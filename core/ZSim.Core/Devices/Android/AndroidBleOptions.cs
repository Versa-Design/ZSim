#nullable enable
using System;

namespace ZSim.Core.Devices.Android
{
    /// <summary>Settings of an <see cref="AndroidBleClient"/>.</summary>
    public sealed class AndroidBleOptions
    {
        /// <summary>Connect timeout the plugin enforces, retries included; the device controllers guard it too.</summary>
        public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>Further attempts after GATT status 133 before the link is up (the GATT object is closed in between).</summary>
        public int Connect133Retries { get; set; } = 1;

        /// <summary>Wait after closing the GATT object of a 133 before the next attempt.</summary>
        public TimeSpan Connect133RetryDelay { get; set; } = TimeSpan.FromMilliseconds(300);

        /// <summary>The plugin fails a queued GATT operation (MTU, CCCD, read, write) whose callback does not come in this time.</summary>
        public TimeSpan OperationTimeout { get; set; } = TimeSpan.FromSeconds(8);

        /// <summary>The same for a service discovery.</summary>
        public TimeSpan DiscoveryTimeout { get; set; } = TimeSpan.FromSeconds(15);

        /// <summary>The plugin closes a link whose disconnection callback does not come in this time.</summary>
        public TimeSpan DisconnectTimeout { get; set; } = TimeSpan.FromSeconds(3);

        /// <summary>
        /// Extra wait beyond the plugin's own timeout before the C# side gives up on an answer (TimeoutException): the plugin's
        /// answer normally comes first, this only catches a plugin that stopped talking. Also covers the queue wait.
        /// </summary>
        public TimeSpan ResponseMargin { get; set; } = TimeSpan.FromSeconds(5);

        /// <summary>ScanSettings mode of every scan (<see cref="AndroidBleProtocol.ScanModeLowLatency"/>: the Devices screen is in front).</summary>
        public int ScanMode { get; set; } = AndroidBleProtocol.ScanModeLowLatency;

        /// <summary>
        /// A change of the scan subscriptions waits this long before the OS scan is (re)started, so that subscriptions made
        /// together (bike, heart rate, nearby count) cost one scan start.
        /// </summary>
        public TimeSpan ScanRestartDelay { get; set; } = TimeSpan.FromMilliseconds(150);

        /// <summary>Most scan starts inside <see cref="ScanThrottleWindow"/>: Android blocks the sixth start within 30 s.</summary>
        public int ScanStartsPerWindow { get; set; } = 5;

        /// <summary>Android's 30 s scan-start window plus a second of margin.</summary>
        public TimeSpan ScanThrottleWindow { get; set; } = TimeSpan.FromSeconds(31);

        /// <summary>Wait before the scan is started again after the stack failed it.</summary>
        public TimeSpan ScanRetryDelay { get; set; } = TimeSpan.FromSeconds(2);

        /// <summary>Android turns a scan running for 30 min into an opportunistic one (no results): restart it before that.</summary>
        public TimeSpan ScanRefreshInterval { get; set; } = TimeSpan.FromMinutes(25);

        /// <summary>Clear the stack's GATT cache before every discovery (hidden API, best effort; off by default).</summary>
        public bool RefreshGattCacheOnDiscover { get; set; }

        /// <summary>A permission prompt without an answer in this time counts as denied, so that the next scan may ask again.</summary>
        public TimeSpan PermissionRequestTimeout { get; set; } = TimeSpan.FromMinutes(2);
    }
}
