#nullable enable
using UnityEngine;
using ZSim.Core.Quality;

namespace ZSim.Unity
{
    /// <summary>
    /// The per-tier budget as a ScriptableObject, the same fields as
    /// <see cref="QualityTierSettings"/> (ScriptableObjects in Unity, JSON in the core tests).
    /// The four assets under Assets/ZSim/Settings/Quality are created from <see cref="QualityTierCatalog"/> by
    /// the ZSim > M0 Setup menu and are the editable copy; the catalog stays the values of record.
    /// </summary>
    [CreateAssetMenu(menuName = "ZSim/Quality Tier", fileName = "QualityTier")]
    public sealed class QualityTierAsset : ScriptableObject
    {
        [SerializeField] private QualityTier tier = QualityTier.High;
        [SerializeField, Range(0.25f, 1f)] private float minRenderScale = 1f;
        [SerializeField, Range(0.25f, 1f)] private float maxRenderScale = 1f;
        [SerializeField] private bool spatialTemporalUpscaling;
        [SerializeField, Range(1, 4)] private int shadowCascades = 4;
        [SerializeField] private int shadowResolution = 2048;
        [SerializeField, Min(0f)] private float shadowDistanceM = 100f;
        [SerializeField] private bool softShadows = true;
        [SerializeField, Min(0f)] private float drawDistanceM = 2000f;
        [SerializeField, Range(0f, 1f)] private float vegetationDensity = 1f;
        [SerializeField] private bool screenSpaceAmbientOcclusion;
        [SerializeField] private bool screenSpaceReflections;
        [SerializeField] private VolumetricsLevel volumetrics;
        [SerializeField] private PostProcessingLevel postProcessing = PostProcessingLevel.Full;
        [SerializeField] private WaterLevel water = WaterLevel.FoamAndRefraction;
        [SerializeField, Min(0)] private int visibleNpcCrowd = 40;
        [SerializeField, Min(1)] private int targetFps = 60;

        public QualityTier Tier => tier;

        public QualityTierSettings ToSettings()
        {
            return new QualityTierSettings(
                tier, minRenderScale, maxRenderScale, spatialTemporalUpscaling,
                shadowCascades, shadowResolution, shadowDistanceM, softShadows,
                drawDistanceM, vegetationDensity,
                screenSpaceAmbientOcclusion, screenSpaceReflections, volumetrics,
                postProcessing, water, visibleNpcCrowd, targetFps);
        }

        public void CopyFrom(in QualityTierSettings settings)
        {
            tier = settings.Tier;
            minRenderScale = settings.MinRenderScale;
            maxRenderScale = settings.MaxRenderScale;
            spatialTemporalUpscaling = settings.SpatialTemporalUpscaling;
            shadowCascades = settings.ShadowCascades;
            shadowResolution = settings.ShadowResolution;
            shadowDistanceM = settings.ShadowDistanceM;
            softShadows = settings.SoftShadows;
            drawDistanceM = settings.DrawDistanceM;
            vegetationDensity = settings.VegetationDensity;
            screenSpaceAmbientOcclusion = settings.ScreenSpaceAmbientOcclusion;
            screenSpaceReflections = settings.ScreenSpaceReflections;
            volumetrics = settings.Volumetrics;
            postProcessing = settings.PostProcessing;
            water = settings.Water;
            visibleNpcCrowd = settings.VisibleNpcCrowd;
            targetFps = settings.TargetFps;
        }
    }
}
