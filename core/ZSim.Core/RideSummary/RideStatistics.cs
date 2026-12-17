#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.RideSummary
{
    /// <summary>
    /// The statistics of a contiguous range of 1 Hz samples (a whole ride, a lap or a segment), as computed by
    /// <see cref="RideSummaryCalculator.Compute(System.Collections.Generic.IReadOnlyList{RideSample}, int, int, int)"/>.
    /// </summary>
    public sealed class RideStatistics
    {
        internal RideStatistics()
        {
        }

        /// <summary>Number of samples, which is the timer time in seconds: each sample stands for one second.</summary>
        public int SampleCount { get; internal set; }

        /// <summary>
        /// Distance covered over the range: the odometer at the first sample of the next range (or at the last sample, for
        /// the final range) minus the odometer at the first sample of this one, so that consecutive ranges add up exactly to
        /// the distance of the whole ride.
        /// </summary>
        public double DistanceM { get; internal set; }

        /// <summary>
        /// Total ascent: the sum of the positive altitude steps from each sample to the next, with the same tiling rule as
        /// <see cref="DistanceM"/>. No smoothing is applied; the altitude comes from the route's profile, not from a barometer.
        /// </summary>
        public double AscentM { get; internal set; }

        /// <summary>Mean power including the zeros of coasting.</summary>
        public double AveragePowerW { get; internal set; }

        public int MaxPowerW { get; internal set; }

        /// <summary>Normalised power of the range on its own: the 30 s rolling average restarts at the first sample of the range.</summary>
        public double NormalizedPowerW { get; internal set; }

        /// <summary>Work in kilojoules (watts times seconds over 1000).</summary>
        public double WorkKilojoules { get; internal set; }

        /// <summary>Mean cadence over the seconds in which the rider pedalled (cadence above zero); 0 when they never did.</summary>
        public double AverageCadenceRpm { get; internal set; }

        public int MaxCadenceRpm { get; internal set; }

        /// <summary>Mean heart rate over the seconds with a reading; null without a heart-rate sensor.</summary>
        public double? AverageHeartRateBpm { get; internal set; }

        public int? MaxHeartRateBpm { get; internal set; }

        /// <summary>Mean of the speed samples.</summary>
        public double AverageSpeedMps { get; internal set; }

        public double MaxSpeedMps { get; internal set; }

        /// <summary>Normalised power over FTP; null when the FTP is unknown.</summary>
        public double? IntensityFactor { get; internal set; }

        /// <summary>Training stress score; null when the FTP is unknown.</summary>
        public double? TrainingStressScore { get; internal set; }

        /// <summary>Seconds in each of the seven Coggan zones (zone 1 first); null when the FTP is unknown.</summary>
        public int[]? TimeInZonesS { get; internal set; }

        /// <summary>The standard best efforts (5 s, 1 min, 5 min, 20 min) that fit in the range; shorter ranges leave out the longer ones.</summary>
        public IReadOnlyList<BestEffort> BestEfforts { get; internal set; } = Array.Empty<BestEffort>();
    }
}
