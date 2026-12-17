#nullable enable
using System;

namespace ZSim.Core.Routes
{
    /// <summary>
    /// How the route is travelled along its road. The route format has a <c>direction</c> field without a settled meaning,
    /// so this is a working interpretation (see docs/route-format.md). <see cref="Forward"/> and
    /// <see cref="Reverse"/> describe the same road ridden in either sense; <see cref="Clockwise"/> and
    /// <see cref="CounterClockwise"/> describe closed loops, as seen from above with north up.
    /// </summary>
    public enum RouteDirection
    {
        Forward = 0,
        Reverse = 1,
        Clockwise = 2,
        CounterClockwise = 3,
    }

    /// <summary>The direction ids used in route.json (<c>"direction": "clockwise"</c>).</summary>
    public static class RouteDirectionIds
    {
        public static string ToId(RouteDirection direction)
        {
            switch (direction)
            {
                case RouteDirection.Forward:
                    return "forward";
                case RouteDirection.Reverse:
                    return "reverse";
                case RouteDirection.Clockwise:
                    return "clockwise";
                case RouteDirection.CounterClockwise:
                    return "counterclockwise";
                default:
                    throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unknown route direction.");
            }
        }

        /// <summary>Parses a direction id, ignoring case; false for null, empty or unknown ids.</summary>
        public static bool TryParse(string? id, out RouteDirection direction)
        {
            switch (id == null ? string.Empty : id.Trim().ToLowerInvariant())
            {
                case "forward":
                    direction = RouteDirection.Forward;
                    return true;
                case "reverse":
                    direction = RouteDirection.Reverse;
                    return true;
                case "clockwise":
                    direction = RouteDirection.Clockwise;
                    return true;
                case "counterclockwise":
                    direction = RouteDirection.CounterClockwise;
                    return true;
                default:
                    direction = RouteDirection.Forward;
                    return false;
            }
        }
    }
}
