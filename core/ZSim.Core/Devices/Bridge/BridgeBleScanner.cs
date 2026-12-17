#nullable enable
using System;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices.Bridge
{
    /// <summary>
    /// <see cref="IBleScanner"/> over the BLE bridge. The bridge runs one Windows scan (active, so the scan response with
    /// the appearance is seen); several scans here share it with the union of their filters, and each receives only
    /// what matches its own filter. A scan survives bridge restarts: it is started again after the next handshake.
    /// </summary>
    public sealed class BridgeBleScanner : IBleScanner
    {
        private readonly BridgeClient client;

        internal BridgeBleScanner(BridgeClient client)
        {
            this.client = client;
        }

        /// <summary>Advertisements are delivered through the client's dispatcher; disposing the result stops this scan.</summary>
        public IDisposable StartScan(BleScanFilter filter, Action<BleAdvertisement> onAdvertisement)
        {
            return client.StartScan(filter, onAdvertisement);
        }
    }
}
