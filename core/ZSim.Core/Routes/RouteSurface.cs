#nullable enable
using System;

namespace ZSim.Core.Routes
{
    /// <summary>
    /// Road surface of a route sample. The physics layer owns the rolling-resistance
    /// table indexed by surface and tyre class; this enum only names the surface a route declares.
    /// </summary>
    public enum RouteSurface
    {
        Asphalt = 0,
        Cobbles = 1,
        Gravel = 2,
        Dirt = 3,
        Wood = 4,
    }

    /// <summary>The surface ids used in route.json (<c>"surface": "asphalt"</c>).</summary>
    public static class RouteSurfaceIds
    {
        public static string ToId(RouteSurface surface)
        {
            switch (surface)
            {
                case RouteSurface.Asphalt:
                    return "asphalt";
                case RouteSurface.Cobbles:
                    return "cobbles";
                case RouteSurface.Gravel:
                    return "gravel";
                case RouteSurface.Dirt:
                    return "dirt";
                case RouteSurface.Wood:
                    return "wood";
                default:
                    throw new ArgumentOutOfRangeException(nameof(surface), surface, "Unknown route surface.");
            }
        }

        /// <summary>Parses a surface id, ignoring case; false for null, empty or unknown ids.</summary>
        public static bool TryParse(string? id, out RouteSurface surface)
        {
            switch (id == null ? string.Empty : id.Trim().ToLowerInvariant())
            {
                case "asphalt":
                    surface = RouteSurface.Asphalt;
                    return true;
                case "cobbles":
                    surface = RouteSurface.Cobbles;
                    return true;
                case "gravel":
                    surface = RouteSurface.Gravel;
                    return true;
                case "dirt":
                    surface = RouteSurface.Dirt;
                    return true;
                case "wood":
                    surface = RouteSurface.Wood;
                    return true;
                default:
                    surface = RouteSurface.Asphalt;
                    return false;
            }
        }
    }
}
