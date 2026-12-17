#nullable enable
namespace ZSim.Core.RideSummary
{
    /// <summary>A lap or a segment of the ride in <c>summary.json</c>.</summary>
    public sealed class SplitSummaryDto
    {
        /// <summary>Position in the list it belongs to, from 0.</summary>
        public int Index { get; set; }

        public RideSplitKind Kind { get; set; }

        public string? Name { get; set; }

        /// <summary>The segment's identifier; null for laps that are not segments.</summary>
        public string? Id { get; set; }

        /// <summary>Seconds from the start of the ride to the first second of the range.</summary>
        public int StartOffsetS { get; set; }

        /// <summary>Length of the range in seconds (the number of samples).</summary>
        public int TimerTimeS { get; set; }

        public double DistanceM { get; set; }

        public double AscentM { get; set; }

        public double AveragePowerW { get; set; }

        public int MaxPowerW { get; set; }

        public double AverageCadenceRpm { get; set; }

        public double? AverageHeartRateBpm { get; set; }

        public int? MaxHeartRateBpm { get; set; }

        public double AverageSpeedMps { get; set; }
    }
}
