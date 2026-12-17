#nullable enable
namespace ZSim.Core.Devices
{
    /// <summary>
    /// Device connection state machine: Idle → Scanning → Connecting → Discovering → Configuring →
    /// Ready → Lost (automatic reconnection with backoff) → Connecting … → Ready, or Disconnected on a user action, an
    /// unsupported device, or when reconnection gives up outside a ride.
    /// </summary>
    public enum ConnectionState
    {
        /// <summary>Nothing selected yet.</summary>
        Idle = 0,

        /// <summary>Looking for devices; advertisements are reported, nothing is connected.</summary>
        Scanning = 1,

        /// <summary>Opening the link and negotiating the ATT MTU.</summary>
        Connecting = 2,

        /// <summary>Discovering services and characteristics.</summary>
        Discovering = 3,

        /// <summary>Reading device information and ranges, enabling notifications, sending the set-up commands.</summary>
        Configuring = 4,

        /// <summary>Configured: telemetry flows and control writes are accepted.</summary>
        Ready = 5,

        /// <summary>The link dropped or an attempt failed; the next attempt is scheduled by the reconnect policy.</summary>
        Lost = 6,

        /// <summary>Closed by the user, refused as unsupported, or reconnection abandoned.</summary>
        Disconnected = 7,
    }
}
