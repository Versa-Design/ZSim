#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Protocol.Ftms
{
    /// <summary>
    /// Fitness Machine Features field of the Fitness Machine Feature characteristic (0x2ACC), FTMS v1.0 section 4.3.1.1:
    /// which data the machine can report in Indoor Bike Data. A set bit means supported. The ZBike Infinity sets
    /// <see cref="Cadence"/>, <see cref="TotalDistance"/>, <see cref="ResistanceLevel"/>, <see cref="ElapsedTime"/>
    /// and <see cref="PowerMeasurement"/> (0x00005086).
    /// </summary>
    [Flags]
    public enum FitnessMachineFeatureFlags : uint
    {
        None = 0,
        AverageSpeed = 1 << 0,
        Cadence = 1 << 1,
        TotalDistance = 1 << 2,
        Inclination = 1 << 3,
        ElevationGain = 1 << 4,
        Pace = 1 << 5,
        StepCount = 1 << 6,
        ResistanceLevel = 1 << 7,
        StrideCount = 1 << 8,
        ExpendedEnergy = 1 << 9,
        HeartRateMeasurement = 1 << 10,
        MetabolicEquivalent = 1 << 11,
        ElapsedTime = 1 << 12,
        RemainingTime = 1 << 13,
        PowerMeasurement = 1 << 14,
        ForceOnBeltAndPowerOutput = 1 << 15,
        UserDataRetention = 1 << 16,
    }

    /// <summary>
    /// Target Setting Features field of the Fitness Machine Feature characteristic (0x2ACC), FTMS v1.0 section 4.3.1.2:
    /// which Control Point procedures the machine accepts. A set bit means supported. The ZBike Infinity sets
    /// <see cref="ResistanceTarget"/>, <see cref="PowerTarget"/> and <see cref="IndoorBikeSimulationParameters"/>
    /// (0x0000200C); the ZBike 2.0 additionally declares
    /// <see cref="WheelCircumferenceConfiguration"/> and <see cref="SpinDownControl"/> (0x0000E00C) without
    /// implementing them.
    /// </summary>
    [Flags]
    public enum TargetSettingFeatureFlags : uint
    {
        None = 0,
        SpeedTarget = 1 << 0,
        InclinationTarget = 1 << 1,
        ResistanceTarget = 1 << 2,
        PowerTarget = 1 << 3,
        HeartRateTarget = 1 << 4,
        TargetedExpendedEnergy = 1 << 5,
        TargetedStepNumber = 1 << 6,
        TargetedStrideNumber = 1 << 7,
        TargetedDistance = 1 << 8,
        TargetedTrainingTime = 1 << 9,
        TargetedTimeInTwoHeartRateZones = 1 << 10,
        TargetedTimeInThreeHeartRateZones = 1 << 11,
        TargetedTimeInFiveHeartRateZones = 1 << 12,
        IndoorBikeSimulationParameters = 1 << 13,
        WheelCircumferenceConfiguration = 1 << 14,
        SpinDownControl = 1 << 15,
        TargetedCadenceConfiguration = 1 << 16,
    }

    /// <summary>
    /// One decoded Fitness Machine Feature value: the two 32-bit sets. Bits the enums do not name (reserved by the
    /// specification today) are preserved in <see cref="Fitness"/> and <see cref="Target"/> by the cast, so a
    /// machine that sets them can still be logged faithfully.
    /// </summary>
    public readonly struct FtmsFeatures
    {
        public FtmsFeatures(FitnessMachineFeatureFlags fitness, TargetSettingFeatureFlags target)
        {
            Fitness = fitness;
            Target = target;
        }

        /// <summary>What the machine reports (Indoor Bike Data fields and similar).</summary>
        public FitnessMachineFeatureFlags Fitness { get; }

        /// <summary>What the machine accepts through the Control Point.</summary>
        public TargetSettingFeatureFlags Target { get; }

        /// <summary>True when every bit of <paramref name="flags"/> is set in the Fitness Machine Features field.</summary>
        public bool Supports(FitnessMachineFeatureFlags flags)
        {
            return (Fitness & flags) == flags;
        }

        /// <summary>True when every bit of <paramref name="flags"/> is set in the Target Setting Features field.</summary>
        public bool Supports(TargetSettingFeatureFlags flags)
        {
            return (Target & flags) == flags;
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "fitness 0x{0:X8} ({1}), target 0x{2:X8} ({3})",
                (uint)Fitness,
                Fitness,
                (uint)Target,
                Target);
        }
    }
}
