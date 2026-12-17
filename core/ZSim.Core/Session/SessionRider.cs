#nullable enable
namespace ZSim.Core.Session
{
    /// <summary>Where a rider of the session comes from.</summary>
    public enum RiderOrigin : byte
    {
        /// <summary>The local player (the session host's player source).</summary>
        Player = 0,

        /// <summary>An NPC from one of the host's NPC sources.</summary>
        Npc = 1,

        /// <summary>A rider received through the session transport.</summary>
        Remote = 2,
    }

    /// <summary>One entry of the <see cref="SessionHost"/> rider registry.</summary>
    public sealed class SessionRider
    {
        internal SessionRider(string riderId, RiderOrigin origin, long registrationOrder)
        {
            RiderId = riderId;
            Origin = origin;
            RegistrationOrder = registrationOrder;
        }

        public string RiderId { get; }

        public RiderOrigin Origin { get; internal set; }

        /// <summary>Order of first appearance in the session (ties the registry order within an origin).</summary>
        public long RegistrationOrder { get; }

        /// <summary>The newest snapshot received or published for the rider.</summary>
        public RiderSnapshot LastSnapshot { get; internal set; }

        /// <summary>Host clock time of the last update, in milliseconds.</summary>
        public long LastUpdateMs { get; internal set; }
    }
}
