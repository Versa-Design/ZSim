#nullable enable
using System.Collections.Generic;
using System.Threading.Tasks;

namespace ZSim.Core.Session
{
    /// <summary>
    /// Carries rider snapshots between the devices of a session. v1 ships only the
    /// in-process implementation (<see cref="InProcessSessionTransport"/>); the networking library is chosen in v2.
    /// Calls come from the main loop only.
    /// </summary>
    public interface ISessionTransport
    {
        /// <summary>Joins a session; snapshots can be sent and received once the task has completed.</summary>
        Task JoinAsync(SessionId id);

        /// <summary>Sends one snapshot to the other members of the session (fire and forget, may be lost).</summary>
        void Send(RiderSnapshot snapshot);

        /// <summary>
        /// Takes every snapshot delivered since the previous call, in delivery order (not necessarily time order).
        /// The sequence is valid until the next call.
        /// </summary>
        IEnumerable<RiderSnapshot> Receive();
    }
}
