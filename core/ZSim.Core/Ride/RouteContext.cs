#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Physics;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// What the engine keeps per route it rides on: the lap span, the timed segments (every segment but the lap) with
    /// their personal-best keys, and the junctions, as arrays so the per-tick queries never allocate. Built once per route
    /// (the start route, and a branch route the first time a junction leads to it).
    /// </summary>
    internal sealed class RouteContext
    {
        public RouteContext(RouteTrack track)
        {
            Track = track ?? throw new ArgumentNullException(nameof(track));
            Id = track.Id;
            FirstS = track.FirstS;
            EndS = track.LastS;
            HasLaps = track.TryGetLapSpan(out double lapStart, out double lapEnd) && lapEnd > lapStart;
            LapStartS = HasLaps ? lapStart : FirstS;
            LapEndS = HasLaps ? lapEnd : EndS;
            LapLengthM = LapEndS - LapStartS;

            var timed = new List<RouteSegment>();
            for (int i = 0; i < track.Segments.Count; i++)
            {
                RouteSegment segment = track.Segments[i];
                if (segment.Type != SegmentType.Lap && segment.EndS > segment.StartS)
                {
                    timed.Add(segment);
                }
            }

            TimedSegments = timed.ToArray();
            SegmentKeys = new string[TimedSegments.Length];
            bool shared = WorldMaps.SharesSegments(track.World);
            for (int i = 0; i < TimedSegments.Length; i++)
            {
                SegmentKeys[i] = shared
                    ? PersonalBestStore.WorldSegmentKey(track.World, WorldNetworkBuilder.WorldSegmentId(TimedSegments[i].Id))
                    : PersonalBestStore.SegmentKey(Id, TimedSegments[i].Id);
            }

            var junctions = new RouteJunction[track.Junctions.Count];
            for (int i = 0; i < junctions.Length; i++)
            {
                junctions[i] = track.Junctions[i];
            }

            Junctions = junctions;
        }

        public RouteTrack Track { get; }

        public string Id { get; }

        public double FirstS { get; }

        public double EndS { get; }

        /// <summary>True for a circuit: the lap segment, or a closed loop.</summary>
        public bool HasLaps { get; }

        public double LapStartS { get; }

        public double LapEndS { get; }

        public double LapLengthM { get; }

        /// <summary>The segments that are timed (sprints and KOMs), sorted by start.</summary>
        public RouteSegment[] TimedSegments { get; }

        /// <summary><see cref="PersonalBestStore.SegmentKey"/> of each timed segment.</summary>
        public string[] SegmentKeys { get; }

        public RouteJunction[] Junctions { get; }

        /// <summary>
        /// The route position of an unwrapped route distance: wrapped every lap on a circuit (RouteTrack.LapAt), clamped at the
        /// end of a point-to-point road, or, with <paramref name="wrapRoad"/>, restarted from the start of a point-to-point road
        /// (the scenery of workouts, which never end at a road's end).
        /// </summary>
        public double Locate(double routeDistanceM, bool wrapRoad, out int lapIndex)
        {
            if (!HasLaps && wrapRoad && LapLengthM > 0.0 && routeDistanceM > EndS)
            {
                double into = routeDistanceM - FirstS;
                double laps = Math.Floor(into / LapLengthM);
                double within = into - (laps * LapLengthM);
                lapIndex = laps >= int.MaxValue ? int.MaxValue : (int)laps;
                return FirstS + Math.Max(0.0, Math.Min(LapLengthM, within));
            }

            RouteLapPosition position = Track.LapAt(routeDistanceM);
            lapIndex = position.LapIndex;
            return position.S;
        }

        /// <summary>The physics surface of the route surface at <paramref name="s"/>.</summary>
        public SurfaceType SurfaceAt(double s)
        {
            switch (Track.SurfaceAt(s))
            {
                case RouteSurface.Cobbles:
                    return SurfaceType.Cobbles;
                case RouteSurface.Gravel:
                    return SurfaceType.Gravel;
                case RouteSurface.Dirt:
                    return SurfaceType.Dirt;
                case RouteSurface.Wood:
                    return SurfaceType.WoodenTrack;
                default:
                    return SurfaceType.Asphalt;
            }
        }
    }
}
