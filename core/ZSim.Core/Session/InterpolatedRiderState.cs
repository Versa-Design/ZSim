#nullable enable
using System.Globalization;

namespace ZSim.Core.Session
{
    /// <summary>How an <see cref="InterpolatedRiderState"/> was obtained from the snapshot buffer.</summary>
    public enum InterpolationKind : byte
    {
        /// <summary>The sample time falls exactly on a snapshot.</summary>
        Exact = 0,

        /// <summary>Linear interpolation between the two snapshots around the sample time.</summary>
        Interpolated = 1,

        /// <summary>Past the newest snapshot by no more than the extrapolation bound: s advanced at the last speed.</summary>
        Extrapolated = 2,

        /// <summary>Before the oldest snapshot, or across a discontinuity (route change, teleport): a snapshot held as is.</summary>
        Held = 3,

        /// <summary>Past the newest snapshot by more than the extrapolation bound: frozen at the bound.</summary>
        Stale = 4,
    }

    /// <summary>
    /// A rider's state at a render time, read from the snapshot buffer by <see cref="SnapshotInterpolator"/>:
    /// what presentation and the HUD draw. Distances are doubles here because they are
    /// interpolated; the rest keeps the snapshot's units.
    /// </summary>
    public readonly struct InterpolatedRiderState
    {
        public InterpolatedRiderState(
            string riderId,
            string routeId,
            double distanceM,
            double laneM,
            double speedMps,
            int powerW,
            int cadenceRpm,
            int heartRateBpm,
            int gearIndex,
            RiderPose pose,
            RiderSnapshotFlags flags,
            long sampleTimeMs,
            InterpolationKind kind,
            long dataAgeMs)
        {
            RiderId = riderId;
            RouteId = routeId;
            DistanceM = distanceM;
            LaneM = laneM;
            SpeedMps = speedMps;
            PowerW = powerW;
            CadenceRpm = cadenceRpm;
            HeartRateBpm = heartRateBpm;
            GearIndex = gearIndex;
            Pose = pose;
            Flags = flags;
            SampleTimeMs = sampleTimeMs;
            Kind = kind;
            DataAgeMs = dataAgeMs;
        }

        public string RiderId { get; }

        public string RouteId { get; }

        public double DistanceM { get; }

        public double LaneM { get; }

        public double SpeedMps { get; }

        public int PowerW { get; }

        public int CadenceRpm { get; }

        public int HeartRateBpm { get; }

        public int GearIndex { get; }

        public RiderPose Pose { get; }

        public RiderSnapshotFlags Flags { get; }

        /// <summary>The session time the state describes (render time minus the buffer delay for buffered riders).</summary>
        public long SampleTimeMs { get; }

        public InterpolationKind Kind { get; }

        /// <summary>Render time minus the time of the newest snapshot of this rider, in milliseconds.</summary>
        public long DataAgeMs { get; }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} {1} at {2:0.000} m, lane {3:0.00} m, {4:0.00} m/s, t {5} ms, age {6} ms",
                RiderId,
                Kind,
                DistanceM,
                LaneM,
                SpeedMps,
                SampleTimeMs,
                DataAgeMs);
        }
    }
}
