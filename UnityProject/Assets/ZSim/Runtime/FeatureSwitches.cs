#nullable enable
using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZSim.Unity
{
    /// <summary>
    /// Test flag <c>-zsimOff a,b,…</c>: switches single features of the tier in use off for one run, to
    /// measure on a device what each one costs. Names: <c>ssao</c>, <c>msaa</c>, <c>hdr</c>, <c>depth</c> (no camera depth
    /// texture), <c>cascades</c> (2), <c>shadowres</c> (1024), <c>shadowdist</c> (50 m), <c>soft</c> (hard shadows),
    /// <c>shadows</c> (none), <c>post</c> (no post-processing), <c>density</c> (vegetation 0.5). Applied after every tier
    /// change; nothing is saved, and the editor is left alone (it would write the shared assets).
    /// </summary>
    public static class FeatureSwitches
    {
        private static string[]? off;

        /// <summary>The features switched off for this run (empty without the flag).</summary>
        public static string[] Off
        {
            get
            {
                if (off == null)
                {
                    string? asked = Application.isEditor ? null : App.AppFlow.ArgumentAfter("-zsimOff");
                    off = string.IsNullOrWhiteSpace(asked)
                        ? Array.Empty<string>()
                        : asked!.ToLowerInvariant().Split(new[] { ',', '+' }, StringSplitOptions.RemoveEmptyEntries);
                }

                return off;
            }
        }

        /// <summary>True when <paramref name="name"/> is switched off for this run.</summary>
        public static bool Has(string name) => Array.IndexOf(Off, name) >= 0;

        /// <summary>The vegetation density to build with.</summary>
        public static float Density(float tierDensity) => Has("density") ? Mathf.Min(tierDensity, 0.5f) : tierDensity;

        /// <summary>Applies the switches to the active pipeline asset; called after each tier change.</summary>
        public static void ApplyToPipeline()
        {
            if (Off.Length == 0 || !(QualitySettings.renderPipeline is UniversalRenderPipelineAsset asset))
            {
                return;
            }

            if (Has("msaa"))
            {
                asset.msaaSampleCount = 1;
            }

            if (Has("hdr"))
            {
                asset.supportsHDR = false;
            }

            if (Has("depth"))
            {
                asset.supportsCameraDepthTexture = false;
            }

            if (Has("cascades"))
            {
                asset.shadowCascadeCount = Mathf.Min(asset.shadowCascadeCount, 2);
            }

            if (Has("shadowres"))
            {
                asset.mainLightShadowmapResolution = Mathf.Min(asset.mainLightShadowmapResolution, 1024);
            }

            if (Has("shadowdist"))
            {
                asset.shadowDistance = Mathf.Min(asset.shadowDistance, 50f);
            }

            if (Has("ssao"))
            {
                foreach (ScriptableRendererData data in asset.rendererDataList)
                {
                    if (data == null)
                    {
                        continue;
                    }

                    foreach (ScriptableRendererFeature feature in data.rendererFeatures)
                    {
                        if (feature is ScreenSpaceAmbientOcclusion)
                        {
                            feature.SetActive(false);
                        }
                    }
                }
            }

            ZSimRuntime.Log.Info("Quality", "test switches off: " + string.Join(", ", Off));
        }

        /// <summary>Applies the switches to one ride camera.</summary>
        public static void ApplyToCamera(Camera camera)
        {
            if (Has("post") && camera.TryGetComponent(out UniversalAdditionalCameraData data))
            {
                data.renderPostProcessing = false;
            }
        }

        /// <summary>Applies the light switches to the scene's lights.</summary>
        public static void ApplyToLights()
        {
            if (!Has("soft") && !Has("shadows"))
            {
                return;
            }

            foreach (Light light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.shadows != LightShadows.None)
                {
                    light.shadows = Has("shadows") ? LightShadows.None : LightShadows.Hard;
                }
            }
        }
    }
}
