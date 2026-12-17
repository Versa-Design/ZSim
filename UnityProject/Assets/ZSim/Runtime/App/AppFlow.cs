#nullable enable
using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZSim.Core.Workouts;
using ZSim.Unity.Devices;

namespace ZSim.Unity.App
{
    /// <summary>
    /// Scene names and the transitions between them (Home, Devices, the ride), plus the command-line routing the
    /// scripted runs use: -zsimScene &lt;name&gt; jumps straight to a scene from Home, -zsimDemoScript alone goes to the
    /// demo ride (its screenshot driver lives there), and -zsimMenuShots &lt;dir&gt; lets <see cref="MenuScreenshot"/>
    /// capture Home and Devices first.
    /// </summary>
    public static class AppFlow
    {
        public const string HomeScene = "Home";
        public const string DevicesScene = "Devices";
        public const string RoutesScene = "Routes";
        public const string GarageScene = "Garage";
        public const string DemoRideScene = "DemoRide";
        public const string BenchmarkScene = "Benchmark";

        public static void LoadHome()
        {
            SceneManager.LoadScene(HomeScene);
        }

        public static void LoadDevices()
        {
            SceneManager.LoadScene(DevicesScene);
        }

        /// <summary>Home → the Garage.</summary>
        public static void LoadGarage()
        {
            SceneManager.LoadScene(GarageScene);
        }

        /// <summary>Ride → the route picker; its RIDE buttons start the ride on the chosen route.</summary>
        public static void LoadRoutes()
        {
            SceneManager.LoadScene(RoutesScene);
        }

        /// <summary>Ride on whichever bike is connected; without one the demo bike stands in (the ride needs a bike or the demo bike).</summary>
        public static void StartRide()
        {
            RideSession.SelectedWorkout = null;
            LoadRide();
        }

        /// <summary>A workout from the Workouts panel: ERG targets from the rider's FTP on a flat road.</summary>
        public static void StartWorkout(Workout workout)
        {
            RideSession.SelectedWorkout = workout ?? throw new ArgumentNullException(nameof(workout));
            ZSimRuntime.Log.Info("App", "workout " + workout.Id + " at FTP " + Riders.FtpW + " W");
            LoadRide();
        }

        /// <summary>The Demo entry: the demo ride on the simulated bike.</summary>
        public static void StartDemoRide()
        {
            RideSession.SelectedWorkout = null;
            RideSession.Style = RideStyle.FreeRide;
            RideSession.DemoRide = true;
            DeviceManager.Instance.UseDemoBike();
            SceneManager.LoadScene(DemoRideScene);
        }

        private static void LoadRide()
        {
            RideSession.DemoRide = false;
            DeviceManager devices = DeviceManager.Instance;
            if (devices.ActiveBike == null)
            {
                // Without a Zycle device: the demo bike when its switch is on, else Devices to pair one.
                if (!TestTools.DemoBike)
                {
                    ZSimRuntime.Log.Info("App", "ride asked without a Zycle device and the demo bike off: Devices");
                    LoadDevices();
                    return;
                }

                devices.UseDemoBike();
            }

            // The loading screen (point 9) loads the ride behind it; scripted runs load it directly.
            if (IsScripted)
            {
                SceneManager.LoadScene(DemoRideScene);
            }
            else
            {
                LoadingScreen.Begin(RideSession.SelectedRoute);
            }
        }

        /// <summary>The route chosen at the first menu when none is (point 11): W1's "Vuelta por l'Horta".</summary>
        public const string DefaultRouteId = "w1_horta_loop";

        /// <summary>True in the scripted runs (-zsimDemoScript, -zsimUiTour, -zsimMenuShots): keyboard and pointer input is ignored so a person typing on the machine cannot steer the capture.</summary>
        public static bool IsScripted => HasFlag("-zsimDemoScript") || HasFlag("-zsimUiTour") || ArgumentAfter("-zsimMenuShots") != null || ArgumentAfter("-zsimLobby") != null || ArgumentAfter("-zsimSoak") != null;

        private static string[]? args;

        /// <summary>
        /// The command line: the process's arguments, plus on Android the intent extra <c>unity</c>
        /// (<c>adb shell am start ... -e unity "-zsimDemoScript ..."</c>), split at spaces.
        /// Read once.
        /// </summary>
        public static string[] Args => args ??= ReadArgs();

        private static string[] ReadArgs()
        {
            string[] process = Environment.GetCommandLineArgs();
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using AndroidJavaObject intent = activity.Call<AndroidJavaObject>("getIntent");
                string? extra = intent.Call<string>("getStringExtra", "unity");
                if (!string.IsNullOrWhiteSpace(extra))
                {
                    string[] words = extra.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (Array.IndexOf(process, words[0]) < 0)
                    {
                        var merged = new string[process.Length + words.Length];
                        process.CopyTo(merged, 0);
                        words.CopyTo(merged, process.Length);
                        process = merged;
                    }

                    Debug.Log("[ZSim] command line from the intent: " + extra);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[ZSim] could not read the intent's command line: " + e.Message);
            }
#endif
            return process;
        }

        public static bool HasFlag(string flag)
        {
            foreach (string arg in Args)
            {
                if (string.Equals(arg, flag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        public static string? ArgumentAfter(string flag)
        {
            string[] all = Args;
            for (int i = 0; i < all.Length - 1; i++)
            {
                if (string.Equals(all[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return all[i + 1];
                }
            }

            return null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RouteFromCommandLine()
        {
            if (SceneManager.GetActiveScene().name != HomeScene)
            {
                return;
            }

            // -zsimRoute <id>: the route is chosen from the start, so Home's hero card shows it (captures).
            string? routeId = ArgumentAfter("-zsimRoute");
            if (routeId != null && AppRoutes.Catalog.TryGetDescriptor(routeId, out ZSim.Core.Routes.Library.RouteDescriptor? chosen))
            {
                RideSession.SelectedRoute = chosen;
            }
            else if (RideSession.SelectedRoute == null && !IsScripted
                     && AppRoutes.Catalog.TryGetDescriptor(DefaultRouteId, out ZSim.Core.Routes.Library.RouteDescriptor? horta))
            {
                // Home, RIDE and the split lobby start on a W1 route, not the 2 km demo fixture.
                // Scripted runs keep the fixture so their captures stay comparable.
                RideSession.SelectedRoute = horta;
            }

            string? tour = ArgumentAfter("-zsimUiTour");
            if (!string.IsNullOrEmpty(tour))
            {
                ZSimRuntime.Log.Info("App", "UI tour into " + tour);
                UiTour.Start(tour);
                return;
            }

            // -zsimSoak <dir>: the long-session soak (menus and rides in a loop, memory and frame times per loop).
            string? soak = ArgumentAfter("-zsimSoak");
            if (!string.IsNullOrEmpty(soak))
            {
                SoakRun.Start(soak);
                return;
            }

            // -zsimLobby <seconds>: the split-screen lobby on its own for that long (it connects to the bikes it hears), then a picture and quit.
            string? lobby = ArgumentAfter("-zsimLobby");
            if (lobby != null && float.TryParse(lobby, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float lobbySeconds))
            {
                ZSimRuntime.Log.Info("App", "split-screen lobby for " + lobbySeconds + " s");
                Split.SplitLobby.Open().RunScripted(lobbySeconds, ArgumentAfter("-zsimShots"));
                return;
            }

            string? scene = ArgumentAfter("-zsimScene");
            if (scene == null && HasFlag("-zsimDemoScript") && ArgumentAfter("-zsimMenuShots") == null)
            {
                scene = DemoRideScene;
            }

            if (scene == null)
            {
                return;
            }

            ZSimRuntime.Log.Info("App", "command line routes to scene " + scene);
            if (scene == DemoRideScene)
            {
                DeviceManager.Instance.UseDemoBike();
            }

            SceneManager.LoadScene(scene);
        }
    }
}
