#nullable enable
using System;
using System.Buffers.Binary;
using System.Globalization;

namespace ZSim.Core.Protocol.Btp
{
    /// <summary>
    /// Codec for the command characteristic of the legacy Bkool trainer service (f03ee002-..., Write Without
    /// Response + Notify, eight octets). The app writes page 0x37 (User
    /// Configuration) to set the rider mass, the bike mass and the gear; the bike notifies page 0x37, 0x31 or 0x30
    /// after every shift or button press. Not a supported API: the published guide reserves the
    /// service, so ZSim uses it behind a feature flag.
    /// </summary>
    /// <remarks>
    /// <para>Page 0x37, as the firmware reads it: byte 0 the page; bytes 1-2 rider mass in 0.01 kg (UINT16
    /// little-endian); byte 3 reserved (0xFF); byte 4 high nibble the low four bits of the bike mass, low nibble 0xF
    /// (wheel diameter offset not used); byte 5 the high eight bits of the bike mass (12 bits in all, 0.05 kg); byte 6
    /// the wheel diameter in 0.01 m; byte 7 the gear ratio in steps of 0.03. The firmware reads all eight octets
    /// without looking at the length of the write, so the encoders always produce eight.</para>
    /// <para>What the firmware does with them: the rider mass is accepted for 0 &lt; m &lt; 200 kg and the bike mass for
    /// 0 &lt; m &lt; 50 kg (anything else silently becomes 75 kg and 10 kg); the wheel
    /// diameter is ignored (fixed 0.70 m x pi); the ratio is snapped to
    /// the first gear of the table whose ratio is at least the requested one minus 0.01
    /// (<c>ZSim.Core.Gears.GearTable.SnapToGear</c>), but only when it differs from the previous ratio byte the bike
    /// received, from any connection (a repeated write changes nothing, an out-of-range byte 0 selects ratio 1.0).
    /// The write is not gated by the commander arbiter, so it works while another app holds control. Writing the
    /// masses without changing the gear means sending the ratio byte of the current gear.</para>
    /// </remarks>
    public static class BtpCommandCodec
    {
        public const string CharacteristicUuid = BtpUuids.Command;

        public const int WireLength = 8;

        /// <summary>Gear ratio per step of the ratio octet (byte 7).</summary>
        public const double GearRatioStep = 0.03;

        /// <summary>Wire units per kg of rider mass (resolution 0.01 kg).</summary>
        public const double UserWeightUnitsPerKg = 100.0;

        /// <summary>Wire units per kg of bike mass (resolution 0.05 kg).</summary>
        public const double BikeWeightUnitsPerKg = 20.0;

        /// <summary>Wire units per metre of wheel diameter (resolution 0.01 m).</summary>
        public const double WheelDiameterUnitsPerM = 100.0;

        /// <summary>Wire units per watt of target power in a page 0x31 notification (resolution 0.25 W).</summary>
        public const double TargetPowerUnitsPerW = 4.0;

        /// <summary>
        /// Page 0x37 for a gear ratio: rider mass, bike mass, wheel diameter and the ratio rounded to the nearest
        /// step of 0.03. Worked example: 75 kg, 10 kg, 0.70 m, ratio 1.38 is
        /// <c>37 4C 1D FF 8F 0C 46 2E</c>; ratio 1.59 ends in <c>35</c>.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">A value does not fit its field (nothing is clamped silently), or the ratio rounds to byte 0 (which the firmware treats as invalid and replaces by 1.0) or above 255.</exception>
        public static byte[] EncodeUserConfiguration(double userWeightKg, double bikeWeightKg, double wheelDiameterM, double gearRatio)
        {
            return EncodeUserConfigurationWithRatioByte(userWeightKg, bikeWeightKg, wheelDiameterM, GearRatioToByte(gearRatio));
        }

        /// <summary>
        /// Page 0x37 with the ratio octet given directly, for a caller that has already chosen the byte that selects
        /// the gear it wants (<c>ZSim.Core.Gears.GearTable.TryGetBtpRatioByte</c>). See
        /// <see cref="EncodeUserConfiguration"/> for the layout.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">A mass or the wheel diameter does not fit its field.</exception>
        public static byte[] EncodeUserConfigurationWithRatioByte(double userWeightKg, double bikeWeightKg, double wheelDiameterM, byte gearRatioByte)
        {
            ushort userWeight = ToUnits(userWeightKg, UserWeightUnitsPerKg, ushort.MaxValue, nameof(userWeightKg));
            ushort bikeWeight = ToUnits(bikeWeightKg, BikeWeightUnitsPerKg, 0x0FFF, nameof(bikeWeightKg));
            ushort wheelDiameter = ToUnits(wheelDiameterM, WheelDiameterUnitsPerM, byte.MaxValue, nameof(wheelDiameterM));

            byte[] frame = new byte[WireLength];
            frame[0] = (byte)BtpPage.UserConfiguration;
            BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(1), userWeight);
            frame[3] = 0xFF;
            frame[4] = (byte)(((bikeWeight & 0x0F) << 4) | 0x0F);
            frame[5] = (byte)(bikeWeight >> 4);
            frame[6] = (byte)wheelDiameter;
            frame[7] = gearRatioByte;
            return frame;
        }

        /// <summary>
        /// The ratio octet for a gear ratio: ratio / 0.03 rounded to the nearest step. To reach a given gear of a
        /// table use <c>GearTable.TryGetBtpRatioByte</c>, which also checks that the firmware's snapping lands on it.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The ratio rounds to byte 0 (the firmware replaces it by 1.0) or to more than 255 (ratio above 7.65).</exception>
        public static byte GearRatioToByte(double gearRatio)
        {
            double steps = Math.Round(gearRatio / GearRatioStep, MidpointRounding.AwayFromZero);
            if (double.IsNaN(steps) || steps < 1.0 || steps > byte.MaxValue)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(gearRatio),
                    gearRatio,
                    "The ratio octet counts steps of 0.03 and must be 1 to 255 (a ratio of about 0.03 to 7.65); byte 0 makes the firmware use 1.0.");
            }

            return (byte)steps;
        }

        /// <summary>The ratio an octet stands for: octet x 0.03, the arithmetic the firmware applies to a write.</summary>
        public static double GearRatioFromByte(byte gearRatioByte)
        {
            return gearRatioByte * GearRatioStep;
        }

        /// <summary>Decodes a notification or throws <see cref="ProtocolFormatException"/> when it is shorter than eight octets.</summary>
        public static BtpCommand Decode(ReadOnlySpan<byte> data)
        {
            if (!TryDecode(data, out BtpCommand command))
            {
                throw new ProtocolFormatException("BTP command: expected " + WireLength + " octets, got " + data.Length + ".");
            }

            return command;
        }

        /// <summary>
        /// Decodes a notification (or a frame written to the bike); false when it is shorter than eight octets.
        /// Pages 0x37, 0x31 and 0x30 are decoded; for any other page the struct carries the page alone. Trailing
        /// octets are ignored.
        /// </summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out BtpCommand command)
        {
            if (data.Length < WireLength)
            {
                command = default;
                return false;
            }

            var page = (BtpPage)data[0];
            switch (page)
            {
                case BtpPage.UserConfiguration:
                    command = DecodeUserConfiguration(data);
                    return true;

                case BtpPage.TargetPower:
                    command = new BtpCommand(page, null, null, null, null, BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(6)) / TargetPowerUnitsPerW, null);
                    return true;

                case BtpPage.BasicResistance:
                    command = new BtpCommand(page, null, null, null, null, null, data[7]);
                    return true;

                default:
                    command = new BtpCommand(page, null, null, null, null, null, null);
                    return true;
            }
        }

        private static BtpCommand DecodeUserConfiguration(ReadOnlySpan<byte> data)
        {
            int userWeight = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(1));
            int bikeWeight = (data[4] >> 4) | (data[5] << 4);
            return new BtpCommand(
                BtpPage.UserConfiguration,
                userWeight / UserWeightUnitsPerKg,
                bikeWeight / BikeWeightUnitsPerKg,
                data[6] / WheelDiameterUnitsPerM,
                data[7],
                null,
                null);
        }

        private static ushort ToUnits(double value, double unitsPerValue, int maximum, string name)
        {
            double scaled = Math.Round(value * unitsPerValue, MidpointRounding.AwayFromZero);
            if (double.IsNaN(scaled) || scaled < 0.0 || scaled > maximum)
            {
                throw new ArgumentOutOfRangeException(
                    name,
                    value,
                    name + " does not fit its field (0 to " + maximum.ToString(CultureInfo.InvariantCulture) + " at resolution 1/" + unitsPerValue.ToString(CultureInfo.InvariantCulture) + ").");
            }

            return (ushort)scaled;
        }
    }
}
