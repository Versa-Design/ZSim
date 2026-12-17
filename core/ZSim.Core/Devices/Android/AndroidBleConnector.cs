#nullable enable
using System.Threading;
using System.Threading.Tasks;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices.Android
{
    /// <summary>
    /// <see cref="IBleConnector"/> over the Android plugin: a direct connection by Bluetooth address (autoConnect false,
    /// TRANSPORT_LE, no bonding), GATT 133 retried once by the plugin after 300 ms, <see cref="AndroidBleOptions.ConnectTimeout"/>
    /// enforced by the plugin. Cancelling the token abandons the attempt; a connection that comes up anyway is closed again.
    /// </summary>
    public sealed class AndroidBleConnector : IBleConnector
    {
        private readonly AndroidBleClient client;

        internal AndroidBleConnector(AndroidBleClient client)
        {
            this.client = client;
        }

        /// <summary>Completes with an <see cref="AndroidGattClient"/> once the plugin reports the link up.</summary>
        public Task<IGattClient> ConnectAsync(string platformId, CancellationToken cancellationToken)
        {
            return client.ConnectAsync(platformId, cancellationToken);
        }
    }
}
