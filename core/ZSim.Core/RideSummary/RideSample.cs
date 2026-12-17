#nullable enable
using System;

namespace ZSim.Core.RideSummary
{
    /// <summary>
    /// One second of a ride as the recorder takes it: what the rider produced and where the avatar was. A plain record with
    /// no behaviour, defined here so that the recorder does not depend on the ride engine's own types.
    /// </summary>
    public readonly struct RideSample
    {
        public RideSample(
            DateTime timestampUtc,
            int powerW,
            int cadenceRpm,
            int? heartRateBpm,
            double speedMps,
            double distanceM,
            double altitudeM,
            double gradePercent,
            int? gearIndex = null,
            double? gearRatio = null)
        {
            TimestampUtc = timestampUtc;
            PowerW = powerW;
            CadenceRpm = cadenceRpm;
            HeartRateBpm = heartRateBpm;
            SpeedMps = speedMps;
            DistanceM = distanceM;
            AltitudeM = altitudeM;
            GradePercent = gradePercent;
            GearIndex = gearIndex;
            GearRatio = gearRatio;
        }

        /// <summary>
        /// The instant of the sample, in UTC. The sample stands for the second that starts at this instant; fractions of a
        /// second are dropped, so two samples within the same second are the same sample.
        /// </summary>
        public DateTime TimestampUtc { get; }

        /// <summary>Measured power in watts.</summary>
        public int PowerW { get; }

        /// <summary>Cadence in rpm (round the bike's half-rpm resolution before building the sample).</summary>
        public int CadenceRpm { get; }

        /// <summary>Heart rate in bpm; null, or zero and below, when no sensor is connected.</summary>
        public int? HeartRateBpm { get; }

        /// <summary>Speed of the avatar in metres per second.</summary>
        public double SpeedMps { get; }

        /// <summary>Distance covered since the start of the ride, in metres.</summary>
        public double DistanceM { get; }

        public double AltitudeM { get; }

        /// <summary>Road grade in percent (positive uphill).</summary>
        public double GradePercent { get; }

        /// <summary>Position of the current gear in the bike's gear table; null when the bike has no gear readout.</summary>
        public int? GearIndex { get; }

        /// <summary>Gear ratio (chainring teeth divided by sprocket teeth); null when unknown.</summary>
        public double? GearRatio { get; }
    }
}
