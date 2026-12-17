#nullable enable

namespace ZSim.Core.Routes
{
    /// <summary>
    /// Where a rider is on a circuit, given the total distance ridden since the start of the ride
    /// (<see cref="RouteTrack.LapAt"/>).
    /// </summary>
    public readonly struct RouteLapPosition
    {
        internal RouteLapPosition(double s, int lapIndex, double lapDistanceM, double lapLengthM)
        {
            S = s;
            LapIndex = lapIndex;
            LapDistanceM = lapDistanceM;
            LapLengthM = lapLengthM;
        }

        /// <summary>The route distance the rider is at, in metres: always on the route, wrapped back to the lap start after each lap.</summary>
        public double S { get; }

        /// <summary>
        /// Zero-based index of the lap being ridden (0 is the first lap, so it also counts the completed laps), or
        /// -1 while the rider is still on the lead-in before the lap segment starts.
        /// </summary>
        public int LapIndex { get; }

        /// <summary>Distance covered in the current lap in metres (0 on the lead-in).</summary>
        public double LapDistanceM { get; }

        /// <summary>Length of one lap in metres; the whole route length when the route has no laps.</summary>
        public double LapLengthM { get; }

        /// <summary>True while the rider is on the lead-in before the first lap.</summary>
        public bool IsLeadIn
        {
            get { return LapIndex < 0; }
        }
    }
}
