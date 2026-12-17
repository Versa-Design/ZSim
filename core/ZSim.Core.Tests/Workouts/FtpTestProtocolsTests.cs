#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Workouts;

namespace ZSim.Core.Tests.Workouts
{
    /// <summary>The FTP test maths: 20-minute test (0.95 x best 20 min) and ramp test (+20 W per minute from 100 W, 0.75 x best minute).</summary>
    [TestFixture]
    public class FtpTestProtocolsTests
    {
        private static List<double> Constant(double watts, int seconds)
        {
            return Enumerable.Repeat(watts, seconds).ToList();
        }

        // ---- the 8-minute test ---------------------------------------------------------------------------------------

        [Test]
        public void TheEightMinuteFtpIsNinetyPercentOfTheAverageOfTheTwoEfforts()
        {
            // 10 min easy, 8 min at 300 W, 10 min easy, 8 min at 280 W, 5 min easy.
            var power = new List<double>();
            power.AddRange(Constant(120.0, 600));
            power.AddRange(Constant(300.0, 480));
            power.AddRange(Constant(110.0, 600));
            power.AddRange(Constant(280.0, 480));
            power.AddRange(Constant(100.0, 300));
            FtpTestResult result = FtpTestProtocols.Analyze(FtpTestKind.EightMinute, power);

            Assert.Multiple(() =>
            {
                Assert.That(result.IsValid, Is.True);
                Assert.That(result.Kind, Is.EqualTo(FtpTestKind.EightMinute));
                Assert.That(result.BestAveragePowerW, Is.EqualTo(290.0).Within(1e-9));
                Assert.That(result.FtpW, Is.EqualTo(261.0).Within(1e-9));
                Assert.That(result.WindowStartS, Is.EqualTo(600.0), "the first effort");
                Assert.That(result.WindowDurationS, Is.EqualTo(480.0));
                Assert.That(result.Factor, Is.EqualTo(0.90));
            });
        }

        [Test]
        public void TheTwoEightMinuteWindowsNeverOverlap()
        {
            // One long hard stretch of 12 minutes: the best single 8 minutes lies inside it, but two windows cannot share it.
            var power = new List<double>();
            power.AddRange(Constant(100.0, 600));
            power.AddRange(Constant(300.0, 720));
            power.AddRange(Constant(100.0, 600));
            FtpTestResult result = FtpTestProtocols.AnalyzeEightMinute(power);
            double brute = BruteForceBestPair(power, 480);

            Assert.Multiple(() =>
            {
                Assert.That(result.BestAveragePowerW, Is.LessThan(300.0), "the second window must reach outside the hard stretch");
                Assert.That(result.BestAveragePowerW, Is.EqualTo(brute).Within(1e-9));
            });
        }

        [Test]
        public void TheBestPairAgreesWithBruteForceOnARaggedRecording()
        {
            var random = new Random(8);
            List<double> power = Enumerable.Range(0, 1500).Select(_ => 100.0 + random.NextDouble() * 250.0).ToList();
            FtpTestResult result = FtpTestProtocols.AnalyzeEightMinute(power, 1.0);
            Assert.That(result.BestAveragePowerW, Is.EqualTo(BruteForceBestPair(power, 480)).Within(1e-6));
        }

        [Test]
        public void ARecordingTooShortForTwoEffortsIsNotAResult()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FtpTestProtocols.AnalyzeEightMinute(Constant(250.0, 959)).IsValid, Is.False);
                Assert.That(FtpTestProtocols.AnalyzeEightMinute(Constant(250.0, 960)).IsValid, Is.True);
                Assert.That(FtpTestProtocols.AnalyzeEightMinute(Constant(250.0, 960)).FtpW, Is.EqualTo(225.0).Within(1e-9));
            });
        }

        private static double BruteForceBestPair(IReadOnlyList<double> power, int window)
        {
            double best = double.NegativeInfinity;
            for (int a = 0; a + window <= power.Count; a++)
            {
                for (int b = a + window; b + window <= power.Count; b++)
                {
                    double sum = 0.0;
                    for (int i = 0; i < window; i++)
                    {
                        sum += power[a + i] + power[b + i];
                    }

                    best = Math.Max(best, sum / (2.0 * window));
                }
            }

            return best;
        }

        // ---- the 20-minute test --------------------------------------------------------------------------------------

        [Test]
        public void TheFtpIsNinetyFivePercentOfTheTwentyMinuteAverage()
        {
            FtpTestResult result = FtpTestProtocols.AnalyzeTwentyMinute(Constant(250.0, 1200));

            Assert.Multiple(() =>
            {
                Assert.That(result.IsValid, Is.True);
                Assert.That(result.Kind, Is.EqualTo(FtpTestKind.TwentyMinute));
                Assert.That(result.BestAveragePowerW, Is.EqualTo(250.0).Within(1e-9));
                Assert.That(result.FtpW, Is.EqualTo(237.5).Within(1e-9));
                Assert.That(result.RoundedFtpW, Is.EqualTo(238), "237.5 rounds up");
                Assert.That(result.WindowStartS, Is.EqualTo(0.0));
                Assert.That(result.WindowDurationS, Is.EqualTo(1200.0));
                Assert.That(result.Factor, Is.EqualTo(0.95));
                Assert.That(FtpTestProtocols.TwentyMinuteFactor, Is.EqualTo(0.95));
            });
        }

        [Test]
        public void TheBestTwentyMinutesAreFoundAnywhereInTheRecording()
        {
            // 10 minutes easy, 20 minutes at 300 W, 10 minutes easy.
            var power = Constant(100.0, 600);
            power.AddRange(Constant(300.0, 1200));
            power.AddRange(Constant(100.0, 600));

            FtpTestResult result = FtpTestProtocols.AnalyzeTwentyMinute(power);

            Assert.Multiple(() =>
            {
                Assert.That(result.BestAveragePowerW, Is.EqualTo(300.0).Within(1e-9));
                Assert.That(result.FtpW, Is.EqualTo(285.0).Within(1e-9));
                Assert.That(result.RoundedFtpW, Is.EqualTo(285));
                Assert.That(result.WindowStartS, Is.EqualTo(600.0));
            });
        }

        [Test]
        public void ThePacingOfTheEffortDoesNotMatterOnlyItsAverage()
        {
            // A fast start and a fade, 20 minutes averaging 270 W, inside a longer ride with a warm-up and an opening 5-minute effort.
            var power = Constant(150.0, 900);
            power.AddRange(Constant(330.0, 300));
            power.AddRange(Constant(120.0, 600));
            var effort = new List<double>();
            for (int i = 0; i < 1200; i++)
            {
                effort.Add(330.0 - (120.0 * i / 1199.0)); // 330 W down to 210 W: average 270 W
            }

            power.AddRange(effort);
            power.AddRange(Constant(100.0, 300));

            FtpTestResult result = FtpTestProtocols.AnalyzeTwentyMinute(power);

            Assert.Multiple(() =>
            {
                Assert.That(result.BestAveragePowerW, Is.EqualTo(270.0).Within(0.01));
                Assert.That(result.FtpW, Is.EqualTo(256.5).Within(0.01));
                Assert.That(result.WindowStartS, Is.EqualTo(1800.0));
            });
        }

        [Test]
        public void ARecordingShorterThanTheWindowIsNotAResult()
        {
            FtpTestResult tooShort = FtpTestProtocols.AnalyzeTwentyMinute(Constant(250.0, 1199));
            FtpTestResult justEnough = FtpTestProtocols.AnalyzeTwentyMinute(Constant(250.0, 1200));
            FtpTestResult empty = FtpTestProtocols.AnalyzeTwentyMinute(new List<double>());

            Assert.Multiple(() =>
            {
                Assert.That(tooShort.IsValid, Is.False);
                Assert.That(tooShort.FtpW, Is.EqualTo(0.0));
                Assert.That(tooShort.BestAveragePowerW, Is.EqualTo(0.0));
                Assert.That(tooShort.RoundedFtpW, Is.EqualTo(0));
                Assert.That(tooShort.Kind, Is.EqualTo(FtpTestKind.TwentyMinute));
                Assert.That(justEnough.IsValid, Is.True);
                Assert.That(empty.IsValid, Is.False);
            });
        }

        [Test]
        public void TheSampleIntervalScalesTheWindow()
        {
            // 2 Hz data: the 20-minute window is 2400 samples.
            var power = Enumerable.Repeat(200.0, 2400).ToList();
            FtpTestResult twoHertz = FtpTestProtocols.AnalyzeTwentyMinute(power, 0.5);
            FtpTestResult tooShort = FtpTestProtocols.AnalyzeTwentyMinute(Enumerable.Repeat(200.0, 2399).ToList(), 0.5);
            var slow = Enumerable.Repeat(200.0, 240).ToList();
            FtpTestResult fiveSeconds = FtpTestProtocols.AnalyzeTwentyMinute(slow, 5.0);

            Assert.Multiple(() =>
            {
                Assert.That(twoHertz.IsValid, Is.True);
                Assert.That(twoHertz.FtpW, Is.EqualTo(190.0).Within(1e-9));
                Assert.That(tooShort.IsValid, Is.False);
                Assert.That(fiveSeconds.IsValid, Is.True);
                Assert.That(fiveSeconds.FtpW, Is.EqualTo(190.0).Within(1e-9));
            });
        }

        [Test]
        public void MissingAndNegativeReadingsCountAsZeroWatts()
        {
            var power = Constant(300.0, 1200);
            power[10] = double.NaN;
            power[20] = -50.0;

            FtpTestResult result = FtpTestProtocols.AnalyzeTwentyMinute(power);

            Assert.That(result.BestAveragePowerW, Is.EqualTo((1198.0 * 300.0) / 1200.0).Within(1e-9));
        }

        [Test]
        public void TheFirstOfTwoEqualWindowsWins()
        {
            // A square wave: two equal 20-minute windows (a plateau of 1200 s at 200 W, 1200 s at 100 W, then the plateau again).
            var power = Constant(200.0, 1200);
            power.AddRange(Constant(100.0, 1200));
            power.AddRange(Constant(200.0, 1200));

            FtpTestResult result = FtpTestProtocols.AnalyzeTwentyMinute(power);

            Assert.That(result.WindowStartS, Is.EqualTo(0.0));
        }

        [Test]
        public void TheSlidingWindowAgreesWithBruteForce()
        {
            var random = new Random(21);
            for (int trial = 0; trial < 50; trial++)
            {
                int count = random.Next(30, 400);
                int window = random.Next(1, 30);
                List<double> power = Enumerable.Range(0, count).Select(_ => random.NextDouble() * 400.0).ToList();

                bool ok = FtpTestProtocols.TryBestAverage(power, 1.0, window, out double average, out double start);

                double bestSum = double.MinValue;
                int bestStart = 0;
                for (int s = 0; s + window <= count; s++)
                {
                    double sum = 0.0;
                    for (int i = s; i < s + window; i++)
                    {
                        sum += power[i];
                    }

                    if (sum > bestSum)
                    {
                        bestSum = sum;
                        bestStart = s;
                    }
                }

                Assert.That(ok, Is.True);
                Assert.That(average, Is.EqualTo(bestSum / window).Within(1e-9), "trial " + trial);
                Assert.That(start, Is.EqualTo((double)bestStart), "trial " + trial);
            }
        }

        // ---- the ramp test -------------------------------------------------------------------------------------------

        [Test]
        public void TheRampTargetsStartAtOneHundredWattsAndRiseTwentyEveryMinute()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FtpTestProtocols.RampStartW, Is.EqualTo(100.0));
                Assert.That(FtpTestProtocols.RampStepW, Is.EqualTo(20.0));
                Assert.That(FtpTestProtocols.RampStepS, Is.EqualTo(60.0));
                Assert.That(FtpTestProtocols.RampStepTargetW(0), Is.EqualTo(100.0));
                Assert.That(FtpTestProtocols.RampStepTargetW(1), Is.EqualTo(120.0));
                Assert.That(FtpTestProtocols.RampStepTargetW(5), Is.EqualTo(200.0));
                Assert.That(FtpTestProtocols.RampStepTargetW(25), Is.EqualTo(600.0));
                Assert.That(FtpTestProtocols.RampTargetAtW(0.0), Is.EqualTo(100.0));
                Assert.That(FtpTestProtocols.RampTargetAtW(59.9), Is.EqualTo(100.0));
                Assert.That(FtpTestProtocols.RampTargetAtW(60.0), Is.EqualTo(120.0));
                Assert.That(FtpTestProtocols.RampTargetAtW(125.0), Is.EqualTo(140.0));
                Assert.That(FtpTestProtocols.RampTargetAtW(-10.0), Is.EqualTo(100.0));
                Assert.That(FtpTestProtocols.RampTargetAtW(double.NaN), Is.EqualTo(100.0));
                Assert.Throws<ArgumentOutOfRangeException>(() => FtpTestProtocols.RampStepTargetW(-1));
            });
        }

        [Test]
        public void TheRampFtpIsSeventyFivePercentOfTheBestMinute()
        {
            // The rider holds every step up to 360 W (14 steps), then quits 30 s into the 380 W step.
            var power = new List<double>();
            for (int step = 0; step < 14; step++)
            {
                power.AddRange(Constant(FtpTestProtocols.RampStepTargetW(step), 60));
            }

            power.AddRange(Constant(380.0, 30));
            power.AddRange(Constant(80.0, 120));

            FtpTestResult result = FtpTestProtocols.AnalyzeRamp(power);

            // The best minute straddles the last two steps: 30 s at 360 W and 30 s at 380 W.
            Assert.Multiple(() =>
            {
                Assert.That(result.IsValid, Is.True);
                Assert.That(result.Kind, Is.EqualTo(FtpTestKind.Ramp));
                Assert.That(result.BestAveragePowerW, Is.EqualTo(370.0).Within(1e-9));
                Assert.That(result.FtpW, Is.EqualTo(277.5).Within(1e-9));
                Assert.That(result.RoundedFtpW, Is.EqualTo(278));
                Assert.That(result.WindowStartS, Is.EqualTo(810.0));
                Assert.That(result.WindowDurationS, Is.EqualTo(60.0));
                Assert.That(result.Factor, Is.EqualTo(0.75));
            });
        }

        [Test]
        public void ARiderWhoFinishesAStepAndStopsGetsThatStep()
        {
            var power = new List<double>();
            for (int step = 0; step < 10; step++)
            {
                power.AddRange(Constant(FtpTestProtocols.RampStepTargetW(step), 60));
            }

            power.AddRange(Constant(0.0, 60));

            FtpTestResult result = FtpTestProtocols.AnalyzeRamp(power);

            Assert.Multiple(() =>
            {
                Assert.That(result.BestAveragePowerW, Is.EqualTo(280.0).Within(1e-9), "step 10: 100 + 9 x 20");
                Assert.That(result.FtpW, Is.EqualTo(210.0).Within(1e-9));
                Assert.That(result.WindowStartS, Is.EqualTo(540.0));
            });
        }

        [Test]
        public void ARampRecordingShorterThanAMinuteIsNotAResult()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FtpTestProtocols.AnalyzeRamp(Constant(300.0, 59)).IsValid, Is.False);
                Assert.That(FtpTestProtocols.AnalyzeRamp(Constant(300.0, 60)).IsValid, Is.True);
            });
        }

        [Test]
        public void AnalyzeChoosesTheProtocolByKind()
        {
            var power = Constant(250.0, 1300);

            Assert.Multiple(() =>
            {
                Assert.That(FtpTestProtocols.Analyze(FtpTestKind.TwentyMinute, power).FtpW, Is.EqualTo(237.5).Within(1e-9));
                Assert.That(FtpTestProtocols.Analyze(FtpTestKind.Ramp, power).FtpW, Is.EqualTo(187.5).Within(1e-9));
                Assert.Throws<ArgumentOutOfRangeException>(() => FtpTestProtocols.Analyze(FtpTestKind.None, power));
            });
        }

        [Test]
        public void BadArgumentsAreRejected()
        {
            var power = Constant(250.0, 100);

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentNullException>(() => FtpTestProtocols.AnalyzeTwentyMinute(null!));
                Assert.Throws<ArgumentOutOfRangeException>(() => FtpTestProtocols.AnalyzeRamp(power, 0.0));
                Assert.Throws<ArgumentOutOfRangeException>(() => FtpTestProtocols.AnalyzeRamp(power, -1.0));
                Assert.Throws<ArgumentOutOfRangeException>(() => FtpTestProtocols.AnalyzeRamp(power, double.NaN));
                Assert.Throws<ArgumentOutOfRangeException>(() => FtpTestProtocols.TryBestAverage(power, 1.0, 0.0, out _, out _));
            });
        }

        // ---- the protocols in the library ----------------------------------------------------------------------------

        [Test]
        public void TheRampTestWorkoutFollowsTheProtocolTargets()
        {
            Workout workout = WorkoutLibrary.Get("ramp-test");
            var timeline = new WorkoutTimeline(workout);
            double firstStepStart = workout.Blocks[0].DurationS;

            Assert.Multiple(() =>
            {
                Assert.That(workout.TestProtocol, Is.EqualTo(FtpTestKind.Ramp));
                Assert.That(workout.UsesAbsolutePower, Is.True);
                for (int step = 0; step < 26; step++)
                {
                    double t = firstStepStart + (step * FtpTestProtocols.RampStepS) + 30.0;
                    Assert.That(timeline.TargetPowerW(t, 123.0), Is.EqualTo(FtpTestProtocols.RampStepTargetW(step)).Within(1e-9), "step " + step);
                    Assert.That(timeline.TargetPowerW(t, 450.0), Is.EqualTo(FtpTestProtocols.RampTargetAtW(t - firstStepStart)).Within(1e-9), "the same whatever the FTP, step " + step);
                }
            });
        }

        [Test]
        public void ARiderFollowingTheRampTestUntilFailureGetsTheExpectedFtp()
        {
            Workout workout = WorkoutLibrary.Get("ramp-test");
            var session = new WorkoutSession(workout, 250.0);
            var recorded = new List<double>();
            session.Start();

            // Ride the targets once a second and fail 20 s into the 340 W step (step index 12, which starts 12 minutes after the warm-up).
            double failAt = workout.Blocks[0].DurationS + (12 * 60.0) + 20.0;
            while (session.State == WorkoutSessionState.Running && session.ElapsedS < failAt)
            {
                recorded.Add(session.TargetPowerW ?? 0.0);
                session.Advance(1.0);
            }

            session.Stop();

            FtpTestResult result = FtpTestProtocols.Analyze(workout.TestProtocol, recorded);

            // The steps up to 320 W were completed; the best minute is the last one: 40 s at 320 W and 20 s at 340 W.
            double expectedBest = ((40.0 * 320.0) + (20.0 * 340.0)) / 60.0;
            Assert.Multiple(() =>
            {
                Assert.That(session.State, Is.EqualTo(WorkoutSessionState.Finished));
                Assert.That(recorded, Has.Count.EqualTo(1040));
                Assert.That(result.IsValid, Is.True);
                Assert.That(result.BestAveragePowerW, Is.EqualTo(expectedBest).Within(1e-9));
                Assert.That(result.FtpW, Is.EqualTo(0.75 * expectedBest).Within(1e-9));
                Assert.That(result.RoundedFtpW, Is.EqualTo(245));
            });
        }

        [Test]
        public void TheTwentyMinuteWorkoutEndsItsEffortWithTheTestBlock()
        {
            Workout workout = WorkoutLibrary.Get("ftp-test-20min");
            WorkoutBlock test = workout.Blocks.Single(b => b.Type == WorkoutBlockType.FreeRide);

            Assert.Multiple(() =>
            {
                Assert.That(workout.TestProtocol, Is.EqualTo(FtpTestKind.TwentyMinute));
                Assert.That(test.DurationS, Is.EqualTo(FtpTestProtocols.TwentyMinuteWindowS));
                Assert.That(test.Mode, Is.EqualTo(WorkoutControlMode.Sim));
                Assert.That(workout.Blocks.Last().Type, Is.EqualTo(WorkoutBlockType.Cooldown));
            });
        }
    }
}
