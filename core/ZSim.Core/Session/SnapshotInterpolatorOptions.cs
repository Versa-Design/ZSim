#nullable enable
namespace ZSim.Core.Session
{
    /// <summary>Settings of <see cref="SnapshotInterpolator"/>.</summary>
    public sealed class SnapshotInterpolatorOptions
    {
        /// <summary>How far behind the render time buffered riders are sampled (150 ms).</summary>
        public int BufferDelayMs { get; set; } = 150;

        /// <summary>Longest extrapolation past the newest snapshot (200 ms); beyond it the rider freezes and is Stale.</summary>
        public int MaxExtrapolationMs { get; set; } = 200;

        /// <summary>Snapshots kept per rider (1.6 s at 10 Hz).</summary>
        public int HistoryLength { get; set; } = 16;

        /// <summary>
        /// Slack, in metres, beyond the distance a rider could cover between two snapshots at their speeds; a larger jump
        /// in s (a lap wrap, a teleport) is a discontinuity and is not interpolated across.
        /// </summary>
        public double DiscontinuityToleranceM { get; set; } = 20.0;
    }
}
