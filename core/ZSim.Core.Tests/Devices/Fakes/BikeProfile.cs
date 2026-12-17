#nullable enable
namespace ZSim.Core.Tests.Devices.Fakes
{
    /// <summary>How a bike answers control point writes.</summary>
    public enum ControlPointRules
    {
        /// <summary>Infinity 1.40+: out-of-range or short operands refused with 0x03, commander arbitration (0x05), 0x02 for other op codes.</summary>
        Infinity140,

        /// <summary>Infinity 1.39: operands clamped, arbitration, 0x02 for other op codes.</summary>
        Infinity139,

        /// <summary>ZBike 2.0: everything answered 0x01, no validation, no arbitration.</summary>
        ZBike20,

        /// <summary>A generic FTMS trainer: 0x03 outside its ranges, 0x05 when another client holds control, also for Request Control.</summary>
        Generic,
    }

    /// <summary>The identity, GATT database and firmware behaviour of one emulated bike.</summary>
    public sealed class BikeProfile
    {
        public string Label { get; set; } = string.Empty;

        public string AdvertisedName { get; set; } = string.Empty;

        public string? Manufacturer { get; set; }

        public string? ModelNumber { get; set; }

        public string? FirmwareRevision { get; set; }

        public string? SerialNumber { get; set; }

        public string? HardwareRevision { get; set; }

        /// <summary>Value of 0x2AD6; null removes the characteristic.</summary>
        public byte[]? ResistanceRange { get; set; }

        /// <summary>Value of 0x2AD8; null removes the characteristic.</summary>
        public byte[]? PowerRange { get; set; }

        public int ResistanceMax { get; set; }

        public int PowerMax { get; set; }

        public bool HasZycleService { get; set; }

        public bool HasBtp { get; set; }

        /// <summary>A service of another vendor's protocol beside the Zycle one, which the device layer never touches.</summary>
        public bool HasOtherVendorService { get; set; }

        /// <summary>Pairing, Calibration and Rose in the Zycle service (the Infinity's; the ZBike 2.0 and the ZPro have none).</summary>
        public bool HasInfinityZycleCharacteristics { get; set; } = true;

        /// <summary>Get Cogs answered (the Infinity); the ZBike 2.0 and the ZPro answer CA.</summary>
        public bool SupportsCogs { get; set; } = true;

        /// <summary>The Zycle Button Event characteristic (Infinity firmware 1.42 and later).</summary>
        public bool HasButtonEvents { get; set; }

        /// <summary>The Zycle Factory characteristic (db6d0006-...), which the app must not take for Button Event.</summary>
        public bool HasFactory { get; set; }

        /// <summary>Set Masses / Get Masses (0x3008 / 0x3009); without them the bike answers CA.</summary>
        public bool SupportsMasses { get; set; }

        /// <summary>The Fitness Machine Service; a Zycle unit without it is refused.</summary>
        public bool HasFtms { get; set; } = true;

        public bool HasStatus { get; set; } = true;

        public bool HasControlPoint { get; set; } = true;

        /// <summary>The bike sends Fitness Machine Status after accepted writes (the ZBike 2.0 never does).</summary>
        public bool SendsStatus { get; set; } = true;

        public byte VersionMajor { get; set; }

        public byte VersionMinor { get; set; }

        public bool SupportsRaceMode { get; set; }

        /// <summary>Indoor Bike Data speed written as m/s × 36 (ZBike 2.0).</summary>
        public bool SpeedScaleBug { get; set; }

        public int MaxMtu { get; set; } = 185;

        public ControlPointRules Rules { get; set; }

        public static BikeProfile Infinity141()
        {
            return new BikeProfile
            {
                Label = "Infinity 1.41",
                AdvertisedName = "ZInfinity",
                Manufacturer = "ZYCLE",
                ModelNumber = "ZInfinity",
                FirmwareRevision = "V1.41 - Oct 14 2026 - 10:21:07",
                SerialNumber = "A1B2C3D4-0000E5F6",
                HardwareRevision = "00052840-41414430-00000400",
                ResistanceRange = new byte[] { 0x00, 0x00, 0x14, 0x00, 0x01, 0x00 },
                PowerRange = new byte[] { 0x00, 0x00, 0xD0, 0x07, 0x01, 0x00 },
                ResistanceMax = 20,
                PowerMax = 2000,
                HasZycleService = true,
                HasBtp = true,
                HasOtherVendorService = true,
                VersionMajor = 1,
                VersionMinor = 41,
                SupportsRaceMode = true,
                MaxMtu = 185,
                Rules = ControlPointRules.Infinity140,
            };
        }

        /// <summary>Firmware 1.42: 1.41 plus the Button Event characteristic.</summary>
        public static BikeProfile Infinity142()
        {
            BikeProfile profile = Infinity141();
            profile.Label = "Infinity 1.42";
            profile.FirmwareRevision = "V1.42 - Nov 30 2026 - 09:00:00";
            profile.VersionMinor = 42;
            profile.HasButtonEvents = true;
            return profile;
        }

        /// <summary>Firmware 1.42 plus Set Masses and the reserved characteristic 0x0006.</summary>
        public static BikeProfile InfinityV115()
        {
            BikeProfile profile = Infinity142();
            profile.Label = "Infinity V1.15";
            profile.HasFactory = true;
            profile.SupportsMasses = true;
            return profile;
        }

        /// <summary>Firmware 1.40: the validated 0-20 / 0-2000 W contract, but no race mode yet (0x3007 answers CA).</summary>
        public static BikeProfile Infinity140()
        {
            BikeProfile profile = Infinity141();
            profile.Label = "Infinity 1.40";
            profile.FirmwareRevision = "V1.40 - Sep 18 2026 - 16:02:44";
            profile.VersionMinor = 40;
            profile.SupportsRaceMode = false;
            return profile;
        }

        public static BikeProfile Infinity139()
        {
            return new BikeProfile
            {
                Label = "Infinity 1.39",
                AdvertisedName = "ZInfinity",
                Manufacturer = "ZYCLE",
                ModelNumber = "ZInfinity",
                FirmwareRevision = "V1.39 - Aug 24 2026 - 14:17:32",
                SerialNumber = "A1B2C3D4-0000E5F6",
                HardwareRevision = "00052840-41414430-00000400",
                ResistanceRange = new byte[] { 0x00, 0x00, 0xC8, 0x00, 0x01, 0x00 },
                PowerRange = new byte[] { 0x00, 0x00, 0xA0, 0x0F, 0x01, 0x00 },
                ResistanceMax = 200,
                PowerMax = 4000,
                HasZycleService = true,
                HasBtp = true,
                HasOtherVendorService = true,
                VersionMajor = 1,
                VersionMinor = 39,
                SupportsRaceMode = false,
                MaxMtu = 185,
                Rules = ControlPointRules.Infinity139,
            };
        }

        public static BikeProfile ZBike20()
        {
            return new BikeProfile
            {
                Label = "ZBike 2.0",
                AdvertisedName = "ZBike2.0",
                Manufacturer = "ZYCLE",
                ModelNumber = "ZBike2.0",
                FirmwareRevision = "V1.15 - Mar  3 2025 - 09:12:45",
                SerialNumber = "0F1E2D3C-00004B5A",
                HardwareRevision = "00052832-41414230-00000200",
                ResistanceRange = new byte[] { 0x00, 0x00, 0xC8, 0x00, 0x01, 0x00 },
                PowerRange = new byte[] { 0x00, 0x00, 0xA0, 0x0F, 0x01, 0x00 },
                ResistanceMax = 200,
                PowerMax = 4000,
                HasZycleService = false,
                HasBtp = true,
                HasOtherVendorService = false,
                SendsStatus = false,
                SpeedScaleBug = true,
                MaxMtu = 247,
                Rules = ControlPointRules.ZBike20,
            };
        }

        /// <summary>
        /// The ZBike 2.0 (Central board) on firmware V1.16: BTP gone, the Zycle service with Information, Command
        /// (Version, race mode, masses, gear commands), Factory and Button Event.
        /// </summary>
        public static BikeProfile ZBike20V116()
        {
            BikeProfile profile = ZBike20();
            profile.Label = "ZBike 2.0 V1.16";
            profile.FirmwareRevision = "V1.16 - Dec  1 2026 - 14:17:32";
            profile.HasBtp = false;
            profile.HasZycleService = true;
            profile.HasInfinityZycleCharacteristics = false;
            profile.SupportsCogs = false;
            profile.HasFactory = true;
            profile.HasButtonEvents = true;
            profile.SupportsRaceMode = true;
            profile.SupportsMasses = true;
            profile.VersionMajor = 1;
            profile.VersionMinor = 16;
            profile.SpeedScaleBug = false;
            return profile;
        }

        /// <summary>The ZPro on the Main V2 board (firmware 5.15+): the Zycle service without gears or Button Event, no BTP.</summary>
        public static BikeProfile ZProV2()
        {
            return new BikeProfile
            {
                Label = "ZPro V2",
                AdvertisedName = "Zycle ZPro",
                Manufacturer = "ZYCLE",
                ModelNumber = "Zycle ZPro",
                FirmwareRevision = "5.15",
                SerialNumber = "ZP-0002",
                ResistanceRange = new byte[] { 0x00, 0x00, 0xC8, 0x00, 0x01, 0x00 },
                PowerRange = new byte[] { 0x00, 0x00, 0xA0, 0x0F, 0x01, 0x00 },
                ResistanceMax = 200,
                PowerMax = 4000,
                HasZycleService = true,
                HasInfinityZycleCharacteristics = false,
                SupportsCogs = false,
                HasFactory = true,
                SupportsRaceMode = true,
                SupportsMasses = true,
                VersionMajor = 5,
                VersionMinor = 15,
                MaxMtu = 185,
                Rules = ControlPointRules.Generic,
            };
        }

        /// <summary>The ZPro on the Main V1 board (firmware up to 5.14): FTMS and the Bkool trainer service only.</summary>
        public static BikeProfile ZProV1()
        {
            BikeProfile profile = ZProV2();
            profile.Label = "ZPro V1";
            profile.FirmwareRevision = "5.14";
            profile.HasZycleService = false;
            profile.HasFactory = false;
            profile.SupportsRaceMode = false;
            profile.SupportsMasses = false;
            profile.HasBtp = true;
            return profile;
        }

        /// <summary>A ZDrive MAX: FTMS and the legacy BTP service only.</summary>
        public static BikeProfile ZDriveMax()
        {
            BikeProfile profile = GenericFtms();
            profile.Label = "ZDrive MAX";
            profile.AdvertisedName = "ZDrive MAX";
            profile.Manufacturer = "ZYCLE";
            profile.ModelNumber = "ZDrive MAX";
            profile.HasBtp = true;
            return profile;
        }

        /// <summary>A trainer of another brand: FTMS only, refused.</summary>
        public static BikeProfile GenericFtms()
        {
            return new BikeProfile
            {
                Label = "generic FTMS",
                AdvertisedName = "TrainerX 42",
                Manufacturer = "Acme Fitness",
                ModelNumber = "TX-42",
                FirmwareRevision = "4.2.0",
                SerialNumber = "TX42-0001",
                HardwareRevision = null,
                ResistanceRange = new byte[] { 0x00, 0x00, 0xE8, 0x03, 0x0A, 0x00 },
                PowerRange = new byte[] { 0x00, 0x00, 0xDC, 0x05, 0x01, 0x00 },
                ResistanceMax = 1000,
                PowerMax = 1500,
                HasZycleService = false,
                HasBtp = false,
                HasOtherVendorService = false,
                MaxMtu = 517,
                Rules = ControlPointRules.Generic,
            };
        }

        public override string ToString()
        {
            return Label;
        }
    }
}
