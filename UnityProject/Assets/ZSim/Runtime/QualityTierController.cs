#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using ZSim.Core.Quality;

namespace ZSim.Unity
{
    /// <summary>
    /// Switches between the four tiers. Each tier is a Unity quality level of the same name whose
    /// render pipeline asset carries the tier's URP budget (created by ZSim > M0 Setup); the auto-detection
    /// benchmark, dynamic resolution and the thermal step-down hook in here later.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-1000)]
    public sealed class QualityTierController : MonoBehaviour
    {
        /// <summary>
        /// The tier a scripted capture on a PC uses when none was chosen or asked for (-zsimTier), so the captures stay
        /// comparable with the earlier sets. A rider's run never uses it.
        /// </summary>
        [SerializeField] private QualityTier startTier = QualityTier.High;
        [SerializeField] private bool applyOnStart = true;

        /// <summary>PlayerPrefs key of the tier the rider chose in Settings; every scene starts on it.</summary>
        public const string ChosenTierKey = "zsim.quality.tier";

        public QualityTier CurrentTier { get; private set; }

        public event Action<QualityTier>? TierChanged;

        // Awake and first in the scene: the ride's world reads the tier's density while it is built.
        private void Awake()
        {
            if (applyOnStart)
            {
                Apply(EffectiveTier(startTier));
            }
        }

        /// <summary>Selects the quality level named after the tier; false (and a warning) when the project has no such level.</summary>
        public bool Apply(QualityTier tier)
        {
            string[] names = QualitySettings.names;
            int index = Array.IndexOf(names, tier.ToString());
            if (index < 0)
            {
                ZSimRuntime.Log.Warning("Quality", "no quality level named " + tier + "; levels: " + string.Join(", ", names));
                return false;
            }

            QualitySettings.SetQualityLevel(index, applyExpensiveChanges: true);
            CurrentTier = tier;
            float scale = ApplyRenderScale(tier);
            ApplyAmbientOcclusion(tier);
            FeatureSwitches.ApplyToPipeline();
            ZSimRuntime.Log.Info("Quality", "tier " + tier + " applied (quality level " + index + ", target "
                + QualityTierCatalog.Get(tier).TargetFps + " fps, render scale " + scale.ToString("F2") + " of " + Screen.width + "x" + Screen.height + ")");
            Applied = tier;
            TierChanged?.Invoke(tier);
            AnyTierChanged?.Invoke(tier);
            return true;
        }

        /// <summary>
        /// On a phone or tablet, switches the tier renderer's SSAO off where <see cref="DeviceQuality.AmbientOcclusion"/> says
        /// so (High). Only in a player: in the editor the change would be saved into the renderer asset.
        /// </summary>
        private static void ApplyAmbientOcclusion(QualityTier tier)
        {
            if (!Application.isMobilePlatform || Application.isEditor || !(QualitySettings.renderPipeline is UniversalRenderPipelineAsset asset))
            {
                return;
            }

            bool on = DeviceQuality.AmbientOcclusion(tier, isMobile: true);
            foreach (ScriptableRendererData data in asset.rendererDataList)
            {
                if (data == null)
                {
                    continue;
                }

                foreach (ScriptableRendererFeature feature in data.rendererFeatures)
                {
                    if (feature is ScreenSpaceAmbientOcclusion && feature.isActive != on)
                    {
                        feature.SetActive(on);
                        ZSimRuntime.Log.Info("Quality", "SSAO " + (on ? "on" : "off") + " for " + tier + " on this device");
                    }
                }
            }
        }

        /// <summary>The tier last applied in any scene (null before the first).</summary>
        public static QualityTier? Applied { get; private set; }

        /// <summary>Raised whenever any scene's controller applies a tier.</summary>
        public static event Action<QualityTier>? AnyTierChanged;

        /// <summary>
        /// The tier this run uses: -zsimTier for one run, else the rider's choice in Settings, else, on a PC in a scripted
        /// capture, <paramref name="scriptedFallback"/>, else the device's default (High; Low on a phone with little
        /// memory). Settings shows this same tier.
        /// </summary>
        public static QualityTier EffectiveTier(QualityTier? scriptedFallback = null)
        {
            string? asked = ZSim.Unity.App.AppFlow.ArgumentAfter("-zsimTier");
            if (asked != null && Enum.TryParse(asked, true, out QualityTier forced) && Enum.IsDefined(typeof(QualityTier), forced))
            {
                return forced;
            }

            if (StoredTier is QualityTier stored)
            {
                return stored;
            }

            if (scriptedFallback is QualityTier fallback && !Application.isMobilePlatform && ZSim.Unity.App.AppFlow.IsScripted)
            {
                return fallback;
            }

            return DeviceQuality.DefaultTier(Application.isMobilePlatform, SystemInfo.systemMemorySize);
        }

        private static readonly Dictionary<UniversalRenderPipelineAsset, float> AssetScales = new Dictionary<UniversalRenderPipelineAsset, float>();

        /// <summary>
        /// On a phone or tablet, lowers the tier asset's render scale so the 3-D view stays under the tier's pixel cap
        /// (<see cref="DeviceQuality.RenderScale"/>); the menus and HUD keep the screen's resolution. A PC (and the editor)
        /// keeps the asset untouched. Returns the scale in use.
        /// </summary>
        private static float ApplyRenderScale(QualityTier tier)
        {
            if (!(QualitySettings.renderPipeline is UniversalRenderPipelineAsset asset))
            {
                return 1f;
            }

            if (!Application.isMobilePlatform || Application.isEditor)
            {
                return asset.renderScale;
            }

            if (!AssetScales.TryGetValue(asset, out float own))
            {
                own = asset.renderScale;
                AssetScales[asset] = own;
            }

            asset.renderScale = DeviceQuality.RenderScale(tier, own, Screen.width, Screen.height, isMobile: true);
            return asset.renderScale;
        }

        /// <summary>
        /// Sets the 3-D view's render scale until the next tier change (the adaptive resolution);
        /// a phone or tablet only, like the pixel cap.
        /// </summary>
        public static void SetRenderScale(float scale)
        {
            if (Application.isMobilePlatform && !Application.isEditor && QualitySettings.renderPipeline is UniversalRenderPipelineAsset asset)
            {
                asset.renderScale = Mathf.Clamp(scale, DeviceQuality.MinRenderScale, 1f);
            }
        }

        /// <summary>The render scale in use, for the frame readout.</summary>
        public static float CurrentRenderScale => QualitySettings.renderPipeline is UniversalRenderPipelineAsset asset ? asset.renderScale : 1f;

        /// <summary>The tier chosen in Settings on this device, if any.</summary>
        public static QualityTier? StoredTier
        {
            get
            {
                int stored = PlayerPrefs.GetInt(ChosenTierKey, -1);
                return Enum.IsDefined(typeof(QualityTier), stored) ? (QualityTier)stored : (QualityTier?)null;
            }
        }

        /// <summary>The rider's choice in Settings: applied now and kept for every scene and the next start.</summary>
        public bool Choose(QualityTier tier)
        {
            if (!Apply(tier))
            {
                return false;
            }

            PlayerPrefs.SetInt(ChosenTierKey, (int)tier);
            PlayerPrefs.Save();
            return true;
        }

        public void StepDown()
        {
            Apply(CurrentTier.StepDown());
        }

        public void StepUp()
        {
            Apply(CurrentTier.StepUp());
        }
    }
}
