#nullable enable
using System;

namespace ZSim.Core.Protocol.Ftms
{
    /// <summary>
    /// Flags word of Indoor Bike Data (FTMS v1.0 section 4.9.1.1). A set bit means the field is present,
    /// except <see cref="MoreData"/>: when that bit is clear the Instantaneous Speed field is present.
    /// </summary>
    [Flags]
    public enum IndoorBikeDataFlags : ushort
    {
        None = 0,
        MoreData = 1 << 0,
        AverageSpeedPresent = 1 << 1,
        InstantaneousCadencePresent = 1 << 2,
        AverageCadencePresent = 1 << 3,
        TotalDistancePresent = 1 << 4,
        ResistanceLevelPresent = 1 << 5,
        InstantaneousPowerPresent = 1 << 6,
        AveragePowerPresent = 1 << 7,
        ExpendedEnergyPresent = 1 << 8,
        HeartRatePresent = 1 << 9,
        MetabolicEquivalentPresent = 1 << 10,
        ElapsedTimePresent = 1 << 11,
        RemainingTimePresent = 1 << 12,
    }

    /// <summary>
    /// One decoded Indoor Bike Data notification. Fields absent from the frame are <c>null</c>.
    /// The ZBike always sends flags 0x0874: instantaneous speed, instantaneous cadence, total distance,
    /// resistance level, instantaneous power and elapsed time.
    /// </summary>
    public readonly struct IndoorBikeData
    {
        internal IndoorBikeData(
            IndoorBikeDataFlags flags,
            double? instantaneousSpeedKmh,
            double? averageSpeedKmh,
            double? instantaneousCadenceRpm,
            double? averageCadenceRpm,
            int? totalDistanceM,
            int? resistanceLevel,
            int? instantaneousPowerW,
            int? averagePowerW,
            int? totalEnergyKcal,
            int? energyPerHourKcal,
            int? energyPerMinuteKcal,
            int? heartRateBpm,
            double? metabolicEquivalent,
            int? elapsedTimeS,
            int? remainingTimeS)
        {
            Flags = flags;
            InstantaneousSpeedKmh = instantaneousSpeedKmh;
            AverageSpeedKmh = averageSpeedKmh;
            InstantaneousCadenceRpm = instantaneousCadenceRpm;
            AverageCadenceRpm = averageCadenceRpm;
            TotalDistanceM = totalDistanceM;
            ResistanceLevel = resistanceLevel;
            InstantaneousPowerW = instantaneousPowerW;
            AveragePowerW = averagePowerW;
            TotalEnergyKcal = totalEnergyKcal;
            EnergyPerHourKcal = energyPerHourKcal;
            EnergyPerMinuteKcal = energyPerMinuteKcal;
            HeartRateBpm = heartRateBpm;
            MetabolicEquivalent = metabolicEquivalent;
            ElapsedTimeS = elapsedTimeS;
            RemainingTimeS = remainingTimeS;
        }

        public IndoorBikeDataFlags Flags { get; }

        /// <summary>
        /// The bike's own virtual road speed in km/h. Diagnostic only: the avatar speed comes from measured
        /// power through the physics model, and a ZBike 2.0 reports one tenth of the true value.
        /// </summary>
        public double? InstantaneousSpeedKmh { get; }

        public double? AverageSpeedKmh { get; }

        public double? InstantaneousCadenceRpm { get; }

        public double? AverageCadenceRpm { get; }

        /// <summary>Partial odometer in metres since power-on, not the lifetime odometer (that one is in Zycle Information).</summary>
        public int? TotalDistanceM { get; }

        /// <summary>
        /// Resistance level on the scale of the Supported Resistance Level Range (0x2AD6): 0-20 on Infinity
        /// firmware 1.40 and later, 0-200 on firmware 1.39 and on the ZBike 2.0. Read the range instead of
        /// assuming a scale.
        /// </summary>
        public int? ResistanceLevel { get; }

        public int? InstantaneousPowerW { get; }

        public int? AveragePowerW { get; }

        public int? TotalEnergyKcal { get; }

        public int? EnergyPerHourKcal { get; }

        public int? EnergyPerMinuteKcal { get; }

        public int? HeartRateBpm { get; }

        public double? MetabolicEquivalent { get; }

        /// <summary>Seconds counted since power-on, only while the rider pedals or coasts.</summary>
        public int? ElapsedTimeS { get; }

        public int? RemainingTimeS { get; }
    }
}
