#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace ZSim.Core.Routes.Worlds
{
    /// <summary>What a link's surroundings look like; the presentation dresses each link by its biome.</summary>
    public enum WorldBiome
    {
        Town = 0,
        Coast = 1,
        Groves = 2,
        Hills = 3,
        Marsh = 4,

        /// <summary>W2: a river valley floor of meadows, hedges and alders.</summary>
        Valley = 5,

        /// <summary>W2: a mountain road; the presentation dresses it by height (forest below about 900 m, pasture and limestone above).</summary>
        Mountain = 6,
    }

    /// <summary>A corner point of a link, rounded with a raised-cosine turn of the given radius (the generated roads' turn shape).</summary>
    public readonly struct WorldCorner
    {
        public WorldCorner(double x, double z, double radiusM)
        {
            X = x;
            Z = z;
            RadiusM = radiusM;
        }

        public double X { get; }

        public double Z { get; }

        /// <summary>Radius of the turn in metres; the turn is 2 x sweep x radius long.</summary>
        public double RadiusM { get; }
    }

    /// <summary>
    /// A height on a link's elevation profile: metres along the link from its start, or from its end when negative (-900 is 900 m
    /// before the end), so a climb keeps its length when the corners change.
    /// </summary>
    public readonly struct WorldHeight
    {
        public WorldHeight(double distanceM, double elevationM)
        {
            DistanceM = distanceM;
            ElevationM = elevationM;
        }

        public double DistanceM { get; }

        public double ElevationM { get; }
    }

    /// <summary>A place where links meet (a fork, the start line, a summit), with its position and height.</summary>
    public sealed class WorldPlace
    {
        public WorldPlace(string id, string name, double x, double z, double elevationM, bool isVillage = false)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            X = x;
            Z = z;
            ElevationM = elevationM;
            IsVillage = isVillage;
        }

        public string Id { get; }

        /// <summary>The name a signpost shows for this place.</summary>
        public string Name { get; }

        public double X { get; }

        public double Z { get; }

        public double ElevationM { get; }

        /// <summary>The place is in a village or town with houses (RooDol boards stand only there and at summits).</summary>
        public bool IsVillage { get; }
    }

    /// <summary>
    /// A piece of road between two places, laid out once: its corners, elevation profile, width and biome. A link whose
    /// <see cref="From"/> and <see cref="To"/> are the same place is a loop.
    /// </summary>
    public sealed class WorldLink
    {
        public WorldLink(
            string id,
            string name,
            string from,
            string to,
            IEnumerable<WorldCorner> corners,
            IEnumerable<WorldHeight> heights,
            WorldBiome biome,
            double widthM,
            int laneCount = 2,
            RouteSurface surface = RouteSurface.Asphalt,
            bool oneWay = false,
            string? joinRoute = null,
            string? sign = null)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            From = from ?? throw new ArgumentNullException(nameof(from));
            To = to ?? throw new ArgumentNullException(nameof(to));
            Corners = new List<WorldCorner>(corners ?? throw new ArgumentNullException(nameof(corners))).AsReadOnly();
            Heights = new List<WorldHeight>(heights ?? throw new ArgumentNullException(nameof(heights))).AsReadOnly();
            Biome = biome;
            WidthM = widthM;
            LaneCount = laneCount;
            Surface = surface;
            OneWay = oneWay;
            JoinRoute = joinRoute;
            Sign = sign;
        }

        public string Id { get; }

        /// <summary>The road's name, shown when the rider is on it.</summary>
        public string Name { get; }

        public string From { get; }

        public string To { get; }

        public IReadOnlyList<WorldCorner> Corners { get; }

        /// <summary>Heights between the two places' own heights (which are the profile's ends).</summary>
        public IReadOnlyList<WorldHeight> Heights { get; }

        public WorldBiome Biome { get; }

        public double WidthM { get; }

        public int LaneCount { get; }

        public RouteSurface Surface { get; }

        /// <summary>True when the link is ridden only from <see cref="From"/> to <see cref="To"/>.</summary>
        public bool OneWay { get; }

        /// <summary>
        /// When set, a rider who turns onto this link joins that route at this link instead of a track of the link alone (a town
        /// circuit made of several links is ridden as its circuit route).
        /// </summary>
        public string? JoinRoute { get; }

        /// <summary>What a junction shows for turning onto this link; null shows the name of the place it leads to.</summary>
        public string? Sign { get; }

        public bool IsLoop
        {
            get { return string.Equals(From, To, StringComparison.Ordinal); }
        }
    }

    /// <summary>One link of a route, ridden from <see cref="WorldLink.From"/> to <see cref="WorldLink.To"/> or the other way.</summary>
    public readonly struct WorldStep
    {
        public WorldStep(string linkId, bool forward = true)
        {
            LinkId = linkId ?? throw new ArgumentNullException(nameof(linkId));
            Forward = forward;
        }

        public string LinkId { get; }

        public bool Forward { get; }
    }

    /// <summary>
    /// A timed segment (sprint or KOM) on one link, in one direction. <see cref="FromM"/> and <see cref="ToM"/> are metres along the
    /// link in its own direction (negative: from its end); every route and link track that rides that stretch in
    /// <see cref="Forward"/> direction carries the segment, and its best is kept per world.
    /// </summary>
    public sealed class WorldSegment
    {
        public WorldSegment(string id, string name, SegmentType type, string linkId, bool forward, double fromM, double toM)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Type = type;
            LinkId = linkId ?? throw new ArgumentNullException(nameof(linkId));
            Forward = forward;
            FromM = fromM;
            ToM = toM;
        }

        public string Id { get; }

        public string Name { get; }

        public SegmentType Type { get; }

        public string LinkId { get; }

        public bool Forward { get; }

        public double FromM { get; }

        public double ToM { get; }
    }

    /// <summary>A route the Routes screen lists: links ridden one after the other, a loop when it ends where it starts.</summary>
    public sealed class WorldRoute
    {
        public WorldRoute(string id, string name, IEnumerable<WorldStep> steps)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Steps = new List<WorldStep>(steps ?? throw new ArgumentNullException(nameof(steps))).AsReadOnly();
        }

        public string Id { get; }

        public string Name { get; }

        public IReadOnlyList<WorldStep> Steps { get; }
    }

    /// <summary>
    /// A world laid out as a road network: places joined by links, segments on links, and the routes through it. The
    /// network is turned into ride tracks by <see cref="WorldNetworkBuilder"/>.
    /// </summary>
    public sealed class WorldMap
    {
        private readonly Dictionary<string, WorldPlace> places = new Dictionary<string, WorldPlace>(StringComparer.Ordinal);
        private readonly Dictionary<string, WorldLink> links = new Dictionary<string, WorldLink>(StringComparer.Ordinal);

        public WorldMap(
            string id,
            string name,
            int version,
            IEnumerable<WorldPlace> places,
            IEnumerable<WorldLink> links,
            IEnumerable<WorldSegment> segments,
            IEnumerable<WorldRoute> routes)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Version = version;
            Places = new List<WorldPlace>(places ?? throw new ArgumentNullException(nameof(places))).AsReadOnly();
            Links = new List<WorldLink>(links ?? throw new ArgumentNullException(nameof(links))).AsReadOnly();
            Segments = new List<WorldSegment>(segments ?? throw new ArgumentNullException(nameof(segments))).AsReadOnly();
            Routes = new List<WorldRoute>(routes ?? throw new ArgumentNullException(nameof(routes))).AsReadOnly();
            foreach (WorldPlace place in Places)
            {
                if (!this.places.TryAdd(place.Id, place))
                {
                    throw new RouteFormatException("World " + id + ": place '" + place.Id + "' appears twice.");
                }
            }

            foreach (WorldLink link in Links)
            {
                if (!this.links.TryAdd(link.Id, link))
                {
                    throw new RouteFormatException("World " + id + ": link '" + link.Id + "' appears twice.");
                }

                if (!this.places.ContainsKey(link.From) || !this.places.ContainsKey(link.To))
                {
                    throw new RouteFormatException("World " + id + ": link '" + link.Id + "' joins a place that does not exist.");
                }
            }
        }

        /// <summary>The world id every track of this world carries (route.json <c>world</c>).</summary>
        public string Id { get; }

        public string Name { get; }

        /// <summary>The version every track of this world carries; bump it when the layout changes.</summary>
        public int Version { get; }

        public IReadOnlyList<WorldPlace> Places { get; }

        public IReadOnlyList<WorldLink> Links { get; }

        public IReadOnlyList<WorldSegment> Segments { get; }

        public IReadOnlyList<WorldRoute> Routes { get; }

        public bool TryGetPlace(string id, [NotNullWhen(true)] out WorldPlace? place)
        {
            return places.TryGetValue(id, out place);
        }

        public bool TryGetLink(string id, [NotNullWhen(true)] out WorldLink? link)
        {
            return links.TryGetValue(id, out link);
        }

        public WorldPlace Place(string id)
        {
            return places.TryGetValue(id, out WorldPlace? place) ? place : throw new RouteFormatException("World " + Id + ": no place '" + id + "'.");
        }

        public WorldLink Link(string id)
        {
            return links.TryGetValue(id, out WorldLink? link) ? link : throw new RouteFormatException("World " + Id + ": no link '" + id + "'.");
        }
    }
}
