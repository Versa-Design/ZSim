#nullable enable
namespace ZSim.Core.Session
{
    /// <summary>Settings of <see cref="SessionHost"/>.</summary>
    public sealed class SessionHostOptions
    {
        /// <summary>Tick period: snapshots are published at 10 Hz.</summary>
        public int TickIntervalMs { get; set; } = 100;

        /// <summary>Interpolation buffer settings for presentation.</summary>
        public SnapshotInterpolatorOptions Interpolation { get; set; } = new SnapshotInterpolatorOptions();

        /// <summary>A remote rider with no snapshot for this long is dropped from the registry.</summary>
        public int RemoteTimeoutMs { get; set; } = 5000;

        /// <summary>
        /// Whether NPC snapshots are sent through the transport as well as the player's (the host is the authority over its NPCs).
        /// </summary>
        public bool SendNpcSnapshots { get; set; } = true;
    }
}
