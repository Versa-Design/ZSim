#nullable enable

namespace ZSim.Core.Routes
{
    /// <summary>
    /// One point of a route. World coordinates follow the Unity convention seen from
    /// above: x east, z north, y up, in metres. Samples are at most 5 m apart.
    /// </summary>
    public readonly struct RouteSample
    {
        public RouteSample(
            double s,
            double x,
            double y,
            double z,
            double gradePercent,
            RouteSurface surface,
            double widthM,
            double bankDeg,
            int laneCount)
        {
            S = s;
            X = x;
            Y = y;
            Z = z;
            GradePercent = gradePercent;
            Surface = surface;
            WidthM = widthM;
            BankDeg = bankDeg;
            LaneCount = laneCount;
        }

        /// <summary>Cumulative distance along the road surface in metres (the 3-D length of the polyline up to this sample).</summary>
        public double S { get; }

        /// <summary>East, in metres.</summary>
        public double X { get; }

        /// <summary>Elevation (up), in metres.</summary>
        public double Y { get; }

        /// <summary>North, in metres.</summary>
        public double Z { get; }

        /// <summary>Road grade in percent (rise over horizontal run times 100), smoothed over about 5 m and clamped to +-20 %.</summary>
        public double GradePercent { get; }

        /// <summary>Surface from this sample up to the next one.</summary>
        public RouteSurface Surface { get; }

        /// <summary>Asphalt width between the edge lines in metres (6 m, shoulders excluded).</summary>
        public double WidthM { get; }

        /// <summary>Banking in degrees; positive when the right edge is lower, which is how a right-hand bend is banked.</summary>
        public double BankDeg { get; }

        /// <summary>Number of lanes NPCs can occupy side by side (at least 1).</summary>
        public int LaneCount { get; }
    }
}
