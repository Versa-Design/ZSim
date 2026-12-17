#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace ZSim.Core.Routes.Worlds
{
    /// <summary>
    /// A <see cref="WorldMap"/> turned into what the ride and the presentation use: every link traced once
    /// (<see cref="Links"/>), a track per listed route (<see cref="Routes"/>) and a track per link and direction
    /// (<see cref="LinkTracks"/>) so a rider who turns off a route can ride anywhere. All tracks are built from the same traced
    /// points, and every fork carries junctions that lead onto the other tracks.
    /// </summary>
    public sealed class WorldNetwork
    {
        private readonly Dictionary<string, RouteTrack> tracks = new Dictionary<string, RouteTrack>(StringComparer.Ordinal);
        private readonly Dictionary<string, LinkGeometry> geometry = new Dictionary<string, LinkGeometry>(StringComparer.Ordinal);

        internal WorldNetwork(WorldMap map, IReadOnlyList<LinkGeometry> links, IReadOnlyList<RouteTrack> routes, IReadOnlyList<RouteTrack> linkTracks, IReadOnlyList<RouteTrack> turnIns, IReadOnlyList<WorldPlaceTurn> placeTurns)
        {
            Map = map;
            PlaceTurns = placeTurns;
            Links = links;
            Routes = routes;
            LinkTracks = linkTracks;
            TurnIns = turnIns;
            var all = new List<RouteTrack>(routes.Count + linkTracks.Count);
            all.AddRange(routes);
            all.AddRange(linkTracks);
            Tracks = all.AsReadOnly();
            foreach (RouteTrack track in all)
            {
                tracks.Add(track.Id, track);
            }

            foreach (RouteTrack track in turnIns)
            {
                tracks.Add(track.Id, track);
            }

            foreach (LinkGeometry link in links)
            {
                geometry.Add(link.Link.Id, link);
            }
        }

        public WorldMap Map { get; }

        /// <summary>Every distinct turn a track takes from one link into the next at a place, once each.</summary>
        public IReadOnlyList<WorldPlaceTurn> PlaceTurns { get; }

        /// <summary>Every link traced, in the map's order.</summary>
        public IReadOnlyList<LinkGeometry> Links { get; }

        /// <summary>The tracks of the map's routes, in the map's order.</summary>
        public IReadOnlyList<RouteTrack> Routes { get; }

        /// <summary>A track per link and direction it can be ridden (links joined through a route have none).</summary>
        public IReadOnlyList<RouteTrack> LinkTracks { get; }

        /// <summary><see cref="Routes"/> then <see cref="LinkTracks"/>: everything a junction's branch names.</summary>
        public IReadOnlyList<RouteTrack> Tracks { get; }

        /// <summary>
        /// The turn-in tracks: a branch taken at a fork rides one of these round the turn, from a few tens of
        /// metres before the place to some 40 m along the new road, before it is handed on to the branch's track. Reached through
        /// <see cref="RouteBranch.TurnIn"/>, not listed in <see cref="Tracks"/>; <see cref="TryGetTrack"/> and <see cref="Contains"/>
        /// know them.
        /// </summary>
        public IReadOnlyList<RouteTrack> TurnIns { get; }

        /// <summary>The id of the track of one link in one direction.</summary>
        public static string LinkTrackId(string worldId, string linkId, bool forward)
        {
            return worldId + "_link_" + linkId + (forward ? string.Empty : "_rev");
        }

        public bool TryGetTrack(string id, [NotNullWhen(true)] out RouteTrack? track)
        {
            return tracks.TryGetValue(id, out track);
        }

        public bool TryGetGeometry(string linkId, [NotNullWhen(true)] out LinkGeometry? link)
        {
            return geometry.TryGetValue(linkId, out link);
        }

        /// <summary>True when the track belongs to this world (a route, a link track or a turn-in track).</summary>
        public bool Contains(string trackId)
        {
            return tracks.ContainsKey(trackId);
        }
    }

    /// <summary>
    /// A turn from one link into the next at a place, as the tracks ride it: a curve of 12-20 m radius that
    /// cuts inside the place's corner, with its own short track for the asphalt drawn under it.
    /// </summary>
    public sealed class WorldPlaceTurn
    {
        public WorldPlaceTurn(string placeId, double x, double z, double radiusM, double tangentM, double sweepDeg, RouteTrack track)
        {
            PlaceId = placeId;
            X = x;
            Z = z;
            RadiusM = radiusM;
            TangentM = tangentM;
            SweepDeg = sweepDeg;
            Track = track;
        }

        public string PlaceId { get; }

        /// <summary>The place's point: the corner the curve cuts.</summary>
        public double X { get; }

        public double Z { get; }

        public double RadiusM { get; }

        /// <summary>Metres from the place to either end of the curve.</summary>
        public double TangentM { get; }

        /// <summary>Signed change of heading, in degrees (positive to the right).</summary>
        public double SweepDeg { get; }

        /// <summary>The curve's own track (centre line, width and heights), for the asphalt under it.</summary>
        public RouteTrack Track { get; }
    }
}
