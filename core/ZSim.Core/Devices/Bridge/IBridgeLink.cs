#nullable enable
using System;

namespace ZSim.Core.Devices.Bridge
{
    /// <summary>
    /// A line-based link to one BLE bridge process (tools/ble-bridge/PROTOCOL.md): the stdin and stdout of
    /// ZSim.BleBridge.exe in Unity, an in-memory pipe in the bridge's console mode and in the tests. A line is one JSON
    /// object without its newline. The link knows nothing of the protocol; <see cref="BridgeClient"/> speaks it.
    /// </summary>
    /// <remarks>
    /// Events may be raised on any thread, but one at a time and in order: for each bridge process <see cref="Opened"/>,
    /// then its lines, then <see cref="Closed"/>. A link that restarts a dead bridge raises <see cref="Opened"/> again.
    /// </remarks>
    public interface IBridgeLink
    {
        /// <summary>True while a bridge process is running and <see cref="Send"/> can reach it.</summary>
        bool IsOpen { get; }

        /// <summary>A bridge process started (the first start and every restart); lines sent from now on reach it.</summary>
        event Action? Opened;

        /// <summary>One line written by the bridge, without the newline.</summary>
        event Action<string>? LineReceived;

        /// <summary>The bridge process ended (exit, crash, kill, or the link was disposed), with a short reason; no line of that process follows.</summary>
        event Action<string>? Closed;

        /// <summary>Queues one line (without newline) for the bridge. False when no bridge process is running. Never blocks.</summary>
        bool Send(string line);
    }
}
