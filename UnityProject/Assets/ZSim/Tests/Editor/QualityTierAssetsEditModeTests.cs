#nullable enable
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using ZSim.Core.Quality;

namespace ZSim.Unity.Tests.Editor
{
    /// <summary>Edit-mode checks that the assets created by ZSim > M0 Setup match the core catalog.</summary>
    public class QualityTierAssetsEditModeTests
    {
        private const string Folder = "Assets/ZSim/Settings/Quality";

        [TestCase(QualityTier.Low)]
        [TestCase(QualityTier.Medium)]
        [TestCase(QualityTier.High)]
        [TestCase(QualityTier.Ultra)]
        public void TheTierAssetMatchesTheCatalog(QualityTier tier)
        {
            var asset = AssetDatabase.LoadAssetAtPath<QualityTierAsset>(Folder + "/" + tier + ".asset");
            Assert.That(asset, Is.Not.Null, "asset exists");
            QualityTierSettings expected = QualityTierCatalog.Get(tier);
            QualityTierSettings actual = asset!.ToSettings();
            Assert.That(actual.Tier, Is.EqualTo(expected.Tier));
            Assert.That(actual.ShadowCascades, Is.EqualTo(expected.ShadowCascades));
            Assert.That(actual.ShadowResolution, Is.EqualTo(expected.ShadowResolution));
            Assert.That(actual.ShadowDistanceM, Is.EqualTo(expected.ShadowDistanceM));
            Assert.That(actual.DrawDistanceM, Is.EqualTo(expected.DrawDistanceM));
            Assert.That(actual.VegetationDensity, Is.EqualTo(expected.VegetationDensity).Within(1e-6f));
            Assert.That(actual.VisibleNpcCrowd, Is.EqualTo(expected.VisibleNpcCrowd));
            Assert.That(actual.TargetFps, Is.EqualTo(expected.TargetFps));
            Assert.That(actual.MaxRenderScale, Is.EqualTo(expected.MaxRenderScale).Within(1e-6f));
        }

        [TestCase(QualityTier.Low)]
        [TestCase(QualityTier.Medium)]
        [TestCase(QualityTier.High)]
        [TestCase(QualityTier.Ultra)]
        public void ThePipelineAssetCarriesTheTierBudget(QualityTier tier)
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Folder + "/" + tier + "_RPAsset.asset");
            Assert.That(pipeline, Is.Not.Null, "pipeline asset exists");
            QualityTierSettings budget = QualityTierCatalog.Get(tier);
            Assert.That(pipeline!.shadowCascadeCount, Is.EqualTo(budget.ShadowCascades));
            Assert.That(pipeline.mainLightShadowmapResolution, Is.EqualTo(budget.ShadowResolution));
            Assert.That(pipeline.shadowDistance, Is.EqualTo(budget.ShadowDistanceM).Within(1e-3f));
            Assert.That(pipeline.supportsSoftShadows, Is.EqualTo(budget.SoftShadows));
            Assert.That(pipeline.renderScale, Is.EqualTo(budget.MaxRenderScale).Within(1e-6f));
        }

        [Test]
        public void TheQualityLevelsAreTheFourTiersWithNoExcludedPlatforms()
        {
            Assert.That(QualitySettings.names, Is.EqualTo(new[] { "Low", "Medium", "High", "Ultra" }));
            foreach (string platform in new[] { "Standalone", "Android", "iPhone" })
            {
                for (int level = 0; level < 4; level++)
                {
                    Assert.That(QualitySettings.IsPlatformIncluded(platform, level), Is.True, platform + " level " + level);
                }
            }
        }
    }
}
