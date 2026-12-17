#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.RideSummary;

namespace ZSim.Core.Tests.RideSummary
{
    [TestFixture]
    public class RollingNormalizedPowerTests
    {
        [Test]
        public void EmptyIsZeroAndAConstantSeriesIsItsOwnNormalisedPower()
        {
            var rolling = new RollingNormalizedPower();
            Assert.That(rolling.NormalizedPowerW, Is.EqualTo(0));
            Assert.That(rolling.IntensityFactor(250), Is.EqualTo(0));

            for (int i = 0; i < 90; i++)
            {
                rolling.Add(200);
                Assert.That(rolling.NormalizedPowerW, Is.EqualTo(200).Within(1e-9), "after " + (i + 1) + " s");
            }

            Assert.That(rolling.SampleCount, Is.EqualTo(90));
            Assert.That(rolling.IntensityFactor(250), Is.EqualTo(0.8).Within(1e-9));
            Assert.That(rolling.IntensityFactor(0), Is.EqualTo(0), "no FTP, no intensity factor");
        }

        [Test]
        public void MatchesTheBatchRoutineAfterEverySample()
        {
            var random = new Random(42);
            var series = new int[200];
            var rolling = new RollingNormalizedPower();
            for (int i = 0; i < series.Length; i++)
            {
                series[i] = i % 7 == 0 ? 0 : random.Next(80, 420);
                rolling.Add(series[i]);
                double expected = PowerMetrics.NormalizedPower(new ReadOnlySpan<int>(series, 0, i + 1));
                Assert.That(rolling.NormalizedPowerW, Is.EqualTo(expected).Within(1e-9), "after sample " + (i + 1));
            }

            Assert.That(rolling.IntensityFactor(250), Is.EqualTo(PowerMetrics.IntensityFactor(rolling.NormalizedPowerW, 250)).Within(1e-12));
        }

        [Test]
        public void ResetStartsOver()
        {
            var rolling = new RollingNormalizedPower();
            for (int i = 0; i < 45; i++)
            {
                rolling.Add(300);
            }

            rolling.Reset();
            Assert.That(rolling.SampleCount, Is.EqualTo(0));
            Assert.That(rolling.NormalizedPowerW, Is.EqualTo(0));
            rolling.Add(100);
            Assert.That(rolling.NormalizedPowerW, Is.EqualTo(100));
        }
    }
}
