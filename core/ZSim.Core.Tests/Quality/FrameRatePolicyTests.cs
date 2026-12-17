#nullable enable
using NUnit.Framework;
using ZSim.Core.Quality;

namespace ZSim.Core.Tests.Quality
{
    [TestFixture]
    public class FrameRatePolicyTests
    {
        [TestCase(false, QualityTier.High, false, false, 60, TestName = "Menus on a PC: 60")]
        [TestCase(false, QualityTier.High, true, false, 60, TestName = "Menus on a charging phone: 60")]
        [TestCase(false, QualityTier.High, true, true, 30, TestName = "Menus on a phone on battery: 30")]
        [TestCase(false, QualityTier.High, false, true, 60, TestName = "Menus on a laptop on battery: 60")]
        [TestCase(true, QualityTier.Ultra, false, false, 60, TestName = "Ride: the Ultra target")]
        [TestCase(true, QualityTier.Medium, true, true, 30, TestName = "Ride: the Medium target")]
        [TestCase(true, QualityTier.Low, true, false, 30, TestName = "Ride: the Low target")]
        public void TheCapFollowsTheScreenTheTierAndThePower(bool inRide, QualityTier tier, bool phone, bool battery, int expected)
        {
            Assert.That(FrameRatePolicy.TargetFps(inRide, tier, phone, battery, measuring: false), Is.EqualTo(expected));
        }

        [Test]
        public void AScriptedMeasurementIsNeverCapped()
        {
            Assert.That(FrameRatePolicy.TargetFps(true, QualityTier.High, false, false, measuring: true), Is.EqualTo(FrameRatePolicy.Uncapped));
            Assert.That(FrameRatePolicy.TargetFps(false, QualityTier.Low, true, true, measuring: true), Is.EqualTo(FrameRatePolicy.Uncapped));
        }
    }
}
