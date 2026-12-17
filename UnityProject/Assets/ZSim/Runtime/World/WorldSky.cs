#nullable enable
using UnityEngine;
using UnityEngine.Rendering;
using ZSim.Core.Routes.Library;

namespace ZSim.Unity.World
{
    /// <summary>
    /// Puts the generated sky in place of the scene's photographic one (first step): the sky material takes the direction of the
    /// scene's sun, the fog takes the horizon colour so
    /// distance fades into the sky, and the ambient light becomes a sky/horizon/ground gradient that
    /// does not depend on a baked environment. Colours are the golden-hour start values; the other times of day
    /// are further sets of the same properties.
    /// </summary>
    public static class WorldSky
    {
        public const string ShaderResource = "WorldSky";

        /// <summary>The sky shader's local keyword for the lighter clouds of Low and Medium.</summary>
        public const string LiteKeyword = "ZSIM_SKY_LITE";

        /// <summary>
        /// The sun's height above the horizon in the generated worlds, in degrees. The scene's sun follows the sunrise
        /// photograph's (2.9°), whose shadows are 20 times as long as their objects are high; at 30° they are 1.7 times.
        /// </summary>
        public const float SunElevationDeg = 30f;

        /// <summary>Applies the sky; false (and nothing changed) when the shader is not in the build.</summary>
        public static bool Apply(RouteWorldTheme theme)
        {
            Shader? shader = Resources.Load<Shader>(ShaderResource);
            if (shader == null || !shader.isSupported)
            {
                return false;
            }

            Light? sun = RenderSettings.sun;
            if (sun != null)
            {
                // Keep the sun's bearing, set its height; the sky below reads the new direction.
                Vector3 forward = sun.transform.forward;
                float bearing = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
                sun.transform.rotation = Quaternion.Euler(SunElevationDeg, bearing, 0f);
            }

            Vector3 toSun = sun != null ? -sun.transform.forward : new Vector3(0.3f, 0.35f, 0.88f).normalized;
            bool mountain = theme == RouteWorldTheme.Mountain;
            // Altitude: a deeper zenith and clearer horizon.
            Color zenith = mountain ? new Color(0.11f, 0.3f, 0.7f) : new Color(0.17f, 0.37f, 0.73f);
            Color horizon = mountain ? new Color(0.7f, 0.81f, 0.93f) : new Color(0.75f, 0.83f, 0.91f);
            var sky = new Material(shader) { name = "World Sky" };
            sky.SetColor("_Zenith", zenith);
            sky.SetColor("_Horizon", horizon);
            sky.SetVector("_SunDir", new Vector4(toSun.x, toSun.y, toSun.z, 0f));
            sky.SetFloat("_Coverage", mountain ? 0.4f : 0.45f);
            if (sun != null)
            {
                sky.SetColor("_SunColor", Color.Lerp(Color.white, sun.color, 0.7f));
            }

            // Three noise octaves instead of five for the clouds on Low and Medium.
            ZSim.Core.Quality.QualityTier tier = QualityTierController.Applied ?? QualityTierController.EffectiveTier();
            if (tier <= ZSim.Core.Quality.QualityTier.Medium)
            {
                sky.EnableKeyword(LiteKeyword);
            }

            RenderSettings.skybox = sky;
            RenderSettings.fogColor = Color.Lerp(horizon, Color.white, 0.08f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.68f, 0.74f, 0.88f);
            RenderSettings.ambientEquatorColor = new Color(0.7f, 0.71f, 0.72f);
            RenderSettings.ambientGroundColor = new Color(0.44f, 0.41f, 0.35f);
            return true;
        }
    }
}
