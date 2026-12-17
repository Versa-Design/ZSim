#nullable enable
using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading.Tasks;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Gears;
using ZSim.Core.Protocol.Btp;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Devices.ZBike
{
    /// <summary>
    /// Connects to a ZBike Infinity, a ZBike 2.0 or (behind a flag) a generic FTMS trainer, configures it, caches its
    /// telemetry, follows its gear and serialises its control writes (5.1.3-5.1.5 and 5.2.5).
    /// </summary>
    /// <remarks>
    /// Configuration sequence, after the link is up: request MTU 185; discover; read Device Information; read Supported
    /// Resistance Level Range and Supported Power Range and derive <see cref="Capabilities"/>; enable control point
    /// indications, then notifications on Indoor Bike Data, Fitness Machine Status, Zycle Information, Zycle Command, the
    /// Power Diagram (while <see cref="SubscribeRoseAsync"/> is in force) and the BTP command (UseBtpInstantGearEvents);
    /// on a bike with the Zycle service send Get Race Mode first, then Version and Get Cogs (which gives the gear
    /// table); FTMS Request Control; Ready. Race mode is a setting stored in the bike that belongs
    /// to the rider: the app never changes it, it reads it and works with the rate it finds (five notifications per
    /// second with race mode on, one per second otherwise; a bike without race mode answers <c>CA</c> and sends one per
    /// second). Zycle Command answers carry no command echo and repeat every tick for whatever command
    /// was written last, so each answer is the first notification after the write that differs from the frame repeated
    /// before it (an identical frame is accepted on its second arrival). The rider masses given to
    /// <see cref="SetRiderAsync"/> are written again after every (re)connection, once the bike reports its gear.
    /// </remarks>
    public sealed class ZBikeDeviceController : BleDeviceController
    {
        /// <summary>Notification period of the bikes (1 Hz).</summary>
        public static readonly TimeSpan NominalPeriod = TimeSpan.FromSeconds(1);

        /// <summary>Notification period of an Infinity in race mode (5 Hz).</summary>
        public static readonly TimeSpan RaceModePeriod = TimeSpan.FromMilliseconds(200);

        // A 28-octet Zycle Command notification needs an ATT MTU of 31, the 100-octet Power Diagram 103.
        private const int ZycleCommandMinimumMtu = 31;
        private const int RoseMinimumMtu = 103;

        private readonly ZBikeControllerOptions options;
        private readonly TelemetryCache<BikeTelemetry> telemetry;
        private readonly TelemetryCache<ZycleInformation> zycleInformation;
        private readonly GearTracker gears;
        private readonly BtpGearWriter gearWriter;
        private Link? link;
        private bool roseRequested;
        private readonly System.Collections.Generic.Dictionary<string, BikeRefusal> refusals = new System.Collections.Generic.Dictionary<string, BikeRefusal>();
        private bool massesWanted;
        private double wantedRiderKg;
        private double wantedBikeKg;
        private ControlResult? disconnectRelease;

        public ZBikeDeviceController(
            IBleConnector connector,
            IBleScanner? scanner,
            IDispatcher dispatcher,
            IClock clock,
            ZBikeControllerOptions? options = null,
            ReconnectPolicy? reconnectPolicy = null)
            : this(connector, scanner, dispatcher, clock, reconnectPolicy, options ?? new ZBikeControllerOptions())
        {
        }

        private ZBikeDeviceController(
            IBleConnector connector,
            IBleScanner? scanner,
            IDispatcher dispatcher,
            IClock clock,
            ReconnectPolicy? reconnectPolicy,
            ZBikeControllerOptions options)
            : base(connector, scanner, dispatcher, clock, options, reconnectPolicy)
        {
            this.options = options;
            TimeSpan staleAfter = TelemetryCache<BikeTelemetry>.StaleAfterFor(NominalPeriod, options.StalenessFactor);
            telemetry = new TelemetryCache<BikeTelemetry>(staleAfter);
            zycleInformation = new TelemetryCache<ZycleInformation>(staleAfter);
            gears = new GearTracker(Report, RaiseGear);
            gearWriter = new BtpGearWriter(Clock, Timers, options.GearWriteInterval, () => gears.Table, () => gears.State, Report);
        }

        /// <summary>
        /// A trainer seen while scanning (Fitness Machine, Zycle or BTP service, or a ZBike name), with the ZBike
        /// its name denotes or <see cref="BikeModel.Unknown"/>: whether it is a Zycle trainer is known only after connecting
        /// (<see cref="RefusalOf"/>).
        /// </summary>
        public event Action<BleAdvertisement, BikeModel>? BikeDiscovered;

        /// <summary>A trainer was refused after service discovery (platform id, reason); see <see cref="RefusalOf"/>.</summary>
        public event Action<string, BikeRefusal>? Refused;

        /// <summary>Every decoded Indoor Bike Data notification (1 Hz, 5 Hz in race mode).</summary>
        public event Action<BikeTelemetry>? TelemetryReceived;

        /// <summary>Every decoded Zycle Information notification (Infinity).</summary>
        public event Action<ZycleInformation>? ZycleInformationReceived;

        /// <summary>
        /// A change of the reported gear, from either channel, resolved against <see cref="GearTable"/>: an instant event
        /// the moment the BTP octet changes, a periodic one when the Zycle Information indices change (a lever shift raises
        /// both, with the same table index), and a periodic one when Zycle Information overrides an instant report that
        /// disagreed. <see cref="CurrentGear"/> holds the reconciled result.
        /// </summary>
        public event Action<GearEvent>? GearChanged;

        /// <summary>Fitness Machine Status notifications: targets changed by this app, the other link, the handlebar buttons or another controller.</summary>
        public event Action<FtmsStatus>? StatusReceived;

        /// <summary>A pedal stroke, while <see cref="SubscribeRoseAsync"/> is in force (Infinity).</summary>
        public event Action<RoseFrame>? RoseReceived;

        /// <summary>
        /// A shifter button was pressed (Infinity firmware 1.42 and later, <see cref="HasButtonEvents"/>): every button,
        /// short or long, whatever the bike's keymap does with it. Each press is raised once.
        /// </summary>
        public event Action<ZycleButtonEvent>? ButtonPressed;

        public BikeModel Model { get; private set; }

        /// <summary>The connected product's name for the screen: the DIS model string, else the advertised name.</summary>
        public string? ProductName { get; private set; }

        /// <summary>Capabilities of the last configured connection; null before the first one.</summary>
        public BikeCapabilities? Capabilities { get; private set; }

        /// <summary>Raw and decoded Zycle Command responses of the last configuration (Infinity).</summary>
        public ZycleCommandResponses ZycleResponses { get; private set; } = ZycleCommandResponses.None;

        /// <summary>Whether the bike takes Set Masses: unknown until the first answer of a connection.</summary>
        public MassesSupport MassesSupport { get; private set; }

        /// <summary>The rider mass the bike reported in use after the last Set Masses, kg; null until one was answered.</summary>
        public double? RiderMassInUseKg { get; private set; }

        /// <summary>The bike mass the bike reported in use after the last Set Masses, kg; null until one was answered.</summary>
        public double? BikeMassInUseKg { get; private set; }

        /// <summary>True when the bike has race mode on (Get Race Mode answered 1): it notifies five times per second.</summary>
        public bool IsRaceModeActive { get; private set; }

        /// <summary>1 s, or 200 ms in race mode.</summary>
        public TimeSpan NominalTelemetryPeriod
        {
            get { return IsRaceModeActive ? RaceModePeriod : NominalPeriod; }
        }

        /// <summary>Age beyond which telemetry is stale: 2.5 × <see cref="NominalTelemetryPeriod"/>.</summary>
        public TimeSpan TelemetryStaleAfter
        {
            get { return telemetry.StaleAfter; }
        }

        /// <summary>Result of the Request Control sent during configuration (or by <see cref="RequestControlAsync"/>).</summary>
        public ControlResult? RequestControlResult { get; private set; }

        /// <summary>The last gear event, from either channel.</summary>
        public GearEvent? LastGear { get; private set; }

        /// <summary>
        /// The bike's gear table: on an Infinity the one built from its Get Cogs answer (null when that answer is missing),
        /// on a ZBike 2.0 its fixed 15 ratios, null on a trainer without gears and until known.
        /// </summary>
        public GearTable? GearTable
        {
            get { return gears.Table; }
        }

        /// <summary>The gear the bike is in, reconciled from both channels; null until it reports one (simulation mode).</summary>
        public GearState? CurrentGear
        {
            get { return gears.State; }
        }

        /// <summary>
        /// Where app-driven shifting is heading: the gear waiting for the debounce, else one written but not reported back
        /// yet, else <see cref="CurrentGear"/>. Shift up or down from here so that quick presses add up.
        /// </summary>
        public int? ShiftTarget
        {
            get { return gearWriter.Target; }
        }

        /// <summary>True while the Power Diagram is subscribed on the current connection.</summary>
        /// <summary>True while the connected bike reports its button presses (<see cref="ButtonPressed"/>).</summary>
        public bool HasButtonEvents
        {
            get { return link?.ButtonEvents == true; }
        }

        public bool IsRoseSubscribed
        {
            get { return link?.RoseSubscribed == true; }
        }

        public bool IsTelemetryStale
        {
            get { return telemetry.IsStale(Clock.Now); }
        }

        public bool IsZycleInformationStale
        {
            get { return zycleInformation.IsStale(Clock.Now); }
        }

        private protected override BleScanFilter ScanFilter
        {
            get { return TrainerScanFilter(); }
        }

        /// <summary>
        /// The scan filter for trainers (this controller's, and the split lobby's): what a Zycle trainer may advertise.
        /// Whether it is one waits for service discovery.
        /// </summary>
        public static BleScanFilter TrainerScanFilter()
        {
            return new BleScanFilter(
                new[] { KnownUuids.FtmsService, KnownUuids.ZycleService, KnownUuids.BtpService },
                new[] { BikeModelDetector.InfinityName, BikeModelDetector.ZBike20Name, BikeModelDetector.ZProName });
        }

        /// <summary>
        /// An advertisement worth connecting to find out: a Fitness Machine, Zycle or BTP service, or a Zycle
        /// trainer's name. Heart-rate straps and everything else are not.
        /// </summary>
        public static bool IsTrainerCandidate(BleAdvertisement advertisement)
        {
            return BikeModelDetector.FromAdvertisement(advertisement.LocalName) != BikeModel.Unknown
                || advertisement.LocalName == BikeModelDetector.ZProName
                || advertisement.HasService(KnownUuids.FtmsService)
                || advertisement.HasService(KnownUuids.ZycleService)
                || advertisement.HasService(KnownUuids.BtpService);
        }

        public bool TryGetTelemetry(out BikeTelemetry sample)
        {
            return telemetry.TryGetLatest(out sample);
        }

        public bool TryGetZycleInformation(out ZycleInformation information)
        {
            return zycleInformation.TryGetLatest(out information);
        }

        /// <summary>
        /// Set Indoor Bike Simulation Parameters (0x11), coalesced: while a write is in flight only the latest pending
        /// parameters go out. Values that do not fit the wire fields are refused with InvalidParameter without writing.
        /// </summary>
        public Task<ControlResult> SetSimulationAsync(double gradePercent, double windSpeedMps, double crr, double cwKgPerM)
        {
            if (!TryGetControlQueue(out ControlWriteQueue? queue, out ControlResult refusal))
            {
                return Task.FromResult(refusal);
            }

            byte[] frame;
            try
            {
                frame = FtmsControlPointCodec.EncodeSetIndoorBikeSimulation(new IndoorBikeSimulationParameters(windSpeedMps, gradePercent, crr, cwKgPerM));
            }
            catch (ArgumentOutOfRangeException exception)
            {
                Report("Simulation parameters refused before writing: " + exception.Message);
                return Task.FromResult(ControlResult.InvalidParameter);
            }

            return queue.EnqueueAsync(frame, coalesce: true);
        }

        /// <summary>Set Target Power (0x05, ERG). A target outside the bike's Supported Power Range is refused with InvalidParameter without writing.</summary>
        public Task<ControlResult> SetTargetPowerAsync(int watts)
        {
            if (!TryGetControlQueue(out ControlWriteQueue? queue, out ControlResult refusal))
            {
                return Task.FromResult(refusal);
            }

            FtmsSupportedRange? range = Capabilities?.PowerRange;
            if ((range.HasValue && !range.Value.Contains(watts)) || watts < short.MinValue || watts > short.MaxValue)
            {
                Report("Target power " + watts + " W is outside " + (range?.ToString() ?? "the field") + "; not written.");
                return Task.FromResult(ControlResult.InvalidParameter);
            }

            return queue.EnqueueAsync(FtmsControlPointCodec.EncodeSetTargetPower(watts));
        }

        /// <summary>
        /// Set Target Resistance Level (0x04, basic mode), <paramref name="level"/> on the bike's own scale (0-20 on
        /// Infinity 1.40+, 0-200 before and on the ZBike 2.0: see <see cref="BikeCapabilities.ResistanceMax"/>). A level
        /// outside the reported range is refused with InvalidParameter without writing.
        /// </summary>
        public Task<ControlResult> SetResistanceAsync(int level)
        {
            if (!TryGetControlQueue(out ControlWriteQueue? queue, out ControlResult refusal))
            {
                return Task.FromResult(refusal);
            }

            FtmsSupportedRange? range = Capabilities?.ResistanceRange;
            if ((range.HasValue && !range.Value.Contains(level)) || level < byte.MinValue || level > byte.MaxValue)
            {
                Report("Resistance level " + level + " is outside " + (range?.ToString() ?? "the field") + "; not written.");
                return Task.FromResult(ControlResult.InvalidParameter);
            }

            return queue.EnqueueAsync(FtmsControlPointCodec.EncodeSetTargetResistanceLevel(level));
        }

        /// <summary>FTMS Request Control (0x00); updates <see cref="RequestControlResult"/>.</summary>
        public async Task<ControlResult> RequestControlAsync()
        {
            if (!TryGetControlQueue(out ControlWriteQueue? queue, out ControlResult refusal))
            {
                return refusal;
            }

            ControlResult result = await queue.EnqueueAsync(FtmsControlPointCodec.EncodeRequestControl()).ConfigureAwait(false);
            RequestControlResult = result;
            return result;
        }

        /// <summary>
        /// Releases the brake as the public guide's rule 10 prescribes: Set Target Resistance Level 0 (the bottom of the
        /// reported range). The firmware keeps the last target after a disconnect; <see cref="BleDeviceController.DisconnectAsync"/>
        /// calls this first. Call it too at ride end; on app exit call <see cref="ReleaseOnAppExitAsync"/>.
        /// </summary>
        public Task<ControlResult> ReleaseBrakeAsync()
        {
            if (!TryGetControlQueue(out ControlWriteQueue? queue, out ControlResult refusal))
            {
                return Task.FromResult(refusal);
            }

            return queue.EnqueueAsync(ReleaseBrakeFrame());
        }

        /// <summary>
        /// Entry point for the Unity shell's application-quit hook: ends the ride (no reconnection),
        /// releases the brake with Set Target Resistance Level 0 when Ready, because the firmware keeps the last target in
        /// force after a disconnect, and closes the link, as <see cref="BleDeviceController.DisconnectAsync"/> does. The
        /// release write goes out at once (behind a control write already in flight); keep pumping the dispatcher and
        /// calling <see cref="BleDeviceController.Tick"/> until the task completes or the exit budget runs out. Returns
        /// the result of the release write: NotSupported for a trainer without control point, Disconnected when there
        /// was no Ready connection.
        /// </summary>
        public async Task<ControlResult> ReleaseOnAppExitAsync()
        {
            IsRideActive = false;
            Link? current = link;
            bool ready = State == ConnectionState.Ready && current != null && current.Session.IsActive && !current.Session.DisconnectRequested;
            bool hasControlPoint = current?.ControlQueue != null;
            disconnectRelease = null;
            await DisconnectAsync().ConfigureAwait(false);
            if (!ready)
            {
                return ControlResult.Disconnected;
            }

            if (!hasControlPoint)
            {
                return ControlResult.NotSupported;
            }

            return disconnectRelease ?? ControlResult.Disconnected;
        }

        /// <summary>
        /// Shifts to gear <paramref name="tableIndex"/> of <see cref="GearTable"/> (1 = easiest) through the interim BTP
        /// page 0x37, behind the UseBtpGearWrite flag: NotSupported while it is off, on a
        /// trainer without the BTP service and without a gear table. Requests are debounced: a burst writes only the final
        /// target, at most once per <see cref="ZBikeControllerOptions.GearWriteInterval"/>, and every caller of the burst
        /// gets the result of that write. Success means the page was written (write without response); the bike confirms
        /// through <see cref="GearChanged"/>. A gear the bike is already in is not written; a gear no ratio octet can
        /// select (within 0.03 of an easier one) is InvalidParameter.
        /// </summary>
        public Task<ControlResult> ShiftToAsync(int tableIndex)
        {
            if (!options.UseBtpGearWrite)
            {
                return Task.FromResult(ControlResult.NotSupported);
            }

            if (!TryGetReadyLink(out _))
            {
                return Task.FromResult(ControlResult.Disconnected);
            }

            return gearWriter.RequestShift(tableIndex);
        }

        /// <summary>
        /// Gives the bike the rider's and the bike's mass (the firmware's road model uses them; it defaults to 75 + 10 kg)
        /// through the interim BTP page 0x37, behind the UseBtpGearWrite flag (NotSupported while it is off). The page
        /// carries a ratio octet that lands on the current gear, so the gear does not move; the write therefore waits until
        /// the bike reports its gear (simulation mode), goes out with the next shift if one comes first, and is repeated
        /// after every (re)connection: masses given while not connected answer Disconnected and are written once
        /// connected. The firmware accepts 0-200 kg and 0-50 kg; anything else is InvalidParameter.
        /// </summary>
        public Task<ControlResult> SetRiderAsync(double userKg, double bikeKg)
        {
            if (!options.UseBtpGearWrite)
            {
                return Task.FromResult(ControlResult.NotSupported);
            }

            if (!TryGetReadyLink(out _))
            {
                return Task.FromResult(gearWriter.KeepRider(userKg, bikeKg) ? ControlResult.Disconnected : ControlResult.InvalidParameter);
            }

            return gearWriter.RequestRider(userKg, bikeKg);
        }

        /// <summary>
        /// Gives the bike the rider's and the bike's mass with the Zycle Set Masses command (0x3008; the firmware's road model
        /// uses them and starts at 75 + 10 kg on every power-up). The masses stand: they are sent
        /// again after every (re)connection, and given while not connected they go out once connected (Disconnected now).
        /// They are brought into the range the bike applies (rider 40-120 kg, bike 3-50 kg). The answer carries the masses
        /// in use (<see cref="RiderMassInUseKg"/>, <see cref="BikeMassInUseKg"/>); a field the bike did not apply is
        /// reported. A firmware without the command answers CA: <see cref="MassesSupport"/> becomes NotSupported and
        /// nothing more is sent on that connection (no BTP fallback; the bike rides at 75 + 10 kg).
        /// </summary>
        public async Task<ZycleCommandResult> SetMassesAsync(double riderKg, double bikeKg)
        {
            if (double.IsNaN(riderKg) || double.IsNaN(bikeKg) || riderKg <= 0.0 || bikeKg <= 0.0)
            {
                return ZycleCommandResult.Refused(ControlResult.InvalidParameter);
            }

            massesWanted = true;
            wantedRiderKg = riderKg;
            wantedBikeKg = bikeKg;
            if (MassesSupport == MassesSupport.NotSupported)
            {
                return ZycleCommandResult.Refused(ControlResult.NotSupported);
            }

            if (!TryGetReadyLink(out _))
            {
                return ZycleCommandResult.Refused(ControlResult.Disconnected);
            }

            byte[] frame = WantedMassesFrame(out ushort rider, out ushort bike);
            ZycleCommandResult result = await SendZycleAsync(ZycleCommand.SetMasses, frame).ConfigureAwait(false);
            ApplyMassesAnswer(result, rider, bike);
            return result;
        }

        /// <summary>
        /// Subscribes to the Power Diagram for the pedal-stroke panel: <see cref="RoseReceived"/> then fires once per pedal
        /// stroke. Only on an Infinity whose ATT MTU is at least 103 (the frame is 100 octets): NotSupported otherwise. The
        /// request stands until <see cref="UnsubscribeRoseAsync"/> and is applied again on every (re)connection; while not
        /// connected the result is Disconnected.
        /// </summary>
        public async Task<ControlResult> SubscribeRoseAsync()
        {
            roseRequested = true;
            if (!TryGetReadyLink(out Link? current))
            {
                return ControlResult.Disconnected;
            }

            if (current.Rose == null)
            {
                return ControlResult.NotSupported;
            }

            if (current.RoseSubscribed)
            {
                return ControlResult.Success;
            }

            try
            {
                await EnableRoseAsync(current).ConfigureAwait(false);
                return ControlResult.Success;
            }
            catch (Exception) when (!current.Session.IsActive)
            {
                return ControlResult.Disconnected;
            }
            catch (Exception exception)
            {
                Report("Power Diagram subscription failed: " + exception.Message);
                return ControlResult.OperationFailed;
            }
        }

        /// <summary>Ends the Power Diagram subscription (CCCD back to 0) and the standing request.</summary>
        public async Task<ControlResult> UnsubscribeRoseAsync()
        {
            roseRequested = false;
            Link? current = link;
            if (current == null || current.Rose == null || !current.RoseSubscribed)
            {
                return ControlResult.Success;
            }

            current.RoseSubscribed = false;
            if (!current.Session.IsActive)
            {
                return ControlResult.Success;
            }

            try
            {
                await current.Session.UnsubscribeAsync(current.Rose).ConfigureAwait(false);
                return ControlResult.Success;
            }
            catch (Exception) when (!current.Session.IsActive)
            {
                return ControlResult.Success;
            }
            catch (Exception exception)
            {
                Report("Power Diagram unsubscription failed: " + exception.Message);
                return ControlResult.OperationFailed;
            }
        }

        /// <summary>
        /// Sends a Zycle command without parameters, Version or a Get (cogs, race mode, masses), after any
        /// command still waiting for its answer. A Get Cogs answer refreshes
        /// <see cref="GearTable"/>, a race mode answer <see cref="IsRaceModeActive"/>. A command that takes parameters is
        /// InvalidParameter.
        /// </summary>
        public Task<ZycleCommandResult> QueryZycleAsync(ZycleCommand query)
        {
            byte[] frame;
            try
            {
                frame = ZycleCommandCodec.EncodeRequest(query);
            }
            catch (ArgumentException)
            {
                return Task.FromResult(ZycleCommandResult.Refused(ControlResult.InvalidParameter));
            }

            return SendZycleAsync(query, frame);
        }

        /// <summary>
        /// Why the trainer with <paramref name="platformId"/> was refused the last time it was connected in this session
        /// (<see cref="BikeRefusal.None"/>: never refused, or accepted since).
        /// </summary>
        public BikeRefusal RefusalOf(string? platformId)
        {
            return platformId != null && refusals.TryGetValue(platformId, out BikeRefusal refusal) ? refusal : BikeRefusal.None;
        }

        private protected override void OnAdvertisement(BleAdvertisement advertisement)
        {
            if (IsTrainerCandidate(advertisement))
            {
                BikeDiscovered?.Invoke(advertisement, BikeModelDetector.FromAdvertisement(advertisement.LocalName));
            }
        }

        private void Refuse(BikeRefusal refusal, string message)
        {
            string? id = PlatformId;
            if (id != null)
            {
                refusals[id] = refusal;
                Refused?.Invoke(id, refusal);
            }

            throw new UnsupportedDeviceException(message);
        }

        private protected override async Task ConfigureAsync(DeviceSession session)
        {
            var current = new Link(session);
            session.Context = current;
            link = current;
            GattServiceCollection services = session.Services;

            DeviceInformation information = await ReadDeviceInformationAsync(session).ConfigureAwait(false);
            bool hasFtms = services.Contains(KnownUuids.FtmsService);
            bool hasZycleService = services.Contains(KnownUuids.ZycleService);
            bool isZycle = BikeModelDetector.IsZycleDevice(hasZycleService, services.Contains(KnownUuids.BtpService));
            BikeModel model = BikeModelDetector.Detect(AdvertisedName, information.ModelNumber, isZycle);
            string shownName = BikeModelDetector.ProductName(information.ModelNumber, AdvertisedName) ?? PlatformId ?? "the trainer";
            if (!isZycle)
            {
                Refuse(BikeRefusal.NotZycle, "'" + shownName + "' is not a Zycle device: it has neither the Zycle service nor the legacy BTP service.");
            }

            if (!hasFtms)
            {
                Refuse(BikeRefusal.NoFitnessMachine, "'" + shownName + "' has no Fitness Machine Service (0x1826), which ZSim rides through.");
            }

            if (PlatformId != null)
            {
                refusals.Remove(PlatformId);
            }

            GattCharacteristic indoorBikeData = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData)
                ?? throw new UnsupportedDeviceException("The Fitness Machine Service has no Indoor Bike Data (0x2AD2).");
            GattCharacteristic? controlPoint = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsControlPoint);
            GattCharacteristic? status = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsStatus);
            GattCharacteristic? information0001 = services.FindCharacteristic(KnownUuids.ZycleService, KnownUuids.ZycleInformation);
            GattCharacteristic? command = services.FindCharacteristic(KnownUuids.ZycleService, KnownUuids.ZycleCommand);
            GattCharacteristic? rose = services.FindCharacteristic(KnownUuids.ZycleService, KnownUuids.ZycleRose);
            // The BTP page is also the only gear readout of a ZBike 2.0 without the Zycle service (before V1.16).
            GattCharacteristic? btpCommand = options.UseBtpInstantGearEvents || options.UseBtpGearWrite || (model == BikeModel.ZBike20 && !hasZycleService)
                ? services.FindCharacteristic(KnownUuids.BtpService, KnownUuids.BtpCommand)
                : null;

            // Instant gear events with their flag; with the gear-write flag alone also on a bike whose only gear readout
            // they are (the ZBike 2.0): a write that only changes the masses has to know the current gear.
            bool subscribeBtp = btpCommand != null && (options.UseBtpInstantGearEvents || !hasZycleService);
            bool hasGearTable = model == BikeModel.ZBikeInfinity || model == BikeModel.ZBike20;
            GattCharacteristic? gearWrite = options.UseBtpGearWrite && hasGearTable ? btpCommand : null;
            bool roseCapable = rose != null && session.Mtu.HasValue && session.Mtu.Value >= RoseMinimumMtu;

            FtmsSupportedRange? resistanceRange = await ReadRangeAsync(
                session,
                services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsSupportedResistanceLevelRange),
                "Supported Resistance Level Range").ConfigureAwait(false);
            FtmsSupportedRange? powerRange = await ReadRangeAsync(
                session,
                services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsSupportedPowerRange),
                "Supported Power Range").ConfigureAwait(false);

            BikeCapabilities capabilities = BikeCapabilities.Derive(
                model,
                information.FirmwareRevision,
                resistanceRange,
                powerRange,
                hasZycleService: hasZycleService,
                hasControlPoint: controlPoint != null,
                hasInstantGearEvents: subscribeBtp,
                hasGearWrite: gearWrite != null,
                hasRose: roseCapable);
            CheckFirmwareAgainstRanges(capabilities, information.FirmwareRevision);
            Model = model;
            ProductName = BikeModelDetector.ProductName(information.ModelNumber, AdvertisedName);
            Capabilities = capabilities;
            current.SpeedScaleBug = capabilities.SpeedScaleBug;
            current.Rose = roseCapable ? rose : null;
            ZycleResponses = ZycleCommandResponses.None;
            RequestControlResult = null;
            ApplyRaceMode(false);
            MassesSupport = MassesSupport.Unknown;
            RiderMassInUseKg = null;
            BikeMassInUseKg = null;
            gears.Reset(model == BikeModel.ZBike20 ? Gears.GearTable.ZBike20 : null);
            gearWriter.Attach(session, gearWrite);

            if (controlPoint != null)
            {
                var queue = new ControlWriteQueue(Clock, frame => session.WriteUnguardedAsync(controlPoint, frame, withResponse: true), options.ControlTimeout);
                current.ControlQueue = queue;
                await session.SubscribeAsync(controlPoint, indicate: true, (value, arrival) => queue.HandleIndication(value)).ConfigureAwait(false);
            }

            await session.SubscribeAsync(indoorBikeData, indicate: false, (value, arrival) => OnIndoorBikeData(current, value, arrival)).ConfigureAwait(false);
            if (status != null)
            {
                await session.SubscribeAsync(status, indicate: false, (value, arrival) => OnStatus(value)).ConfigureAwait(false);
            }

            if (information0001 != null)
            {
                await session.SubscribeAsync(information0001, indicate: false, (value, arrival) => OnZycleInformation(value, arrival)).ConfigureAwait(false);
            }

            if (command != null)
            {
                var channel = new ZycleCommandChannel(session, command, options.ZycleCommandTimeout, Report);
                current.Zycle = channel;
                await session.SubscribeAsync(command, indicate: false, (value, arrival) => channel.OnNotification(value)).ConfigureAwait(false);
            }

            GattCharacteristic? buttonEvent = services.FindCharacteristic(KnownUuids.ZycleService, KnownUuids.ZycleButtonEvent);
            if (buttonEvent != null)
            {
                try
                {
                    current.ButtonEvents = true;
                    await session.SubscribeAsync(buttonEvent, indicate: false, (value, arrival) => OnButtonEvent(current, value)).ConfigureAwait(false);
                }
                catch (Exception exception) when (session.IsActive && !(exception is OperationCanceledException))
                {
                    current.ButtonEvents = false;
                    Report("Button Event subscription failed: " + exception.Message);
                }
            }

            if (current.Rose != null && roseRequested)
            {
                try
                {
                    await EnableRoseAsync(current).ConfigureAwait(false);
                }
                catch (Exception exception) when (session.IsActive && !(exception is OperationCanceledException))
                {
                    Report("Power Diagram subscription failed: " + exception.Message);
                }
            }

            if (subscribeBtp)
            {
                await session.SubscribeAsync(btpCommand!, indicate: false, (value, arrival) => OnBtpCommand(value, arrival)).ConfigureAwait(false);
            }

            if (current.Zycle != null)
            {
                await RunZycleCommandsAsync(current).ConfigureAwait(false);
            }

            if (model == BikeModel.ZBikeInfinity && gears.Table == null)
            {
                Report("The bike's chainrings and sprockets could not be read; its gear is not shown on this connection.");
            }

            if (current.ControlQueue != null)
            {
                ControlResult result = await current.ControlQueue.EnqueueAsync(FtmsControlPointCodec.EncodeRequestControl()).ConfigureAwait(false);
                session.ThrowIfInactive();
                RequestControlResult = result;
                if (result != ControlResult.Success)
                {
                    Report("Request Control answered " + result + "; telemetry continues and control writes may be refused.");
                }
            }

            gearWriter.OnConfigured();
        }

        private protected override async Task BeforeUserDisconnectAsync(DeviceSession session)
        {
            if (!(session.Context is Link current))
            {
                return;
            }

            gearWriter.CancelPending(ControlResult.Disconnected);
            if (current.ControlQueue == null)
            {
                return;
            }

            current.ControlQueue.CancelPending(ControlResult.Disconnected);
            ControlResult result = await current.ControlQueue.EnqueueAsync(ReleaseBrakeFrame()).ConfigureAwait(false);
            disconnectRelease = result;
            if (result != ControlResult.Success)
            {
                Report("Brake release before disconnecting: " + result + ".");
            }
        }

        private protected override void OnSessionEnded(DeviceSession session)
        {
            if (!(session.Context is Link ended))
            {
                return;
            }

            if (ReferenceEquals(link, ended))
            {
                link = null;
            }

            ended.RoseSubscribed = false;
            ended.ButtonEvents = false;
            ended.ControlQueue?.Close(ControlResult.Disconnected);
            gearWriter.Detach(session, ControlResult.Disconnected);
        }

        private protected override void OnTick()
        {
            link?.ControlQueue?.Tick();
        }

        private bool TryGetReadyLink([NotNullWhen(true)] out Link? current)
        {
            current = link;
            if (State != ConnectionState.Ready || current == null || !current.Session.IsActive || current.Session.DisconnectRequested)
            {
                current = null;
                return false;
            }

            return true;
        }

        private bool TryGetControlQueue([NotNullWhen(true)] out ControlWriteQueue? queue, out ControlResult refusal)
        {
            queue = null;
            refusal = ControlResult.Disconnected;
            if (!TryGetReadyLink(out Link? current))
            {
                return false;
            }

            if (current.ControlQueue == null)
            {
                refusal = ControlResult.NotSupported;
                return false;
            }

            queue = current.ControlQueue;
            return true;
        }

        private byte[] ReleaseBrakeFrame()
        {
            int minimum = Capabilities?.ResistanceRange?.Minimum ?? 0;
            return FtmsControlPointCodec.EncodeSetTargetResistanceLevel(Math.Min(byte.MaxValue, Math.Max(0, minimum)));
        }

        private async Task<FtmsSupportedRange?> ReadRangeAsync(DeviceSession session, GattCharacteristic? characteristic, string name)
        {
            if (characteristic == null)
            {
                Report(name + " is absent; its limits are unknown.");
                return null;
            }

            byte[] value = await session.ReadAsync(characteristic).ConfigureAwait(false);
            if (FtmsSupportedRangeCodec.TryDecode(value, out FtmsSupportedRange range))
            {
                return range;
            }

            Report(name + ": a value of " + value.Length + " octets is not a range; its limits are unknown.");
            return null;
        }

        private void CheckFirmwareAgainstRanges(BikeCapabilities capabilities, FirmwareRevision? firmware)
        {
            if (!firmware.HasValue || capabilities.Model != BikeModel.ZBikeInfinity)
            {
                return;
            }

            bool validating = firmware.Value.IsAtLeast(1, 40);
            if ((validating && capabilities.Generation == FirmwareGeneration.Infinity139)
                || (!validating && capabilities.Generation == FirmwareGeneration.Infinity140OrLater))
            {
                Report("Firmware " + firmware.Value + " disagrees with the ranges read (" + capabilities.Generation + "); the ranges win.");
            }
        }

        private async Task RunZycleCommandsAsync(Link current)
        {
            ZycleCommandChannel channel = current.Zycle!;
            DeviceSession session = current.Session;
            if (session.Mtu.HasValue && session.Mtu.Value < ZycleCommandMinimumMtu)
            {
                Report("ATT MTU " + session.Mtu.Value + " is too small for the 28-octet Zycle Command responses; set-up commands skipped.");
                return;
            }

            // The characteristic repeats, every tick, the response to the command written last by any client. Learn that
            // frame first so that a repeat crossing the first write is not taken for its response.
            if (!await channel.LearnRepeatedFrameAsync().ConfigureAwait(false))
            {
                Report("No Zycle Command notification arrived; set-up commands skipped.");
                return;
            }

            // Race mode is read, never set: it is the rider's stored setting and the app works with the rate it finds. It is
            // read first because the period it gives is the one the telemetry of this connection is judged by.
            ZycleCommandResult raceMode = await channel.SendAsync(ZycleCommand.GetRaceMode, ZycleCommandCodec.EncodeGetRaceMode()).ConfigureAwait(false);
            ApplyRaceModeAnswer(raceMode);
            ZycleCommandResult version = await channel.SendAsync(ZycleCommand.Version, ZycleCommandCodec.EncodeVersion()).ConfigureAwait(false);
            // Only the Infinity has cogs to report: the other bikes with the Zycle service answer CA.
            ZycleCommandResult? cogs = null;
            if (Model == BikeModel.ZBikeInfinity)
            {
                cogs = await channel.SendAsync(ZycleCommand.GetCogs, ZycleCommandCodec.EncodeGetCogs()).ConfigureAwait(false);
            }

            ZycleResponses = new ZycleCommandResponses(version.RawFrame, cogs?.RawFrame, raceMode.RawFrame);
            if (massesWanted)
            {
                // The bike forgets the masses at every power-up: they go out on every connection.
                byte[] frame = WantedMassesFrame(out ushort rider, out ushort bike);
                ApplyMassesAnswer(await channel.SendAsync(ZycleCommand.SetMasses, frame).ConfigureAwait(false), rider, bike);
            }

            if (!cogs.HasValue)
            {
                return;
            }

            if (!cogs.Value.IsSuccess)
            {
                Report("Get Cogs: no valid answer (" + cogs.Value.Result + ").");
                return;
            }

            GearTable? table = TableFromCogs(cogs.Value.Response);
            if (table != null)
            {
                gears.SetTable(table, gearReset: false);
            }
        }

        private void ApplyRaceModeAnswer(ZycleCommandResult answer)
        {
            bool? enabled = answer.IsSuccess ? answer.Response.RaceMode : null;
            if (!enabled.HasValue)
            {
                Report(answer.IsInvalidCommand
                    ? "Race mode: the bike answered CA (its firmware has no race mode); telemetry at 1 Hz."
                    : "Race mode: no valid answer (" + answer.Result + "); telemetry assumed at 1 Hz.");
            }

            ApplyRaceMode(enabled == true);
            if (enabled.HasValue)
            {
                Report(enabled.Value ? "Race mode is on: telemetry at 5 Hz." : "Race mode is off: telemetry at 1 Hz.");
            }
        }

        // The wanted masses as a Set Masses frame, brought into the range the bike applies.
        private byte[] WantedMassesFrame(out ushort rider, out ushort bike)
        {
            rider = ZycleCommandCodec.ToCentiKg(wantedRiderKg);
            bike = ZycleCommandCodec.ToCentiKg(wantedBikeKg);
            ushort riderInRange = Math.Min(ZycleCommandCodec.RiderMassMaxCentiKg, Math.Max(ZycleCommandCodec.RiderMassMinCentiKg, rider));
            ushort bikeInRange = Math.Min(ZycleCommandCodec.BikeMassMaxCentiKg, Math.Max(ZycleCommandCodec.BikeMassMinCentiKg, bike));
            if (riderInRange != rider || bikeInRange != bike)
            {
                Report("Set Masses: " + Kg(rider) + " + " + Kg(bike) + " kg brought into the bike's range as " + Kg(riderInRange) + " + " + Kg(bikeInRange) + " kg.");
            }

            rider = riderInRange;
            bike = bikeInRange;
            return ZycleCommandCodec.EncodeSetMasses(rider, bike);
        }

        private void ApplyMassesAnswer(ZycleCommandResult answer, ushort rider, ushort bike)
        {
            if (answer.IsInvalidCommand)
            {
                MassesSupport = MassesSupport.NotSupported;
                Report("Set Masses: the bike answered CA (its firmware has no Set Masses); it rides at its own 75 + 10 kg.");
                return;
            }

            if (answer.Result == ControlResult.NotSupported)
            {
                // No Zycle Command characteristic (a ZBike 2.0 before V1.15, a generic trainer): nothing to send.
                MassesSupport = MassesSupport.NotSupported;
                return;
            }

            if (!answer.IsSuccess)
            {
                Report("Set Masses: no valid answer (" + answer.Result + ").");
                return;
            }

            MassesSupport = MassesSupport.Supported;
            double riderInUse = answer.Response.RiderMassKg ?? 0.0;
            double bikeInUse = answer.Response.BikeMassKg ?? 0.0;
            RiderMassInUseKg = riderInUse;
            BikeMassInUseKg = bikeInUse;
            bool riderApplied = ZycleCommandCodec.ToCentiKg(riderInUse) == rider;
            bool bikeApplied = ZycleCommandCodec.ToCentiKg(bikeInUse) == bike;
            Report(riderApplied && bikeApplied
                ? "Set Masses: rider " + Kg(rider) + " kg and bike " + Kg(bike) + " kg in use."
                : "Set Masses: sent rider " + Kg(rider) + " kg and bike " + Kg(bike) + " kg, the bike uses " + riderInUse.ToString("0.00", CultureInfo.InvariantCulture)
                    + " and " + bikeInUse.ToString("0.00", CultureInfo.InvariantCulture) + " kg (" + (riderApplied ? "the bike mass" : bikeApplied ? "the rider mass" : "neither") + " was not applied).");
        }

        private static string Kg(ushort centiKg)
        {
            return (centiKg / 100.0).ToString("0.00", CultureInfo.InvariantCulture);
        }

        private void ApplyRaceMode(bool active)
        {
            IsRaceModeActive = active;
            TimeSpan staleAfter = TelemetryCache<BikeTelemetry>.StaleAfterFor(NominalTelemetryPeriod, options.StalenessFactor);
            telemetry.StaleAfter = staleAfter;
            zycleInformation.StaleAfter = staleAfter;
        }

        // The table a Get Cogs answer describes: the bike's own chainrings and sprockets. Null when it names none.
        private GearTable? TableFromCogs(ZycleCommandResponse cogs)
        {
            var teeth = new byte[ZycleCommandCodec.CogsLength];
            cogs.CopyCogsTo(teeth);
            if (Gears.GearTable.TryCreate(teeth, out GearTable? table))
            {
                return table;
            }

            Report("Get Cogs: the answer names no chainring or no sprocket.");
            return null;
        }

        private async Task<ZycleCommandResult> SendZycleAsync(ZycleCommand request, byte[] frame)
        {
            if (!TryGetReadyLink(out Link? current))
            {
                return ZycleCommandResult.Refused(ControlResult.Disconnected);
            }

            ZycleCommandChannel? channel = current.Zycle;
            DeviceSession session = current.Session;
            if (channel == null || (session.Mtu.HasValue && session.Mtu.Value < ZycleCommandMinimumMtu))
            {
                return ZycleCommandResult.Refused(ControlResult.NotSupported);
            }

            ZycleCommandResult result;
            try
            {
                result = await channel.SendAsync(request, frame).ConfigureAwait(false);
            }
            catch (Exception) when (!session.IsActive)
            {
                return ZycleCommandResult.Refused(ControlResult.Disconnected);
            }
            catch (Exception exception)
            {
                Report("Zycle command " + request + " failed: " + exception.Message);
                return ZycleCommandResult.Refused(ControlResult.OperationFailed);
            }

            if (result.IsSuccess)
            {
                ApplyZycleAnswer(request, result.Response);
            }

            return result;
        }

        private void ApplyZycleAnswer(ZycleCommand request, ZycleCommandResponse response)
        {
            switch (request)
            {
                case ZycleCommand.GetRaceMode:
                    ApplyRaceMode(response.RaceMode == true);
                    break;

                case ZycleCommand.GetCogs:
                    GearTable? table = TableFromCogs(response);
                    if (table != null && gears.SetTable(table, gearReset: false))
                    {
                        gearWriter.OnTableChanged();
                    }

                    break;
            }
        }

        private async Task EnableRoseAsync(Link current)
        {
            current.RoseSubscribed = true;
            try
            {
                await current.Session.SubscribeAsync(current.Rose!, indicate: false, (value, arrival) => OnRose(current, value, arrival)).ConfigureAwait(false);
            }
            catch
            {
                current.RoseSubscribed = false;
                throw;
            }
        }

        private void OnIndoorBikeData(Link current, byte[] value, TimeSpan arrival)
        {
            if (!FtmsIndoorBikeDataCodec.TryDecode(value, out IndoorBikeData data))
            {
                Report("Indoor Bike Data frame of " + value.Length + " octets ignored.");
                return;
            }

            BikeTelemetry sample = BikeTelemetry.FromIndoorBikeData(data, arrival, current.SpeedScaleBug);
            telemetry.Update(sample, arrival);
            TelemetryReceived?.Invoke(sample);
        }

        private void OnStatus(byte[] value)
        {
            if (FtmsStatusCodec.TryDecode(value, out FtmsStatus status))
            {
                StatusReceived?.Invoke(status);
            }
        }

        private void OnZycleInformation(byte[] value, TimeSpan arrival)
        {
            if (!ZycleInformationCodec.TryDecode(value, out ZycleInformation information))
            {
                Report("Zycle Information frame of " + value.Length + " octets ignored.");
                return;
            }

            zycleInformation.Update(information, arrival);
            ZycleInformationReceived?.Invoke(information);
            if (information.ChainringIndex is int chainring && information.SprocketIndex is int sprocket)
            {
                gears.OnPeriodic(chainring, sprocket, arrival);
                OnGearReported();
            }
        }

        // BTP command notification. Page 0x37 (simulation mode) carries the gear as ratio / 0.03 in byte 7 and the masses
        // the bike is using; pages 0x30 and 0x31 (basic and ERG mode) carry no gear and are ignored.
        private void OnBtpCommand(byte[] value, TimeSpan arrival)
        {
            if (!BtpCommandCodec.TryDecode(value, out BtpCommand command)
                || command.Page != BtpPage.UserConfiguration
                || !command.GearRatioByte.HasValue
                || !command.UserWeightKg.HasValue
                || !command.BikeWeightKg.HasValue)
            {
                return;
            }

            gearWriter.OnMassesReported(
                (int)Math.Round(command.UserWeightKg.Value * BtpCommandCodec.UserWeightUnitsPerKg),
                (int)Math.Round(command.BikeWeightKg.Value * BtpCommandCodec.BikeWeightUnitsPerKg));
            gears.OnInstant(command.GearRatioByte.Value, arrival);
            OnGearReported();
        }

        private void OnGearReported()
        {
            if (gears.State?.TableIndex != null)
            {
                gearWriter.OnGearReported();
            }
        }

        private void OnButtonEvent(Link current, byte[] value)
        {
            if (!current.ButtonEvents || !ReferenceEquals(link, current))
            {
                return;
            }

            if (!ZycleButtonEventCodec.TryDecode(value, out ZycleButtonEvent press))
            {
                Report("Button Event: unreadable frame of " + value.Length + " octets.");
                return;
            }

            // The sequence number tells a repeated notification from a new press, and a jump a lost one.
            if (current.LastButtonSequence == press.Sequence)
            {
                return;
            }

            if (current.LastButtonSequence >= 0)
            {
                int lost = (press.Sequence - current.LastButtonSequence - 1) & 0xFF;
                if (lost > 0)
                {
                    Report("Button Event: " + lost + " press(es) lost before #" + press.Sequence + ".");
                }
            }

            current.LastButtonSequence = press.Sequence;
            ButtonPressed?.Invoke(press);
        }

        private void OnRose(Link current, byte[] value, TimeSpan arrival)
        {
            if (!current.RoseSubscribed || !roseRequested)
            {
                return;
            }

            if (!ZyclePowerDiagramCodec.TryDecode(value, out ZyclePowerDiagram diagram))
            {
                Report("Power Diagram frame of " + value.Length + " octets ignored.");
                return;
            }

            double? balance = null;
            double? smoothness = null;
            if (!zycleInformation.IsStale(arrival) && zycleInformation.TryGetLatest(out ZycleInformation information))
            {
                balance = information.BalanceLeftPercent;
                smoothness = information.SmoothnessPercent;
            }

            RoseReceived?.Invoke(new RoseFrame(diagram, balance, smoothness, arrival));
        }

        private void RaiseGear(GearEvent gear)
        {
            LastGear = gear;
            GearChanged?.Invoke(gear);
        }

        /// <summary>What one connection of the bike owns; dropped with its session.</summary>
        private sealed class Link
        {
            public Link(DeviceSession session)
            {
                Session = session;
            }

            public DeviceSession Session { get; }

            public ControlWriteQueue? ControlQueue { get; set; }

            public bool SpeedScaleBug { get; set; }

            public ZycleCommandChannel? Zycle { get; set; }

            /// <summary>The Power Diagram, when the MTU is large enough for it.</summary>
            public GattCharacteristic? Rose { get; set; }

            public bool RoseSubscribed { get; set; }

            /// <summary>The bike has the Button Event characteristic and it is subscribed.</summary>
            public bool ButtonEvents { get; set; }

            /// <summary>Sequence number of the last button event of this connection; -1 before the first.</summary>
            public int LastButtonSequence { get; set; } = -1;
        }
    }
}
