#nullable enable
using System;

namespace ZSim.Core.Routes
{
    /// <summary>
    /// Where the road is at one route distance, as returned by <see cref="RouteTrack.PoseAt"/>: world position
    /// (optionally offset sideways within the road), heading and the road properties at that point.
    /// </summary>
    public readonly struct RoutePose
    {
        internal RoutePose(
            double s,
            double x,
            double y,
            double z,
            double headingRad,
            double forwardX,
            double forwardZ,
            double gradePercent,
            double bankDeg,
            double widthM,
            double lateralOffsetM,
            RouteSurface surface,
            int laneCount)
        {
            S = s;
            X = x;
            Y = y;
            Z = z;
            HeadingRad = headingRad;
            ForwardX = forwardX;
            ForwardZ = forwardZ;
            GradePercent = gradePercent;
            BankDeg = bankDeg;
            WidthM = widthM;
            LateralOffsetM = lateralOffsetM;
            Surface = surface;
            LaneCount = laneCount;
        }

        /// <summary>The route distance the pose is for, clamped to the route's extent.</summary>
        public double S { get; }

        /// <summary>World position, east in metres.</summary>
        public double X { get; }

        /// <summary>World position, up in metres (includes the effect of banking when offset sideways).</summary>
        public double Y { get; }

        /// <summary>World position, north in metres.</summary>
        public double Z { get; }

        /// <summary>Heading in radians in [0, 2 pi), measured clockwise from north (the +z axis), so 0 is north and pi/2 is east.</summary>
        public double HeadingRad { get; }

        /// <summary>East component of the horizontal unit vector the road points along.</summary>
        public double ForwardX { get; }

        /// <summary>North component of the horizontal unit vector the road points along.</summary>
        public double ForwardZ { get; }

        /// <summary>Road grade in percent at this point (linear between samples).</summary>
        public double GradePercent { get; }

        /// <summary>Banking in degrees; positive when the right edge is lower.</summary>
        public double BankDeg { get; }

        public double WidthM { get; }

        /// <summary>The sideways offset actually applied after clamping to the road, positive to the right of the direction of travel.</summary>
        public double LateralOffsetM { get; }

        public RouteSurface Surface { get; }

        public int LaneCount { get; }

        public double HeadingDeg
        {
            get { return HeadingRad * 180.0 / Math.PI; }
        }

        /// <summary>Pitch of the road in radians (positive uphill), from the grade.</summary>
        public double PitchRad
        {
            get { return Math.Atan(GradePercent / 100.0); }
        }
    }
}
