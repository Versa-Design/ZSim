#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Protocol.CyclingPower
{
    /// <summary>
    /// Bits 0-19 of the Cycling Power Feature characteristic (0x2A65), Cycling Power Service v1.1 section 3.1:
    /// what the sensor can report and which optional procedures it supports. A set bit means supported, except
    /// <see cref="TorqueBasedSensor"/> (the Sensor Measurement Context: clear is force based, set is torque based).
    /// The ZBike Infinity declares only <see cref="WheelRevolutionData"/> and <see cref="CrankRevolutionData"/>
    /// (0x0000000C); the ZBike 2.0 also sets <see cref="FactoryCalibrationDate"/> without
    /// exposing a control point to read it (0x0004000C).
    /// </summary>
    [Flags]
    public enum CyclingPowerFeatureFlags : uint
    {
        None = 0,
        PedalPowerBalance = 1 << 0,
        AccumulatedTorque = 1 << 1,
        WheelRevolutionData = 1 << 2,
        CrankRevolutionData = 1 << 3,
        ExtremeMagnitudes = 1 << 4,
        ExtremeAngles = 1 << 5,
        TopAndBottomDeadSpotAngles = 1 << 6,
        AccumulatedEnergy = 1 << 7,
        OffsetCompensationIndicator = 1 << 8,
        OffsetCompensation = 1 << 9,
        MeasurementContentMasking = 1 << 10,
        MultipleSensorLocations = 1 << 11,
        CrankLengthAdjustment = 1 << 12,
        ChainLengthAdjustment = 1 << 13,
        ChainWeightAdjustment = 1 << 14,
        SpanLengthAdjustment = 1 << 15,
        TorqueBasedSensor = 1 << 16,
        InstantaneousMeasurementDirection = 1 << 17,
        FactoryCalibrationDate = 1 << 18,
        EnhancedOffsetCompensation = 1 << 19,
    }

    /// <summary>Bits 20-21 of the Cycling Power Feature: whether the sensor is one part of a distributed system.</summary>
    public enum CyclingPowerDistributedSystemSupport : byte
    {
        Unspecified = 0,
        NotInDistributedSystem = 1,
        CanBeUsedInDistributedSystem = 2,
        Reserved = 3,
    }

    /// <summary>One decoded Cycling Power Feature value (UINT32, little-endian).</summary>
    public readonly struct CyclingPowerFeature
    {
        public CyclingPowerFeature(uint raw)
        {
            Raw = raw;
        }

        /// <summary>The 32-bit field as sent, including the distributed-system bits and any bit not yet assigned.</summary>
        public uint Raw { get; }

        /// <summary>Bits 0-19 as named flags (bits 20-31 are exposed through <see cref="DistributedSystemSupport"/> and <see cref="Raw"/>).</summary>
        public CyclingPowerFeatureFlags Flags
        {
            get { return (CyclingPowerFeatureFlags)(Raw & 0x000FFFFFu); }
        }

        public CyclingPowerDistributedSystemSupport DistributedSystemSupport
        {
            get { return (CyclingPowerDistributedSystemSupport)((Raw >> 20) & 0x3u); }
        }

        /// <summary>True when every bit of <paramref name="flags"/> is set.</summary>
        public bool Supports(CyclingPowerFeatureFlags flags)
        {
            return (Flags & flags) == flags;
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "0x{0:X8} ({1})", Raw, Flags);
        }
    }
}
