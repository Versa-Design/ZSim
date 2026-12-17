#nullable enable
using System.Threading;
using System.Threading.Tasks;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices.Bridge
{
    /// <summary>
    /// <see cref="IBleConnector"/> over the BLE bridge: <c>connect</c> by Bluetooth address (the platform id on Windows),
    /// with <see cref="BridgeClientOptions.ConnectTimeout"/> as the bridge's timeout. Cancelling the token sends
    /// <c>cancel</c>; a connection the bridge completes anyway is closed again.
    /// </summary>
    public sealed class BridgeBleConnector : IBleConnector
    {
        private readonly BridgeClient client;

        internal BridgeBleConnector(BridgeClient client)
        {
            this.client = client;
        }

        /// <summary>Completes with a <see cref="BridgeGattClient"/> once the bridge reports the link up.</summary>
        public Task<IGattClient> ConnectAsync(string platformId, CancellationToken cancellationToken)
        {
            return client.ConnectAsync(platformId, cancellationToken);
        }
    }
}
