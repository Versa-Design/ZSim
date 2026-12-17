using NUnit.Framework;
using ZSim.Core.Quality;

namespace ZSim.Core.Tests.Quality
{
    public class AdaptiveRenderScaleTests
    {
        // Exact in binary: 32 and 16 frames make a whole second.
        private const float OnMs = 31.25f;
        private const float OverMs = 62.5f;

        private static int Feed(AdaptiveRenderScale adaptive, float frameMs, double seconds)
        {
            int changes = 0;
            int frames = (int)System.Math.Round(seconds * 1000.0 / frameMs);
            for (int i = 0; i < frames; i++)
            {
                if (adaptive.Add(frameMs))
                {
                    changes++;
                }
            }

            return changes;
        }

        private static AdaptiveRenderScale Started(float start = 0.62f, float floor = 0.5f)
        {
            var adaptive = new AdaptiveRenderScale();
            adaptive.Reset(30, start, floor);
            return adaptive;
        }

        [Test]
        public void OnBudgetKeepsTheScale()
        {
            AdaptiveRenderScale adaptive = Started();
            Assert.That(Feed(adaptive, OnMs, 120), Is.Zero);
            Assert.That(adaptive.Scale, Is.EqualTo(0.62f).Within(1e-4));
        }

        [Test]
        public void FiveSecondsOverBudgetStepDownOnce()
        {
            AdaptiveRenderScale adaptive = Started();
            Assert.That(Feed(adaptive, OverMs, 4.5), Is.Zero);
            Assert.That(Feed(adaptive, OverMs, 1.0), Is.EqualTo(1));
            Assert.That(adaptive.Scale, Is.EqualTo(0.52f).Within(1e-4));
        }

        [Test]
        public void ShortHitchesDoNotStepDown()
        {
            AdaptiveRenderScale adaptive = Started();
            for (int i = 0; i < 30; i++)
            {
                Feed(adaptive, OverMs, AdaptiveRenderScale.OverSeconds - 1);
                Feed(adaptive, OnMs, 1);
            }

            Assert.That(adaptive.Scale, Is.EqualTo(0.62f).Within(1e-4));
        }

        [Test]
        public void NeverBelowTheFloor()
        {
            AdaptiveRenderScale adaptive = Started();
            Feed(adaptive, 2f * OverMs, 60);
            Assert.That(adaptive.Scale, Is.EqualTo(0.5f).Within(1e-4));
        }

        [Test]
        public void ClimbsBackAfterSteadySecondsButNotAboveTheStart()
        {
            AdaptiveRenderScale adaptive = Started();
            Feed(adaptive, OverMs, 5);
            Assert.That(adaptive.Scale, Is.EqualTo(0.52f).Within(1e-4));
            Assert.That(Feed(adaptive, OnMs, AdaptiveRenderScale.ClimbSeconds - 1), Is.Zero);
            Assert.That(Feed(adaptive, OnMs, 1.5), Is.EqualTo(1));
            Assert.That(adaptive.Scale, Is.EqualTo(0.57f).Within(1e-4));
            Feed(adaptive, OnMs, 300);
            Assert.That(adaptive.Scale, Is.EqualTo(0.62f).Within(1e-4));
        }

        [Test]
        public void AClimbThatFailsDoublesTheNextWait()
        {
            AdaptiveRenderScale adaptive = Started();
            Feed(adaptive, OverMs, 5);
            Feed(adaptive, OnMs, AdaptiveRenderScale.ClimbSeconds + 0.5);
            Assert.That(adaptive.Scale, Is.EqualTo(0.57f).Within(1e-4));
            Feed(adaptive, OverMs, 5);
            Assert.That(adaptive.Scale, Is.EqualTo(0.47f).Within(1e-4).Or.EqualTo(0.5f).Within(1e-4));
            Assert.That(adaptive.ClimbWaitSeconds, Is.EqualTo(2 * AdaptiveRenderScale.ClimbSeconds));
        }

        [Test]
        public void TheFloorFollowsTheTier()
        {
            Assert.That(DeviceQuality.AdaptiveFloor(QualityTier.Medium, 0.62f), Is.EqualTo(0.5f).Within(1e-4));
            Assert.That(DeviceQuality.AdaptiveFloor(QualityTier.High, 1f), Is.EqualTo(0.7f).Within(1e-4));
            Assert.That(DeviceQuality.AdaptiveFloor(QualityTier.Low, 0.4f), Is.EqualTo(0.4f).Within(1e-4));
        }
    }
}
