#nullable enable
using System;

namespace ZSim.Core.Quality
{
    public enum VolumetricsLevel
    {
        Off = 0,
        Low = 1,
        On = 2,
    }

    public enum PostProcessingLevel
    {
        /// <summary>Colour grading only.</summary>
        Grading = 0,

        /// <summary>Bloom and colour grading.</summary>
        BloomAndGrading = 1,

        /// <summary>Everything except depth of field.</summary>
        FullWithoutDepthOfField = 2,

        Full = 3,
    }

    public enum WaterLevel
    {
        Flat = 0,
        FlatAnimated = 1,
        FoamAndRefraction = 2,
        ReflectionsFoamAndRefraction = 3,
    }

    /// <summary>
    /// The per-tier budget, one row of its table. The Unity side keeps the same
    /// fields on a ScriptableObject and applies them to the render pipeline.
    /// </summary>
    public readonly struct QualityTierSettings
    {
        public QualityTierSettings(
            QualityTier tier,
            float minRenderScale,
            float maxRenderScale,
            bool spatialTemporalUpscaling,
            int shadowCascades,
            int shadowResolution,
            float shadowDistanceM,
            bool softShadows,
            float drawDistanceM,
            float vegetationDensity,
            bool screenSpaceAmbientOcclusion,
            bool screenSpaceReflections,
            VolumetricsLevel volumetrics,
            PostProcessingLevel postProcessing,
            WaterLevel water,
            int visibleNpcCrowd,
            int targetFps)
        {
            Tier = tier;
            MinRenderScale = minRenderScale;
            MaxRenderScale = maxRenderScale;
            SpatialTemporalUpscaling = spatialTemporalUpscaling;
            ShadowCascades = shadowCascades;
            ShadowResolution = shadowResolution;
            ShadowDistanceM = shadowDistanceM;
            SoftShadows = softShadows;
            DrawDistanceM = drawDistanceM;
            VegetationDensity = vegetationDensity;
            ScreenSpaceAmbientOcclusion = screenSpaceAmbientOcclusion;
            ScreenSpaceReflections = screenSpaceReflections;
            Volumetrics = volumetrics;
            PostProcessing = postProcessing;
            Water = water;
            VisibleNpcCrowd = visibleNpcCrowd;
            TargetFps = targetFps;
        }

        public QualityTier Tier { get; }

        /// <summary>Lower bound of the dynamic resolution scale (1 = native).</summary>
        public float MinRenderScale { get; }

        /// <summary>Upper bound of the dynamic resolution scale (1 = native).</summary>
        public float MaxRenderScale { get; }

        /// <summary>Spatial-Temporal Post-processing upscaling from the render scale to native (Ultra on PC).</summary>
        public bool SpatialTemporalUpscaling { get; }

        public int ShadowCascades { get; }

        /// <summary>Main light shadow map resolution in texels.</summary>
        public int ShadowResolution { get; }

        public float ShadowDistanceM { get; }

        public bool SoftShadows { get; }

        public float DrawDistanceM { get; }

        /// <summary>Fraction of the authored vegetation that is spawned (1 = all).</summary>
        public float VegetationDensity { get; }

        public bool ScreenSpaceAmbientOcclusion { get; }

        public bool ScreenSpaceReflections { get; }

        public VolumetricsLevel Volumetrics { get; }

        public PostProcessingLevel PostProcessing { get; }

        public WaterLevel Water { get; }

        /// <summary>Riders drawn around the player at once.</summary>
        public int VisibleNpcCrowd { get; }

        public int TargetFps { get; }

        /// <summary>Frame budget for <see cref="TargetFps"/>, in milliseconds.</summary>
        public float FrameBudgetMs => 1000f / TargetFps;
    }

    /// <summary>The values of record for the four tiers, highest tier first.</summary>
    public static class QualityTierCatalog
    {
        public static readonly QualityTierSettings Ultra = new QualityTierSettings(
            QualityTier.Ultra,
            minRenderScale: 0.67f, maxRenderScale: 1f, spatialTemporalUpscaling: true,
            shadowCascades: 4, shadowResolution: 4096, shadowDistanceM: 150f, softShadows: true,
            drawDistanceM: 3000f, vegetationDensity: 1f,
            screenSpaceAmbientOcclusion: true, screenSpaceReflections: true, volumetrics: VolumetricsLevel.On,
            postProcessing: PostProcessingLevel.Full, water: WaterLevel.ReflectionsFoamAndRefraction,
            visibleNpcCrowd: 60, targetFps: 60);

        public static readonly QualityTierSettings High = new QualityTierSettings(
            QualityTier.High,
            minRenderScale: 0.8f, maxRenderScale: 1f, spatialTemporalUpscaling: false,
            shadowCascades: 4, shadowResolution: 2048, shadowDistanceM: 100f, softShadows: true,
            drawDistanceM: 2000f, vegetationDensity: 0.8f,
            screenSpaceAmbientOcclusion: true, screenSpaceReflections: false, volumetrics: VolumetricsLevel.Low,
            postProcessing: PostProcessingLevel.FullWithoutDepthOfField, water: WaterLevel.FoamAndRefraction,
            visibleNpcCrowd: 40, targetFps: 60);

        public static readonly QualityTierSettings Medium = new QualityTierSettings(
            QualityTier.Medium,
            minRenderScale: 0.6f, maxRenderScale: 0.85f, spatialTemporalUpscaling: false,
            shadowCascades: 2, shadowResolution: 1024, shadowDistanceM: 50f, softShadows: false,
            drawDistanceM: 1200f, vegetationDensity: 0.5f,
            screenSpaceAmbientOcclusion: false, screenSpaceReflections: false, volumetrics: VolumetricsLevel.Off,
            postProcessing: PostProcessingLevel.BloomAndGrading, water: WaterLevel.FlatAnimated,
            visibleNpcCrowd: 15, targetFps: 30);

        public static readonly QualityTierSettings Low = new QualityTierSettings(
            QualityTier.Low,
            minRenderScale: 0.5f, maxRenderScale: 0.7f, spatialTemporalUpscaling: false,
            shadowCascades: 1, shadowResolution: 512, shadowDistanceM: 30f, softShadows: false,
            drawDistanceM: 800f, vegetationDensity: 0.25f,
            screenSpaceAmbientOcclusion: false, screenSpaceReflections: false, volumetrics: VolumetricsLevel.Off,
            postProcessing: PostProcessingLevel.Grading, water: WaterLevel.Flat,
            visibleNpcCrowd: 8, targetFps: 30);

        /// <summary>All four tiers, lowest first, indexed by <see cref="QualityTier"/>.</summary>
        public static readonly QualityTierSettings[] All = { Low, Medium, High, Ultra };

        public static QualityTierSettings Get(QualityTier tier)
        {
            int index = (int)tier;
            if (index < 0 || index >= All.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(tier), tier, "unknown quality tier");
            }

            return All[index];
        }
    }
}
