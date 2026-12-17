#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace ZSim.Core.Devices.Ble
{
    /// <summary>
    /// Scanning, implemented by each platform plugin (Android/iOS asset, Windows C++/WinRT DLL).
    /// The callback may run on any thread: the core marshals it through its <see cref="IDispatcher"/>.
    /// </summary>
    public interface IBleScanner
    {
        /// <summary>
        /// Starts delivering advertisements that match <paramref name="filter"/> (active scan: the ZBikes put the
        /// appearance in the scan response). Disposing the result stops this scan; a platform that can run only one OS
        /// scan multiplexes several of these.
        /// </summary>
        IDisposable StartScan(BleScanFilter filter, Action<BleAdvertisement> onAdvertisement);
    }

    /// <summary>Opens a connection to a peripheral by its <see cref="BleAdvertisement.PlatformId"/>.</summary>
    public interface IBleConnector
    {
        /// <summary>
        /// Connects without pairing or bonding (the ZBikes refuse pairing). Completes once the link is up; may complete
        /// on any thread. Cancelling the token abandons the attempt.
        /// </summary>
        Task<IGattClient> ConnectAsync(string platformId, CancellationToken cancellationToken);
    }

    /// <summary>Why a link went down.</summary>
    public enum BleDisconnectReason
    {
        Unknown = 0,

        /// <summary>This side asked for it (<see cref="IGattClient.DisconnectAsync"/>).</summary>
        LocalRequest = 1,

        /// <summary>The peripheral closed the link.</summary>
        RemoteRequest = 2,

        /// <summary>Supervision timeout: out of range or powered off.</summary>
        LinkLoss = 3,

        /// <summary>A stack or GATT error ended the link.</summary>
        Error = 4,
    }

    /// <summary>
    /// A GATT client on one connected peripheral, implemented by each platform plugin. Every task and callback may
    /// complete on any thread; the core wraps the client in <see cref="DispatchedGattClient"/> so that its own code only
    /// ever runs on the thread that pumps the <see cref="IDispatcher"/>. Implementations serialise GATT operations as
    /// their stack requires (Android: one at a time).
    /// </summary>
    public interface IGattClient
    {
        string PlatformId { get; }

        /// <summary>Raised once when the link goes down, whatever the cause.</summary>
        event Action<BleDisconnectReason>? Disconnected;

        /// <summary>Requests an ATT MTU and returns the negotiated value (platforms that negotiate it themselves return what they got).</summary>
        Task<int> RequestMtuAsync(int mtu, CancellationToken cancellationToken);

        /// <summary>Discovers all primary services and their characteristics.</summary>
        Task<GattServiceCollection> DiscoverAsync(CancellationToken cancellationToken);

        Task<byte[]> ReadAsync(GattCharacteristic characteristic, CancellationToken cancellationToken);

        /// <summary>Writes with a Write Request (<paramref name="withResponse"/>) or a Write Command.</summary>
        Task WriteAsync(GattCharacteristic characteristic, byte[] value, bool withResponse, CancellationToken cancellationToken);

        /// <summary>
        /// Writes the characteristic's CCCD (indications when <paramref name="indicate"/>, else notifications) and from
        /// then on passes every value to <paramref name="onValue"/>; each call receives a fresh array.
        /// </summary>
        Task SubscribeAsync(GattCharacteristic characteristic, bool indicate, Action<byte[]> onValue, CancellationToken cancellationToken);

        /// <summary>
        /// Writes the characteristic's CCCD back to 0 (neither notifications nor indications) and stops passing its values
        /// to the callback given to <see cref="SubscribeAsync"/>. Completes at once for a characteristic that is not subscribed.
        /// </summary>
        Task UnsubscribeAsync(GattCharacteristic characteristic, CancellationToken cancellationToken);

        /// <summary>Closes the link; <see cref="Disconnected"/> follows.</summary>
        Task DisconnectAsync();
    }
}
