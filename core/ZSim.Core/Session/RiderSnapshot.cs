#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Session
{
    /// <summary>
    /// Where one rider is and what it is doing at one instant: the unit the session host publishes at 10 Hz and
    /// presentation, HUD and (later) the network consume (<c>RiderSnapshot</c>).
    /// Field types are the wire ranges of <see cref="RiderSnapshotCodec"/>, so encoding never clamps:
    /// distance, lane and speed are 32-bit floats, power 0-65535 W, cadence, heart rate and gear index 0-255.
    /// Equality is by value over every field (ordinal string comparison, float <c>Equals</c>).
    /// </summary>
    public readonly struct RiderSnapshot : IEquatable<RiderSnapshot>
    {
        private readonly string? _riderId;
        private readonly string? _routeId;

        public RiderSnapshot(
            string riderId,
            string routeId,
            float distanceM,
            float laneM,
            float speedMps,
            ushort powerW,
            byte cadenceRpm,
            byte heartRateBpm,
            byte gearIndex,
            RiderPose pose,
            long timeMs,
            RiderSnapshotFlags flags)
        {
            _riderId = riderId ?? throw new ArgumentNullException(nameof(riderId));
            _routeId = routeId ?? throw new ArgumentNullException(nameof(routeId));
            DistanceM = distanceM;
            LaneM = laneM;
            SpeedMps = speedMps;
            PowerW = powerW;
            CadenceRpm = cadenceRpm;
            HeartRateBpm = heartRateBpm;
            GearIndex = gearIndex;
            Pose = pose;
            TimeMs = timeMs;
            Flags = flags;
        }

        /// <summary>Stable rider identity (a profile UUID for people, the personality id for NPCs).</summary>
        public string RiderId
        {
            get { return _riderId ?? string.Empty; }
        }

        /// <summary>Route the distance is measured along.</summary>
        public string RouteId
        {
            get { return _routeId ?? string.Empty; }
        }

        /// <summary>Distance <c>s</c> along the route, in metres.</summary>
        public float DistanceM { get; }

        /// <summary>Lateral offset from the road centre line, in metres (lanes -2.5 to +2.5).</summary>
        public float LaneM { get; }

        /// <summary>Speed along the route, in m/s.</summary>
        public float SpeedMps { get; }

        public ushort PowerW { get; }

        public byte CadenceRpm { get; }

        /// <summary>Heart rate in bpm; 0 when the rider has no heart-rate data.</summary>
        public byte HeartRateBpm { get; }

        /// <summary>Index in the rider's sorted gear table (0 is the lowest ratio).</summary>
        public byte GearIndex { get; }

        public RiderPose Pose { get; }

        /// <summary>Session time of the state, in milliseconds (the host's tick time for local riders).</summary>
        public long TimeMs { get; }

        public RiderSnapshotFlags Flags { get; }

        public static bool operator ==(RiderSnapshot left, RiderSnapshot right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(RiderSnapshot left, RiderSnapshot right)
        {
            return !left.Equals(right);
        }

        /// <summary>The same state stamped at another time.</summary>
        public RiderSnapshot WithTime(long timeMs)
        {
            return new RiderSnapshot(RiderId, RouteId, DistanceM, LaneM, SpeedMps, PowerW, CadenceRpm, HeartRateBpm, GearIndex, Pose, timeMs, Flags);
        }

        /// <summary>The same state with other flags.</summary>
        public RiderSnapshot WithFlags(RiderSnapshotFlags flags)
        {
            return new RiderSnapshot(RiderId, RouteId, DistanceM, LaneM, SpeedMps, PowerW, CadenceRpm, HeartRateBpm, GearIndex, Pose, TimeMs, flags);
        }

        public bool Equals(RiderSnapshot other)
        {
            return string.Equals(RiderId, other.RiderId, StringComparison.Ordinal)
                && string.Equals(RouteId, other.RouteId, StringComparison.Ordinal)
                && DistanceM.Equals(other.DistanceM)
                && LaneM.Equals(other.LaneM)
                && SpeedMps.Equals(other.SpeedMps)
                && PowerW == other.PowerW
                && CadenceRpm == other.CadenceRpm
                && HeartRateBpm == other.HeartRateBpm
                && GearIndex == other.GearIndex
                && Pose == other.Pose
                && TimeMs == other.TimeMs
                && Flags == other.Flags;
        }

        public override bool Equals(object? obj)
        {
            return obj is RiderSnapshot other && Equals(other);
        }

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(RiderId, StringComparer.Ordinal);
            hash.Add(RouteId, StringComparer.Ordinal);
            hash.Add(DistanceM);
            hash.Add(LaneM);
            hash.Add(SpeedMps);
            hash.Add(PowerW);
            hash.Add(CadenceRpm);
            hash.Add(HeartRateBpm);
            hash.Add(GearIndex);
            hash.Add(Pose);
            hash.Add(TimeMs);
            hash.Add(Flags);
            return hash.ToHashCode();
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} on {1} at {2:0.00} m, lane {3:0.00} m, {4:0.00} m/s, {5} W, {6} rpm, {7} bpm, gear {8}, {9}, t {10} ms, {11}",
                RiderId,
                RouteId,
                DistanceM,
                LaneM,
                SpeedMps,
                PowerW,
                CadenceRpm,
                HeartRateBpm,
                GearIndex,
                Pose,
                TimeMs,
                Flags);
        }
    }
}
