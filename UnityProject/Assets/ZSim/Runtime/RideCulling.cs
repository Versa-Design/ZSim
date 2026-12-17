#nullable enable
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using ZSim.Core.Quality;
using ZSim.Unity.Split;

namespace ZSim.Unity
{
    /// <summary>
    /// The ride cameras' distance culling and post anti-aliasing per tier. Unity does not save
    /// <c>Camera.layerCullDistances</c> in a scene, so they are set here, by code, when a ride loads and whenever the tier
    /// changes, on every camera of the ride (split panes included). Only the layers of single objects are culled: single
    /// trees at the tier's tree distance and single bushes, rocks and animals at its near distance
    /// (<see cref="DeviceQuality"/>); merged meshes (verges, rails, towns, walls) and the far crowns are drawn as before.
    /// </summary>
    public static class RideCulling
    {
        /// <summary>Layer of the single trees (<see cref="World.WorldContext.SingleTreeLayer"/>).</summary>
        public const int SingleTreeLayer = 10;

        /// <summary>Layer of the single small things (<see cref="World.WorldContext.SingleSmallLayer"/>).</summary>
        public const int SingleSmallLayer = 11;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            QualityTierController.AnyTierChanged -= OnTierChanged;
            QualityTierController.AnyTierChanged += OnTierChanged;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.name == App.AppFlow.DemoRideScene)
            {
                ApplyAll(QualityTierController.Applied ?? QualityTierController.EffectiveTier());
            }
        }

        private static void OnTierChanged(QualityTier tier)
        {
            if (SceneManager.GetActiveScene().name == App.AppFlow.DemoRideScene)
            {
                ApplyAll(tier);
            }
        }

        /// <summary>Applies the tier's culling and anti-aliasing to every camera that draws the world.</summary>
        public static void ApplyAll(QualityTier tier)
        {
            int count = 0;
            foreach (Camera camera in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (camera.targetTexture == null && (camera.cullingMask & (1 << SingleTreeLayer)) != 0)
                {
                    Apply(camera, tier);
                    FeatureSwitches.ApplyToCamera(camera);
                    count++;
                }
            }

            FeatureSwitches.ApplyToLights();
            SplitTrims trim = Trim(tier);
            ZSimRuntime.Log.Info("Quality", "ride culling for " + tier + " on " + count + " camera(s): single trees "
                + trim.TreeCullM + " m, single bushes and animals " + trim.NearCullM + " m, post AA "
                + DeviceQuality.Antialiasing(tier) + (trim.Trims ? ", split of " + Panes + " trimmed: " + trim : string.Empty));
        }

        /// <summary>The panes of the ride: the split screen's seats, else one.</summary>
        public static int Panes => LocalRide.IsActive ? LocalRide.Seats.Count : 1;

        /// <summary>What this ride draws on <paramref name="tier"/>: the tier's own, or a Low split's trims.</summary>
        public static SplitTrims Trim(QualityTier tier)
        {
            return DeviceQuality.SplitTrim(tier, Panes);
        }

        /// <summary>Applies the tier's culling and anti-aliasing to one camera.</summary>
        public static void Apply(Camera camera, QualityTier tier)
        {
            var distances = new float[32];
            SplitTrims trim = Trim(tier);
            distances[SingleTreeLayer] = trim.TreeCullM;
            distances[SingleSmallLayer] = trim.NearCullM;
            // URP measures along the view direction; spherical culling is only for the built-in renderer (it logs a warning).
            camera.layerCullDistances = distances;

            if (camera.TryGetComponent(out UniversalAdditionalCameraData data))
            {
                switch (DeviceQuality.Antialiasing(tier))
                {
                    case PostAntialiasing.Fxaa:
                        data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
                        break;
                    case PostAntialiasing.Smaa:
                        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                        break;
                    default:
                        data.antialiasing = AntialiasingMode.None;
                        break;
                }
            }
        }
    }
}
