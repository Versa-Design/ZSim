#nullable enable
using System;

namespace ZSim.Core.Protocol.Dis
{
    /// <summary>The trainers the device layer tells apart (<c>DeviceInfo.model</c>).</summary>
    public enum BikeModel
    {
        /// <summary>Not known yet (a trainer heard but not connected), or not a Zycle device.</summary>
        Unknown = 0,

        /// <summary>ZBike 2.0: advertises and reports <c>ZBike2.0</c>.</summary>
        ZBike20 = 1,

        /// <summary>ZBike Infinity: advertises and reports <c>ZInfinity</c>.</summary>
        ZBikeInfinity = 2,

        /// <summary>
        /// Any other Zycle trainer (the ZPro, the ZDrive, the ZBike FREE ...): recognised by its services, named by its
        /// Device Information model string or its advertised name.
        /// </summary>
        OtherZycle = 3,
    }

    /// <summary>Why the bike controller refused a trainer after service discovery.</summary>
    public enum BikeRefusal
    {
        None = 0,

        /// <summary>Neither the Zycle service nor the legacy BTP service: not a Zycle trainer.</summary>
        NotZycle = 1,

        /// <summary>A Zycle trainer without the Fitness Machine Service (0x1826), which ZSim rides through.</summary>
        NoFitnessMachine = 2,
    }

    /// <summary>
    /// Recognises a Zycle trainer from the services it exposes (the Zycle service 0xBA4B, or failing that the legacy BTP service)
    /// and names the ZBikes from the advertised Complete Local Name and the DIS Model
    /// Number String, which their firmware sets to the same fixed string.
    /// Names never decide whether a trainer is accepted.
    /// </summary>
    public static class BikeModelDetector
    {
        public const string InfinityName = "ZInfinity";

        public const string ZBike20Name = "ZBike2.0";

        /// <summary>The ZPro's advertised name and model string (both boards).</summary>
        public const string ZProName = "Zycle ZPro";

        /// <summary>
        /// The model a name or a DIS model string denotes: <see cref="BikeModel.ZBikeInfinity"/>,
        /// <see cref="BikeModel.ZBike20"/>, or <see cref="BikeModel.Unknown"/> for anything else (exact match after
        /// trimming whitespace and NULs, case-insensitive).
        /// </summary>
        public static BikeModel FromName(string? name)
        {
            string? trimmed = Trim(name);
            if (trimmed == null)
            {
                return BikeModel.Unknown;
            }

            if (string.Equals(trimmed, InfinityName, StringComparison.OrdinalIgnoreCase))
            {
                return BikeModel.ZBikeInfinity;
            }

            if (string.Equals(trimmed, ZBike20Name, StringComparison.OrdinalIgnoreCase))
            {
                return BikeModel.ZBike20;
            }

            return BikeModel.Unknown;
        }

        /// <summary>The model an advertisement names: a ZBike by its name, else <see cref="BikeModel.Unknown"/> until it is connected.</summary>
        public static BikeModel FromAdvertisement(string? localName)
        {
            return FromName(localName);
        }

        /// <summary>A Zycle trainer has the Zycle service, or failing that the legacy BTP service.</summary>
        public static bool IsZycleDevice(bool hasZycleService, bool hasBtpService)
        {
            return hasZycleService || hasBtpService;
        }

        /// <summary>
        /// Model of a connected device: <see cref="BikeModel.Unknown"/> when it is not a Zycle device; else the ZBike its
        /// DIS model string names, else the one its advertised name names, else <see cref="BikeModel.OtherZycle"/>.
        /// </summary>
        public static BikeModel Detect(string? advertisedName, string? disModelNumber, bool isZycleDevice)
        {
            if (!isZycleDevice)
            {
                return BikeModel.Unknown;
            }

            BikeModel fromDis = FromName(disModelNumber);
            if (fromDis != BikeModel.Unknown)
            {
                return fromDis;
            }

            BikeModel fromName = FromName(advertisedName);
            return fromName != BikeModel.Unknown ? fromName : BikeModel.OtherZycle;
        }

        /// <summary>The product's name on screen: the DIS model string, else the advertised name; null when neither is known.</summary>
        public static string? ProductName(string? disModelNumber, string? advertisedName)
        {
            return Trim(disModelNumber) ?? Trim(advertisedName);
        }

        private static string? Trim(string? name)
        {
            if (name == null)
            {
                return null;
            }

            string trimmed = name.Trim().TrimEnd('\0').Trim();
            return trimmed.Length == 0 ? null : trimmed;
        }
    }
}
