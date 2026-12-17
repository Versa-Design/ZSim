#nullable enable
using System;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices.Android
{
    /// <summary>
    /// <see cref="IBleScanner"/> over the Android plugin. All subscriptions share one OS scan (LOW_LATENCY, the union of
    /// their filters as Android ScanFilters), and each receives only what matches its own filter. Starting a scan asks for
    /// the runtime permissions when they are missing; restarts are coalesced and kept under five per 30 s.
    /// </summary>
    public sealed class AndroidBleScanner : IBleScanner
    {
        private readonly AndroidBleClient client;

        internal AndroidBleScanner(AndroidBleClient client)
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
