#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.RideSummary
{
    /// <summary>
    /// The content of <c>summary.json</c>, stored next to the ride's FIT file. The JSON keys are the
    /// property names in camelCase, so Newtonsoft can read the file back into this class; <see cref="RideSummaryJson"/>
    /// writes it without any package.
    /// </summary>
    public sealed class RideSummaryDto
    {
        /// <summary>Version of the layout of the file, 1 for this one.</summary>
        public int SchemaVersion { get; set; } = RideSummaryJson.SchemaVersion;

        /// <summary>The first second of the ride.</summary>
        public DateTime StartTimeUtc { get; set; }

        /// <summary>The end of the last recorded second.</summary>
        public DateTime EndTimeUtc { get; set; }

        /// <summary>From the start to the end of the ride, gaps included.</summary>
        public int ElapsedTimeS { get; set; }

        /// <summary>Seconds with a sample.</summary>
        public int TimerTimeS { get; set; }

        public double DistanceM { get; set; }

        public double AscentM { get; set; }

        /// <summary>The FTP the metrics were computed with; 0 when unknown (then there is no intensity factor, TSS or zones).</summary>
        public int FtpW { get; set; }

        public double AveragePowerW { get; set; }

        public int MaxPowerW { get; set; }

        public double NormalizedPowerW { get; set; }

        public double? IntensityFactor { get; set; }

        public double? TrainingStressScore { get; set; }

        public double WorkKilojoules { get; set; }

        public double AverageCadenceRpm { get; set; }

        public int MaxCadenceRpm { get; set; }

        public double? AverageHeartRateBpm { get; set; }

        public int? MaxHeartRateBpm { get; set; }

        public double AverageSpeedMps { get; set; }

        public double MaxSpeedMps { get; set; }

        /// <summary>Seconds in each of the seven zones (the rider's, see <see cref="ZoneUpperPercent"/>), zone 1 first; null when the FTP is unknown.</summary>
        public int[]? TimeInZonesS { get; set; }

        /// <summary>The rider's custom zone bounds (zones 1-6, % of FTP) the time in zones used; null for Coggan's.</summary>
        public int[]? ZoneUpperPercent { get; set; }

        /// <summary>The best average power over 1 s ... 60 min (<see cref="PowerMetrics.PowerCurveWindows"/>); null in files written before it.</summary>
        public List<BestEffort>? PowerCurve { get; set; }

        // ---- what the ride was (written by the ride engine; null in files written before schema 2) ----

        /// <summary>The rider's profile id.</summary>
        public string? RiderId { get; set; }

        /// <summary>The ride mode id (<see cref="ZSim.Core.Ride.RideModeIds"/>): "free_ride", "route", "workout"...</summary>
        public string? Mode { get; set; }

        /// <summary>Ridden on the demo bike (never a personal best).</summary>
        public bool? IsDemo { get; set; }

        public string? RouteId { get; set; }

        public string? RouteName { get; set; }

        public string? WorkoutId { get; set; }

        public string? WorkoutName { get; set; }

        /// <summary>The finish time of a Route ride, s.</summary>
        public double? RouteTimeS { get; set; }

        /// <summary>The finish beat the rider's best (null without a finish).</summary>
        public bool? RoutePersonalBest { get; set; }

        public double? PreviousRouteBestS { get; set; }

        /// <summary>The FTP an FTP test measured, W.</summary>
        public int? FtpEstimateW { get; set; }

        /// <summary>Every timed segment completed, with its result against the rider's best; null in files written before it.</summary>
        public List<SegmentTimeDto>? SegmentTimes { get; set; }

        /// <summary>A race's results (schema 3); null for every other ride.</summary>
        public RaceSummaryDto? Race { get; set; }

        public List<BestEffort> BestEfforts { get; set; } = new List<BestEffort>();

        /// <summary>The laps in order; they tile the ride.</summary>
        public List<SplitSummaryDto> Laps { get; set; } = new List<SplitSummaryDto>();

        /// <summary>The segments the rider completed, in order.</summary>
        public List<SplitSummaryDto> Segments { get; set; } = new List<SplitSummaryDto>();

        /// <summary>The title of the ride for a list: the workout, else the route.</summary>
        public string Title => WorkoutName ?? RouteName ?? string.Empty;
    }

    /// <summary>A race in summary.json: the category, the player's place and the results board with the jerseys.</summary>
    public sealed class RaceSummaryDto
    {
        /// <summary>"A" to "E".</summary>
        public string Category { get; set; } = string.Empty;

        /// <summary>Riders in the race, the player included.</summary>
        public int Riders { get; set; }

        /// <summary>The player's place.</summary>
        public int Position { get; set; }

        public List<RaceStandingDto> Standings { get; set; } = new List<RaceStandingDto>();

        public RaceJerseyDto? SprintJersey { get; set; }

        public RaceJerseyDto? KomJersey { get; set; }
    }

    /// <summary>One line of a race's results board in summary.json.</summary>
    public sealed class RaceStandingDto
    {
        public int Position { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Country { get; set; } = string.Empty;

        public bool IsPlayer { get; set; }

        public bool Finished { get; set; }

        /// <summary>Ride time at the line, s; null for a rider still racing.</summary>
        public double? TimeS { get; set; }

        /// <summary>Behind the winner, s; null for a rider still racing.</summary>
        public double? GapS { get; set; }

        /// <summary>Distance covered since the start line, m.</summary>
        public double DistanceM { get; set; }

        public int SprintPoints { get; set; }

        public int KomPoints { get; set; }
    }

    /// <summary>A jersey's holder in summary.json.</summary>
    public sealed class RaceJerseyDto
    {
        public string Name { get; set; } = string.Empty;

        public string Country { get; set; } = string.Empty;

        public bool IsPlayer { get; set; }

        public int Points { get; set; }
    }

    /// <summary>A timed segment's result in summary.json.</summary>
    public sealed class SegmentTimeDto
    {
        public string Id { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        /// <summary>"kom" or "sprint".</summary>
        public string Type { get; set; } = string.Empty;

        public int LapIndex { get; set; }

        public double ElapsedS { get; set; }

        public double AveragePowerW { get; set; }

        public bool PersonalBest { get; set; }

        public double? PreviousBestS { get; set; }

        /// <summary>False on the demo bike: the time never counts as a best.</summary>
        public bool Counts { get; set; }
    }
}
