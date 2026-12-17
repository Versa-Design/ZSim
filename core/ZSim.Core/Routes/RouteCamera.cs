#nullable enable
using System;

namespace ZSim.Core.Routes
{
    /// <summary>
    /// A landmark camera: when the rider passes route distance <see cref="S"/> the replay
    /// and cinematic cameras may cut to a fixed viewpoint at the world position (X, Y, Z).
    /// </summary>
    public sealed class RouteCamera
    {
        /// <summary>The camera type used for scenic landmark shots.</summary>
        public const string LandmarkType = "landmark";

        public RouteCamera(double s, string type, double x, double y, double z)
        {
            S = s;
            Type = type ?? throw new ArgumentNullException(nameof(type));
            X = x;
            Y = y;
            Z = z;
        }

        /// <summary>Route distance at which the camera applies, in metres.</summary>
        public double S { get; }

        /// <summary>Camera type id, <see cref="LandmarkType"/> for scenic shots.</summary>
        public string Type { get; }

        /// <summary>World position, east in metres.</summary>
        public double X { get; }

        /// <summary>World position, up in metres.</summary>
        public double Y { get; }

        /// <summary>World position, north in metres.</summary>
        public double Z { get; }
    }
}
