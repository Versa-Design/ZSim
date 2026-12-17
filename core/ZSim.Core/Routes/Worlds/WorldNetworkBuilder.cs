#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Routes.Import;

namespace ZSim.Core.Routes.Worlds
{
    /// <summary>
    /// Builds a <see cref="WorldNetwork"/> from a <see cref="WorldMap"/>. Every link is traced once; route tracks and link
    /// tracks are the traced points of their links joined end to end, so a shared stretch is the same road in every track.
    /// Junctions:
    /// <list type="bullet">
    /// <item>On a route, at every place where another way leaves: <c>continue</c> (the route's way, the default) or a branch onto
    /// each other way.</item>
    /// <item>On a link track, at its very end: a branch onto each way on (no U-turn), the straightest one by default, so a rider
    /// who wanders never reaches a dead end. On a loop link, riding the loop again is <c>continue</c>.</item>
    /// <item>A way onto a link with <see cref="WorldLink.JoinRoute"/> joins that route where it rides the link
    /// (<see cref="RouteBranch.ToS"/>); any other way joins the link's own track at its start.</item>
    /// <item>Where a way leaves a place with a turn, every branch there goes through a turn-in track
    /// (<see cref="RouteBranch.TurnIn"/>): the last stretch of the road arriving, the same rounded turn a route rides at a
    /// place (H5), then the first metres of the way, whose single-way junction hands the rider on to the branch's target where
    /// the two are the same line. The junction is settled where the turn-in leaves the road (<see cref="RouteJunction.SwitchS"/>).
    /// Route and link tracks do not change.</item>
    /// </list>
    /// A timed segment ridden more than once on a route gets the id <c>id#2</c>, <c>id#3</c>; its best is still the world's one.
    /// Deterministic: the same map gives the same tracks.
    /// </summary>
    public static class WorldNetworkBuilder
    {
        /// <summary>Separates a segment's world id from its repeat number on one route.</summary>
        public const char RepeatSeparator = '#';

        /// <summary>A way out within this many degrees of the way in is drawn straight on.</summary>
        public const double StraightDeg = 30.0;

        /// <summary>How far before and after a place the headings of the ways are measured, in metres.</summary>
        private const double HeadingReachM = 12.0;

        /// <summary>Smallest radius of a route's turn from one link into the next at a place, in metres.</summary>
        public const double TurnMinRadiusM = 12.0;

        /// <summary>Largest radius of a turn at a place, in metres.</summary>
        public const double TurnMaxRadiusM = 20.0;

        /// <summary>The distance from the place to where a turn starts that the radius aims for, in metres.</summary>
        private const double TurnTangentM = 15.0;

        /// <summary>A turn sharper than this (a way back) keeps its corner.</summary>
        private const double TurnMaxSweepDeg = 150.0;

        /// <summary>How far before the widest turn at a place a junction is settled, so two traced points on both tracks are the same road.</summary>
        private const double SwitchMarginM = 2.0 * LinkTracer.MaxSpacingM;

        /// <summary>How much of the arriving road a turn-in track carries before its switch point, in metres.</summary>
        private const double TurnInLeadInM = 10.0;

        /// <summary>How far along the way a turn-in track hands the rider on to the branch's target, in metres (at least past the turns).</summary>
        private const double TurnInRunOutM = 40.0;

        /// <summary>How much road a turn-in track carries past its hand-over, in metres.</summary>
        private const double TurnInTailM = 10.0;

        public static WorldNetwork Build(WorldMap map)
        {
            if (map == null)
            {
                throw new ArgumentNullException(nameof(map));
            }

            var links = new List<LinkGeometry>(map.Links.Count);
            var geometry = new Dictionary<string, LinkGeometry>(StringComparer.Ordinal);
            foreach (WorldLink link in map.Links)
            {
                LinkGeometry traced = LinkTracer.Trace(link, map.Place(link.From), map.Place(link.To));
                links.Add(traced);
                geometry.Add(link.Id, traced);
            }

            var routes = new List<Assembly>();
            var byId = new Dictionary<string, Assembly>(StringComparer.Ordinal);
            foreach (WorldRoute route in map.Routes)
            {
                var steps = new List<Leg>();
                foreach (WorldStep step in route.Steps)
                {
                    steps.Add(new Leg(geometry[map.Link(step.LinkId).Id], step.Forward));
                }

                var assembly = new Assembly(route.Id, route.Name, steps, false, map);
                routes.Add(assembly);
                Add(byId, assembly);
            }

            var linkTracks = new List<Assembly>();
            foreach (LinkGeometry link in links)
            {
                if (link.Link.JoinRoute != null)
                {
                    if (!byId.ContainsKey(link.Link.JoinRoute))
                    {
                        throw new RouteFormatException("World " + map.Id + ": link '" + link.Link.Id + "' joins route '" + link.Link.JoinRoute + "', which the map does not list.");
                    }

                    continue;
                }

                foreach (bool forward in new[] { true, false })
                {
                    if (!forward && (link.Link.OneWay || link.Link.IsLoop))
                    {
                        continue;
                    }

                    var assembly = new Assembly(
                        WorldNetwork.LinkTrackId(map.Id, link.Link.Id, forward),
                        link.Link.Name,
                        new List<Leg> { new Leg(link, forward) },
                        true,
                        map);
                    linkTracks.Add(assembly);
                    Add(byId, assembly);
                }
            }

            var context = new Context(map, geometry, byId);
            var routeTracks = new List<RouteTrack>(routes.Count);
            foreach (Assembly assembly in routes)
            {
                routeTracks.Add(assembly.ToTrack(context));
            }

            var linkTrackList = new List<RouteTrack>(linkTracks.Count);
            foreach (Assembly assembly in linkTracks)
            {
                linkTrackList.Add(assembly.ToTrack(context));
            }

            var turnIns = new List<RouteTrack>(context.TurnIns.Count);
            foreach (TurnIn turnIn in context.TurnIns)
            {
                turnIns.Add(turnIn.Track);
            }

            // Every distinct turn at a place, once: the world lays asphalt under it and keeps rails and arches off it.
            var turns = new List<WorldPlaceTurn>();
            var seenTurns = new HashSet<string>(StringComparer.Ordinal);
            foreach (Assembly assembly in routes)
            {
                assembly.AddTurns(map, turns, seenTurns);
            }

            foreach (Assembly assembly in linkTracks)
            {
                assembly.AddTurns(map, turns, seenTurns);
            }

            foreach (TurnIn turnIn in context.TurnIns)
            {
                turnIn.Assembly.AddTurns(map, turns, seenTurns);
            }

            return new WorldNetwork(map, links.AsReadOnly(), routeTracks.AsReadOnly(), linkTrackList.AsReadOnly(), turnIns.AsReadOnly(), turns.AsReadOnly());
        }

        /// <summary>The world-wide id of a route segment: its id without the repeat number.</summary>
        public static string WorldSegmentId(string segmentId)
        {
            if (segmentId == null)
            {
                throw new ArgumentNullException(nameof(segmentId));
            }

            int at = segmentId.IndexOf(RepeatSeparator);
            return at < 0 ? segmentId : segmentId.Substring(0, at);
        }

        private static void Add(Dictionary<string, Assembly> byId, Assembly assembly)
        {
            if (!byId.TryAdd(assembly.Id, assembly))
            {
                throw new RouteFormatException("Track id '" + assembly.Id + "' is used twice.");
            }
        }

        private static double WrapAngle(double angle)
        {
            while (angle > Math.PI)
            {
                angle -= 2.0 * Math.PI;
            }

            while (angle < -Math.PI)
            {
                angle += 2.0 * Math.PI;
            }

            return angle;
        }

        /// <summary>Heading leaving a place along a link in one direction (radians clockwise from north).</summary>
        private static double LeavingHeading(Leg leg)
        {
            LinkGeometry g = leg.Geometry;
            int n = g.Count;
            int start = leg.Forward ? 0 : n - 1;
            int step = leg.Forward ? 1 : -1;
            int j = start + step;
            while (j > 0 && j < n - 1 && Math.Abs(g.Along[j] - g.Along[start]) < HeadingReachM)
            {
                j += step;
            }

            return Math.Atan2(g.X[j] - g.X[start], g.Z[j] - g.Z[start]);
        }

        /// <summary>Heading arriving at a place along a link in one direction.</summary>
        private static double ArrivingHeading(Leg leg)
        {
            LinkGeometry g = leg.Geometry;
            int n = g.Count;
            int end = leg.Forward ? n - 1 : 0;
            int step = leg.Forward ? -1 : 1;
            int j = end + step;
            while (j > 0 && j < n - 1 && Math.Abs(g.Along[j] - g.Along[end]) < HeadingReachM)
            {
                j += step;
            }

            return Math.Atan2(g.X[end] - g.X[j], g.Z[end] - g.Z[j]);
        }

        private static RouteTurn TurnFor(double sweep)
        {
            if (Math.Abs(sweep) <= StraightDeg * Math.PI / 180.0)
            {
                return RouteTurn.Straight;
            }

            return sweep > 0.0 ? RouteTurn.Right : RouteTurn.Left;
        }

        /// <summary>A link ridden in one direction.</summary>
        private readonly struct Leg
        {
            public Leg(LinkGeometry geometry, bool forward)
            {
                Geometry = geometry;
                Forward = forward;
            }

            public LinkGeometry Geometry { get; }

            public bool Forward { get; }

            public WorldLink Link
            {
                get { return Geometry.Link; }
            }

            public string StartPlace
            {
                get { return Forward ? Link.From : Link.To; }
            }

            public string EndPlace
            {
                get { return Forward ? Link.To : Link.From; }
            }

            public bool Is(Leg other)
            {
                return ReferenceEquals(Link, other.Link) && Forward == other.Forward;
            }

            public bool IsReverseOf(Leg other)
            {
                return ReferenceEquals(Link, other.Link) && Forward != other.Forward;
            }
        }

        /// <summary>Horizontal distance of point <paramref name="j"/> (in riding order) from the leg's start place.</summary>
        private static double Along(Leg leg, int j)
        {
            LinkGeometry g = leg.Geometry;
            int n = g.Count;
            return leg.Forward ? g.Along[j] : g.LengthM - g.Along[n - 1 - j];
        }

        /// <summary>Position and height on a leg <paramref name="along"/> metres from its start, in riding order.</summary>
        private static void PointOn(Leg leg, double along, out double x, out double y, out double z)
        {
            LinkGeometry g = leg.Geometry;
            int n = g.Count;
            int j = 0;
            while (j < n - 2 && Along(leg, j + 1) < along)
            {
                j++;
            }

            double a = Along(leg, j);
            double b = Along(leg, j + 1);
            double u = b > a ? Math.Max(0.0, Math.Min(1.0, (along - a) / (b - a))) : 0.0;
            int k0 = leg.Forward ? j : n - 1 - j;
            int k1 = leg.Forward ? j + 1 : n - 2 - j;
            x = g.X[k0] + (u * (g.X[k1] - g.X[k0]));
            y = g.Y[k0] + (u * (g.Y[k1] - g.Y[k0]));
            z = g.Z[k0] + (u * (g.Z[k1] - g.Z[k0]));
        }

        /// <summary>
        /// The curve a route rides from one leg into the next at their place: a cubic close to a circular arc of 12-20 m
        /// radius, from <see cref="Tangent"/> metres before the place on the one leg to as far after it on the other. Its
        /// heights are the legs' own (both land level at a place), so the vertical curves stay as they are.
        /// </summary>
        private sealed class Fillet
        {
            private Fillet(string key, string place, double radius, double tangent, double sweepDeg, double[] x, double[] y, double[] z)
            {
                Key = key;
                Place = place;
                RadiusM = radius;
                Tangent = tangent;
                SweepDeg = sweepDeg;
                X = x;
                Y = y;
                Z = z;
            }

            public string Key { get; }

            public string Place { get; }

            public double RadiusM { get; }

            /// <summary>Metres from the place to either end of the curve, along the legs.</summary>
            public double Tangent { get; }

            public double SweepDeg { get; }

            public double[] X { get; }

            public double[] Y { get; }

            public double[] Z { get; }

            public int Count
            {
                get { return X.Length; }
            }

            /// <summary>The point nearest the place, halfway round (where the next leg begins on the track).</summary>
            public int Middle
            {
                get { return (X.Length - 1) / 2; }
            }

            /// <summary>The curve from <paramref name="arriving"/> into <paramref name="leaving"/>; null when the route goes straight on or turns back.</summary>
            public static Fillet? Make(Leg arriving, Leg leaving)
            {
                double sweep = WrapAngle(LeavingHeading(leaving) - ArrivingHeading(arriving));
                double angle = Math.Abs(sweep);
                if (angle < Math.PI / 180.0 || angle > TurnMaxSweepDeg * Math.PI / 180.0)
                {
                    return null;
                }

                double half = Math.Tan(angle * 0.5);
                double radius = Math.Max(TurnMinRadiusM, Math.Min(TurnMaxRadiusM, TurnTangentM / half));
                double room = 0.3 * Math.Min(arriving.Geometry.LengthM, leaving.Geometry.LengthM);
                double tangent = Math.Min(radius * half, room);
                radius = tangent / half;

                LinkGeometry a = arriving.Geometry;
                double lengthA = a.LengthM;
                PointOn(arriving, lengthA - tangent, out double ax, out double ay, out double az);
                PointOn(arriving, lengthA, out double px, out _, out double pz);
                PointOn(leaving, tangent, out double bx, out double by, out double bz);
                double inA = Math.Sqrt(((px - ax) * (px - ax)) + ((pz - az) * (pz - az)));
                double outB = Math.Sqrt(((bx - px) * (bx - px)) + ((bz - pz) * (bz - pz)));
                // The handle of a cubic that follows a circular arc of this sweep, as a share of the tangent.
                double handle = (4.0 / 3.0) * Math.Tan(angle * 0.25) / half;
                double c1x = ax + ((px - ax) * handle);
                double c1z = az + ((pz - az) * handle);
                double c2x = bx + ((px - bx) * handle);
                double c2z = bz + ((pz - bz) * handle);
                double arc = radius * angle;
                int steps = Math.Max(6, 2 * (int)Math.Ceiling(arc / 4.0));
                var x = new double[steps + 1];
                var y = new double[steps + 1];
                var z = new double[steps + 1];
                for (int k = 0; k <= steps; k++)
                {
                    double t = k / (double)steps;
                    double m = 1.0 - t;
                    x[k] = (m * m * m * ax) + (3.0 * m * m * t * c1x) + (3.0 * m * t * t * c2x) + (t * t * t * bx);
                    z[k] = (m * m * m * az) + (3.0 * m * m * t * c1z) + (3.0 * m * t * t * c2z) + (t * t * t * bz);
                    // The heights of the legs, read at the matching distance from the place.
                    if (t < 0.5)
                    {
                        PointOn(arriving, lengthA - (inA * (1.0 - (2.0 * t))), out _, out y[k], out _);
                    }
                    else
                    {
                        PointOn(leaving, outB * ((2.0 * t) - 1.0), out _, out y[k], out _);
                    }
                }

                x[0] = ax;
                z[0] = az;
                y[0] = ay;
                x[steps] = bx;
                z[steps] = bz;
                y[steps] = by;
                string key = arriving.EndPlace + ":" + arriving.Link.Id + (arriving.Forward ? "+" : "-") + ">" + leaving.Link.Id + (leaving.Forward ? "+" : "-");
                return new Fillet(key, arriving.EndPlace, radius, tangent, sweep * 180.0 / Math.PI, x, y, z);
            }

            /// <summary>Appends points <paramref name="from"/> to <paramref name="to"/>; the first half belongs to leg <paramref name="leg"/>, the rest to the next.</summary>
            public void Emit(int from, int to, List<double> xs, List<double> ys, List<double> zs, List<int> owner, int leg)
            {
                for (int k = from; k <= to; k++)
                {
                    xs.Add(X[k]);
                    ys.Add(Y[k]);
                    zs.Add(Z[k]);
                    owner.Add(k <= Middle ? leg : leg + 1);
                }
            }
        }

        /// <summary>A built turn-in track and where the rider joins it.</summary>
        private sealed class TurnIn
        {
            public TurnIn(Assembly assembly, RouteTrack track, double entryS)
            {
                Assembly = assembly;
                Track = track;
                EntryS = entryS;
            }

            public Assembly Assembly { get; }

            public RouteTrack Track { get; }

            /// <summary>Track distance of the switch point, where the road arriving and the turn-in are the same line.</summary>
            public double EntryS { get; }
        }

        private sealed class Context
        {
            private readonly Dictionary<string, double> approach = new Dictionary<string, double>(StringComparer.Ordinal);
            private readonly Dictionary<string, TurnIn> turnIns = new Dictionary<string, TurnIn>(StringComparer.Ordinal);

            public Context(WorldMap map, Dictionary<string, LinkGeometry> geometry, Dictionary<string, Assembly> tracks)
            {
                Map = map;
                Geometry = geometry;
                Tracks = tracks;
            }

            public WorldMap Map { get; }

            public Dictionary<string, LinkGeometry> Geometry { get; }

            public Dictionary<string, Assembly> Tracks { get; }

            /// <summary>Every turn-in track, in the order the junctions asked for them.</summary>
            public List<TurnIn> TurnIns { get; } = new List<TurnIn>();

            /// <summary>
            /// How far before the place the widest turn from <paramref name="arriving"/> into any way on starts (0 when every way
            /// on is straight or back). Every track arriving along this leg, whatever its own way, is still on the road there.
            /// </summary>
            public double Approach(Leg arriving)
            {
                string key = arriving.Link.Id + (arriving.Forward ? "+" : "-");
                if (!approach.TryGetValue(key, out double widest))
                {
                    widest = 0.0;
                    foreach (Leg way in Leaving(arriving.EndPlace))
                    {
                        if (!way.IsReverseOf(arriving))
                        {
                            widest = Math.Max(widest, Fillet.Make(arriving, way)?.Tangent ?? 0.0);
                        }
                    }

                    approach.Add(key, widest);
                }

                return widest;
            }

            /// <summary>Where on <paramref name="arriving"/> (metres from its start) its junction is settled when it has turn-ins.</summary>
            public double SwitchAlong(Leg arriving)
            {
                double length = arriving.Geometry.LengthM;
                return length - Approach(arriving) - Math.Min(SwitchMarginM, 0.1 * length);
            }

            /// <summary>
            /// The turn-in from <paramref name="arriving"/> onto <paramref name="way"/> towards <paramref name="target"/>, built on
            /// first use: from a little before the switch point, round the place's turn, to <see cref="TurnInRunOutM"/> along the
            /// way (past the turns at the start of the target), where a single-way junction hands the rider to the target.
            /// </summary>
            public TurnIn TurnInFor(Leg arriving, Leg way, string target, int lane, string label)
            {
                string key = arriving.Link.Id + (arriving.Forward ? "+" : "-") + ">" + way.Link.Id + (way.Forward ? "+" : "-");
                if (turnIns.TryGetValue(key, out TurnIn? built))
                {
                    return built;
                }

                Assembly onto = Tracks[target];
                if (!onto.TryFindLegIndex(way, out int leg))
                {
                    throw new RouteFormatException("World " + Map.Id + ": track '" + target + "' does not ride link '" + way.Link.Id + "'.");
                }

                double lengthIn = arriving.Geometry.LengthM;
                double lengthOut = way.Geometry.LengthM;
                double switchAlong = SwitchAlong(arriving);
                double cropStart = switchAlong - Math.Min(TurnInLeadInM, 0.15 * lengthIn);
                double turn = Fillet.Make(arriving, way)?.Tangent ?? 0.0;
                double past = Math.Max(turn, onto.StartTangent(leg)) + Math.Min(TurnInTailM, 0.15 * lengthOut);
                double handOver = Math.Max(Math.Min(TurnInRunOutM, 0.5 * lengthOut), past);
                double cropEnd = handOver + Math.Min(TurnInTailM, 0.15 * lengthOut);
                string place = arriving.EndPlace;
                string id = Map.Id + "_turn_" + place + "_" + arriving.Link.Id + (arriving.Forward ? string.Empty : "_rev") + "_" + way.Link.Id + (way.Forward ? string.Empty : "_rev");
                var assembly = new Assembly(id, onto.Name, new List<Leg> { arriving, way }, false, Map, cropStart, cropEnd);
                var end = new RouteJunction(
                    assembly.RouteS(1, handOver),
                    new[] { new RouteBranch(target, lane, onto.RouteS(leg, handOver), RouteTurn.Straight, label) },
                    target,
                    singleWay: true);
                built = new TurnIn(assembly, assembly.ToTurnInTrack(end), assembly.RouteS(0, switchAlong));
                turnIns.Add(key, built);
                TurnIns.Add(built);
                return built;
            }

            /// <summary>Every way a rider can leave a place, in the map's link order.</summary>
            public List<Leg> Leaving(string place)
            {
                var legs = new List<Leg>();
                foreach (WorldLink link in Map.Links)
                {
                    if (string.Equals(link.From, place, StringComparison.Ordinal))
                    {
                        legs.Add(new Leg(Geometry[link.Id], true));
                    }

                    if (string.Equals(link.To, place, StringComparison.Ordinal) && !link.OneWay && !link.IsLoop)
                    {
                        legs.Add(new Leg(Geometry[link.Id], false));
                    }
                }

                return legs;
            }
        }

        /// <summary>A track being assembled: its legs, their traced points joined end to end, and the samples.</summary>
        private sealed class Assembly
        {
            private readonly List<Leg> legs;
            private readonly int[] legStart;
            private readonly RouteSample[] samples;

            /// <summary>Route distance of every traced point of every leg, in riding order (points under a turn mapped onto it).</summary>
            private readonly double[][] pointS;

            /// <summary>The turn after each leg (the last one: a loop's seam), or null where the route goes straight on or ends.</summary>
            private readonly Fillet?[] fillets;
            private readonly bool isLinkTrack;
            private readonly WorldMap map;

            /// <summary>A turn-in track keeps only the first leg from here on, in metres from its start.</summary>
            private readonly double cropStart;

            /// <summary>A turn-in track keeps the last leg only up to here.</summary>
            private readonly double cropEnd;

            public Assembly(string id, string name, List<Leg> legs, bool isLinkTrack, WorldMap map, double cropStart = 0.0, double cropEnd = double.PositiveInfinity)
            {
                Id = id;
                Name = name;
                this.legs = legs;
                this.isLinkTrack = isLinkTrack;
                this.map = map;
                this.cropStart = cropStart;
                this.cropEnd = cropEnd;
                if (legs.Count == 0)
                {
                    throw new RouteFormatException("Route " + id + " has no links.");
                }

                for (int i = 1; i < legs.Count; i++)
                {
                    if (!string.Equals(legs[i - 1].EndPlace, legs[i].StartPlace, StringComparison.Ordinal))
                    {
                        throw new RouteFormatException("Route " + id + ": link '" + legs[i].Link.Id + "' does not start where '" + legs[i - 1].Link.Id + "' ends.");
                    }

                    if (legs[i].Link.OneWay && !legs[i].Forward)
                    {
                        throw new RouteFormatException("Route " + id + ": link '" + legs[i].Link.Id + "' is one-way.");
                    }
                }

                if (legs[0].Link.OneWay && !legs[0].Forward)
                {
                    throw new RouteFormatException("Route " + id + ": link '" + legs[0].Link.Id + "' is one-way.");
                }

                int count = legs.Count;
                IsTurnIn = cropStart > 0.0 || !double.IsPositiveInfinity(cropEnd);
                IsLoop = !IsTurnIn && string.Equals(legs[0].StartPlace, legs[count - 1].EndPlace, StringComparison.Ordinal);

                // A turn from one leg into the next at a place is a curve, not a corner: it replaces the last
                // metres of the one and the first of the other. A loop's seam turns too; the track then starts mid-turn.
                fillets = new Fillet?[count];
                for (int i = 0; i < count; i++)
                {
                    if (i < count - 1 || IsLoop)
                    {
                        fillets[i] = Fillet.Make(legs[i], legs[(i + 1) % count]);
                    }
                }

                Fillet? seam = IsLoop ? fillets[count - 1] : null;
                var x = new List<double>();
                var y = new List<double>();
                var z = new List<double>();
                var owner = new List<int>();
                var kept = new int[count][];
                var turnFrom = new int[count];
                var turnTo = new int[count];
                legStart = new int[count + 1];
                if (seam != null)
                {
                    // The second half of the seam's turn opens the track.
                    seam.Emit(seam.Middle, seam.Count - 1, x, y, z, owner, 0);
                }

                for (int i = 0; i < count; i++)
                {
                    LinkGeometry g = legs[i].Geometry;
                    int n = g.Count;
                    double length = g.LengthM;
                    Fillet? before = i > 0 ? fillets[i - 1] : seam;
                    Fillet? after = i < count - 1 ? fillets[i] : seam;
                    double trimStart = before?.Tangent ?? 0.0;
                    double trimEnd = after?.Tangent ?? 0.0;
                    if (i == 0)
                    {
                        legStart[0] = 0;
                    }

                    kept[i] = new int[n];
                    for (int j = 0; j < n; j++)
                    {
                        kept[i][j] = -1;
                        double along = Along(legs[i], j);
                        bool firstPoint = j == 0;
                        if ((i == 0 && along < cropStart) || (i == count - 1 && along > cropEnd))
                        {
                            // Outside a turn-in track.
                            continue;
                        }

                        if (trimStart > 0.0 ? along <= trimStart : (firstPoint && i > 0))
                        {
                            // Under the turn before, or the place point the leg before already gave.
                            continue;
                        }

                        if (trimEnd > 0.0 && along >= length - trimEnd)
                        {
                            continue;
                        }

                        int k = legs[i].Forward ? j : n - 1 - j;
                        kept[i][j] = x.Count;
                        x.Add(g.X[k]);
                        y.Add(g.Y[k]);
                        z.Add(g.Z[k]);
                        owner.Add(i);
                    }

                    if (i < count - 1)
                    {
                        Fillet? turn = fillets[i];
                        if (turn != null)
                        {
                            turnFrom[i] = x.Count;
                            turn.Emit(0, turn.Count - 1, x, y, z, owner, i);
                            turnTo[i] = x.Count - 1;
                            legStart[i + 1] = turnFrom[i] + turn.Middle;
                        }
                        else
                        {
                            legStart[i + 1] = x.Count - 1;
                        }
                    }
                    else if (seam != null)
                    {
                        // The first half of the seam's turn closes the loop where the track began.
                        turnFrom[i] = x.Count;
                        seam.Emit(0, seam.Middle, x, y, z, owner, i);
                        turnTo[i] = x.Count - 1;
                    }
                }

                legStart[count] = x.Count - 1;
                BuiltSamples built = RouteSampleBuilder.Build(x, y, z, null, RouteSurface.Asphalt, 7.0, 2);
                samples = new RouteSample[built.Samples.Length];
                for (int i = 0; i < samples.Length; i++)
                {
                    RouteSample s = built.Samples[i];
                    WorldLink link = legs[owner[i]].Link;
                    samples[i] = new RouteSample(s.S, s.X, s.Y, s.Z, s.GradePercent, link.Surface, link.WidthM, 0.0, link.LaneCount);
                }

                // Every traced point's route distance: its own sample, or its share of the turn that replaced it.
                pointS = new double[count][];
                for (int i = 0; i < count; i++)
                {
                    LinkGeometry g = legs[i].Geometry;
                    int n = g.Count;
                    double length = g.LengthM;
                    Fillet? before = i > 0 ? fillets[i - 1] : seam;
                    Fillet? after = i < count - 1 ? fillets[i] : seam;
                    pointS[i] = new double[n];
                    for (int j = 0; j < n; j++)
                    {
                        if (kept[i][j] >= 0)
                        {
                            pointS[i][j] = samples[kept[i][j]].S;
                            continue;
                        }

                        double along = Along(legs[i], j);
                        if (before != null && along <= before.Tangent)
                        {
                            // On the second half of the turn before this leg.
                            double u = (before.Tangent + along) / (2.0 * before.Tangent);
                            pointS[i][j] = i > 0
                                ? Between(turnFrom[i - 1], turnTo[i - 1], u)
                                : ((u - 0.5) / 0.5) * samples[seam!.Count - 1 - seam.Middle].S;
                        }
                        else if (after != null && along >= length - after.Tangent)
                        {
                            // On the first half of the turn after this leg.
                            double u = (after.Tangent + (along - length)) / (2.0 * after.Tangent);
                            pointS[i][j] = i < count - 1
                                ? Between(turnFrom[i], turnTo[i], u)
                                : samples[turnFrom[i]].S + ((u / 0.5) * (samples[samples.Length - 1].S - samples[turnFrom[i]].S));
                        }
                        else if (i == count - 1 && along > cropEnd)
                        {
                            // Past the end of a turn-in track.
                            pointS[i][j] = samples[samples.Length - 1].S;
                        }
                        else
                        {
                            // The place point the leg before already gave (or, before a turn-in track, its first point).
                            pointS[i][j] = samples[legStart[i]].S;
                        }
                    }
                }
            }

            public string Id { get; }

            public string Name { get; }

            public bool IsLoop { get; }

            /// <summary>True for a turn-in track: two legs, cropped, no loop and no fork of its own.</summary>
            public bool IsTurnIn { get; }

            /// <summary>Route distance where leg <paramref name="index"/> starts (the place it leaves).</summary>
            public double LegStartS(int index)
            {
                return samples[legStart[index]].S;
            }

            /// <summary>Route distance where this track rides <paramref name="leg"/> away from its start place, if it does.</summary>
            public bool TryFindLeg(Leg leg, out double s)
            {
                if (TryFindLegIndex(leg, out int index))
                {
                    s = LegStartS(index);
                    return true;
                }

                s = 0.0;
                return false;
            }

            /// <summary>The first of this track's legs that rides <paramref name="leg"/> (the one <see cref="TryFindLeg"/> joins).</summary>
            public bool TryFindLegIndex(Leg leg, out int index)
            {
                for (int i = 0; i < legs.Count; i++)
                {
                    if (legs[i].Is(leg))
                    {
                        index = i;
                        return true;
                    }
                }

                index = -1;
                return false;
            }

            /// <summary>Metres of leg <paramref name="index"/>, from its start, that the turn before it replaces (0 when none).</summary>
            public double StartTangent(int index)
            {
                Fillet? before = index > 0 ? fillets[index - 1] : IsLoop ? fillets[legs.Count - 1] : null;
                return before?.Tangent ?? 0.0;
            }

            /// <summary>A turn-in track: its own samples and segments, and only the single-way junction at its end.</summary>
            public RouteTrack ToTurnInTrack(RouteJunction end)
            {
                var segments = new List<RouteSegment>();
                AddWorldSegments(segments);
                return Track(segments, new List<RouteJunction> { end });
            }

            public RouteTrack ToTrack(Context context)
            {
                double last = samples[samples.Length - 1].S;
                var segments = new List<RouteSegment>();
                if (IsLoop)
                {
                    segments.Add(new RouteSegment("lap", SegmentType.Lap, 0.0, last, "Lap"));
                }

                AddWorldSegments(segments);

                var junctions = new List<RouteJunction>();
                for (int i = 0; i + 1 < legs.Count; i++)
                {
                    RouteJunction? junction = JunctionAt(context, i, legs[i + 1], LegStartS(i + 1));
                    if (junction != null)
                    {
                        junctions.Add(junction);
                    }
                }

                if (isLinkTrack)
                {
                    Leg only = legs[0];
                    RouteJunction? end = JunctionAt(context, 0, only.Link.IsLoop ? only : (Leg?)null, last);
                    if (end != null)
                    {
                        junctions.Add(end);
                    }
                }

                return Track(segments, junctions);
            }

            private RouteTrack Track(List<RouteSegment> segments, List<RouteJunction> junctions)
            {
                return new RouteTrack(
                    Id,
                    Name,
                    map.Id,
                    map.Version,
                    isLinkTrack && !legs[0].Forward ? RouteDirection.Reverse : RouteDirection.Forward,
                    samples,
                    null,
                    null,
                    segments,
                    junctions,
                    new[] { 0.0 },
                    null,
                    RouteDefaults.Standard);
            }

            /// <summary>
            /// The junction where leg <paramref name="arrivingIndex"/> ends: a branch for every way on other than <paramref name="own"/>
            /// (this track's own way, taken by <c>continue</c>) and the way back. Null when there is no other way. Where a way on
            /// turns, every branch goes through a turn-in track and the junction is settled where those leave this road.
            /// </summary>
            private RouteJunction? JunctionAt(Context context, int arrivingIndex, Leg? own, double s)
            {
                Leg arriving = legs[arrivingIndex];
                bool turnIns = context.Approach(arriving) > 0.0;
                string place = arriving.EndPlace;
                double heading = ArrivingHeading(arriving);
                var branches = new List<RouteBranch>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                string defaultChoice = RouteJunction.ContinueId;
                double straightest = own.HasValue ? Math.Abs(WrapAngle(LeavingHeading(own.Value) - heading)) : double.PositiveInfinity;
                foreach (Leg way in context.Leaving(place))
                {
                    if (way.IsReverseOf(arriving) || (own.HasValue && way.Is(own.Value)))
                    {
                        continue;
                    }

                    string target;
                    double toS = 0.0;
                    WorldLink link = way.Link;
                    if (link.JoinRoute != null)
                    {
                        target = link.JoinRoute;
                        if (!context.Tracks[target].TryFindLeg(way, out toS))
                        {
                            throw new RouteFormatException("World " + map.Id + ": route '" + target + "' does not ride link '" + link.Id + "' from " + place + ".");
                        }
                    }
                    else
                    {
                        target = WorldNetwork.LinkTrackId(map.Id, link.Id, way.Forward);
                    }

                    if (string.Equals(target, Id, StringComparison.Ordinal) || !seen.Add(target))
                    {
                        continue;
                    }

                    double sweep = WrapAngle(LeavingHeading(way) - heading);
                    string label = link.Sign ?? map.Place(way.EndPlace).Name;
                    int lane = Math.Max(0, link.LaneCount - 1);
                    TurnIn? turnIn = turnIns ? context.TurnInFor(arriving, way, target, lane, label) : null;
                    branches.Add(new RouteBranch(target, lane, toS, TurnFor(sweep), label, turnIn?.Track, turnIn?.EntryS ?? 0.0));
                    if (isLinkTrack && Math.Abs(sweep) < straightest)
                    {
                        straightest = Math.Abs(sweep);
                        defaultChoice = target;
                    }
                }

                if (branches.Count == 0)
                {
                    return null;
                }

                // The own way's arrow and place, for the prompt's tile that keeps the rider on this track.
                RouteTurn continueTurn = RouteTurn.None;
                string? continueLabel = null;
                if (own.HasValue)
                {
                    Leg way = own.Value;
                    continueTurn = TurnFor(WrapAngle(LeavingHeading(way) - heading));
                    continueLabel = way.Link.Sign ?? map.Place(way.EndPlace).Name;
                }

                double switchS = turnIns ? RouteS(arrivingIndex, context.SwitchAlong(arriving)) : s;
                return new RouteJunction(s, branches, defaultChoice, continueTurn, continueLabel, switchS);
            }

            private void AddWorldSegments(List<RouteSegment> segments)
            {
                var used = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < legs.Count; i++)
                {
                    Leg leg = legs[i];
                    double length = leg.Geometry.LengthM;
                    foreach (WorldSegment segment in map.Segments)
                    {
                        if (!string.Equals(segment.LinkId, leg.Link.Id, StringComparison.Ordinal) || segment.Forward != leg.Forward)
                        {
                            continue;
                        }

                        double a = Resolve(segment.FromM, length);
                        double b = Resolve(segment.ToM, length);
                        if (!(b > a))
                        {
                            throw new RouteFormatException("World " + map.Id + ": segment '" + segment.Id + "' is empty or inverted.");
                        }

                        double from = leg.Forward ? a : length - b;
                        double to = leg.Forward ? b : length - a;
                        if (IsTurnIn)
                        {
                            // Only what the turn-in carries of the two roads.
                            from = i == 0 ? Math.Max(from, cropStart) : from;
                            to = i == legs.Count - 1 ? Math.Min(to, cropEnd) : to;
                            if (!(to > from))
                            {
                                continue;
                            }
                        }

                        used.TryGetValue(segment.Id, out int count);
                        count++;
                        used[segment.Id] = count;
                        string id = count == 1 ? segment.Id : segment.Id + RepeatSeparator + count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        segments.Add(new RouteSegment(id, segment.Type, RouteS(i, from), RouteS(i, to), segment.Name));
                    }
                }
            }

            private static double Resolve(double value, double length)
            {
                double d = value < 0.0 ? length + value : value;
                return Math.Max(0.0, Math.Min(length, d));
            }

            /// <summary>Route distance of a point <paramref name="along"/> metres (horizontal) into leg <paramref name="index"/>.</summary>
            public double RouteS(int index, double along)
            {
                int n = legs[index].Geometry.Count;
                for (int j = 0; j < n - 1; j++)
                {
                    double a = Along(legs[index], j);
                    double b = Along(legs[index], j + 1);
                    if (along <= b || j == n - 2)
                    {
                        double u = b > a ? Math.Max(0.0, Math.Min(1.0, (along - a) / (b - a))) : 0.0;
                        double s0 = pointS[index][j];
                        double s1 = pointS[index][j + 1];
                        return Math.Round(s0 + (u * (s1 - s0)), 3);
                    }
                }

                return pointS[index][n - 1];
            }

            /// <summary>The route distance a share <paramref name="u"/> of the way through the turn emitted from sample <paramref name="from"/> to <paramref name="to"/>.</summary>
            private double Between(int from, int to, double u)
            {
                return samples[from].S + (u * (samples[to].S - samples[from].S));
            }

            /// <summary>Adds this track's turns that are not listed yet.</summary>
            public void AddTurns(WorldMap map, List<WorldPlaceTurn> turns, HashSet<string> seen)
            {
                for (int i = 0; i < fillets.Length; i++)
                {
                    Fillet? turn = fillets[i];
                    if (turn == null || !seen.Add(turn.Key))
                    {
                        continue;
                    }

                    WorldLink link = legs[i].Link;
                    BuiltSamples built = RouteSampleBuilder.Build(turn.X, turn.Y, turn.Z, null, RouteSurface.Asphalt, 7.0, 2);
                    var ribbon = new RouteSample[built.Samples.Length];
                    for (int k = 0; k < ribbon.Length; k++)
                    {
                        RouteSample s = built.Samples[k];
                        ribbon[k] = new RouteSample(s.S, s.X, s.Y, s.Z, s.GradePercent, link.Surface, link.WidthM, 0.0, link.LaneCount);
                    }

                    WorldPlace place = map.Place(turn.Place);
                    var track = new RouteTrack("turn " + turn.Key, "Turn at " + place.Name, map.Id, map.Version, RouteDirection.Forward, ribbon);
                    turns.Add(new WorldPlaceTurn(turn.Place, place.X, place.Z, turn.RadiusM, turn.Tangent, turn.SweepDeg, track));
                }
            }
        }
    }
}
