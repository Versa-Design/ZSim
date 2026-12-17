#nullable enable
using System.Collections.Generic;

namespace ZSim.Core.Session
{
    /// <summary>
    /// Something that owns riders and can say where they are now: the local player, the NPC field, and in v2 the
    /// remote riders. The <see cref="SessionHost"/> reads every source once per tick.
    /// </summary>
    public interface ISnapshotSource
    {
        /// <summary>
        /// The current state of every rider this source owns, in a stable order. The host stamps the tick time and
        /// the origin flags, so the snapshot's own time and origin bits are ignored. The sequence is read once,
        /// immediately; implementations may reuse the same collection between calls.
        /// </summary>
        IEnumerable<RiderSnapshot> Current();
    }
}
