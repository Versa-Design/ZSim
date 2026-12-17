#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Session
{
    /// <summary>How a rider is sampled.</summary>
    public enum InterpolationMode
    {
        /// <summary>At the render time minus the buffer delay: smooth for riders whose snapshots arrive at 10 Hz (NPCs, remote riders).</summary>
        Buffered = 0,

        /// <summary>At the render time itself, extrapolating from the newest snapshot: the local player.</summary>
        Direct = 1,
    }

    /// <summary>
    /// Per-rider snapshot buffers sampled at render rate: linear interpolation between the
    /// snapshots around the sample time, extrapolation of s at the last speed for at most
    /// <see cref="SnapshotInterpolatorOptions.MaxExtrapolationMs"/>, and no interpolation across a discontinuity.
    /// Snapshots may arrive late or out of order; each rider keeps the newest
    /// <see cref="SnapshotInterpolatorOptions.HistoryLength"/> in time order. Single-threaded.
    /// </summary>
    public sealed class SnapshotInterpolator
    {
        private readonly Dictionary<string, List<RiderSnapshot>> _tracks = new Dictionary<string, List<RiderSnapshot>>(StringComparer.Ordinal);
        private readonly SnapshotInterpolatorOptions _options;

        public SnapshotInterpolator(SnapshotInterpolatorOptions? options = null)
        {
            _options = options ?? new SnapshotInterpolatorOptions();
            if (_options.BufferDelayMs < 0 || _options.MaxExtrapolationMs < 0 || _options.HistoryLength < 2 || !(_options.DiscontinuityToleranceM >= 0))
            {
                throw new ArgumentException("Delays must be non-negative and the history at least two snapshots.", nameof(options));
            }
        }

        public int BufferDelayMs
        {
            get { return _options.BufferDelayMs; }
        }

        public int MaxExtrapolationMs
        {
            get { return _options.MaxExtrapolationMs; }
        }

        /// <summary>Riders with at least one snapshot.</summary>
        public int RiderCount
        {
            get { return _tracks.Count; }
        }

        /// <summary>
        /// Adds a snapshot to its rider's buffer. A snapshot with the time of one already held replaces it. False when it
        /// is rejected: no rider id, or older than everything held in a full buffer.
        /// </summary>
        public bool Push(in RiderSnapshot snapshot)
        {
            string id = snapshot.RiderId;
            if (id.Length == 0)
            {
                return false;
            }

            if (!_tracks.TryGetValue(id, out List<RiderSnapshot>? track))
            {
                track = new List<RiderSnapshot>(_options.HistoryLength + 1);
                _tracks.Add(id, track);
            }

            int index = track.Count;
            while (index > 0 && track[index - 1].TimeMs > snapshot.TimeMs)
            {
                index--;
            }

            if (index > 0 && track[index - 1].TimeMs == snapshot.TimeMs)
            {
                track[index - 1] = snapshot;
                return true;
            }

            if (index == 0 && track.Count >= _options.HistoryLength)
            {
                return false;
            }

            track.Insert(index, snapshot);
            if (track.Count > _options.HistoryLength)
            {
                track.RemoveAt(0);
            }

            return true;
        }

        public bool Contains(string riderId)
        {
            return _tracks.ContainsKey(riderId);
        }

        /// <summary>Forgets a rider (it left the session or was despawned).</summary>
        public bool Remove(string riderId)
        {
            return _tracks.Remove(riderId);
        }

        public void Clear()
        {
            _tracks.Clear();
        }

        /// <summary>The newest snapshot held for a rider.</summary>
        public bool TryGetLatest(string riderId, out RiderSnapshot snapshot)
        {
            if (_tracks.TryGetValue(riderId, out List<RiderSnapshot>? track) && track.Count > 0)
            {
                snapshot = track[track.Count - 1];
                return true;
            }

            snapshot = default;
            return false;
        }

        /// <summary>
        /// The rider's state for a frame rendered at <paramref name="renderTimeMs"/>: sampled at that time minus
        /// <see cref="BufferDelayMs"/> in <see cref="InterpolationMode.Buffered"/> mode, at that time in
        /// <see cref="InterpolationMode.Direct"/> mode. False when the rider has no snapshot.
        /// </summary>
        public bool TrySample(string riderId, long renderTimeMs, InterpolationMode mode, out InterpolatedRiderState state)
        {
            if (!_tracks.TryGetValue(riderId, out List<RiderSnapshot>? track) || track.Count == 0)
            {
                state = default;
                return false;
            }

            long target = mode == InterpolationMode.Buffered ? renderTimeMs - _options.BufferDelayMs : renderTimeMs;
            RiderSnapshot newest = track[track.Count - 1];
            long age = renderTimeMs - newest.TimeMs;

            if (target >= newest.TimeMs)
            {
                long ahead = target - newest.TimeMs;
                if (ahead == 0)
                {
                    state = FromSnapshot(newest, target, InterpolationKind.Exact, age);
                    return true;
                }

                long used = Math.Min(ahead, _options.MaxExtrapolationMs);
                double distance = newest.DistanceM + (newest.SpeedMps * used / 1000.0);
                InterpolationKind kind = ahead <= _options.MaxExtrapolationMs ? InterpolationKind.Extrapolated : InterpolationKind.Stale;
                state = FromSnapshot(newest, target, kind, age, distance);
                return true;
            }

            RiderSnapshot oldest = track[0];
            if (target <= oldest.TimeMs)
            {
                InterpolationKind kind = target == oldest.TimeMs ? InterpolationKind.Exact : InterpolationKind.Held;
                state = FromSnapshot(oldest, target, kind, age);
                return true;
            }

            int upper = track.Count - 1;
            while (upper > 0 && track[upper - 1].TimeMs > target)
            {
                upper--;
            }

            RiderSnapshot a = track[upper - 1];
            RiderSnapshot b = track[upper];
            if (a.TimeMs == target)
            {
                state = FromSnapshot(a, target, InterpolationKind.Exact, age);
                return true;
            }

            if (IsDiscontinuous(a, b))
            {
                state = FromSnapshot(a, target, InterpolationKind.Held, age);
                return true;
            }

            double alpha = (target - a.TimeMs) / (double)(b.TimeMs - a.TimeMs);
            state = new InterpolatedRiderState(
                a.RiderId,
                a.RouteId,
                Lerp(a.DistanceM, b.DistanceM, alpha),
                Lerp(a.LaneM, b.LaneM, alpha),
                Lerp(a.SpeedMps, b.SpeedMps, alpha),
                (int)Math.Round(Lerp(a.PowerW, b.PowerW, alpha)),
                (int)Math.Round(Lerp(a.CadenceRpm, b.CadenceRpm, alpha)),
                (int)Math.Round(Lerp(a.HeartRateBpm, b.HeartRateBpm, alpha)),
                a.GearIndex,
                a.Pose,
                a.Flags,
                target,
                InterpolationKind.Interpolated,
                age);
            return true;
        }

        private static double Lerp(double a, double b, double alpha)
        {
            return a + ((b - a) * alpha);
        }

        private static InterpolatedRiderState FromSnapshot(in RiderSnapshot s, long target, InterpolationKind kind, long age)
        {
            return FromSnapshot(s, target, kind, age, s.DistanceM);
        }

        private static InterpolatedRiderState FromSnapshot(in RiderSnapshot s, long target, InterpolationKind kind, long age, double distance)
        {
            return new InterpolatedRiderState(
                s.RiderId,
                s.RouteId,
                distance,
                s.LaneM,
                s.SpeedMps,
                s.PowerW,
                s.CadenceRpm,
                s.HeartRateBpm,
                s.GearIndex,
                s.Pose,
                s.Flags,
                target,
                kind,
                age);
        }

        private bool IsDiscontinuous(in RiderSnapshot a, in RiderSnapshot b)
        {
            if (!string.Equals(a.RouteId, b.RouteId, StringComparison.Ordinal))
            {
                return true;
            }

            double reach = (Math.Max(Math.Abs(a.SpeedMps), Math.Abs(b.SpeedMps)) * (b.TimeMs - a.TimeMs) / 1000.0) + _options.DiscontinuityToleranceM;
            return Math.Abs(b.DistanceM - (double)a.DistanceM) > reach;
        }
    }
}
