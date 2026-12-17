#nullable enable
using ZSim.Core.Routes;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// The timed segment the player is riding now, for the live segment banner (<see cref="RideEngine.TryGetActiveSegment"/>):
    /// the segment, the time since its start, the metres to its end and the best to beat (null without one).
    /// </summary>
    public readonly struct ActiveSegment
    {
        public ActiveSegment(string routeId, RouteSegment segment, double elapsedS, double remainingM, double? bestS)
        {
            RouteId = routeId;
            Segment = segment;
            ElapsedS = elapsedS;
            RemainingM = remainingM;
            BestS = bestS;
        }

        public string RouteId { get; }

        public RouteSegment Segment { get; }

        /// <summary>Time since the start line, s (pauses included, as the segment result counts it).</summary>
        public double ElapsedS { get; }

        /// <summary>Distance to the end line, m.</summary>
        public double RemainingM { get; }

        /// <summary>The stored best of this segment, s; null when the rider has none.</summary>
        public double? BestS { get; }
    }
}
