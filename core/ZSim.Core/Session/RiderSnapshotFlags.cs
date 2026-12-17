#nullable enable
using System;

namespace ZSim.Core.Session
{
    /// <summary>
    /// Flags of a <see cref="RiderSnapshot"/> (32 bits on the wire). The origin bits (<see cref="Player"/>,
    /// <see cref="Npc"/>, <see cref="Remote"/>) are owned by the <see cref="SessionHost"/>, which sets them from the
    /// source a snapshot came through; the others are set by the producer.
    /// </summary>
    [Flags]
    public enum RiderSnapshotFlags : uint
    {
        None = 0,

        /// <summary>The local rider on this device.</summary>
        Player = 1u << 0,

        /// <summary>A rider driven by an NPC brain.</summary>
        Npc = 1u << 1,

        /// <summary>A rider received through an <see cref="ISessionTransport"/>.</summary>
        Remote = 1u << 2,

        /// <summary>The rider is in another rider's draft (HUD drafting icon).</summary>
        Drafting = 1u << 3,

        /// <summary>The ride runs on the demo bike (DEMO badge, excluded from PBs).</summary>
        Demo = 1u << 4,

        /// <summary>No fresh power data: the value is held or zero.</summary>
        NoData = 1u << 5,

        /// <summary>The ride is paused.</summary>
        Paused = 1u << 6,

        /// <summary>The rider has crossed the finish of the current race or route.</summary>
        Finished = 1u << 7,

        /// <summary>The bits the session host sets from the snapshot's origin.</summary>
        OriginMask = Player | Npc | Remote,
    }
}
