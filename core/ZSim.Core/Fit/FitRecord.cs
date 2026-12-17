#nullable enable
namespace ZSim.Core.Fit
{
    /// <summary>
    /// One <c>record</c> message (a 1 Hz sample) in physical units. The encoder applies the Profile's scales
    /// (<see cref="FitScaling"/>); a missing optional value is written as the field's invalid value.
    /// </summary>
    public readonly struct FitRecord
    {
        public FitRecord(
            uint timestamp,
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
            Timestamp = timestamp;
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

        /// <summary>FIT timestamp (seconds since 1989-12-31T00:00:00Z).</summary>
        public uint Timestamp { get; }

        public int PowerW { get; }

        public int CadenceRpm { get; }

        /// <summary>Null, or zero and below, when there is no heart-rate sensor.</summary>
        public int? HeartRateBpm { get; }

        public double SpeedMps { get; }

        /// <summary>Cumulative distance since the start of the activity.</summary>
        public double DistanceM { get; }

        public double AltitudeM { get; }

        public double GradePercent { get; }

        /// <summary>Developer field: index into the bike's gear table; written only when <see cref="FitActivityInfo.GearDeveloperFields"/> is set.</summary>
        public int? GearIndex { get; }

        /// <summary>Developer field: gear ratio; written only when <see cref="FitActivityInfo.GearDeveloperFields"/> is set.</summary>
        public double? GearRatio { get; }
    }
}
