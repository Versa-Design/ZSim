#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// Personal bests per segment and per route, in memory ("per-route PBs", "Stored per route/segment per profile"). The ride
    /// engine compares and updates it as segments and routes are completed; persistence loads it before a ride with <see
    /// cref="SetSegmentBest"/> / <see cref="SetRouteBest"/> and saves <see cref="Entries"/>.
    /// </summary>
    public sealed class PersonalBestStore
    {
        private readonly Dictionary<string, double> bests = new Dictionary<string, double>(StringComparer.Ordinal);

        public int Count
        {
            get { return bests.Count; }
        }

        /// <summary>Every stored best: the key (see <see cref="SegmentKey"/> and <see cref="RouteKey"/>) and the time in seconds.</summary>
        public IEnumerable<KeyValuePair<string, double>> Entries
        {
            get { return bests; }
        }

        /// <summary>The key of a segment's best: route id and segment id.</summary>
        public static string SegmentKey(string routeId, string segmentId)
        {
            return "segment:" + (routeId ?? throw new ArgumentNullException(nameof(routeId))) + "/" + (segmentId ?? throw new ArgumentNullException(nameof(segmentId)));
        }

        /// <summary>
        /// The key of a segment's best in a world whose routes share their roads (a road network such as W1): world id and segment
        /// id, so the same climb has one best whichever route it was ridden on.
        /// </summary>
        public static string WorldSegmentKey(string worldId, string segmentId)
        {
            return "segment:world:" + (worldId ?? throw new ArgumentNullException(nameof(worldId))) + "/" + (segmentId ?? throw new ArgumentNullException(nameof(segmentId)));
        }

        /// <summary>The key of a route's best over a number of laps (1 for a point-to-point route).</summary>
        public static string RouteKey(string routeId, int laps)
        {
            return "route:" + (routeId ?? throw new ArgumentNullException(nameof(routeId))) + "/" + laps.ToString(CultureInfo.InvariantCulture);
        }

        public bool TryGetSegmentBest(string routeId, string segmentId, out double seconds)
        {
            return bests.TryGetValue(SegmentKey(routeId, segmentId), out seconds);
        }

        public bool TryGetRouteBest(string routeId, int laps, out double seconds)
        {
            return bests.TryGetValue(RouteKey(routeId, laps), out seconds);
        }

        public void SetSegmentBest(string routeId, string segmentId, double seconds)
        {
            Set(SegmentKey(routeId, segmentId), seconds);
        }

        public void SetRouteBest(string routeId, int laps, double seconds)
        {
            Set(RouteKey(routeId, laps), seconds);
        }

        public void Clear()
        {
            bests.Clear();
        }

        /// <summary>
        /// Compares <paramref name="seconds"/> with the best under <paramref name="key"/>; when <paramref name="update"/>, a better
        /// (or first) time is stored. Returns true when it is a best.
        /// </summary>
        internal bool Offer(string key, double seconds, bool update, out double? previous)
        {
            previous = bests.TryGetValue(key, out double best) ? best : (double?)null;
            if (!(seconds > 0.0) || double.IsInfinity(seconds))
            {
                return false;
            }

            bool improved = !previous.HasValue || seconds < previous.Value;
            if (improved && update)
            {
                bests[key] = seconds;
            }

            return improved;
        }

        internal void Set(string key, double seconds)
        {
            if (!(seconds > 0.0) || double.IsInfinity(seconds))
            {
                throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "A best time must be a positive number of seconds.");
            }

            bests[key] = seconds;
        }
    }
}
