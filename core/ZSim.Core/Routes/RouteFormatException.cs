#nullable enable
using System;

namespace ZSim.Core.Routes
{
    /// <summary>
    /// Thrown when route data cannot be used: a route.json that is malformed or fails validation, a GPX file
    /// that is not GPX or has no usable track, an elevation profile that is not a profile.
    /// The message names the offending field or element and, for JSON and XML, the line number.
    /// </summary>
    public sealed class RouteFormatException : Exception
    {
        public RouteFormatException(string message)
            : base(message)
        {
        }

        public RouteFormatException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
