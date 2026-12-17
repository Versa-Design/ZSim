#nullable enable
using UnityEngine;
using ZSim.Core.Diagnostics;
using ZSim.Core.Threading;

namespace ZSim.Unity
{
    /// <summary>
    /// Composition root of the thin Unity layer (ZSim.Unity.Runtime): the one logger and the
    /// one MainThreadQueue the adapters share. Created on the main thread before the first scene loads, so a
    /// device thread that reaches <see cref="MainThread"/> later always finds a queue bound to the main thread.
    /// </summary>
    public static class ZSimRuntime
    {
        public static StructuredLogger Log { get; private set; } = null!;

        /// <summary>The last entries, for the diagnostics screen and the crash handler.</summary>
        public static LogRingBuffer RecentLog { get; private set; } = null!;

        public static MainThreadQueue MainThread { get; private set; } = null!;

        public static bool IsInitialized => MainThread != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (!IsInitialized)
            {
                RecentLog = new LogRingBuffer();
                Log = new StructuredLogger(minimumLevel: Debug.isDebugBuild ? LogLevel.Debug : LogLevel.Info);
                Log.AddSink(RecentLog);
                Log.AddSink(new UnityConsoleLogSink());
                MainThread = new MainThreadQueue(e => Log.Error("MainThreadQueue", "a queued item threw", e));
                Log.Info("App", "ZSim runtime initialised: Unity " + Application.unityVersion + ", "
                    + SystemInfo.graphicsDeviceType + ", " + SystemInfo.graphicsDeviceName + ", " + SystemInfo.deviceModel);
            }

            // Statics survive a play-mode session when domain reload is off; the pump object does not.
            MainThreadQueuePump.EnsureExists();
        }
    }
}
