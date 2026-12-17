#nullable enable
using System.Collections.Concurrent;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Protocol.Zycle;
using ZSim.Unity.App;
using ZSim.Unity.Demo;

namespace ZSim.Unity.Devices
{
    /// <summary>
    /// The menus from the bike's buttons. Every real press of every connected bike (the
    /// split-screen seats included) is queued here from any thread; each frame the next one becomes a key of a virtual
    /// keyboard, pressed for one frame and released on the next: arrows, Enter or Escape (<see cref="BikeMenuKeys"/>).
    /// So the bars drive every screen, the lobby and the pause menu through the same navigation as the keyboard, and
    /// nothing else needs to know where a key came from. In a ride only Back acts (it opens the pause menu).
    /// </summary>
    public sealed class BikeMenuInput : MonoBehaviour
    {
        private static readonly ConcurrentQueue<ZycleButtonEvent> Pending = new ConcurrentQueue<ZycleButtonEvent>();
        private static BikeMenuInput? instance;

        private Keyboard? keys;
        private Key held = Key.None;

        /// <summary>The number of presses that became keys (logs and tests).</summary>
        public static int KeysPressed { get; private set; }

        /// <summary>Queues a press; safe from any thread.</summary>
        public static void Enqueue(in ZycleButtonEvent press)
        {
            Pending.Enqueue(press);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (instance != null)
            {
                return;
            }

            var go = new GameObject("BikeMenuInput");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<BikeMenuInput>();
        }

        private void Update()
        {
            if (keys != null && held != Key.None)
            {
                // Released one frame after it went down, so wasPressedThisFrame and the UI's navigation see one press.
                InputSystem.QueueStateEvent(keys, new KeyboardState());
                held = Key.None;
                return;
            }

            if (!Pending.TryDequeue(out ZycleButtonEvent press))
            {
                return;
            }

            MenuKey key = BikeMenuKeys.KeyFor(press, Context());
            Key down = key switch
            {
                MenuKey.Left => Key.LeftArrow,
                MenuKey.Up => Key.UpArrow,
                MenuKey.Right => Key.RightArrow,
                MenuKey.Down => Key.DownArrow,
                MenuKey.Select => Key.Enter,
                MenuKey.Back => Key.Escape,
                _ => Key.None,
            };
            if (down == Key.None)
            {
                return;
            }

            // Added on the first press only, so a ride without bike buttons has no extra device.
            keys ??= InputSystem.AddDevice<Keyboard>("ZycleBikeButtons");
            InputSystem.QueueStateEvent(keys, new KeyboardState(down));
            held = down;
            KeysPressed++;
            ZSimRuntime.Log.Info("Devices", "bike button: " + key + " (" + press + ")");
        }

        private static MenuContext Context()
        {
            if (SceneManager.GetActiveScene().name != AppFlow.DemoRideScene || RideSummaryView.Current != null || RaceResultsView.Current != null)
            {
                return MenuContext.Menu;
            }

            DemoRideController? ride = FindFirstObjectByType<DemoRideController>();
            return ride == null ? MenuContext.Menu : ride.IsPaused ? MenuContext.Paused : MenuContext.Riding;
        }

        private void OnDestroy()
        {
            if (keys != null && keys.added)
            {
                InputSystem.RemoveDevice(keys);
            }

            if (instance == this)
            {
                instance = null;
            }
        }
    }
}
