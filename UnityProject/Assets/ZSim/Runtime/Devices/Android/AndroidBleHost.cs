#if UNITY_ANDROID && !UNITY_EDITOR
#nullable enable
using System;
using UnityEngine;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Android;
using ZSim.Core.Threading;

namespace ZSim.Unity.Devices.Android
{
    /// <summary>
    /// Keeps the one <see cref="AndroidBleClient"/> of the app alive across scenes and ticks it every frame (timeouts, scan
    /// restarts, retries). Created by <see cref="AndroidBle"/> the first time a scanner or connector is asked for; disposes
    /// the client (scan stopped, links closed, plugin shut down) when the application quits. Run
    /// ZBikeDeviceController.ReleaseOnAppExitAsync first, or the brake stays on.
    /// </summary>
    [DefaultExecutionOrder(-900)]
    [DisallowMultipleComponent]
    internal sealed class AndroidBleHost : MonoBehaviour
    {
        private AndroidBleClient? client;

        public static void Attach(AndroidBleClient client)
        {
            var host = new GameObject("ZSim.AndroidBle");
            DontDestroyOnLoad(host);
            host.AddComponent<AndroidBleHost>().client = client ?? throw new ArgumentNullException(nameof(client));
        }

        private void Update()
        {
            client?.Tick();
        }

        private void OnApplicationQuit()
        {
            Shutdown();
        }

        private void OnDestroy()
        {
            Shutdown();
        }

        private void Shutdown()
        {
            AndroidBleClient? current = client;
            client = null;
            current?.Dispose();
        }
    }

    /// <summary>
    /// The dispatcher of the Android client: every plugin event and completion is posted to MainThreadQueue, drained at the
    /// start of each frame by MainThreadQueuePump (before DeviceManager.Update pumps its own queue).
    /// </summary>
    internal sealed class MainThreadDispatcher : IDispatcher
    {
        private readonly MainThreadQueue queue;

        public MainThreadDispatcher(MainThreadQueue queue)
        {
            this.queue = queue ?? throw new ArgumentNullException(nameof(queue));
        }

        public void Post(Action action)
        {
            queue.Post(action);
        }
    }
}
#endif
