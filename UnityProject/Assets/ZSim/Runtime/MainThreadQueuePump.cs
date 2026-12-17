#nullable enable
using UnityEngine;

namespace ZSim.Unity
{
    /// <summary>
    /// Drains <see cref="ZSimRuntime.MainThread"/> once per frame, before every other script's Update, so device
    /// callbacks posted from plugin threads run on the main thread at the start of the frame.
    /// Created by <see cref="ZSimRuntime"/>; one per application, kept across scene loads.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class MainThreadQueuePump : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("Upper bound on queued items run per frame; the rest keep their order and wait for the next frame.")]
        [Min(1)]
        private int maxItemsPerFrame = 256;

        public static MainThreadQueuePump? Instance { get; private set; }

        /// <summary>Items run by the last Update, for the diagnostics screen.</summary>
        public int LastDrainCount { get; private set; }

        public static void EnsureExists()
        {
            if (Instance != null)
            {
                return;
            }

            var host = new GameObject("ZSim.MainThreadQueuePump");
            DontDestroyOnLoad(host);
            host.AddComponent<MainThreadQueuePump>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            ZSimRuntime.MainThread.BindToCurrentThread();
        }

        private void Update()
        {
            using (CoreThreadScope.Enter())
            {
                LastDrainCount = ZSimRuntime.MainThread.Drain(maxItemsPerFrame);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
