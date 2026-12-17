#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSim.Core.RideSummary;

namespace ZSim.Core.Tests.RideSummary
{
    [TestFixture]
    public class RideSummaryCalculatorTests
    {
        private static readonly DateTime Start = SyntheticRide.Start;

        private static RideSample At(int t, int power = 200, int cadence = 90, int? heartRate = 140, double speed = 10.0, double distance = 0.0, double altitude = 100.0, double grade = 0.0)
        {
            return new RideSample(Start.AddSeconds(t), power, cadence, heartRate, speed, distance, altitude, grade);
        }

        [Test]
        public void ConstantTwoHundredWattsForAnHourAtAnFtpOf250()
        {
            List<RideSample> ride = SyntheticRide.Constant(3600, 200);

            RideStatistics stats = RideSummaryCalculator.Compute(ride, 250);

            Assert.Multiple(() =>
            {
                Assert.That(stats.SampleCount, Is.EqualTo(3600));
                Assert.That(stats.AveragePowerW, Is.EqualTo(200.0));
                Assert.That(stats.MaxPowerW, Is.EqualTo(200));
                Assert.That(stats.NormalizedPowerW, Is.EqualTo(200.0).Within(1e-9));
                Assert.That(stats.IntensityFactor, Is.EqualTo(0.8).Within(1e-9));
                Assert.That(stats.TrainingStressScore, Is.EqualTo(64.0).Within(1e-9));
                Assert.That(stats.WorkKilojoules, Is.EqualTo(720.0).Within(1e-9));
                Assert.That(stats.TimeInZonesS, Is.EqualTo(new[] { 0, 0, 3600, 0, 0, 0, 0 }), "200 W is 80 % of FTP: zone 3, tempo");
            });
        }

        [Test]
        public void StatisticsOfARangeUseOnlyThatRange()
        {
            var ride = new List<RideSample>();
            for (int t = 0; t < 100; t++)
            {
                ride.Add(At(t, power: t < 50 ? 100 : 300));
            }

            RideStatistics first = RideSummaryCalculator.Compute(ride, 0, 50, 250);
            RideStatistics second = RideSummaryCalculator.Compute(ride, 50, 50, 250);

            Assert.Multiple(() =>
            {
                Assert.That(first.AveragePowerW, Is.EqualTo(100.0));
                Assert.That(first.MaxPowerW, Is.EqualTo(100));
                Assert.That(second.AveragePowerW, Is.EqualTo(300.0));
                Assert.That(second.NormalizedPowerW, Is.EqualTo(300.0).Within(1e-9), "the rolling average restarts at the range");
            });
        }

        [Test]
        public void DistanceOfConsecutiveRangesAddsUpToTheDistanceOfTheRide()
        {
            var ride = new List<RideSample>();
            for (int t = 0; t < 100; t++)
            {
                ride.Add(At(t, distance: 10.0 * t));
            }

            double lap1 = RideSummaryCalculator.Compute(ride, 0, 30, 0).DistanceM;
            double lap2 = RideSummaryCalculator.Compute(ride, 30, 30, 0).DistanceM;
            double lap3 = RideSummaryCalculator.Compute(ride, 60, 40, 0).DistanceM;
            double whole = RideSummaryCalculator.Compute(ride, 0).DistanceM;

            Assert.Multiple(() =>
            {
                Assert.That(lap1, Is.EqualTo(300.0), "ends where lap 2 starts");
                Assert.That(lap2, Is.EqualTo(300.0));
                Assert.That(lap3, Is.EqualTo(390.0), "the last lap ends at the last sample");
                Assert.That(lap1 + lap2 + lap3, Is.EqualTo(whole));
                Assert.That(whole, Is.EqualTo(990.0));
            });
        }

        [Test]
        public void AscentSumsThePositiveStepsAndTilesLikeDistance()
        {
            // Altitude climbs 1 m per second for 50 samples, then descends 1 m per second.
            var ride = new List<RideSample>();
            for (int t = 0; t < 100; t++)
            {
                ride.Add(At(t, altitude: t <= 49 ? t : 98 - t));
            }

            double lap1 = RideSummaryCalculator.Compute(ride, 0, 25, 0).AscentM;
            double lap2 = RideSummaryCalculator.Compute(ride, 25, 25, 0).AscentM;
            double lap3 = RideSummaryCalculator.Compute(ride, 50, 50, 0).AscentM;
            double whole = RideSummaryCalculator.Compute(ride, 0).AscentM;

            Assert.Multiple(() =>
            {
                Assert.That(whole, Is.EqualTo(49.0), "49 steps up");
                Assert.That(lap1, Is.EqualTo(25.0));
                Assert.That(lap2, Is.EqualTo(24.0), "the step into lap 3 goes down");
                Assert.That(lap3, Is.EqualTo(0.0));
                Assert.That(lap1 + lap2 + lap3, Is.EqualTo(whole));
            });
        }

        [Test]
        public void SmallUpAndDownStepsCountOnlyTheUpwardOnes()
        {
            var ride = new List<RideSample>
            {
                At(0, altitude: 100.0),
                At(1, altitude: 100.4),
                At(2, altitude: 100.1),
                At(3, altitude: 100.5),
                At(4, altitude: 100.5),
            };

            Assert.That(RideSummaryCalculator.Compute(ride, 0).AscentM, Is.EqualTo(0.4 + 0.4).Within(1e-9));
        }

        [Test]
        public void AverageCadenceCountsOnlyTheSecondsOfPedalling()
        {
            var ride = new List<RideSample> { At(0, cadence: 0), At(1, cadence: 80), At(2, cadence: 100), At(3, cadence: 0) };

            RideStatistics stats = RideSummaryCalculator.Compute(ride, 0);

            Assert.That(stats.AverageCadenceRpm, Is.EqualTo(90.0));
            Assert.That(stats.MaxCadenceRpm, Is.EqualTo(100));
        }

        [Test]
        public void ARideWithoutPedallingHasZeroCadence()
        {
            RideStatistics stats = RideSummaryCalculator.Compute(new List<RideSample> { At(0, cadence: 0), At(1, cadence: 0) }, 0);

            Assert.That(stats.AverageCadenceRpm, Is.EqualTo(0.0));
            Assert.That(stats.MaxCadenceRpm, Is.EqualTo(0));
        }

        [Test]
        public void HeartRateIsAveragedOverTheSecondsWithAReading()
        {
            var ride = new List<RideSample> { At(0, heartRate: null), At(1, heartRate: 120), At(2, heartRate: 0), At(3, heartRate: 160) };

            RideStatistics stats = RideSummaryCalculator.Compute(ride, 0);

            Assert.That(stats.AverageHeartRateBpm, Is.EqualTo(140.0));
            Assert.That(stats.MaxHeartRateBpm, Is.EqualTo(160));
        }

        [Test]
        public void WithoutAHeartRateSensorThereIsNoHeartRate()
        {
            var ride = new List<RideSample> { At(0, heartRate: null), At(1, heartRate: null) };

            RideStatistics stats = RideSummaryCalculator.Compute(ride, 0);

            Assert.That(stats.AverageHeartRateBpm, Is.Null);
            Assert.That(stats.MaxHeartRateBpm, Is.Null);
        }

        [Test]
        public void SpeedIsTheMeanAndTheMaximumOfTheSamples()
        {
            var ride = new List<RideSample> { At(0, speed: 6.0), At(1, speed: 9.0), At(2, speed: 12.0) };

            RideStatistics stats = RideSummaryCalculator.Compute(ride, 0);

            Assert.That(stats.AverageSpeedMps, Is.EqualTo(9.0));
            Assert.That(stats.MaxSpeedMps, Is.EqualTo(12.0));
        }

        [Test]
        public void WithoutAnFtpThereIsNoIntensityFactorTssOrZones()
        {
            RideStatistics stats = RideSummaryCalculator.Compute(SyntheticRide.Constant(60, 200), 0);

            Assert.Multiple(() =>
            {
                Assert.That(stats.IntensityFactor, Is.Null);
                Assert.That(stats.TrainingStressScore, Is.Null);
                Assert.That(stats.TimeInZonesS, Is.Null);
                Assert.That(stats.NormalizedPowerW, Is.EqualTo(200.0).Within(1e-9), "power metrics that do not need the FTP are still there");
            });
        }

        [Test]
        public void TimeInZonesFollowsTheSevenCogganZones()
        {
            // FTP 200: 10 s each of 100, 140, 170, 200, 230, 280 and 400 W.
            var ride = new List<RideSample>();
            int[] watts = { 100, 140, 170, 200, 230, 280, 400 };
            int t = 0;
            foreach (int w in watts)
            {
                for (int i = 0; i < 10; i++)
                {
                    ride.Add(At(t++, power: w));
                }
            }

            RideStatistics stats = RideSummaryCalculator.Compute(ride, 200);

            Assert.That(stats.TimeInZonesS, Is.EqualTo(new[] { 10, 10, 10, 10, 10, 10, 10 }));
        }

        [Test]
        public void TheBestEffortsOfARideAreThoseThatFit()
        {
            var ride = new List<RideSample>();
            for (int t = 0; t < 400; t++)
            {
                ride.Add(At(t, power: t >= 100 && t < 105 ? 900 : 200));
            }

            RideStatistics stats = RideSummaryCalculator.Compute(ride, 250);

            Assert.Multiple(() =>
            {
                Assert.That(stats.BestEfforts, Has.Count.EqualTo(3), "5 s, 1 min and 5 min; not 20 min");
                Assert.That(stats.BestEfforts[0].WindowSeconds, Is.EqualTo(5));
                Assert.That(stats.BestEfforts[0].AveragePowerW, Is.EqualTo(900.0));
                Assert.That(stats.BestEfforts[0].StartOffsetS, Is.EqualTo(100));
                Assert.That(stats.BestEfforts[1].WindowSeconds, Is.EqualTo(60));
                Assert.That(stats.BestEfforts[1].AveragePowerW, Is.EqualTo(((5 * 900) + (55 * 200)) / 60.0).Within(1e-9));
                Assert.That(stats.BestEfforts[2].WindowSeconds, Is.EqualTo(300));
            });
        }

        [Test]
        public void AnEmptyRangeHasNoStatistics()
        {
            RideStatistics stats = RideSummaryCalculator.Compute(new List<RideSample> { At(0) }, 0, 0, 250);

            Assert.That(stats.SampleCount, Is.EqualTo(0));
            Assert.That(stats.BestEfforts, Is.Empty);
        }

        [Test]
        public void AnInvalidRangeIsRefused()
        {
            var ride = new List<RideSample> { At(0), At(1), At(2) };

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => RideSummaryCalculator.Compute(ride, -1, 1, 250));
                Assert.Throws<ArgumentOutOfRangeException>(() => RideSummaryCalculator.Compute(ride, 0, 4, 250));
                Assert.Throws<ArgumentOutOfRangeException>(() => RideSummaryCalculator.Compute(ride, 2, 2, 250));
                Assert.Throws<ArgumentOutOfRangeException>(() => RideSummaryCalculator.Compute(ride, 0, -1, 250));
                Assert.Throws<ArgumentNullException>(() => RideSummaryCalculator.Compute(null!, 250));
            });
        }

        [Test]
        public void SummarizeReportsTheTimeOfTheRide()
        {
            RideSummaryDto summary = RideSummaryCalculator.Summarize(SyntheticRide.Constant(120, 200), 250, new List<RideSplit>(), new List<RideSplit>());

            Assert.Multiple(() =>
            {
                Assert.That(summary.SchemaVersion, Is.EqualTo(3));
                Assert.That(summary.StartTimeUtc, Is.EqualTo(Start));
                Assert.That(summary.StartTimeUtc.Kind, Is.EqualTo(DateTimeKind.Utc));
                Assert.That(summary.EndTimeUtc, Is.EqualTo(Start.AddSeconds(120)), "one second after the last sample");
                Assert.That(summary.ElapsedTimeS, Is.EqualTo(120));
                Assert.That(summary.TimerTimeS, Is.EqualTo(120));
                Assert.That(summary.FtpW, Is.EqualTo(250));
                Assert.That(summary.Laps, Is.Empty);
                Assert.That(summary.Segments, Is.Empty);
            });
        }

        [Test]
        public void AGapInTheTimestampsCountsTowardsTheElapsedTimeOnly()
        {
            var ride = new List<RideSample>();
            for (int t = 0; t < 10; t++)
            {
                ride.Add(At(t));
            }

            for (int t = 20; t < 30; t++)
            {
                ride.Add(At(t));
            }

            RideSummaryDto summary = RideSummaryCalculator.Summarize(ride, 250, new List<RideSplit>(), new List<RideSplit>());

            Assert.That(summary.ElapsedTimeS, Is.EqualTo(30));
            Assert.That(summary.TimerTimeS, Is.EqualTo(20));
        }

        [Test]
        public void SummarizeCarriesLapsAndSegmentsWithTheirOffsets()
        {
            List<RideSample> ride = SyntheticRide.Constant(100, 200);
            var laps = new List<RideSplit>
            {
                new RideSplit(0, 40, RideSplitKind.Lap),
                new RideSplit(40, 60, RideSplitKind.Interval, "Sweet spot"),
            };
            var segments = new List<RideSplit> { new RideSplit(70, 20, RideSplitKind.Segment, "Marina Sprint", "sprint_marina") };

            RideSummaryDto summary = RideSummaryCalculator.Summarize(ride, 250, laps, segments);

            Assert.Multiple(() =>
            {
                Assert.That(summary.Laps, Has.Count.EqualTo(2));
                Assert.That(summary.Laps[0].Index, Is.EqualTo(0));
                Assert.That(summary.Laps[0].Kind, Is.EqualTo(RideSplitKind.Lap));
                Assert.That(summary.Laps[0].StartOffsetS, Is.EqualTo(0));
                Assert.That(summary.Laps[0].TimerTimeS, Is.EqualTo(40));
                Assert.That(summary.Laps[0].DistanceM, Is.EqualTo(400.0), "40 samples at 10 m/s, up to the first sample of the next lap");
                Assert.That(summary.Laps[1].Name, Is.EqualTo("Sweet spot"));
                Assert.That(summary.Laps[1].StartOffsetS, Is.EqualTo(40));
                Assert.That(summary.Laps[1].DistanceM, Is.EqualTo(590.0), "to the last sample");
                Assert.That(summary.Laps[0].DistanceM + summary.Laps[1].DistanceM, Is.EqualTo(summary.DistanceM));

                Assert.That(summary.Segments, Has.Count.EqualTo(1));
                Assert.That(summary.Segments[0].Id, Is.EqualTo("sprint_marina"));
                Assert.That(summary.Segments[0].Name, Is.EqualTo("Marina Sprint"));
                Assert.That(summary.Segments[0].Kind, Is.EqualTo(RideSplitKind.Segment));
                Assert.That(summary.Segments[0].StartOffsetS, Is.EqualTo(70));
                Assert.That(summary.Segments[0].TimerTimeS, Is.EqualTo(20));
                Assert.That(summary.Segments[0].AveragePowerW, Is.EqualTo(200.0));
                Assert.That(summary.Segments[0].AverageSpeedMps, Is.EqualTo(10.0));
            });
        }

        [Test]
        public void SummarizeRefusesAnEmptyRideAndEmptySplits()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentException>(() => RideSummaryCalculator.Summarize(new List<RideSample>(), 250, new List<RideSplit>(), new List<RideSplit>()));
                Assert.Throws<ArgumentException>(() => RideSummaryCalculator.Summarize(
                    SyntheticRide.Constant(10, 200), 250, new List<RideSplit> { new RideSplit(0, 0, RideSplitKind.Lap) }, new List<RideSplit>()));
                Assert.Throws<ArgumentNullException>(() => RideSummaryCalculator.Summarize(null!, 250, new List<RideSplit>(), new List<RideSplit>()));
                Assert.Throws<ArgumentNullException>(() => RideSummaryCalculator.Summarize(SyntheticRide.Constant(10, 200), 250, null!, new List<RideSplit>()));
                Assert.Throws<ArgumentNullException>(() => RideSummaryCalculator.Summarize(SyntheticRide.Constant(10, 200), 250, new List<RideSplit>(), null!));
            });
        }
    }
}
