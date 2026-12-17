#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ZSim.Core.Devices.Android;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Diagnostics;
#if UNITY_ANDROID && !UNITY_EDITOR
using ZSim.Core.Devices;
#endif

namespace ZSim.Unity.Devices.Android
{
    /// <summary>
    /// The Android Bluetooth LE transport of the device controllers: the in-house Java plugin (Assets/Plugins/Android/zsim-ble)
    /// behind one <see cref="AndroidBleClient"/> for the whole app (core/ZSim.Core/Devices/Android). The device seam calls
    /// <see cref="CreateScanner"/> and <see cref="CreateConnector"/> (both are the same client) and passes them to
    /// ZBikeDeviceController and HeartRateDeviceController, as it does with the Windows bridge:
    /// <code>new BleStack(AndroidBle.CreateScanner(), AndroidBle.CreateConnector(), AndroidBle.UnavailableReason)</code>
    /// Scanning asks for the runtime permissions by itself; <see cref="Status"/> is the line for the Bluetooth chip and
    /// <see cref="Log"/> the last 200 events for the diagnostics panel. Main thread only, except <see cref="Log"/>.
    /// In the editor and on other platforms everything is a stub that reports <see cref="UnavailableReason"/>.
    /// </summary>
    public static class AndroidBle
    {
        public const string EditorUnavailableReason = "Android Bluetooth is not available in the editor";
        public const string PlatformUnavailableReason = "Android Bluetooth exists only in Android builds";
        private const string Category = "AndroidBle";

        private static readonly AndroidBleLog EventLog = new AndroidBleLog();
        private static AndroidBleUnavailable? unavailable;
#if UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidBleClient? client;
        private static string? failure;
        private static bool started;
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        /// <summary>The rider refused the Bluetooth (or, on Android 10 and 11, location) permission: the permissions still missing. Main thread.</summary>
        public static event Action<IReadOnlyList<string>>? PermissionsDenied;

        /// <summary>Bluetooth was switched on or off. Main thread.</summary>
        public static event Action<AndroidAdapterState>? AdapterStateChanged;
#else
        /// <summary>Never raised outside Android builds.</summary>
        public static event Action<IReadOnlyList<string>>? PermissionsDenied
        {
            add { }
            remove { }
        }

        /// <summary>Never raised outside Android builds.</summary>
        public static event Action<AndroidAdapterState>? AdapterStateChanged
        {
            add { }
            remove { }
        }
#endif

        /// <summary>The last 200 plugin and transport events, timestamped (thread-safe; poll <see cref="AndroidBleLog.Version"/>).</summary>
        public static AndroidBleLog Log
        {
            get { return EventLog; }
        }

        /// <summary>
        /// Null when the plugin runs (Bluetooth may still be off or not permitted: see <see cref="Status"/>); otherwise why
        /// this build has no Android Bluetooth (the editor, another platform, a phone without Bluetooth LE).
        /// </summary>
        public static string? UnavailableReason
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                EnsureClient();
                return failure;
#elif UNITY_EDITOR
                return EditorUnavailableReason;
#else
                return PlatformUnavailableReason;
#endif
            }
        }

        public static bool IsAvailable
        {
            get { return UnavailableReason == null; }
        }

        /// <summary>The client behind the scanner and connector (for diagnostics); null in the editor or when the plugin failed to load.</summary>
        public static AndroidBleClient? Client
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return EnsureClient();
#else
                return null;
#endif
            }
        }

        /// <summary>One line for the Bluetooth chip: "Bluetooth on", "Bluetooth is off · ...", "Allow Nearby devices ...".</summary>
        public static string Status
        {
            get { return QueryBluetoothState().Describe(); }
        }

        /// <summary>The shared scanner: one OS scan for every subscription, permissions asked before the first one.</summary>
        public static IBleScanner CreateScanner()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            AndroidBleClient? current = EnsureClient();
            if (current != null)
            {
                return current.Scanner;
            }
#endif
            return Unavailable();
        }

        /// <summary>The shared connector: direct connections by Bluetooth address, never bonding.</summary>
        public static IBleConnector CreateConnector()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            AndroidBleClient? current = EnsureClient();
            if (current != null)
            {
                return current.Connector;
            }
#endif
            return Unavailable();
        }

        /// <summary>Adapter present and on, permissions of this API level, location services where needed (a few JNI calls: not every frame).</summary>
        public static AndroidBluetoothState QueryBluetoothState()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            AndroidBleClient? current = EnsureClient();
            if (current != null)
            {
                return current.QueryState();
            }

            return new AndroidBluetoothState(AndroidAdapterState.Unsupported, AndroidBlePermissions.ApiLevel, null, false, failure);
#else
            return new AndroidBluetoothState(AndroidAdapterState.Unsupported, 0, null, false, UnavailableReason);
#endif
        }

        /// <summary>Asks for the missing runtime permissions now (an "Allow" button); see <see cref="AndroidBlePermissions.Request"/>.</summary>
        public static void RequestPermissions(Action onGranted, Action<IReadOnlyList<string>> onDenied, bool fromTap = false)
        {
            AndroidBlePermissions.Request(onGranted, onDenied, fromTap);
        }

        private static AndroidBleUnavailable Unavailable()
        {
            return unavailable ??= new AndroidBleUnavailable(UnavailableReason ?? EditorUnavailableReason);
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidBleClient? EnsureClient()
        {
            if (started)
            {
                return client;
            }

            started = true;
            try
            {
                var created = new AndroidBleClient(
                    new AndroidJniBlePlugin(),
                    AndroidBlePermissions.Gateway,
                    new MainThreadDispatcher(ZSimRuntime.MainThread),
                    new StopwatchClock(),
                    new AndroidBleOptions(),
                    EventLog);
                created.Diagnostic += message => ZSimRuntime.Log.Info(Category, message);
                created.PermissionsDenied += denied => PermissionsDenied?.Invoke(denied);
                created.AdapterStateChanged += state => AdapterStateChanged?.Invoke(state);
                failure = created.InitializationError;
                client = created;
                AndroidBleHost.Attach(created);
                ZSimRuntime.Log.Info(Category, failure == null
                    ? "Android Bluetooth ready (API " + AndroidBlePermissions.ApiLevel + ", " + AndroidBlePermissions.Plan + ")"
                    : "Android Bluetooth unavailable: " + failure);
            }
            catch (Exception exception)
            {
                failure = "the Bluetooth plugin failed to load (" + exception.GetType().Name + ": " + exception.Message + ")";
                EventLog.Add(LogLevel.Error, AndroidBleLogSource.Transport, failure);
                ZSimRuntime.Log.Error(Category, failure, exception);
            }

            return client;
        }
#endif
    }

    /// <summary>
    /// The Android transport where there is none (the editor, other platforms, a plugin that failed to load): scans find
    /// nothing, connections fail with <see cref="Reason"/>.
    /// </summary>
    public sealed class AndroidBleUnavailable : IBleScanner, IBleConnector
    {
        public AndroidBleUnavailable(string reason)
        {
            Reason = string.IsNullOrEmpty(reason) ? AndroidBle.EditorUnavailableReason : reason;
        }

        public string Reason { get; }

        public IDisposable StartScan(BleScanFilter filter, Action<BleAdvertisement> onAdvertisement)
        {
            AndroidBle.Log.Add(LogLevel.Info, AndroidBleLogSource.Transport, "scan requested: " + Reason);
            return NoScan.Instance;
        }

        public Task<IGattClient> ConnectAsync(string platformId, CancellationToken cancellationToken)
        {
            return Task.FromException<IGattClient>(new NotSupportedException(Reason));
        }

        private sealed class NoScan : IDisposable
        {
            public static readonly NoScan Instance = new NoScan();

            public void Dispose()
            {
            }
        }
    }
}
