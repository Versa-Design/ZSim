#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Routes.Generation;
using ZSim.Core.Routes.Worlds;

namespace ZSim.Core.Routes
{
    /// <summary>A brand piece placed along a route by <see cref="BrandPlacement"/>.</summary>
    public enum BrandKind
    {
        /// <summary>An extra ZYCLE arch across the road, every 8 to 10 km.</summary>
        ZycleArch = 0,

        /// <summary>A RooDol A-frame advertising board at the roadside, in a village.</summary>
        RoodolAFrame = 1,

        /// <summary>A large RooDol board on two legs, in a village or near a summit.</summary>
        RoodolBoard = 2,
    }

    /// <summary>One brand piece: what, where along the route and on which side (+1 right, -1 left; 0 across the road).</summary>
    public readonly struct BrandItem
    {
        public BrandItem(BrandKind kind, double s, int side)
        {
            Kind = kind;
            S = s;
            Side = side;
        }

        public BrandKind Kind { get; }

        public double S { get; }

        public int Side { get; }

        public bool IsRoodol => Kind != BrandKind.ZycleArch;
    }

    /// <summary>What <see cref="BrandPlacement.Place"/> needs to know about a route besides its track.</summary>
    public sealed class BrandPlacementInput
    {
        public BrandPlacementInput(RouteTrack track, int seed)
        {
            Track = track ?? throw new ArgumentNullException(nameof(track));
            Seed = seed;
        }

        public RouteTrack Track { get; }

        public int Seed { get; }

        /// <summary>The arches already on the route (start or lap line, finish, KOM, sprint, summit), as route distances.</summary>
        public IReadOnlyList<double> Arches { get; set; } = Array.Empty<double>();

        /// <summary>The tops of the route's climbs (KOM finishes, the summit), as route distances.</summary>
        public IReadOnlyList<double> Summits { get; set; } = Array.Empty<double>();

        /// <summary>The stretches of the route in villages, as route distances (see <see cref="BrandPlacement.VillageStretches"/>).</summary>
        public IReadOnlyList<(double FromS, double ToS)> Villages { get; set; } = Array.Empty<(double, double)>();

        /// <summary>The forks of the world's road network (x, z in metres), besides the route's own junctions.</summary>
        public IReadOnlyList<(double X, double Z)> Forks { get; set; } = Array.Empty<(double, double)>();

        /// <summary>True on a stretch the route rides a second time: the living layer stands on the first pass only.</summary>
        public Func<double, bool>? Repeated { get; set; }
    }

    /// <summary>
    /// Where the Zycle and RooDol branding stands along a route, seeded per route
    /// so every ride of a route looks the same:
    /// <list type="bullet">
    /// <item>an extra ZYCLE arch every 8 to 10 km after the start, never within 500 m of another arch or 2 km of the end;</item>
    /// <item>RooDol about every 2 km, only in or near villages (an A-frame or a large board) and just below summits (a large
    /// board), never in open country;</item>
    /// <item>nothing within 30 m of a junction or a fork, nothing on a stretch ridden a second time;</item>
    /// <item>no two RooDol boards in one view: at least 1.5 km apart along the route and 400 m apart in a straight line.</item>
    /// </list>
    /// The logo banners on the barriers and the flags at the start and finish follow the arches and need no rules here.
    /// </summary>
    public static class BrandPlacement
    {
        public const double ArchMinSpacingM = 8000.0;
        public const double ArchMaxSpacingM = 10000.0;

        /// <summary>An extra arch keeps this far from every other arch, along the route.</summary>
        public const double ArchClearM = 500.0;

        /// <summary>No extra arch in the last stretch of a route: the finish or the lap line comes soon after.</summary>
        public const double ArchEndClearM = 2000.0;

        /// <summary>Nothing stands within this distance of a junction or a fork.</summary>
        public const double JunctionClearM = 30.0;

        /// <summary>RooDol boards are at least this far apart along the route (about one per 2 km).</summary>
        public const double RoodolSpacingM = 1500.0;

        /// <summary>A long village stretch gets a RooDol candidate this often.</summary>
        public const double RoodolEveryM = 2000.0;

        /// <summary>And at least this far apart in a straight line, so two never share a view.</summary>
        public const double RoodolViewM = 400.0;

        /// <summary>A summit board stands this far before the top, beside the final ramp and short of the crowd at the arch.</summary>
        public const double SummitLeadM = 100.0;

        /// <summary>A village board stands this far into the village stretch.</summary>
        public const double VillageEntryM = 40.0;

        /// <summary>A RooDol board keeps this far from an arch, along the route.</summary>
        public const double RoodolArchClearM = 40.0;

        /// <summary>A route sample within this distance of a village place is in the village.</summary>
        public const double VillageRadiusM = 280.0;

        private const double ShiftStepM = 10.0;
        private const double MaxShiftM = 300.0;

        /// <summary>Places the brand pieces of a route, sorted by distance.</summary>
        public static List<BrandItem> Place(BrandPlacementInput input)
        {
            if (input == null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            var random = new PathRandom(unchecked((input.Seed * 7919) + StableHash(input.Track.Id)));
            var items = new List<BrandItem>();
            PlaceArches(input, random, items);
            PlaceRoodol(input, random, items);
            items.Sort((a, b) => a.S.CompareTo(b.S));
            return items;
        }

        /// <summary>
        /// The stretches of a route within <see cref="VillageRadiusM"/> of a village place of its world, as [from, to] route
        /// distances in the order ridden. A loop that starts in a village gives two stretches, one at each end.
        /// </summary>
        public static List<(double FromS, double ToS)> VillageStretches(RouteTrack track, IEnumerable<WorldPlace> places, double radiusM = VillageRadiusM)
        {
            if (track == null)
            {
                throw new ArgumentNullException(nameof(track));
            }

            var villages = new List<WorldPlace>();
            foreach (WorldPlace place in places)
            {
                if (place.IsVillage)
                {
                    villages.Add(place);
                }
            }

            var stretches = new List<(double, double)>();
            if (villages.Count == 0)
            {
                return stretches;
            }

            double radiusSquared = radiusM * radiusM;
            double from = double.NaN;
            double last = double.NaN;
            for (int i = 0; i < track.SampleCount; i++)
            {
                RouteSample sample = track.GetSample(i);
                bool inside = false;
                foreach (WorldPlace village in villages)
                {
                    double dx = sample.X - village.X;
                    double dz = sample.Z - village.Z;
                    if ((dx * dx) + (dz * dz) <= radiusSquared)
                    {
                        inside = true;
                        break;
                    }
                }

                if (inside)
                {
                    if (double.IsNaN(from))
                    {
                        from = sample.S;
                    }

                    last = sample.S;
                }
                else if (!double.IsNaN(from))
                {
                    stretches.Add((from, last));
                    from = double.NaN;
                }
            }

            if (!double.IsNaN(from))
            {
                stretches.Add((from, last));
            }

            return stretches;
        }

        private static void PlaceArches(BrandPlacementInput input, PathRandom random, List<BrandItem> items)
        {
            RouteTrack track = input.Track;
            double end = track.LastS - ArchEndClearM;
            double target = track.FirstS + random.Range(ArchMinSpacingM, ArchMaxSpacingM);
            while (target < end)
            {
                double s = Shift(input, target, 25.0, ArchClearM, candidate =>
                    candidate < end && FarFromArches(input, items, candidate, ArchClearM));
                if (double.IsNaN(s))
                {
                    target += ArchClearM;
                    continue;
                }

                items.Add(new BrandItem(BrandKind.ZycleArch, s, 0));
                target = s + random.Range(ArchMinSpacingM, ArchMaxSpacingM);
            }
        }

        private static void PlaceRoodol(BrandPlacementInput input, PathRandom random, List<BrandItem> items)
        {
            RouteTrack track = input.Track;

            // Summits first, as they are fewer; then the villages, from the start.
            var candidates = new List<(double S, BrandKind Kind, double From, double To)>();
            foreach (double top in input.Summits)
            {
                candidates.Add((top - SummitLeadM, BrandKind.RoodolBoard, top - SummitLeadM - 60.0, top + 40.0));
            }

            var villages = new List<(double FromS, double ToS)>(input.Villages);
            villages.Sort((a, b) => a.FromS.CompareTo(b.FromS));
            foreach ((double from, double to) in villages)
            {
                for (double s = from + VillageEntryM; s <= to - 10.0; s += RoodolEveryM)
                {
                    BrandKind kind = random.NextBool() ? BrandKind.RoodolAFrame : BrandKind.RoodolBoard;
                    candidates.Add((s, kind, from, to));
                }
            }

            foreach ((double s, BrandKind kind, double from, double to) in candidates)
            {
                double lo = Math.Max(from, track.FirstS + 5.0);
                double hi = Math.Min(to, track.LastS - 5.0);
                double placed = Shift(input, s, ShiftStepM, 60.0, candidate =>
                    candidate >= lo && candidate <= hi
                    && FarFromArches(input, items, candidate, RoodolArchClearM)
                    && FarFromOtherRoodol(track, items, candidate));
                if (!double.IsNaN(placed))
                {
                    items.Add(new BrandItem(kind, placed, 1));
                }
            }
        }

        /// <summary>The nearest distance to <paramref name="target"/>, stepping out both ways, that is clear and passes <paramref name="accept"/>; NaN if none.</summary>
        private static double Shift(BrandPlacementInput input, double target, double step, double maxShiftM, Func<double, bool> accept)
        {
            double limit = Math.Min(maxShiftM, MaxShiftM);
            for (double shift = 0.0; shift <= limit; shift += step)
            {
                for (int sign = 1; sign >= -1; sign -= 2)
                {
                    if (shift == 0.0 && sign < 0)
                    {
                        continue;
                    }

                    double s = target + (sign * shift);
                    if (s < input.Track.FirstS || s > input.Track.LastS)
                    {
                        continue;
                    }

                    if (IsClear(input, s) && accept(s))
                    {
                        return s;
                    }
                }
            }

            return double.NaN;
        }

        /// <summary>Not on a repeated stretch, and at least <see cref="JunctionClearM"/> from every junction of the route and every fork of the world.</summary>
        public static bool IsClear(BrandPlacementInput input, double s)
        {
            if (input.Repeated != null && input.Repeated(s))
            {
                return false;
            }

            RouteTrack track = input.Track;
            foreach (RouteJunction junction in track.Junctions)
            {
                if (AlongDistance(track, junction.S, s) < JunctionClearM)
                {
                    return false;
                }
            }

            if (input.Forks.Count > 0)
            {
                RoutePose pose = track.PoseAt(s);
                foreach ((double x, double z) in input.Forks)
                {
                    double dx = pose.X - x;
                    double dz = pose.Z - z;
                    if ((dx * dx) + (dz * dz) < JunctionClearM * JunctionClearM)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool FarFromArches(BrandPlacementInput input, List<BrandItem> items, double s, double clearM)
        {
            foreach (double arch in input.Arches)
            {
                if (AlongDistance(input.Track, arch, s) < clearM)
                {
                    return false;
                }
            }

            foreach (BrandItem item in items)
            {
                if (item.Kind == BrandKind.ZycleArch && AlongDistance(input.Track, item.S, s) < clearM)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool FarFromOtherRoodol(RouteTrack track, List<BrandItem> items, double s)
        {
            RoutePose here = track.PoseAt(s);
            foreach (BrandItem item in items)
            {
                if (!item.IsRoodol)
                {
                    continue;
                }

                if (AlongDistance(track, item.S, s) < RoodolSpacingM)
                {
                    return false;
                }

                RoutePose there = track.PoseAt(item.S);
                double dx = here.X - there.X;
                double dz = here.Z - there.Z;
                if ((dx * dx) + (dz * dz) < RoodolViewM * RoodolViewM)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>FNV-1a of the route id: the same on every runtime, unlike <c>string.GetHashCode</c>.</summary>
        private static int StableHash(string text)
        {
            uint hash = 2166136261u;
            foreach (char c in text)
            {
                hash = unchecked((hash ^ c) * 16777619u);
            }

            return unchecked((int)hash);
        }

        /// <summary>The distance along the route between two points, the shorter way round on a loop.</summary>
        public static double AlongDistance(RouteTrack track, double a, double b)
        {
            double d = Math.Abs(a - b);
            if (track.IsClosedLoop)
            {
                double lap = track.LastS - track.FirstS;
                d = Math.Min(d, lap - d);
            }

            return d;
        }
    }
}
