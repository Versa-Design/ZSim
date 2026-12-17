#nullable enable
using System.Globalization;

namespace ZSim.Core.Protocol.Btp
{
    /// <summary>
    /// First octet of a BTP command: its page number in the Bkool protocol.
    /// The bike notifies three of them, depending on its mode; any other value is preserved
    /// by the cast.
    /// </summary>
    public enum BtpPage : byte
    {
        /// <summary>Basic resistance mode (the bike's page 0x30 notification carries a position octet in byte 7).</summary>
        BasicResistance = 0x30,

        /// <summary>Power (ERG) mode: the target power in bytes 6-7.</summary>
        TargetPower = 0x31,

        /// <summary>User configuration: rider mass, bike mass, wheel diameter and gear ratio. Simulation mode.</summary>
        UserConfiguration = 0x37,
    }

    /// <summary>
    /// One decoded BTP command notification (characteristic f03ee002-..., eight octets). Members that do not belong
    /// to <see cref="Page"/> are null.
    /// </summary>
    /// <remarks>
    /// The bike notifies right after every shift or button press, so this is the quickest gear event (the periodic
    /// Zycle Information follows within a second). Page 0x37 (simulation mode) is the one that matters for gears;
    /// on a ZBike 2.0 it is the only place the gear is visible at all.
    /// </remarks>
    public readonly struct BtpCommand
    {
        internal BtpCommand(
            BtpPage page,
            double? userWeightKg,
            double? bikeWeightKg,
            double? wheelDiameterM,
            byte? gearRatioByte,
            double? targetPowerW,
            byte? basicResistanceOctet)
        {
            Page = page;
            UserWeightKg = userWeightKg;
            BikeWeightKg = bikeWeightKg;
            WheelDiameterM = wheelDiameterM;
            GearRatioByte = gearRatioByte;
            TargetPowerW = targetPowerW;
            BasicResistanceOctet = basicResistanceOctet;
        }

        public BtpPage Page { get; }

        /// <summary>Page 0x37: the rider mass the bike is using, in kg (resolution 0.01 kg).</summary>
        public double? UserWeightKg { get; }

        /// <summary>Page 0x37: the bike mass the bike is using, in kg (12-bit field, resolution 0.05 kg).</summary>
        public double? BikeWeightKg { get; }

        /// <summary>Page 0x37: the wheel diameter in metres (resolution 0.01 m). The firmware reports its own 0.70 m and ignores this field on writes.</summary>
        public double? WheelDiameterM { get; }

        /// <summary>Page 0x37: byte 7 as sent.</summary>
        public byte? GearRatioByte { get; }

        /// <summary>
        /// Page 0x37: the engaged gear ratio, byte 7 x 0.03. The bike builds the byte by <b>truncating</b> its ratio
        /// x 33.333333, so the decoded value lies up to one step (0.03)
        /// below the true ratio (ratio 1.37 is sent as byte 45 and decodes to 1.35). Match it to a gear with
        /// "first table ratio at or above the decoded ratio", not with an exact comparison.
        /// </summary>
        public double? GearRatio
        {
            get { return GearRatioByte.HasValue ? (double?)BtpCommandCodec.GearRatioFromByte(GearRatioByte.Value) : null; }
        }

        /// <summary>Page 0x31: the target power in watts (UINT16 little-endian in bytes 6-7, resolution 0.25 W).</summary>
        public double? TargetPowerW { get; }

        /// <summary>
        /// Page 0x30: byte 7 as sent. It is the low octet of the bike's magnet position (0-2100, so truncated), not the
        /// resistance as a percentage and not the 0-20 level; read the level from FTMS or Zycle Information instead.
        /// </summary>
        public byte? BasicResistanceOctet { get; }

        public override string ToString()
        {
            switch (Page)
            {
                case BtpPage.UserConfiguration:
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}: rider {1:0.00} kg, bike {2:0.00} kg, wheel {3:0.00} m, ratio {4:0.00}",
                        Page,
                        UserWeightKg,
                        BikeWeightKg,
                        WheelDiameterM,
                        GearRatio);
                case BtpPage.TargetPower:
                    return string.Format(CultureInfo.InvariantCulture, "{0}: {1:0.00} W", Page, TargetPowerW);
                case BtpPage.BasicResistance:
                    return string.Format(CultureInfo.InvariantCulture, "{0}: octet {1}", Page, BasicResistanceOctet);
                default:
                    return "0x" + ((byte)Page).ToString("X2", CultureInfo.InvariantCulture);
            }
        }
    }
}
