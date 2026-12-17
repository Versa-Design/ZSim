#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices.Bridge
{
    /// <summary>
    /// The platform stack behind a <see cref="BridgeServer"/>: the Windows Runtime Bluetooth APIs in ZSim.BleBridge.exe,
    /// an emulated bike in the tests. Callbacks may run on any thread. Throw <see cref="BridgeException"/> to choose the
    /// error code the client receives (for example <c>accessDenied</c>); any other exception becomes <c>internal</c>.
    /// </summary>
    public interface IBridgeBackend
    {
        Task<BridgeRadioState> GetRadioStateAsync(CancellationToken cancellationToken);

        /// <summary>
        /// Starts reporting every advertisement around, each merged with the scan response of its address (active scan),
        /// until the result is disposed; the server filters. <paramref name="onStopped"/> runs when the platform ends the
        /// scan by itself (radio switched off, adapter removed) with a short reason.
        /// </summary>
        IDisposable StartScan(Action<BridgeAdvertisement> onAdvertisement, Action<string> onStopped);

        /// <summary>
        /// Connects to <paramref name="address"/> ("C8:10:2E:00:00:01") without pairing; completes once the link is up.
        /// The server cancels <paramref name="cancellationToken"/> after <paramref name="timeout"/>.
        /// </summary>
        Task<IBridgeDevice> ConnectAsync(string address, TimeSpan timeout, CancellationToken cancellationToken);
    }

    /// <summary>
    /// A connected peripheral as <see cref="IBridgeBackend.ConnectAsync"/> returns it: a GATT client plus what the
    /// <c>connected</c> event reports. <see cref="IGattClient.Disconnected"/> fires once, for a drop or after
    /// <see cref="IGattClient.DisconnectAsync"/>; the characteristics passed to the GATT methods are those of the last
    /// <see cref="IGattClient.DiscoverAsync"/>.
    /// </summary>
    public interface IBridgeDevice : IGattClient
    {
        /// <summary>The name the stack holds for the device (GAP name or advertised name); null when unknown.</summary>
        string? Name { get; }

        /// <summary>True when the device is paired in the operating system (Windows Settings), which can block GATT access.</summary>
        bool IsPaired { get; }

        bool IsConnected { get; }

        /// <summary>The ATT MTU the stack reports now (23 until the exchange completes).</summary>
        int Mtu { get; }
    }
}
