#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.RideSummary;

namespace ZSim.Core.Tests.RideSummary
{
    [TestFixture]
    public class PowerMetricsTests
    {
        private static int[] Repeat(int watts, int seconds)
        {
            var power = new int[seconds];
            for (int i = 0; i < seconds; i++)
            {
                power[i] = watts;
            }

            return power;
        }

        private static int[] Join(params int[][] parts)
        {
            var all = new System.Collections.Generic.List<int>();
            foreach (int[] part in parts)
            {
                all.AddRange(part);
            }

            return all.ToArray();
        }

        /// <summary>Normalised power written the long way (recompute each 30 s mean from scratch), as an oracle for the sliding sum.</summary>
        private static double NaiveNormalizedPower(int[] power)
        {
            if (power.Length < 30)
            {
                return Average(power);
            }

            double sum = 0;
            int windows = 0;
            for (int end = 29; end < power.Length; end++)
            {
                double mean = 0;
                for (int i = end - 29; i <= end; i++)
                {
                    mean += power[i];
                }

                mean /= 30.0;
                sum += Math.Pow(mean, 4);
                windows++;
            }

            return Math.Pow(sum / windows, 0.25);
        }

        private static double Average(int[] power)
        {
            double sum = 0;
            foreach (int p in power)
            {
                sum += p;
            }

            return sum / power.Length;
        }

        [Test]
        public void ConstantPowerHasNormalizedPowerEqualToThePower()
        {
            Assert.That(PowerMetrics.NormalizedPower(Repeat(200, 3600)), Is.EqualTo(200.0).Within(1e-9));
        }

        [Test]
        public void ThirtySecondsAtZeroThenThirtyAtFourHundredWatts()
        {
            // Windows end at second 30..60: k of the 30 samples are 400 W, k = 0..30, so the rolling mean is 400 k / 30.
            // The mean of (400 k / 30)^4 over k = 0..30 is (400 / 30)^4 * 5273999 / 31, and 5273999 / 31 = 170129 exactly.
            // NP = (40 / 3) * 170129^(1/4) = 270.7904375053606.
            int[] power = Join(Repeat(0, 30), Repeat(400, 30));

            Assert.That(PowerMetrics.NormalizedPower(power), Is.EqualTo(270.7904375053606).Within(1e-9));
        }

        [Test]
        public void ThirtySecondsAt100ThenThirtyAt300Watts()
        {
            int[] power = Join(Repeat(100, 30), Repeat(300, 30));

            Assert.That(PowerMetrics.NormalizedPower(power), Is.EqualTo(223.0694887793096).Within(1e-9));
        }

        [Test]
        public void VariablePowerIsHigherNormalizedThanAveraged()
        {
            int[] power = Join(Repeat(100, 600), Repeat(300, 600), Repeat(100, 600), Repeat(300, 600));

            Assert.That(PowerMetrics.AveragePower(power), Is.EqualTo(200.0).Within(1e-12));
            Assert.That(PowerMetrics.NormalizedPower(power), Is.GreaterThan(200.0));
        }

        [TestCase(30)]
        [TestCase(31)]
        [TestCase(59)]
        [TestCase(60)]
        [TestCase(61)]
        [TestCase(1000)]
        public void TheSlidingSumAgreesWithTheNaiveRollingMean(int seconds)
        {
            var power = new int[seconds];
            for (int i = 0; i < seconds; i++)
            {
                power[i] = 80 + ((i * 37) % 301) + (i % 7 == 0 ? 500 : 0);
            }

            Assert.That(PowerMetrics.NormalizedPower(power), Is.EqualTo(NaiveNormalizedPower(power)).Within(1e-6));
        }

        [Test]
        public void ASeriesShorterThanTheWindowReturnsItsAverage()
        {
            Assert.That(PowerMetrics.NormalizedPower(new[] { 100, 200, 300 }), Is.EqualTo(200.0));
            Assert.That(PowerMetrics.NormalizedPower(Repeat(250, 29)), Is.EqualTo(250.0));
        }

        [Test]
        public void ASeriesOfExactlyTheWindowHasOneRollingValue()
        {
            Assert.That(PowerMetrics.NormalizedPower(Repeat(250, 30)), Is.EqualTo(250.0).Within(1e-9));
        }

        [Test]
        public void AnEmptySeriesHasNoPower()
        {
            Assert.That(PowerMetrics.NormalizedPower(ReadOnlySpan<int>.Empty), Is.EqualTo(0.0));
            Assert.That(PowerMetrics.AveragePower(ReadOnlySpan<int>.Empty), Is.EqualTo(0.0));
            Assert.That(PowerMetrics.WorkKilojoules(ReadOnlySpan<int>.Empty), Is.EqualTo(0.0));
        }

        [Test]
        public void ZerosOfCoastingCountInTheAverageAndInTheNormalizedPower()
        {
            int[] pedalling = Repeat(200, 600);
            int[] withCoasting = Join(Repeat(200, 300), Repeat(0, 300));

            Assert.That(PowerMetrics.AveragePower(withCoasting), Is.EqualTo(100.0));
            Assert.That(PowerMetrics.NormalizedPower(withCoasting), Is.LessThan(PowerMetrics.NormalizedPower(pedalling)));
        }

        [Test]
        public void WorkIsTheSumOfWattSecondsInKilojoules()
        {
            Assert.That(PowerMetrics.WorkKilojoules(Repeat(200, 3600)), Is.EqualTo(720.0).Within(1e-9));
            Assert.That(PowerMetrics.WorkKilojoules(new[] { 100, 200, 300 }), Is.EqualTo(0.6).Within(1e-12));
        }

        [Test]
        public void IntensityFactorIsNormalizedPowerOverFtp()
        {
            Assert.That(PowerMetrics.IntensityFactor(200, 250), Is.EqualTo(0.8).Within(1e-12));
            Assert.That(PowerMetrics.IntensityFactor(250, 250), Is.EqualTo(1.0));
            Assert.That(PowerMetrics.IntensityFactor(300, 250), Is.EqualTo(1.2).Within(1e-12));
        }

        [Test]
        public void OneHourAtFtpIsOneHundredTss()
        {
            Assert.That(PowerMetrics.TrainingStressScore(3600, 250, 250), Is.EqualTo(100.0).Within(1e-9));
        }

        [Test]
        public void OneHourAt200WattsWithAnFtpOf250Is64Tss()
        {
            // (3600 * 200 * 0.8) / (250 * 3600) * 100 = 64
            Assert.That(PowerMetrics.TrainingStressScore(3600, 200, 250), Is.EqualTo(64.0).Within(1e-9));
        }

        [Test]
        public void HalfAnHourAt200WattsWithAnFtpOf250Is32Tss()
        {
            Assert.That(PowerMetrics.TrainingStressScore(1800, 200, 250), Is.EqualTo(32.0).Within(1e-9));
        }

        [Test]
        public void IntensityFactorAndTssNeedAPositiveFtp()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => PowerMetrics.IntensityFactor(200, 0));
                Assert.Throws<ArgumentOutOfRangeException>(() => PowerMetrics.IntensityFactor(200, -250));
                Assert.Throws<ArgumentOutOfRangeException>(() => PowerMetrics.TrainingStressScore(3600, 200, 0));
                Assert.Throws<ArgumentOutOfRangeException>(() => PowerMetrics.TrainingStressScore(3600, 200, double.NaN));
            });
        }

        [Test]
        public void BestEffortsFindTheHighestWindowWithItsStart()
        {
            int[] power = Repeat(150, 600);
            for (int i = 100; i < 105; i++)
            {
                power[i] = 1000;
            }

            for (int i = 200; i < 260; i++)
            {
                power[i] = 400;
            }

            BestEffort? fiveSeconds = PowerMetrics.FindBestEffort(power, 5);
            BestEffort? oneMinute = PowerMetrics.FindBestEffort(power, 60);
            BestEffort? fiveMinutes = PowerMetrics.FindBestEffort(power, 300);
            BestEffort? twentyMinutes = PowerMetrics.FindBestEffort(power, 1200);

            Assert.Multiple(() =>
            {
                Assert.That(fiveSeconds!.Value.AveragePowerW, Is.EqualTo(1000.0));
                Assert.That(fiveSeconds.Value.StartOffsetS, Is.EqualTo(100));
                Assert.That(fiveSeconds.Value.WindowSeconds, Is.EqualTo(5));
                Assert.That(oneMinute!.Value.AveragePowerW, Is.EqualTo(400.0));
                Assert.That(oneMinute.Value.StartOffsetS, Is.EqualTo(200));

                // 5 x 1000 + 60 x 400 + 235 x 150 = 64250 W over 300 s; the earliest of the equal windows wins.
                Assert.That(fiveMinutes!.Value.AveragePowerW, Is.EqualTo(64250.0 / 300.0).Within(1e-12));
                Assert.That(fiveMinutes.Value.StartOffsetS, Is.EqualTo(0));
                Assert.That(twentyMinutes, Is.Null, "the ride is shorter than 20 minutes");
            });
        }

        [Test]
        public void ABestEffortOfTheWholeSeriesIsItsAverage()
        {
            int[] power = { 100, 200, 300, 400 };

            BestEffort? effort = PowerMetrics.FindBestEffort(power, 4);

            Assert.That(effort!.Value.AveragePowerW, Is.EqualTo(250.0));
            Assert.That(effort.Value.StartOffsetS, Is.EqualTo(0));
        }

        [Test]
        public void ABestEffortWindowLongerThanTheSeriesIsNull()
        {
            Assert.That(PowerMetrics.FindBestEffort(new[] { 100, 200 }, 3), Is.Null);
            Assert.That(PowerMetrics.FindBestEffort(ReadOnlySpan<int>.Empty, 1), Is.Null);
        }

        [Test]
        public void ABestEffortWindowMustBePositive()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => PowerMetrics.FindBestEffort(new[] { 100 }, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => PowerMetrics.FindBestEffort(new[] { 100 }, -5));
        }

        [Test]
        public void TheStandardBestEffortsAreFiveSecondsOneFiveAndTwentyMinutes()
        {
            Assert.That(PowerMetrics.StandardBestEffortWindows, Is.EqualTo(new[] { 5, 60, 300, 1200 }));
        }
    }
}
