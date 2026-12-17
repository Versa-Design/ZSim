#nullable enable
using System;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Protocol.Ftms;

namespace ZSim.Core.Devices.ZBike
{
    /// <summary>The FTMS contract a bike implements.</summary>
    public enum FirmwareGeneration
    {
        /// <summary>Not a ZBike (another Zycle trainer), or an Infinity whose ranges and firmware string were both unreadable.</summary>
        Unknown = 0,

        /// <summary>ZBike 2.0 (V1.15): resistance 0-200, power 0-4000 W, operands clamped, every write answered 0x01, no Status notifications.</summary>
        ZBike20 = 1,

        /// <summary>ZBike Infinity up to 1.39 (the public guide): resistance 0-200, power 0-4000 W, operands clamped.</summary>
        Infinity139 = 2,

        /// <summary>ZBike Infinity 1.40 and later: resistance 0-20, power 0-2000 W, out-of-range or short writes refused with 0x03.</summary>
        Infinity140OrLater = 3,
    }

    /// <summary>Where the engaged gear can be read from.</summary>
    [Flags]
    public enum GearReadoutSources
    {
        None = 0,

        /// <summary>Zycle Information (chainring and sprocket indices, every 1 s or 200 ms in race mode).</summary>
        Periodic = 1,

        /// <summary>BTP command notification page 0x37 (ratio byte), sent at once on every shift; behind the UseBtpInstantGearEvents flag.</summary>
        Instant = 2,
    }

    /// <summary>
    /// What a connected bike can do, derived at connect from its model, the Device Information firmware string, the
    /// Supported Resistance Level / Power Range characteristics and the services it exposes.
    /// The resistance and power limits always come from the ranges the bike reports, never from a table.
    /// </summary>
    public sealed class BikeCapabilities
    {
        private BikeCapabilities(
            BikeModel model,
            FirmwareGeneration generation,
            bool hasZycleService,
            GearReadoutSources gearReadout,
            bool raceMode,
            bool aeroHalfFactor,
            bool speedScaleBug,
            int concurrentLinks,
            FtmsSupportedRange? resistanceRange,
            FtmsSupportedRange? powerRange,
            bool hasControlPoint,
            bool sendsStatus,
            bool gearWrite,
            bool rose)
        {
            Model = model;
            Generation = generation;
            HasZycleService = hasZycleService;
            GearReadout = gearReadout;
            RaceMode = raceMode;
            AeroHalfFactor = aeroHalfFactor;
            SpeedScaleBug = speedScaleBug;
            ConcurrentLinks = concurrentLinks;
            ResistanceRange = resistanceRange;
            PowerRange = powerRange;
            HasControlPoint = hasControlPoint;
            SendsStatus = sendsStatus;
            GearWrite = gearWrite;
            Rose = rose;
        }

        public BikeModel Model { get; }

        public FirmwareGeneration Generation { get; }

        /// <summary>The Zycle proprietary service was discovered (the Infinity; the ZBike 2.0 from V1.16; the ZPro V2).</summary>
        public bool HasZycleService { get; }

        /// <summary>
        /// The bike reports its gear and the gear table is known: the Infinity (Get Cogs), and the ZBike 2.0 (its fixed table)
        /// through Zycle Information from V1.16 or the BTP page before. Other Zycle trainers have none.
        /// </summary>
        public bool HasGears
        {
            get { return GearReadout != GearReadoutSources.None && (Model == BikeModel.ZBikeInfinity || Model == BikeModel.ZBike20); }
        }

        /// <summary>Virtual shifting with a configurable cassette: the Infinity only.</summary>
        public bool VirtualShifting
        {
            get { return Model == BikeModel.ZBikeInfinity && HasZycleService; }
        }

        public GearReadoutSources GearReadout { get; }

        /// <summary>
        /// The bike may support race mode: it has the Zycle Command characteristic, so Set Race Mode is tried (Infinity 1.41+,
        /// ZBike 2.0 1.16+, ZPro V2; others answer CA). Whether it is on is <see cref="ZBikeDeviceController.IsRaceModeActive"/>.
        /// </summary>
        public bool RaceMode { get; }

        /// <summary>
        /// The bike derives its aero constant as K = 0.5 × Cw × 0.01 (Infinity, ZBike 2.0 from V1.16, assumed for other
        /// trainers); false means K = Cw × 0.01 (ZBike 2.0 up to V1.15), twice the drag for the same Cw.
        /// </summary>
        public bool AeroHalfFactor { get; }

        /// <summary>Indoor Bike Data speed is one tenth of the true value (ZBike 2.0 up to V1.15); the controller corrects it.</summary>
        public bool SpeedScaleBug { get; }

        /// <summary>How many centrals the bike accepts at once: 2 on the Infinity, 1 on the ZBike 2.0 (and assumed for other trainers).</summary>
        public int ConcurrentLinks { get; }

        /// <summary>Supported Resistance Level Range (0x2AD6) as read; null when absent or unreadable.</summary>
        public FtmsSupportedRange? ResistanceRange { get; }

        /// <summary>Supported Power Range (0x2AD8) as read; null when absent or unreadable.</summary>
        public FtmsSupportedRange? PowerRange { get; }

        /// <summary>Maximum resistance level: 20 on Infinity 1.40+, 200 on 1.39 and on the ZBike 2.0; null when the range is unknown.</summary>
        public int? ResistanceMax
        {
            get { return ResistanceRange?.Maximum; }
        }

        /// <summary>Maximum target power in watts: 2000 on Infinity 1.40+, 4000 on 1.39 and on the ZBike 2.0; null when the range is unknown.</summary>
        public int? PowerMax
        {
            get { return PowerRange?.Maximum; }
        }

        public bool HasControlPoint { get; }

        /// <summary>The bike sends Fitness Machine Status notifications (the ZBike 2.0 declares the characteristic but never notifies).</summary>
        public bool SendsStatus { get; }

        /// <summary>
        /// App-driven shifting and rider masses are available: the UseBtpGearWrite flag is on, the bike exposes the BTP
        /// command characteristic and its gear table is known (both ZBikes; never a generic trainer).
        /// </summary>
        public bool GearWrite { get; }

        /// <summary>The pedal-stroke diagram can be subscribed: the Zycle Power Diagram exists and the ATT MTU is at least 103.</summary>
        public bool Rose { get; }

        /// <summary>Out-of-range operands are refused with 0x03 rather than clamped.</summary>
        public bool RefusesOutOfRangeOperands
        {
            get { return Generation == FirmwareGeneration.Infinity140OrLater; }
        }

        /// <summary>Derives the capabilities of a configured connection.</summary>
        public static BikeCapabilities Derive(
            BikeModel model,
            FirmwareRevision? firmware,
            FtmsSupportedRange? resistanceRange,
            FtmsSupportedRange? powerRange,
            bool hasZycleService,
            bool hasControlPoint,
            bool hasInstantGearEvents,
            bool hasGearWrite = false,
            bool hasRose = false)
        {
            bool infinity = model == BikeModel.ZBikeInfinity;
            GearReadoutSources gear = GearReadoutSources.None;
            if (hasZycleService)
            {
                gear |= GearReadoutSources.Periodic;
            }

            if (hasInstantGearEvents)
            {
                gear |= GearReadoutSources.Instant;
            }

            return new BikeCapabilities(
                model,
                DeriveGeneration(model, firmware, resistanceRange, powerRange),
                hasZycleService,
                gear,
                raceMode: hasZycleService,
                aeroHalfFactor: model != BikeModel.ZBike20 || (firmware.HasValue && firmware.Value.IsAtLeast(1, 16)),
                speedScaleBug: HasSpeedScaleBug(model, firmware),
                concurrentLinks: infinity ? 2 : 1,
                resistanceRange,
                powerRange,
                hasControlPoint,
                sendsStatus: model != BikeModel.ZBike20,
                gearWrite: hasGearWrite,
                rose: hasRose);
        }

        /// <summary>
        /// The ZBike 2.0 wrote the Indoor Bike Data speed as m/s × 36 (a tenth of the true value) up to V1.15; V1.16 writes
        /// m/s × 360 like the Infinity. An unknown firmware string keeps the old behaviour.
        /// </summary>
        public static bool HasSpeedScaleBug(BikeModel model, FirmwareRevision? firmware)
        {
            if (model != BikeModel.ZBike20)
            {
                return false;
            }

            return !firmware.HasValue || firmware.Value.Major < 1 || (firmware.Value.Major == 1 && firmware.Value.Minor <= 15);
        }

        /// <summary>
        /// The firmware generation: the ZBike 2.0 is its own; on the Infinity the ranges decide (0-20 / 0-2000 W means 1.40
        /// or later, 0-200 / 0-4000 W means 1.39), and the firmware string only when both ranges are unknown.
        /// </summary>
        public static FirmwareGeneration DeriveGeneration(BikeModel model, FirmwareRevision? firmware, FtmsSupportedRange? resistanceRange, FtmsSupportedRange? powerRange)
        {
            if (model == BikeModel.ZBike20)
            {
                return FirmwareGeneration.ZBike20;
            }

            if (model != BikeModel.ZBikeInfinity)
            {
                return FirmwareGeneration.Unknown;
            }

            if (resistanceRange?.Maximum == 20 || powerRange?.Maximum == 2000)
            {
                return FirmwareGeneration.Infinity140OrLater;
            }

            if (resistanceRange?.Maximum == 200 || powerRange?.Maximum == 4000)
            {
                return FirmwareGeneration.Infinity139;
            }

            if (resistanceRange == null && powerRange == null && firmware.HasValue)
            {
                return firmware.Value.IsAtLeast(1, 40) ? FirmwareGeneration.Infinity140OrLater : FirmwareGeneration.Infinity139;
            }

            return FirmwareGeneration.Unknown;
        }

        public override string ToString()
        {
            return Model + " " + Generation + ", resistance " + (ResistanceRange?.ToString() ?? "?") + ", power " + (PowerRange?.ToString() ?? "?")
                + ", gear " + GearReadout + (GearWrite ? " + write" : string.Empty) + (Rose ? ", rose" : string.Empty) + ", links " + ConcurrentLinks;
        }
    }
}
