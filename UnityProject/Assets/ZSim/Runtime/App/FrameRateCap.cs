#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZSim.Core.Quality;

namespace ZSim.Unity.App
{
    /// <summary>
    /// Applies <see cref="FrameRatePolicy"/> on every scene load: menus at 60 fps (30 on a phone on its
    /// battery), rides at the quality tier's target, no cap while a scripted measurement or batch run is going.
    /// </summary>
    public static class FrameRateCap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            QualityTierController.AnyTierChanged -= OnTierChanged;
            QualityTierController.AnyTierChanged += OnTierChanged;
        }

        // A tier picked in Settings, or applied by the scene's controller after the load, moves the ride's target with it.
        private static void OnTierChanged(QualityTier tier)
        {
            Apply(SceneManager.GetActiveScene().name);
        }

        // The first scene of a run is not reported through sceneLoaded to a handler added before it loads.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ApplyToFirstScene()
        {
            Apply(SceneManager.GetActiveScene().name);
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single)
            {
                Apply(scene.name);
            }
        }

        /// <summary>Sets <c>Application.targetFrameRate</c> for the scene named <paramref name="sceneName"/>.</summary>
        public static void Apply(string sceneName)
        {
            bool inRide = sceneName == AppFlow.DemoRideScene;
            bool measuring = AppFlow.IsScripted || Application.isBatchMode || sceneName == AppFlow.BenchmarkScene;
            bool phone = Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.IPhonePlayer;
            bool onBattery = SystemInfo.batteryStatus == BatteryStatus.Discharging;
            QualityTier tier = QualityTierController.Applied ?? QualityTierController.EffectiveTier();
            int fps = FrameRatePolicy.TargetFps(inRide, tier, phone, onBattery, measuring);
            int? hz = PaceDisplay(fps);
            if (fps == FrameRatePolicy.Uncapped && hz is int top && Application.platform == RuntimePlatform.Android)
            {
                // On Android -1 means 30 fps; a measurement asks for the panel's top rate instead.
                fps = top;
            }

            if (Application.targetFrameRate != fps)
            {
                Application.targetFrameRate = fps;
                ZSimRuntime.Log.Info("Quality", "frame cap " + (fps > 0 ? fps + " fps" : "off") + " (" + sceneName + ", tier " + tier
                    + (hz is int rate ? ", display " + rate + " Hz" : string.Empty) + ")");
            }
        }

        private static int requestedHz;

        /// <summary>
        /// On Android, asks for the display refresh rate that paces <paramref name="fps"/> evenly
        /// (<see cref="DeviceQuality.RefreshRateFor"/>): 60 Hz for 60 or 30 fps on a 144 Hz panel, instead of frames
        /// alternating between two and three refreshes. Returns the rate asked for; null elsewhere.
        /// </summary>
        private static int? PaceDisplay(int fps)
        {
            if (Application.platform != RuntimePlatform.Android)
            {
                return null;
            }

            var rates = new List<int>();
            foreach (Resolution mode in Screen.resolutions)
            {
                int hz = Mathf.RoundToInt((float)mode.refreshRateRatio.value);
                if (hz > 0 && !rates.Contains(hz))
                {
                    rates.Add(hz);
                }
            }

            int? chosen = DeviceQuality.RefreshRateFor(fps, rates);
            if (chosen is int want && want != requestedHz)
            {
                RefreshRate rate = default;
                foreach (Resolution mode in Screen.resolutions)
                {
                    if (Mathf.RoundToInt((float)mode.refreshRateRatio.value) == want)
                    {
                        rate = mode.refreshRateRatio;
                        break;
                    }
                }

                Screen.SetResolution(Screen.width, Screen.height, Screen.fullScreenMode, rate);
                requestedHz = want;
                ZSimRuntime.Log.Info("Quality", "display rate " + want + " Hz asked for " + fps + " fps (modes " + string.Join("/", rates)
                    + " Hz; was " + Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value) + " Hz)");
            }

            return chosen;
        }
    }
}
