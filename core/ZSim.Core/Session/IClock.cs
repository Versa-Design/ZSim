#nullable enable
namespace ZSim.Core.Session
{
    /// <summary>
    /// Monotonic millisecond time source injected into everything that ticks (the session host, the demo bike,
    /// the in-process transport), so the simulation is deterministic and tests control time.
    /// Implementations never read a wall clock inside the core; Unity adapts its own time to this interface.
    /// </summary>
    public interface IClock
    {
        /// <summary>Milliseconds since an arbitrary origin; never decreases.</summary>
        long NowMs { get; }
    }
}
