#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using ZSim.Core.Devices.Ble;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using ZSim.Unity.Devices.Windows;
#elif UNITY_ANDROID
using ZSim.Unity.Devices.Android;
#endif

namespace ZSim.Unity.Devices
{
    /// <summary>The scanner and connector a build talks Bluetooth through, or the reason it cannot.</summary>
    public sealed class BleStack
    {
        public BleStack(IBleScanner scanner, IBleConnector connector, string? unavailableReason)
        {
            Scanner = scanner ?? throw new ArgumentNullException(nameof(scanner));
            Connector = connector ?? throw new ArgumentNullException(nameof(connector));
            UnavailableReason = unavailableReason;
        }

        public IBleScanner Scanner { get; }

        public IBleConnector Connector { get; }

        /// <summary>Null when Bluetooth works on this build; otherwise the sentence the devices screen shows.</summary>
        public string? UnavailableReason { get; }

        public bool IsAvailable => UnavailableReason == null;
    }

    /// <summary>
    /// Picks the Bluetooth implementation for the running platform. On Windows (player and editor) it is the BLE
    /// bridge sidecar (core/ZSim.Core/Devices/Bridge over Runtime/Devices/Windows/BridgeProcessLink):
    /// stdio only, so no firewall prompt. Android builds use the in-house Java plugin through
    /// Runtime/Devices/Android (ble-transport.md section 9; the Devices screen asks for the permissions first). iOS
    /// gets <see cref="NoBleScanner"/> until its plugin exists; so does a Windows build whose StreamingAssets lack
    /// the bridge executable.
    /// </summary>
    public static class BlePlatform
    {
        public const string BridgeMissingReason = "Bluetooth bridge missing: run tools/ble-bridge/publish.ps1 before the Windows build";

        public static BleStack Create()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            WindowsBleBridge? bridge = WindowsBleBridge.EnsureStarted();
            if (bridge != null && bridge.Scanner != null && bridge.Connector != null)
            {
                return new BleStack(bridge.Scanner, bridge.Connector, null);
            }

            var missing = new NoBleScanner();
            return new BleStack(missing, missing, BridgeMissingReason);
#elif UNITY_ANDROID
            // JNI under UNITY_ANDROID && !UNITY_EDITOR; the editor with the Android target takes the Windows branch above.
            return new BleStack(AndroidBle.CreateScanner(), AndroidBle.CreateConnector(), AndroidBle.UnavailableReason);
#else
            var none = new NoBleScanner();
            return new BleStack(none, none, NoBleScanner.Reason);
#endif
        }
    }

    /// <summary>The Bluetooth stack of a build that has none yet: scans find nothing, connections are refused with the reason.</summary>
    public sealed class NoBleScanner : IBleScanner, IBleConnector
    {
        public const string Reason = "Bluetooth not available on this build yet";

        public IDisposable StartScan(BleScanFilter filter, Action<BleAdvertisement> onAdvertisement)
        {
            return EmptyScan.Instance;
        }

        public Task<IGattClient> ConnectAsync(string platformId, CancellationToken cancellationToken)
        {
            return Task.FromException<IGattClient>(new NotSupportedException(Reason));
        }

        private sealed class EmptyScan : IDisposable
        {
            public static readonly EmptyScan Instance = new EmptyScan();

            public void Dispose()
            {
            }
        }
    }
}
