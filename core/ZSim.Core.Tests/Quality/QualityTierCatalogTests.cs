#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Quality;

namespace ZSim.Core.Tests.Quality
{
    [TestFixture]
    public class QualityTierCatalogTests
    {
        [Test]
        public void TheCatalogHoldsTheFourTiersLowestFirst()
        {
            Assert.That(QualityTierCatalog.All.Select(t => t.Tier), Is.EqualTo(new[] { QualityTier.Low, QualityTier.Medium, QualityTier.High, QualityTier.Ultra }));
            foreach (QualityTier tier in Enum.GetValues(typeof(QualityTier)))
            {
                Assert.That(QualityTierCatalog.Get(tier).Tier, Is.EqualTo(tier), tier.ToString());
            }

            Assert.Throws<ArgumentOutOfRangeException>(() => QualityTierCatalog.Get((QualityTier)4));
        }

        [Test]
        public void TheValuesOfRecordMatchTheBudgetTable()
        {
            QualityTierSettings ultra = QualityTierCatalog.Ultra;
            QualityTierSettings high = QualityTierCatalog.High;
            QualityTierSettings medium = QualityTierCatalog.Medium;
            QualityTierSettings low = QualityTierCatalog.Low;

            Assert.Multiple(() =>
            {
                Assert.That((ultra.ShadowCascades, ultra.ShadowResolution, ultra.ShadowDistanceM), Is.EqualTo((4, 4096, 150f)), "Ultra shadows");
                Assert.That((high.ShadowCascades, high.ShadowResolution, high.ShadowDistanceM), Is.EqualTo((4, 2048, 100f)), "High shadows");
                Assert.That((medium.ShadowCascades, medium.ShadowResolution, medium.ShadowDistanceM), Is.EqualTo((2, 1024, 50f)), "Medium shadows");
                Assert.That((low.ShadowCascades, low.ShadowResolution, low.ShadowDistanceM), Is.EqualTo((1, 512, 30f)), "Low shadows");

                Assert.That((ultra.DrawDistanceM, ultra.VegetationDensity), Is.EqualTo((3000f, 1f)), "Ultra distance");
                Assert.That((high.DrawDistanceM, high.VegetationDensity), Is.EqualTo((2000f, 0.8f)), "High distance");
                Assert.That((medium.DrawDistanceM, medium.VegetationDensity), Is.EqualTo((1200f, 0.5f)), "Medium distance");
                Assert.That((low.DrawDistanceM, low.VegetationDensity), Is.EqualTo((800f, 0.25f)), "Low distance");

                Assert.That(QualityTierCatalog.All.Select(t => t.VisibleNpcCrowd), Is.EqualTo(new[] { 8, 15, 40, 60 }), "crowd");
                Assert.That(QualityTierCatalog.All.Select(t => t.TargetFps), Is.EqualTo(new[] { 30, 30, 60, 60 }), "target fps");

                Assert.That(ultra.SpatialTemporalUpscaling, Is.True, "STP from 67 % on Ultra");
                Assert.That(ultra.MinRenderScale, Is.EqualTo(0.67f).Within(1e-6));
                Assert.That((high.MinRenderScale, high.MaxRenderScale), Is.EqualTo((0.8f, 1f)), "High dynamic 80-100 %");
                Assert.That((medium.MinRenderScale, medium.MaxRenderScale), Is.EqualTo((0.6f, 0.85f)), "Medium dynamic 60-85 %");
                Assert.That((low.MinRenderScale, low.MaxRenderScale), Is.EqualTo((0.5f, 0.7f)), "Low 50-70 %");

                Assert.That((ultra.ScreenSpaceAmbientOcclusion, ultra.ScreenSpaceReflections, ultra.Volumetrics), Is.EqualTo((true, true, VolumetricsLevel.On)), "Ultra effects");
                Assert.That((high.ScreenSpaceAmbientOcclusion, high.ScreenSpaceReflections, high.Volumetrics), Is.EqualTo((true, false, VolumetricsLevel.Low)), "High effects");
                Assert.That(medium.ScreenSpaceAmbientOcclusion || medium.ScreenSpaceReflections || medium.Volumetrics != VolumetricsLevel.Off, Is.False, "Medium effects off");
                Assert.That(low.ScreenSpaceAmbientOcclusion || low.ScreenSpaceReflections || low.Volumetrics != VolumetricsLevel.Off, Is.False, "Low effects off");

                Assert.That(QualityTierCatalog.All.Select(t => t.PostProcessing), Is.EqualTo(new[] { PostProcessingLevel.Grading, PostProcessingLevel.BloomAndGrading, PostProcessingLevel.FullWithoutDepthOfField, PostProcessingLevel.Full }), "post-processing");
                Assert.That(QualityTierCatalog.All.Select(t => t.Water), Is.EqualTo(new[] { WaterLevel.Flat, WaterLevel.FlatAnimated, WaterLevel.FoamAndRefraction, WaterLevel.ReflectionsFoamAndRefraction }), "water");
            });
        }

        [Test]
        public void EveryBudgetGrowsWithTheTier()
        {
            QualityTierSettings[] tiers = QualityTierCatalog.All;
            for (int i = 1; i < tiers.Length; i++)
            {
                QualityTierSettings lower = tiers[i - 1];
                QualityTierSettings higher = tiers[i];
                Assert.Multiple(() =>
                {
                    Assert.That(higher.ShadowCascades, Is.GreaterThanOrEqualTo(lower.ShadowCascades), higher.Tier + " cascades");
                    Assert.That(higher.ShadowResolution, Is.GreaterThan(lower.ShadowResolution), higher.Tier + " shadow resolution");
                    Assert.That(higher.ShadowDistanceM, Is.GreaterThan(lower.ShadowDistanceM), higher.Tier + " shadow distance");
                    Assert.That(higher.DrawDistanceM, Is.GreaterThan(lower.DrawDistanceM), higher.Tier + " draw distance");
                    Assert.That(higher.VegetationDensity, Is.GreaterThan(lower.VegetationDensity), higher.Tier + " vegetation");
                    Assert.That(higher.VisibleNpcCrowd, Is.GreaterThan(lower.VisibleNpcCrowd), higher.Tier + " crowd");
                    Assert.That(higher.MaxRenderScale, Is.GreaterThanOrEqualTo(lower.MaxRenderScale), higher.Tier + " render scale");
                    Assert.That(higher.TargetFps, Is.GreaterThanOrEqualTo(lower.TargetFps), higher.Tier + " target fps");
                    Assert.That(higher.FrameBudgetMs, Is.LessThanOrEqualTo(lower.FrameBudgetMs), higher.Tier + " frame budget");
                });
            }
        }

        [Test]
        public void SteppingDownStopsAtLowAndSteppingUpAtUltra()
        {
            Assert.Multiple(() =>
            {
                Assert.That(QualityTier.Ultra.StepDown(), Is.EqualTo(QualityTier.High));
                Assert.That(QualityTier.High.StepDown(), Is.EqualTo(QualityTier.Medium));
                Assert.That(QualityTier.Medium.StepDown(), Is.EqualTo(QualityTier.Low));
                Assert.That(QualityTier.Low.StepDown(), Is.EqualTo(QualityTier.Low));
                Assert.That(QualityTier.Low.StepUp(), Is.EqualTo(QualityTier.Medium));
                Assert.That(QualityTier.Ultra.StepUp(), Is.EqualTo(QualityTier.Ultra));
                Assert.That(QualityTierCatalog.Get(QualityTier.High).FrameBudgetMs, Is.EqualTo(1000f / 60f).Within(1e-4));
            });
        }
    }
}
