#nullable enable
using NUnit.Framework;
using ZSim.Core.Quality;

namespace ZSim.Core.Tests.Quality
{
    [TestFixture]
    public class DeviceQualityTests
    {
        [TestCase(false, 16000, QualityTier.High, TestName = "A PC starts on High")]
        [TestCase(true, 7600, QualityTier.High, TestName = "An 8 GB tablet starts on High")]
        [TestCase(true, 5500, QualityTier.High, TestName = "A 6 GB phone (5.5 GB reported) starts on High")]
        [TestCase(true, 3700, QualityTier.Low, TestName = "A 4 GB phone starts on Low")]
        [TestCase(true, 0, QualityTier.High, TestName = "Unknown memory: High")]
        public void Default_tier(bool mobile, int memoryMb, QualityTier expected)
        {
            Assert.That(DeviceQuality.DefaultTier(mobile, memoryMb), Is.EqualTo(expected));
        }

        [TestCase(3)]
        [TestCase(4)]
        public void A_low_split_of_three_or_four_panes_is_trimmed(int panes)
        {
            SplitTrims trim = DeviceQuality.SplitTrim(QualityTier.Low, panes);
            Assert.Multiple(() =>
            {
                Assert.That(trim.Trims, Is.True);
                Assert.That(trim.TreeCullM, Is.EqualTo(200f), "trees 350 -> 200 m");
                Assert.That(trim.NearCullM, Is.EqualTo(90f), "bushes and animals 150 -> 90 m");
                Assert.That(trim.DensityFactor, Is.EqualTo(0.6f));
                Assert.That(trim.Crowd(QualityTierCatalog.Get(QualityTier.Low).VisibleNpcCrowd), Is.EqualTo(4), "NPC riders 8 -> 4");
                Assert.That(trim.Crowd(10), Is.EqualTo(5), "traffic halved");
                Assert.That(trim.Crowd(1), Is.EqualTo(1));
                Assert.That(trim.Crowd(0), Is.EqualTo(0));
            });
        }

        [TestCase(QualityTier.Low, 1)]
        [TestCase(QualityTier.Low, 2)]
        [TestCase(QualityTier.Medium, 4)]
        [TestCase(QualityTier.High, 3)]
        [TestCase(QualityTier.Ultra, 4)]
        public void Other_rides_keep_the_tier_as_it_is(QualityTier tier, int panes)
        {
            SplitTrims trim = DeviceQuality.SplitTrim(tier, panes);
            Assert.Multiple(() =>
            {
                Assert.That(trim.Trims, Is.False);
                Assert.That(trim.TreeCullM, Is.EqualTo(DeviceQuality.TreeCullM(tier)));
                Assert.That(trim.NearCullM, Is.EqualTo(DeviceQuality.NearCullM(tier)));
                Assert.That(trim.DensityFactor, Is.EqualTo(1f));
                Assert.That(trim.Crowd(QualityTierCatalog.Get(tier).VisibleNpcCrowd), Is.EqualTo(QualityTierCatalog.Get(tier).VisibleNpcCrowd));
            });
        }

        [TestCase(QualityTier.Medium, false, false)]
        [TestCase(QualityTier.High, false, true)]
        [TestCase(QualityTier.High, true, false)]
        [TestCase(QualityTier.Ultra, true, true)]
        public void Ambient_occlusion(QualityTier tier, bool mobile, bool expected)
        {
            Assert.That(DeviceQuality.AmbientOcclusion(tier, mobile), Is.EqualTo(expected));
        }

        [Test]
        public void The_tablet_renders_the_3d_view_under_each_tiers_cap()
        {
            // A 2880 x 1800 tablet.
            foreach (QualityTier tier in new[] { QualityTier.Low, QualityTier.Medium, QualityTier.High, QualityTier.Ultra })
            {
                float scale = DeviceQuality.RenderScale(tier, 1f, 2880, 1800, isMobile: true);
                double pixels = 2880 * scale * 1800 * scale;
                Assert.That(pixels, Is.LessThanOrEqualTo(DeviceQuality.PixelCap(tier) * 1.001), tier.ToString());
            }

            Assert.That(DeviceQuality.RenderScale(QualityTier.High, 1f, 2880, 1800, true), Is.EqualTo(0.667f).Within(0.002f), "High: 1920 x 1200");
        }

        [Test]
        public void The_cap_never_raises_the_tiers_own_scale_nor_drops_below_the_floor()
        {
            Assert.Multiple(() =>
            {
                Assert.That(DeviceQuality.RenderScale(QualityTier.Low, 0.7f, 1280, 720, true), Is.EqualTo(0.7f), "a small screen keeps the asset's scale");
                Assert.That(DeviceQuality.RenderScale(QualityTier.Low, 1f, 7680, 4320, true), Is.EqualTo(DeviceQuality.MinRenderScale), "floor");
            });
        }

        [Test]
        public void A_pc_keeps_the_assets_scale()
        {
            Assert.That(DeviceQuality.RenderScale(QualityTier.High, 1f, 3840, 2160, isMobile: false), Is.EqualTo(1f));
        }

        [Test]
        public void Cull_distances_grow_with_the_tier_and_trees_outlast_bushes()
        {
            QualityTier[] tiers = { QualityTier.Low, QualityTier.Medium, QualityTier.High, QualityTier.Ultra };
            for (int i = 0; i < tiers.Length; i++)
            {
                Assert.That(DeviceQuality.TreeCullM(tiers[i]), Is.GreaterThan(DeviceQuality.NearCullM(tiers[i])), tiers[i] + " trees beyond bushes");
                if (i > 0)
                {
                    Assert.That(DeviceQuality.NearCullM(tiers[i]), Is.GreaterThan(DeviceQuality.NearCullM(tiers[i - 1])));
                    Assert.That(DeviceQuality.TreeCullM(tiers[i]), Is.GreaterThan(DeviceQuality.TreeCullM(tiers[i - 1])));
                }
            }

            Assert.That(DeviceQuality.TreeCullM(QualityTier.Ultra), Is.LessThan(QualityTierCatalog.Ultra.DrawDistanceM), "inside the far plane");
        }

        [Test]
        public void Post_antialiasing_only_where_there_is_no_msaa_to_do_it()
        {
            Assert.Multiple(() =>
            {
                Assert.That(DeviceQuality.Antialiasing(QualityTier.Low), Is.EqualTo(PostAntialiasing.None));
                Assert.That(DeviceQuality.Antialiasing(QualityTier.Medium), Is.EqualTo(PostAntialiasing.Fxaa));
                Assert.That(DeviceQuality.Antialiasing(QualityTier.High), Is.EqualTo(PostAntialiasing.None));
                Assert.That(DeviceQuality.Antialiasing(QualityTier.Ultra), Is.EqualTo(PostAntialiasing.None));
            });
        }

        [TestCase(60, new[] { 30, 48, 50, 60, 90, 120, 144 }, 60, TestName = "60 fps on a 144 Hz tablet: 60 Hz")]
        [TestCase(30, new[] { 30, 48, 50, 60, 90, 120, 144 }, 60, TestName = "30 fps on a 144 Hz tablet: 60 Hz, never 30")]
        [TestCase(30, new[] { 90, 120, 144 }, 90, TestName = "30 fps without 60 Hz: 90 Hz")]
        [TestCase(60, new[] { 90, 144 }, 144, TestName = "No even mode: the highest")]
        [TestCase(-1, new[] { 60, 120, 144 }, 144, TestName = "No cap: the highest")]
        public void Refresh_rate_paces_the_target(int fps, int[] modes, int expected)
        {
            Assert.That(DeviceQuality.RefreshRateFor(fps, modes), Is.EqualTo(expected));
        }

        [Test]
        public void No_modes_no_rate()
        {
            Assert.That(DeviceQuality.RefreshRateFor(60, new int[0]), Is.Null);
        }
    }
}
