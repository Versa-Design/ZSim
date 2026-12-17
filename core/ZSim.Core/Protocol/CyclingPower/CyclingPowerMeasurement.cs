#nullable enable
using System;

namespace ZSim.Core.Protocol.CyclingPower
{
    /// <summary>
    /// Flags word of the Cycling Power Measurement characteristic (0x2A63), Cycling Power Service v1.1 section 3.2.
    /// A set bit means the field is present, except <see cref="PedalPowerBalanceReferenceLeft"/>,
    /// <see cref="AccumulatedTorqueCrankBased"/> and <see cref="OffsetCompensationIndicator"/>, which qualify other
    /// fields. The ZBike always sends 0x0030: wheel and crank revolution data.
    /// </summary>
    [Flags]
    public enum CyclingPowerMeasurementFlags : ushort
    {
        None = 0,
        PedalPowerBalancePresent = 1 << 0,

        /// <summary>Clear: the pedal power balance reference is unknown. Set: it is the left pedal.</summary>
        PedalPowerBalanceReferenceLeft = 1 << 1,
        AccumulatedTorquePresent = 1 << 2,

        /// <summary>Clear: the accumulated torque is wheel based. Set: it is crank based.</summary>
        AccumulatedTorqueCrankBased = 1 << 3,
        WheelRevolutionDataPresent = 1 << 4,
        CrankRevolutionDataPresent = 1 << 5,
        ExtremeForceMagnitudesPresent = 1 << 6,
        ExtremeTorqueMagnitudesPresent = 1 << 7,
        ExtremeAnglesPresent = 1 << 8,
        TopDeadSpotAnglePresent = 1 << 9,
        BottomDeadSpotAnglePresent = 1 << 10,
        AccumulatedEnergyPresent = 1 << 11,
        OffsetCompensationIndicator = 1 << 12,
    }

    /// <summary>
    /// One decoded Cycling Power Measurement notification. Fields absent from the frame are <c>null</c>.
    /// </summary>
    /// <remarks>
    /// The Extreme Angles field (flag bit 8, three octets) is skipped, not interpreted: no device ZSim talks to sends
    /// it and nothing pins the packing of its two 12-bit angles. Every other field of the specification is decoded.
    /// The ZBike sends flags 0x0030 in a 14-octet frame once per second (race mode: five times per second), last in
    /// the sweep and the first to be dropped when the transmit queue fills: power, wheel revolution data and crank
    /// revolution data. Two things differ from a power meter:
    /// <list type="bullet">
    /// <item>The "wheel" revolutions are <b>flywheel</b> revolutions, not road-wheel revolutions: the firmware
    /// derives them from the crank revolutions as crank x 9.0 on the Infinity and
    /// crank x 7.5 on the ZBike 2.0, and stamps them with the crank event time. They say
    /// nothing about the virtual gear or the avatar speed.</item>
    /// <item>The crank revolutions are the only cadence information; there is no cadence field. Derive it from two
    /// frames with <see cref="CyclingPowerMeasurementCodec.CadenceFromCrankRevolutions(in CyclingPowerMeasurement, in CyclingPowerMeasurement)"/>,
    /// or better, read the cadence from FTMS Indoor Bike Data.</item>
    /// </list>
    /// </remarks>
    public readonly struct CyclingPowerMeasurement
    {
        internal CyclingPowerMeasurement(
            CyclingPowerMeasurementFlags flags,
            int instantaneousPowerW,
            double? pedalPowerBalancePercent,
            double? accumulatedTorqueNm,
            uint? cumulativeWheelRevolutions,
            ushort? lastWheelEventTime,
            ushort? cumulativeCrankRevolutions,
            ushort? lastCrankEventTime,
            int? maximumForceN,
            int? minimumForceN,
            double? maximumTorqueNm,
            double? minimumTorqueNm,
            int? topDeadSpotAngleDegrees,
            int? bottomDeadSpotAngleDegrees,
            int? accumulatedEnergyKj)
        {
            Flags = flags;
            InstantaneousPowerW = instantaneousPowerW;
            PedalPowerBalancePercent = pedalPowerBalancePercent;
            AccumulatedTorqueNm = accumulatedTorqueNm;
            CumulativeWheelRevolutions = cumulativeWheelRevolutions;
            LastWheelEventTime = lastWheelEventTime;
            CumulativeCrankRevolutions = cumulativeCrankRevolutions;
            LastCrankEventTime = lastCrankEventTime;
            MaximumForceN = maximumForceN;
            MinimumForceN = minimumForceN;
            MaximumTorqueNm = maximumTorqueNm;
            MinimumTorqueNm = minimumTorqueNm;
            TopDeadSpotAngleDegrees = topDeadSpotAngleDegrees;
            BottomDeadSpotAngleDegrees = bottomDeadSpotAngleDegrees;
            AccumulatedEnergyKj = accumulatedEnergyKj;
        }

        public CyclingPowerMeasurementFlags Flags { get; }

        /// <summary>Instantaneous power in watts (SINT16). Same value as FTMS Indoor Bike Data and Zycle Information.</summary>
        public int InstantaneousPowerW { get; }

        /// <summary>Share of the power from the pedal named by the balance reference, in percent (resolution 0.5 %).</summary>
        public double? PedalPowerBalancePercent { get; }

        /// <summary>Accumulated torque in N.m (resolution 1/32 N.m).</summary>
        public double? AccumulatedTorqueNm { get; }

        /// <summary>
        /// Cumulative wheel revolutions (UINT32). On the ZBike these are flywheel revolutions: crank revolutions
        /// x 9.0 (Infinity) or x 7.5 (ZBike 2.0), not road-wheel revolutions.
        /// </summary>
        public uint? CumulativeWheelRevolutions { get; }

        /// <summary>
        /// Time of the last wheel event in units of 1/2048 s (UINT16, wraps every 32 s). On the ZBike it is the last
        /// crank event restated in these units, not an independent wheel sensor reading.
        /// </summary>
        public ushort? LastWheelEventTime { get; }

        /// <summary>Cumulative crank revolutions (UINT16, wraps at 65536).</summary>
        public ushort? CumulativeCrankRevolutions { get; }

        /// <summary>Time of the last crank event in units of 1/1024 s (UINT16, wraps every 64 s).</summary>
        public ushort? LastCrankEventTime { get; }

        public int? MaximumForceN { get; }

        public int? MinimumForceN { get; }

        /// <summary>Maximum torque magnitude in N.m (resolution 1/32 N.m).</summary>
        public double? MaximumTorqueNm { get; }

        /// <summary>Minimum torque magnitude in N.m (resolution 1/32 N.m).</summary>
        public double? MinimumTorqueNm { get; }

        public int? TopDeadSpotAngleDegrees { get; }

        public int? BottomDeadSpotAngleDegrees { get; }

        /// <summary>Accumulated energy in kJ.</summary>
        public int? AccumulatedEnergyKj { get; }

        /// <summary>True when the frame carried the Wheel Revolution Data pair.</summary>
        public bool HasWheelRevolutionData
        {
            get { return CumulativeWheelRevolutions.HasValue && LastWheelEventTime.HasValue; }
        }

        /// <summary>True when the frame carried the Crank Revolution Data pair.</summary>
        public bool HasCrankRevolutionData
        {
            get { return CumulativeCrankRevolutions.HasValue && LastCrankEventTime.HasValue; }
        }
    }
}
