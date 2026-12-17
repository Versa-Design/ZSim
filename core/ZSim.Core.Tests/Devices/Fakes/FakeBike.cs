#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Gears;

namespace ZSim.Core.Tests.Devices.Fakes
{
    /// <summary>
    /// Emulates the firmware behind the GATT database of a <see cref="BikeProfile"/>: the periodic sweep (Indoor Bike Data,
    /// Zycle Information, the Zycle Command response of the command written last, the BTP command page) every second or
    /// every 200 ms in race mode (re-armed at once when race mode changes, like BleTxTimerApplyPeriod), control point
    /// indications and Status notifications, the Zycle commands (no echo, CA for unknown commands, Set commands answered
    /// as the matching Get), shifts, BTP page 0x37 writes (masses, ratio snapped to the gear table, a repeated ratio
    /// ignored) and Power Diagram notifications. Bike state survives reconnections.
    /// </summary>
    public sealed class FakeBike
    {
        public const byte ModeBasic = 0x01;
        public const byte ModeErg = 0x02;
        public const byte ModeSimulation = 0x04;

        private static readonly BleUuid CyclingPowerService = BleUuid.FromUInt16(0x1818);
        // A made-up service standing for another vendor's protocol on the same bike: the device layer must never touch it.
        private static readonly BleUuid OtherVendorService = BleUuid.Parse("0a000001-7c1d-4b6e-9f3a-5d2e8c1b4f60");
        // Characteristics of the Zycle service that Zycle reserves: a real bike has them and the device layer must never touch them.
        private static readonly BleUuid ZycleReserved0002 = BleUuid.Parse("db6d0002-a18d-44ae-90f1-38d01dec8f51");
        private static readonly BleUuid ZycleReserved0003 = BleUuid.Parse("db6d0003-a18d-44ae-90f1-38d01dec8f51");
        private static readonly BleUuid ZycleReserved0006 = BleUuid.Parse("db6d0006-a18d-44ae-90f1-38d01dec8f51");
        private static readonly BleUuid ZycleRose = KnownUuids.ZycleRose;

        private readonly IClock clock;
        private bool raceMode;
        private TimeSpan nextSweep;

        // The ratio the bike received last: 1.0 after power-up.
        private float lastReceivedRatio = 1.0f;

        public FakeBike(BikeProfile profile, IClock clock)
        {
            Profile = profile;
            this.clock = clock;

            // Race mode is the rider's setting, stored in the bike; the app only reads it. The fake's rider keeps it on
            // where the firmware has it, and a test about a bike with it off says so.
            RaceMode = profile.SupportsRaceMode;
            nextSweep = clock.Now + Period;
        }

        public BikeProfile Profile { get; }

        public List<FakeGattClient> Connections { get; } = new List<FakeGattClient>();

        public FakeGattClient? Current
        {
            get { return Connections.LastOrDefault(); }
        }

        /// <summary>Called with every new connection before the controller uses it (to set holds).</summary>
        public Action<FakeGattClient>? OnConnectionCreated { get; set; }

        /// <summary>Race mode, a setting the bike keeps. Changing it restarts the notification period from now.</summary>
        public bool RaceMode
        {
            get
            {
                return raceMode;
            }

            set
            {
                if (value != raceMode)
                {
                    raceMode = value;
                    nextSweep = clock.Now + Period;
                }
            }
        }

        /// <summary>The Zycle command written last (0 at boot), whose response the sweep repeats.</summary>
        public ushort CurrentCommand { get; set; }

        /// <summary>Another app or another controller holds the commander role.</summary>
        public bool ControlHeldByOther { get; set; }

        /// <summary>Indications of the next N control point writes are lost.</summary>
        public int DropIndications { get; set; }

        /// <summary>Stops the periodic sweep (the bike goes quiet without dropping the link).</summary>
        public bool Silent { get; set; }

        public byte Mode { get; set; } = ModeBasic;

        public int PowerW { get; set; } = 180;

        public double CadenceRpm { get; set; } = 88.0;

        public double TrueSpeedKmh { get; set; } = 32.4;

        public int DistanceM { get; set; } = 16533;

        public int ElapsedS { get; set; } = 1837;

        public int ResistanceLevel { get; set; } = 5;

        public int TargetPowerW { get; set; }

        public int Chainring { get; set; } = 1;

        public int Sprocket { get; set; } = 5;

        public byte RatioByte { get; set; } = 39;

        public byte[] Cogs { get; set; } = { 34, 50, 34, 30, 27, 24, 21, 19, 17, 15, 14, 13, 12, 11, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };

        /// <summary>Rider mass the firmware uses (a float, default 75 kg).</summary>
        public float UserMassKg { get; set; } = 75.0f;

        /// <summary>Bike mass the firmware uses (a float, default 10 kg).</summary>
        public float BikeMassKg { get; set; } = 10.0f;

        /// <summary>Rider mass of the road model, 0.01 kg (Set Masses; 75 kg after power-up).</summary>
        public ushort RiderMassCentiKg { get; set; } = 7500;

        /// <summary>Bike mass of the road model, 0.01 kg (Set Masses; 10 kg after power-up).</summary>
        public ushort BikeMassCentiKg { get; set; } = 1000;

        /// <summary>Answers Set Masses without applying the bike mass (to test the report of a field not applied).</summary>
        public bool ShouldKeepBikeMass { get; set; }

        public List<byte[]> ControlPointWrites { get; } = new List<byte[]>();

        public List<byte[]> ZycleCommandWrites { get; } = new List<byte[]>();

        /// <summary>Every BTP command write, as written.</summary>
        public List<byte[]> BtpWrites { get; } = new List<byte[]>();

        /// <summary>Clock time of each entry of <see cref="BtpWrites"/>.</summary>
        public List<TimeSpan> BtpWriteTimes { get; } = new List<TimeSpan>();

        /// <summary>Page 0x37 writes whose ratio equalled the previous one and was therefore ignored by the firmware.</summary>
        public int IgnoredRatioWrites { get; private set; }

        public TimeSpan Period
        {
            get { return RaceMode ? TimeSpan.FromMilliseconds(200) : TimeSpan.FromSeconds(1); }
        }

        /// <summary>The gear table the bike runs: every chainring with every sprocket of its cogs on an Infinity, fixed on a ZBike 2.0.</summary>
        public GearTable Table
        {
            get
            {
                if (!Profile.HasZycleService || !Profile.SupportsCogs)
                {
                    return GearTable.ZBike20;
                }

                return GearTable.TryCreate(Cogs, out GearTable? table) ? table : throw new InvalidOperationException("The fake bike's cogs name no chainring or no sprocket.");
            }
        }

        /// <summary>Table index of the engaged chainring and sprocket; 0 when the table has no such pair.</summary>
        public int GearIndex
        {
            get { return Table.TryGetGearIndex(Chainring, Sprocket, out int index) ? index : 0; }
        }

        /// <summary>The octet the firmware notifies for a ratio: (uint32_t)(ratio * 33.333333), truncated.</summary>
        public static byte NotificationOctet(double ratio)
        {
            return (byte)(uint)((double)(float)ratio * 33.333333);
        }

        /// <summary>A 100-octet Power Diagram: 24 pairs (angle, power in 0.1 W) big-endian, then the padding pair (0, point 0).</summary>
        public static byte[] RoseFrame(IReadOnlyList<double> powersW)
        {
            var frame = new byte[100];
            for (int bin = 0; bin < 24; bin++)
            {
                BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(bin * 4), (ushort)(bin * 15));
                BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan((bin * 4) + 2), (ushort)Math.Round(powersW[bin] * 10.0));
            }

            BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(96), 0);
            BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(98), (ushort)Math.Round(powersW[0] * 10.0));
            return frame;
        }

        /// <summary>Puts the bike in gear <paramref name="gearIndex"/> of its table without a notification (a state to start from).</summary>
        public void SetGear(int gearIndex)
        {
            GearTableEntry gear = Table.GetGear(gearIndex);
            Chainring = gear.Chainring;
            Sprocket = gear.Sprocket;
            RatioByte = NotificationOctet(gear.Ratio);
        }

        /// <summary>The rider shifts with the levers to gear <paramref name="gearIndex"/>: consistent indices and octet, BTP page at once.</summary>
        public void ShiftToGear(int gearIndex)
        {
            SetGear(gearIndex);
            if (Profile.HasBtp)
            {
                Current?.Notify(KnownUuids.BtpCommand, BtpFrame());
            }
        }

        /// <summary>One pedal revolution with the motor still: the Power Diagram goes to a subscribed client.</summary>
        public void NotifyRose(IReadOnlyList<double> powersW)
        {
            Current?.Notify(ZycleRose, RoseFrame(powersW));
        }

        /// <summary>Sequence number of the last button event sent.</summary>
        public byte ButtonSequence { get; set; }

        /// <summary>A shifter press as Button Event reports it (five octets); the sequence number counts on by itself.</summary>
        public void PressButton(byte button, bool longPress = false, byte function = 0x50, bool virtualPress = false)
        {
            ButtonSequence = (byte)(ButtonSequence + 1);
            NotifyButtonFrame(new[] { ButtonSequence, button, (byte)(longPress ? 1 : 0), function, (byte)(virtualPress ? 1 : 0) });
        }

        /// <summary>Any octets on the Button Event characteristic (repeats, bad frames).</summary>
        public void NotifyButtonFrame(byte[] frame)
        {
            if (Profile.HasButtonEvents)
            {
                Current?.Notify(KnownUuids.ZycleButtonEvent, frame);
            }
        }

        public FakeGattClient Connect(string platformId)
        {
            var client = new FakeGattClient(platformId, BuildServices(), Profile.MaxMtu);
            Put(client, KnownUuids.ManufacturerName, Profile.Manufacturer);
            Put(client, KnownUuids.ModelNumber, Profile.ModelNumber);
            Put(client, KnownUuids.FirmwareRevision, Profile.FirmwareRevision);
            Put(client, KnownUuids.SerialNumber, Profile.SerialNumber);
            Put(client, KnownUuids.HardwareRevision, Profile.HardwareRevision);
            if (Profile.ResistanceRange != null)
            {
                client.ReadValues[KnownUuids.FtmsSupportedResistanceLevelRange] = Profile.ResistanceRange;
            }

            if (Profile.PowerRange != null)
            {
                client.ReadValues[KnownUuids.FtmsSupportedPowerRange] = Profile.PowerRange;
            }

            client.ReadValues[KnownUuids.ZycleInformation] = InformationFrame();
            client.OnWrite = (characteristic, value, withResponse) => OnWrite(client, characteristic, value);
            Connections.Add(client);
            OnConnectionCreated?.Invoke(client);
            return client;
        }

        /// <summary>Runs the sweeps due at <paramref name="now"/>.</summary>
        public void Advance(TimeSpan now)
        {
            while (now >= nextSweep)
            {
                // Schedule the next sweep first: a race mode change during this one re-arms the timer from now.
                nextSweep += Period;
                Sweep();
            }
        }

        /// <summary>One periodic sweep, in the firmware's order (BLE_Transmit).</summary>
        public void Sweep()
        {
            FakeGattClient? client = Current;
            if (client == null || !client.IsConnected || Silent)
            {
                return;
            }

            if (Profile.HasBtp)
            {
                client.Notify(KnownUuids.BtpCommand, BtpFrame());
            }

            client.Notify(KnownUuids.FtmsIndoorBikeData, IndoorBikeDataFrame());
            if (Profile.HasZycleService)
            {
                client.Notify(KnownUuids.ZycleInformation, InformationFrame());
                client.Notify(KnownUuids.ZycleCommand, CommandResponse());
            }
        }

        /// <summary>The rider shifts: the BTP page goes out at once, Zycle Information shows it on the next sweep.</summary>
        public void Shift(int chainring, int sprocket, byte ratioByte)
        {
            Chainring = chainring;
            Sprocket = sprocket;
            RatioByte = ratioByte;
            if (Profile.HasBtp)
            {
                Current?.Notify(KnownUuids.BtpCommand, BtpFrame());
            }
        }

        public byte[] IndoorBikeDataFrame()
        {
            var frame = new byte[15];
            BinaryPrimitives.WriteUInt16LittleEndian(frame, 0x0874);
            double speedUnits = Profile.SpeedScaleBug ? TrueSpeedKmh * 10.0 : TrueSpeedKmh * 100.0;
            BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(2), (ushort)Math.Round(speedUnits));
            BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(4), (ushort)Math.Round(CadenceRpm * 2.0));
            frame[6] = (byte)DistanceM;
            frame[7] = (byte)(DistanceM >> 8);
            frame[8] = (byte)(DistanceM >> 16);
            BinaryPrimitives.WriteInt16LittleEndian(frame.AsSpan(9), (short)ResistanceLevel);
            BinaryPrimitives.WriteInt16LittleEndian(frame.AsSpan(11), (short)PowerW);
            BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(13), (ushort)ElapsedS);
            return frame;
        }

        public byte[] InformationFrame()
        {
            var frame = new byte[15];
            BinaryPrimitives.WriteUInt16BigEndian(frame, (ushort)PowerW);
            BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(2), (ushort)Math.Round(CadenceRpm));
            BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(4), 1234567u);
            frame[8] = Mode;
            switch (Mode)
            {
                case ModeSimulation:
                    frame[9] = (byte)Chainring;
                    frame[10] = (byte)Sprocket;
                    break;
                case ModeErg:
                    frame[9] = (byte)TargetPowerW;
                    frame[10] = (byte)(TargetPowerW >> 8);
                    break;
                default:
                    frame[9] = (byte)(Profile.ResistanceMax == 20 ? ResistanceLevel * 10 : ResistanceLevel);
                    break;
            }

            BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(11), 512);
            BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(13), 734);
            return frame;
        }

        public byte[] BtpFrame()
        {
            switch (Mode)
            {
                case ModeSimulation:
                    uint user = (uint)(UserMassKg * 100.0);
                    uint bike = (uint)(BikeMassKg * 20.0);
                    return new byte[] { 0x37, (byte)user, (byte)(user >> 8), 0xFF, (byte)(((bike & 0x0F) << 4) | 0x0F), (byte)(bike >> 4), 0x46, RatioByte };
                case ModeErg:
                    int quarterWatts = TargetPowerW * 4;
                    return new byte[] { 0x31, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, (byte)quarterWatts, (byte)(quarterWatts >> 8) };
                default:
                    return new byte[] { 0x30, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, (byte)ResistanceLevel };
            }
        }

        /// <summary>The 28-octet notification for <see cref="CurrentCommand"/>: payload only, zero-padded, CA when unknown.</summary>
        public byte[] CommandResponse()
        {
            var frame = new byte[28];
            byte[] payload;
            switch (CurrentCommand)
            {
                case 0x0001:
                    payload = new[] { Profile.VersionMajor, Profile.VersionMinor };
                    break;
                case 0x1100 when Profile.SupportsCogs:
                    payload = Cogs;
                    break;
                case 0x3007 when Profile.SupportsRaceMode:
                    payload = new[] { RaceMode ? (byte)1 : (byte)0 };
                    break;
                case 0x3009 when Profile.SupportsMasses:
                    payload = new[] { (byte)(RiderMassCentiKg >> 8), (byte)RiderMassCentiKg, (byte)(BikeMassCentiKg >> 8), (byte)BikeMassCentiKg };
                    break;
                default:
                    payload = new byte[] { 0xCA };
                    break;
            }

            payload.CopyTo(frame, 0);
            return frame;
        }

        private static void Put(FakeGattClient client, BleUuid characteristic, string? value)
        {
            if (value != null)
            {
                client.ReadValues[characteristic] = System.Text.Encoding.UTF8.GetBytes(value);
            }
        }

        private static GattCharacteristic Characteristic(BleUuid service, BleUuid uuid, GattCharacteristicProperties properties)
        {
            return new GattCharacteristic(service, uuid, properties);
        }

        private static BleUuid Sig(ushort alias)
        {
            return BleUuid.FromUInt16(alias);
        }

        private IEnumerable<GattService> BuildServices()
        {
            const GattCharacteristicProperties read = GattCharacteristicProperties.Read;
            const GattCharacteristicProperties notify = GattCharacteristicProperties.Notify;
            const GattCharacteristicProperties writeNoResponse = GattCharacteristicProperties.WriteWithoutResponse;

            BleUuid ftms = KnownUuids.FtmsService;
            var ftmsCharacteristics = new List<GattCharacteristic>
            {
                Characteristic(ftms, Sig(0x2ACC), read),
                Characteristic(ftms, KnownUuids.FtmsIndoorBikeData, notify),
            };
            if (Profile.ResistanceRange != null)
            {
                ftmsCharacteristics.Add(Characteristic(ftms, KnownUuids.FtmsSupportedResistanceLevelRange, read));
            }

            if (Profile.PowerRange != null)
            {
                ftmsCharacteristics.Add(Characteristic(ftms, KnownUuids.FtmsSupportedPowerRange, read));
            }

            if (Profile.HasStatus)
            {
                ftmsCharacteristics.Add(Characteristic(ftms, KnownUuids.FtmsStatus, notify));
            }

            if (Profile.HasControlPoint)
            {
                ftmsCharacteristics.Add(Characteristic(ftms, KnownUuids.FtmsControlPoint, GattCharacteristicProperties.Write | GattCharacteristicProperties.Indicate));
            }

            if (Profile.HasFtms)
            {
                yield return new GattService(ftms, ftmsCharacteristics);
            }

            yield return new GattService(CyclingPowerService, new[]
            {
                Characteristic(CyclingPowerService, Sig(0x2A63), notify),
                Characteristic(CyclingPowerService, Sig(0x2A65), read),
                Characteristic(CyclingPowerService, Sig(0x2A5D), read),
            });

            BleUuid dis = KnownUuids.DeviceInformationService;
            var disCharacteristics = new List<GattCharacteristic>();
            AddIfPresent(disCharacteristics, dis, KnownUuids.ManufacturerName, Profile.Manufacturer);
            AddIfPresent(disCharacteristics, dis, KnownUuids.ModelNumber, Profile.ModelNumber);
            AddIfPresent(disCharacteristics, dis, KnownUuids.HardwareRevision, Profile.HardwareRevision);
            AddIfPresent(disCharacteristics, dis, KnownUuids.FirmwareRevision, Profile.FirmwareRevision);
            AddIfPresent(disCharacteristics, dis, KnownUuids.SerialNumber, Profile.SerialNumber);
            yield return new GattService(dis, disCharacteristics);

            if (Profile.HasZycleService)
            {
                BleUuid zycle = KnownUuids.ZycleService;
                var zycleCharacteristics = new List<GattCharacteristic>
                {
                    Characteristic(zycle, KnownUuids.ZycleInformation, read | notify),
                    Characteristic(zycle, KnownUuids.ZycleCommand, writeNoResponse | notify),
                };
                if (Profile.HasInfinityZycleCharacteristics)
                {
                    zycleCharacteristics.Add(Characteristic(zycle, ZycleReserved0002, writeNoResponse | notify | read));
                    zycleCharacteristics.Add(Characteristic(zycle, ZycleReserved0003, writeNoResponse | notify | read));
                    zycleCharacteristics.Add(Characteristic(zycle, ZycleRose, read | notify));
                }

                if (Profile.HasFactory)
                {
                    zycleCharacteristics.Add(Characteristic(zycle, ZycleReserved0006, writeNoResponse | notify | read));
                }

                if (Profile.HasButtonEvents)
                {
                    zycleCharacteristics.Add(Characteristic(zycle, KnownUuids.ZycleButtonEvent, notify));
                }

                yield return new GattService(zycle, zycleCharacteristics);
            }

            if (Profile.HasOtherVendorService)
            {
                yield return new GattService(OtherVendorService, new[]
                {
                    Characteristic(OtherVendorService, BleUuid.Parse("0a000002-7c1d-4b6e-9f3a-5d2e8c1b4f60"), notify),
                    Characteristic(OtherVendorService, BleUuid.Parse("0a000003-7c1d-4b6e-9f3a-5d2e8c1b4f60"), GattCharacteristicProperties.Write | writeNoResponse),
                    Characteristic(OtherVendorService, BleUuid.Parse("0a000004-7c1d-4b6e-9f3a-5d2e8c1b4f60"), GattCharacteristicProperties.Indicate),
                });
            }

            if (Profile.HasBtp)
            {
                BleUuid btp = KnownUuids.BtpService;
                yield return new GattService(btp, new[]
                {
                    Characteristic(btp, KnownUuids.BtpCommand, writeNoResponse | notify),
                    Characteristic(btp, BleUuid.Parse("f03ee004-4910-473c-be46-960948c2f59c"), notify),
                    Characteristic(btp, BleUuid.Parse("f03ee006-4910-473c-be46-960948c2f59c"), notify),
                });
            }
        }

        private static void AddIfPresent(List<GattCharacteristic> list, BleUuid service, BleUuid uuid, string? value)
        {
            if (value != null)
            {
                list.Add(Characteristic(service, uuid, GattCharacteristicProperties.Read));
            }
        }

        private void OnWrite(FakeGattClient client, GattCharacteristic characteristic, byte[] value)
        {
            if (characteristic.Uuid == KnownUuids.FtmsControlPoint)
            {
                OnControlPoint(client, value);
            }
            else if (characteristic.Uuid == KnownUuids.ZycleCommand)
            {
                OnZycleCommand(value);
            }
            else if (characteristic.Uuid == KnownUuids.BtpCommand)
            {
                OnBtpCommand(value);
            }
        }

        // What the bike does with the page (the ZBike 2.0 does the same).
        private void OnBtpCommand(byte[] value)
        {
            BtpWrites.Add(value);
            BtpWriteTimes.Add(clock.Now);
            if (value.Length < 8 || value[0] != 0x37)
            {
                return;
            }

            float user = (float)((float)(value[1] | (value[2] << 8)) * 0.01f);
            UserMassKg = user > 0 && user < 200 ? user : 75.0f;
            float bike = (float)((((value[4] & 0xF0) >> 4) | (value[5] << 4)) * 0.05);
            BikeMassKg = bike > 0 && bike < 50 ? bike : 10.0f;
            float ratio = (float)(value[7] * 0.03);
            if (ratio == lastReceivedRatio)
            {
                IgnoredRatioWrites++;
                return;
            }

            lastReceivedRatio = ratio;
            SetGear(Table.SnapToGear(ratio));
        }

        private void OnZycleCommand(byte[] value)
        {
            ZycleCommandWrites.Add(value);
            if (value.Length < 2)
            {
                return;
            }

            var id = (ushort)((value[0] << 8) | value[1]);
            CurrentCommand = id;
            if (id == 0x3008 && Profile.SupportsMasses)
            {
                // Each field applies on its own when in range; 0xFFFF keeps it.
                if (value.Length >= 6)
                {
                    var rider = (ushort)((value[2] << 8) | value[3]);
                    var bike = (ushort)((value[4] << 8) | value[5]);
                    if (rider >= 4000 && rider <= 12000)
                    {
                        RiderMassCentiKg = rider;
                    }

                    if (bike >= 300 && bike <= 5000 && !ShouldKeepBikeMass)
                    {
                        BikeMassCentiKg = bike;
                    }
                }

                CurrentCommand = 0x3009;
            }
        }

        private void OnControlPoint(FakeGattClient client, byte[] value)
        {
            ControlPointWrites.Add(value);
            byte opCode = value[0];
            byte result = Evaluate(value, out byte[]? status);
            if (DropIndications > 0)
            {
                DropIndications--;
                return;
            }

            client.Notify(KnownUuids.FtmsControlPoint, new byte[] { 0x80, opCode, result });
            if (result == 0x01 && status != null && Profile.SendsStatus && Profile.HasStatus)
            {
                client.Notify(KnownUuids.FtmsStatus, status);
            }
        }

        private byte Evaluate(byte[] value, out byte[]? status)
        {
            status = null;
            bool validating = Profile.Rules == ControlPointRules.Infinity140 || Profile.Rules == ControlPointRules.Generic;
            bool arbitrated = Profile.Rules != ControlPointRules.ZBike20;
            switch (value[0])
            {
                case 0x00:
                    return Profile.Rules == ControlPointRules.Generic && ControlHeldByOther ? (byte)0x05 : (byte)0x01;

                case 0x04:
                    {
                        if (value.Length < 2)
                        {
                            return validating ? (byte)0x03 : (byte)0x01;
                        }

                        int level = value[1];
                        if (level > Profile.ResistanceMax)
                        {
                            if (validating)
                            {
                                return 0x03;
                            }

                            level = Profile.ResistanceMax;
                        }

                        if (arbitrated && ControlHeldByOther)
                        {
                            return 0x05;
                        }

                        Mode = ModeBasic;
                        ResistanceLevel = level;
                        status = new byte[] { 0x07, (byte)level };
                        return 0x01;
                    }

                case 0x05:
                    {
                        if (value.Length < 3)
                        {
                            return validating ? (byte)0x03 : (byte)0x01;
                        }

                        int watts = BinaryPrimitives.ReadInt16LittleEndian(value.AsSpan(1));
                        if (watts < 0 || watts > Profile.PowerMax)
                        {
                            if (validating)
                            {
                                return 0x03;
                            }

                            watts = Math.Max(0, Math.Min(Profile.PowerMax, watts));
                        }

                        if (arbitrated && ControlHeldByOther)
                        {
                            return 0x05;
                        }

                        Mode = ModeErg;
                        TargetPowerW = watts;
                        status = new byte[] { 0x08, (byte)watts, (byte)(watts >> 8) };
                        return 0x01;
                    }

                case 0x11:
                    if (value.Length < 7)
                    {
                        return validating ? (byte)0x03 : (byte)0x01;
                    }

                    if (arbitrated && ControlHeldByOther)
                    {
                        return 0x05;
                    }

                    Mode = ModeSimulation;
                    status = new byte[7];
                    status[0] = 0x12;
                    Array.Copy(value, 1, status, 1, 6);
                    return 0x01;

                default:
                    return Profile.Rules == ControlPointRules.ZBike20 ? (byte)0x01 : (byte)0x02;
            }
        }
    }
}
