#nullable enable
using UnityEngine;
using UnityEngine.SceneManagement;
using ZSim.Core.Quality;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The adaptive render scale of a ride on a phone or tablet (logic in <see cref="AdaptiveRenderScale"/>): the 3-D view's scale
    /// steps down by 0.1 while the 95th-percentile frame time
    /// stays over the tier's budget for 5 s, down to <see cref="DeviceQuality.AdaptiveFloor"/>, and climbs back slowly
    /// once steady; the menus and HUD keep the screen's resolution. It starts afresh at every ride and tier change. Off on
    /// a PC and in the editor; <c>-zsimOff adaptive</c> switches it off for one run.
    /// </summary>
    public sealed class AdaptiveResolution : MonoBehaviour
    {
        private const float SettleS = 3f;

        private readonly AdaptiveRenderScale adaptive = new AdaptiveRenderScale();
        private bool riding;
        private float settleUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!Application.isMobilePlatform || Application.isEditor || FeatureSwitches.Has("adaptive")
                || FindAnyObjectByType<AdaptiveResolution>() != null)
            {
                return;
            }

            var host = new GameObject("ZSim Adaptive Resolution");
            DontDestroyOnLoad(host);
            host.AddComponent<AdaptiveResolution>();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            QualityTierController.AnyTierChanged += OnTierChanged;
            Restart(SceneManager.GetActiveScene().name);
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            QualityTierController.AnyTierChanged -= OnTierChanged;
        }

        private void OnSceneLoaded(Scene loaded, LoadSceneMode mode)
        {
            if (mode == LoadSceneMode.Single)
            {
                Restart(loaded.name);
            }
        }

        private void OnTierChanged(QualityTier tier)
        {
            Restart(SceneManager.GetActiveScene().name);
        }

        private void Restart(string scene)
        {
            riding = scene == AppFlow.DemoRideScene;
            settleUntil = Time.unscaledTime + SettleS;
            QualityTier tier = QualityTierController.Applied ?? QualityTierController.EffectiveTier();
            float start = QualityTierController.CurrentRenderScale;
            adaptive.Reset(QualityTierCatalog.Get(tier).TargetFps, start, DeviceQuality.AdaptiveFloor(tier, start));
        }

        private void Update()
        {
            if (!riding)
            {
                return;
            }

            float ms = Time.unscaledDeltaTime * 1000f;
            // The world's build (behind the loading screen) and the first seconds after it are not the ride's frame times.
            if (LoadingScreen.Current != null || ms > 1000f)
            {
                settleUntil = Time.unscaledTime + SettleS;
                return;
            }

            if (Time.unscaledTime < settleUntil)
            {
                return;
            }

            float before = QualityTierController.CurrentRenderScale;
            if (adaptive.Add(ms))
            {
                QualityTierController.SetRenderScale(adaptive.Scale);
                ZSimRuntime.Log.Info("Quality", "adaptive render scale " + before.ToString("F2") + " -> " + adaptive.Scale.ToString("F2")
                    + " (p95 " + adaptive.LastP95Ms.ToString("F1") + " ms; next climb after " + adaptive.ClimbWaitSeconds + " steady s)");
            }
        }
    }
}
