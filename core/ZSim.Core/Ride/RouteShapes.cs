#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// Shape versions of routes and segments: a hash of the track's
    /// samples rounded to the metre. A personal best or a ghost keeps the version of the road it was set on; when the road
    /// changes (H5 rounded the turns, H6 moved the hairpins and changed the grades of the W2 passes) the version no longer
    /// matches and the best or ghost is dropped, so no time is compared with one set on another road.
    /// </summary>
    public sealed class RouteShapes
    {
        private readonly IRouteResolver routes;
        private readonly Dictionary<RouteTrack, string> whole = new Dictionary<RouteTrack, string>();

        public RouteShapes(IRouteResolver routes)
        {
            this.routes = routes ?? throw new ArgumentNullException(nameof(routes));
        }

        /// <summary>The shape version of a whole route: 16 hexadecimal digits from its samples rounded to the metre.</summary>
        public static string Of(RouteTrack track)
        {
            if (track == null)
            {
                throw new ArgumentNullException(nameof(track));
            }

            ulong hash = Basis;
            for (int i = 0; i < track.SampleCount; i++)
            {
                RouteSample sample = track.GetSample(i);
                hash = Mix(hash, sample.X, sample.Y, sample.Z);
            }

            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The shape version of a route's stretch (a segment) from <paramref name="fromS"/> to <paramref name="toS"/>: the road
        /// every 25 m rounded to the metre, leaving out 30 m at each end, where the turns onto and off the next road differ
        /// between routes.
        /// </summary>
        public static string OfStretch(RouteTrack track, double fromS, double toS)
        {
            if (track == null)
            {
                throw new ArgumentNullException(nameof(track));
            }

            ulong hash = Basis;
            for (double s = fromS + 30.0; s <= toS - 30.0; s += 25.0)
            {
                RoutePose pose = track.PoseAt(s);
                hash = Mix(hash, pose.X, pose.Y, pose.Z);
            }

            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The current shape version of a best's key (<see cref="PersonalBestStore.RouteKey"/>, <see cref="PersonalBestStore.SegmentKey"/>,
        /// <see cref="PersonalBestStore.WorldSegmentKey"/>), or null for a route or segment this catalog does not know.
        /// </summary>
        public string? ShapeOfKey(string key)
        {
            if (!TryParse(key, out string routeOrWorld, out string? segment, out bool world))
            {
                return null;
            }

            if (world)
            {
                if (!HeroWorlds.TryGet(routeOrWorld, out HeroWorld? hero))
                {
                    return null;
                }

                // The first route that rides it: positions on two routes differ by a millimetre or so, which can tip a rounding.
                foreach (RouteTrack route in hero!.Network.Routes)
                {
                    foreach (RouteSegment found in route.Segments)
                    {
                        if (WorldNetworkBuilder.WorldSegmentId(found.Id) == segment)
                        {
                            return OfStretch(route, found.StartS, found.EndS);
                        }
                    }
                }

                return null;
            }

            if (!routes.TryGetRoute(routeOrWorld, out RouteTrack? track))
            {
                return null;
            }

            if (segment == null)
            {
                return OfRoute(track);
            }

            foreach (RouteSegment found in track.Segments)
            {
                if (found.Id == segment)
                {
                    return OfStretch(track, found.StartS, found.EndS);
                }
            }

            return null;
        }

        /// <summary>The current shape version of a route by id, or null when the catalog does not know it.</summary>
        public string? ShapeOfRoute(string routeId)
        {
            return routes.TryGetRoute(routeId, out RouteTrack? track) ? OfRoute(track) : null;
        }

        /// <summary>
        /// True for a best or ghost written before shape versions (no version) on a road of a hero world (W1, W2): those roads
        /// changed after it was set. Elsewhere such a best keeps its place and takes the current version.
        /// </summary>
        public bool UnversionedIsStale(string key)
        {
            if (!TryParse(key, out string routeOrWorld, out _, out bool world))
            {
                return false;
            }

            if (world)
            {
                return HeroWorlds.TryGet(routeOrWorld, out _);
            }

            return routes.TryGetRoute(routeOrWorld, out RouteTrack? track) && HeroWorlds.TryGetWorldOf(track, out _);
        }

        /// <summary>Whether a best or ghost of <paramref name="key"/> with <paramref name="shape"/> still belongs to today's road.</summary>
        public bool IsCurrent(string key, string? shape)
        {
            string? current = ShapeOfKey(key);
            if (current == null)
            {
                return true;
            }

            return shape == null ? !UnversionedIsStale(key) : string.Equals(shape, current, StringComparison.Ordinal);
        }

        private string OfRoute(RouteTrack track)
        {
            if (!whole.TryGetValue(track, out string? shape))
            {
                shape = Of(track);
                whole.Add(track, shape);
            }

            return shape;
        }

        /// <summary>"route:id/laps", "segment:id/seg" or "segment:world:w/seg".</summary>
        private static bool TryParse(string key, out string routeOrWorld, out string? segment, out bool world)
        {
            routeOrWorld = string.Empty;
            segment = null;
            world = false;
            if (key == null)
            {
                return false;
            }

            string rest;
            if (key.StartsWith("route:", StringComparison.Ordinal))
            {
                rest = key.Substring(6);
                int slash = rest.LastIndexOf('/');
                routeOrWorld = slash > 0 ? rest.Substring(0, slash) : rest;
                return routeOrWorld.Length > 0;
            }

            if (!key.StartsWith("segment:", StringComparison.Ordinal))
            {
                return false;
            }

            rest = key.Substring(8);
            if (rest.StartsWith("world:", StringComparison.Ordinal))
            {
                world = true;
                rest = rest.Substring(6);
            }

            int split = rest.LastIndexOf('/');
            if (split <= 0 || split == rest.Length - 1)
            {
                return false;
            }

            routeOrWorld = rest.Substring(0, split);
            segment = rest.Substring(split + 1);
            return true;
        }

        private const ulong Basis = 14695981039346656037UL;

        /// <summary>FNV-1a over a point rounded to the metre.</summary>
        private static ulong Mix(ulong hash, double x, double y, double z)
        {
            hash = Mix(hash, (long)Math.Round(x));
            hash = Mix(hash, (long)Math.Round(y));
            return Mix(hash, (long)Math.Round(z));
        }

        private static ulong Mix(ulong hash, long value)
        {
            for (int b = 0; b < 8; b++)
            {
                hash ^= (byte)(value >> (b * 8));
                hash *= 1099511628211UL;
            }

            return hash;
        }
    }
}
