#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
#nullable enable
using UnityEngine;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.Bridge;

namespace ZSim.Unity.Devices.Windows
{
    /// <summary>
    /// The Windows BLE transport for the device controllers: one <see cref="BridgeProcessLink"/> (the ZSim.BleBridge.exe
    /// sidecar) and one <see cref="BridgeClient"/> for the whole app, kept across scenes. Pass <see cref="Scanner"/> and
    /// <see cref="Connector"/> to ZBikeDeviceController and HeartRateDeviceController; this component ticks the client
    /// every frame (request timeouts, scan retries).
    /// </summary>
    /// <remarks>
    /// The link already delivers the bridge's lines on the main thread through MainThreadQueue, so the client runs with
    /// <see cref="ImmediateDispatcher"/>: handling them is not deferred by a second frame, and the controllers still
    /// marshal everything through their own dispatcher (DispatchedGattClient). On quit the bridge is stopped here; run
    /// ZBikeDeviceController.ReleaseOnAppExitAsync to completion first (Application.wantsToQuit), or the brake stays on.
    /// </remarks>
    [DefaultExecutionOrder(-900)]
    [DisallowMultipleComponent]
    public sealed class WindowsBleBridge : MonoBehaviour
    {
        private const string Category = "BleBridge";

        public static WindowsBleBridge? Instance { get; private set; }

        public BridgeProcessLink? Link { get; private set; }

        public BridgeClient? Client { get; private set; }

        public IBleScanner? Scanner
        {
            get { return Client?.Scanner; }
        }

        public IBleConnector? Connector
        {
            get { return Client?.Connector; }
        }

        /// <summary>
        /// Creates the host once and starts the bridge. Returns null (and logs why) when no ZSim.BleBridge.exe exists:
        /// run <c>dotnet build tools/ble-bridge</c> for the editor, tools/ble-bridge/publish.ps1 before a player build.
        /// Main thread only.
        /// </summary>
        public static WindowsBleBridge? EnsureStarted()
        {
            if (Instance != null)
            {
                return Instance;
            }

            string? executable = BridgeProcessLink.FindExecutable();
            if (executable == null)
            {
                ZSimRuntime.Log.Error(Category, "ZSim.BleBridge.exe not found: build tools/ble-bridge (editor) or run tools/ble-bridge/publish.ps1 (player).");
                return null;
            }

            var host = new GameObject("ZSim.WindowsBleBridge");
            DontDestroyOnLoad(host);
            WindowsBleBridge bridge = host.AddComponent<WindowsBleBridge>();
            bridge.Begin(executable);
            return bridge;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
        }

        private void Begin(string executable)
        {
            // -zsimBleTrace <file>: the bridge writes every notification and write with its arrival time (the split-screen gaps).
            string? trace = App.AppFlow.ArgumentAfter("-zsimBleTrace");
            var link = new BridgeProcessLink(executable, ZSimRuntime.MainThread, ZSimRuntime.Log, string.IsNullOrEmpty(trace) ? null : trace);
            var client = new BridgeClient(link, ImmediateDispatcher.Instance, new StopwatchClock(), new BridgeClientOptions { ClientName = "ZSim " + Application.version });
            client.Diagnostic += message => ZSimRuntime.Log.Info(Category, message);
            client.StateChanged += state => ZSimRuntime.Log.Info(Category, "Bridge " + state + (state == BridgeClientState.Ready && client.Info != null
                ? " (bridge " + client.Info.BridgeVersion + ", radio " + BridgeProtocol.FormatRadio(client.Info.Radio) + ")"
                : string.Empty));
            Link = link;
            Client = client;
            link.Start();
        }

        private void Update()
        {
            using (CoreThreadScope.Enter())
            {
                Client?.Tick();
            }
        }

        private void OnApplicationQuit()
        {
            Shutdown();
        }

        private void OnDestroy()
        {
            Shutdown();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Shutdown()
        {
            BridgeClient? client = Client;
            BridgeProcessLink? link = Link;
            Client = null;
            Link = null;
            client?.Dispose();
            link?.Dispose();
        }
    }
}
#endif
