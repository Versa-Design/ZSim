#nullable enable
using System.Globalization;
using ZSim.Core.Routes;

namespace ZSim.Core.Ride
{
    /// <summary>One segment the player rode from start to end (for the segment panel and the ride summary).</summary>
    public readonly struct SegmentResult
    {
        public SegmentResult(
            string routeId,
            RouteSegment segment,
            int lapIndex,
            double startTimeS,
            double elapsedS,
            double averagePowerW,
            bool isPersonalBest,
            double? previousBestS,
            bool countsForPersonalBest)
        {
            RouteId = routeId;
            Segment = segment;
            LapIndex = lapIndex;
            StartTimeS = startTimeS;
            ElapsedS = elapsedS;
            AveragePowerW = averagePowerW;
            IsPersonalBest = isPersonalBest;
            PreviousBestS = previousBestS;
            CountsForPersonalBest = countsForPersonalBest;
        }

        public string RouteId { get; }

        public RouteSegment Segment { get; }

        public string SegmentId
        {
            get { return Segment.Id; }
        }

        public string Name
        {
            get { return Segment.Name; }
        }

        public SegmentType Type
        {
            get { return Segment.Type; }
        }

        /// <summary>The lap of the route the segment was ridden on (0 for the first; -1 on a lead-in).</summary>
        public int LapIndex { get; }

        /// <summary>Ride time (since go) at which the player crossed the segment start, s.</summary>
        public double StartTimeS { get; }

        /// <summary>Start to end on the ride clock (an auto-pause inside the segment counts), s.</summary>
        public double ElapsedS { get; }

        public double AveragePowerW { get; }

        /// <summary>True when the time beat the stored best (or there was none) and the ride counts for PBs.</summary>
        public bool IsPersonalBest { get; }

        /// <summary>The best time before this effort, s; null when there was none.</summary>
        public double? PreviousBestS { get; }

        /// <summary>False on the demo bike, whose rides never touch the personal bests.</summary>
        public bool CountsForPersonalBest { get; }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} ({1}) lap {2}: {3:0.00} s at {4:0} W{5}",
                SegmentId,
                Type,
                LapIndex,
                ElapsedS,
                AveragePowerW,
                IsPersonalBest ? ", PB" : string.Empty);
        }
    }

    /// <summary>One crossing of a loop's lap line by the player.</summary>
    public readonly struct LapResult
    {
        public LapResult(string routeId, int lapNumber, double startTimeS, double elapsedS, double distanceM, bool isFullLap, double averagePowerW)
        {
            RouteId = routeId;
            LapNumber = lapNumber;
            StartTimeS = startTimeS;
            ElapsedS = elapsedS;
            DistanceM = distanceM;
            IsFullLap = isFullLap;
            AveragePowerW = averagePowerW;
        }

        public string RouteId { get; }

        /// <summary>1 for the first lap line crossed, 2 for the second, ...</summary>
        public int LapNumber { get; }

        /// <summary>Ride time at the start of the lap (go, or the previous lap line), s.</summary>
        public double StartTimeS { get; }

        public double ElapsedS { get; }

        /// <summary>Distance ridden in the lap, m.</summary>
        public double DistanceM { get; }

        /// <summary>False for a first lap that started after the lap line (a start mid-loop or a lead-in).</summary>
        public bool IsFullLap { get; }

        public double AveragePowerW { get; }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "lap {0}: {1:0.00} s, {2:0} m{3}", LapNumber, ElapsedS, DistanceM, IsFullLap ? string.Empty : " (partial)");
        }
    }

    /// <summary>One line of a race's results board, at the moment the player finished (or stopped).</summary>
    public readonly struct RaceStanding
    {
        public RaceStanding(
            int position,
            string riderId,
            string name,
            bool isPlayer,
            bool hasFinished,
            double finishTimeS,
            double gapS,
            double raceDistanceM,
            string country = "",
            int sprintPoints = 0,
            int komPoints = 0)
        {
            Country = country;
            SprintPoints = sprintPoints;
            KomPoints = komPoints;
            Position = position;
            RiderId = riderId;
            Name = name;
            IsPlayer = isPlayer;
            HasFinished = hasFinished;
            FinishTimeS = finishTimeS;
            GapS = gapS;
            RaceDistanceM = raceDistanceM;
        }

        /// <summary>1 for the winner.</summary>
        public int Position { get; }

        public string RiderId { get; }

        public string Name { get; }

        public bool IsPlayer { get; }

        /// <summary>False for riders still racing when the results were taken; they rank by distance after every finisher.</summary>
        public bool HasFinished { get; }

        /// <summary>Ride time at the finish line, s (interpolated within the tick); NaN when not finished.</summary>
        public double FinishTimeS { get; }

        /// <summary>Behind the winner, s; NaN when not finished.</summary>
        public double GapS { get; }

        /// <summary>Distance covered since the start line, m.</summary>
        public double RaceDistanceM { get; }

        /// <summary>ISO 3166 alpha-2 country of an NPC; empty for the player.</summary>
        public string Country { get; }

        /// <summary>Points over the sprint lines (5-4-3-2-1 for the first five).</summary>
        public int SprintPoints { get; }

        /// <summary>Points over the KOM lines.</summary>
        public int KomPoints { get; }

        public override string ToString()
        {
            return HasFinished
                ? string.Format(CultureInfo.InvariantCulture, "{0}. {1} ({2}) {3:0.00} s +{4:0.00} s", Position, Name, RiderId, FinishTimeS, GapS)
                : string.Format(CultureInfo.InvariantCulture, "{0}. {1} ({2}) racing, {3:0} m", Position, Name, RiderId, RaceDistanceM);
        }
    }
}
