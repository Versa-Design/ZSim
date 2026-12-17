#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Workouts;
using ZSim.Core.Workouts.Zwo;
using static ZSim.Core.Tests.Workouts.WorkoutTestSupport;

namespace ZSim.Core.Tests.Workouts
{
    /// <summary>The 34 built-in workouts (30 training sessions, three FTP tests, a free ride): what each one is, and that all of them are sound.</summary>
    [TestFixture]
    public class WorkoutLibraryTests
    {
        private static readonly (string Id, double DurationS)[] Expected =
        {
            ("tempo-intro-30", 1800.0),
            ("pyramid-40", 2400.0),
            ("endurance-60", 3600.0),
            ("sweet-spot-2x20", 4380.0),
            ("threshold-3x10", 4080.0),
            ("vo2max-5x3", 3120.0),
            ("sprints-6x15s", 3480.0),
            ("recovery-45", 2700.0),
            ("over-unders-3x12", 4080.0),
            ("endurance-45-cadence", 2700.0),
            ("endurance-90", 5400.0),
            ("long-steady-120", 7200.0),
            ("endurance-tempo-75", 4500.0),
            ("tempo-2x20", 4380.0),
            ("tempo-3x15", 4500.0),
            ("sweet-spot-3x10", 3600.0),
            ("sweet-spot-3x15", 4800.0),
            ("sweet-spot-progression", 4680.0),
            ("threshold-3x12", 4440.0),
            ("threshold-2x20", 4680.0),
            ("cruise-intervals-5x6", 3600.0),
            ("vo2max-5x4", 3720.0),
            ("vo2max-30-30", 2760.0),
            ("vo2max-40-20", 3240.0),
            ("vo2max-pyramid", 2880.0),
            ("anaerobic-8x1", 3300.0),
            ("sprint-ladder", 3310.0),
            ("recovery-30", 1800.0),
            ("openers-30", 1800.0),
            ("easy-cadence-40", 2400.0),
            ("ramp-test", 2160.0),
            ("ftp-test-20min", 3960.0),
            ("ftp-test-8min", 2820.0),
            ("free-ride-60", 3600.0),
        };

        [Test]
        public void TheLibraryHoldsTheThirtyFourWorkoutsInOrder()
        {
            Assert.Multiple(() =>
            {
                Assert.That(WorkoutLibrary.All, Has.Count.EqualTo(34));
                Assert.That(WorkoutLibrary.All.Select(w => w.Id), Is.EqualTo(Expected.Select(e => e.Id)));
                Assert.That(WorkoutLibrary.All.Select(w => w.TotalDurationS), Is.EqualTo(Expected.Select(e => e.DurationS)));
            });
        }

        [Test]
        public void EveryWorkoutIsDescribed()
        {
            foreach (Workout workout in WorkoutLibrary.All)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(workout.Name, Is.Not.Empty, workout.Id);
                    Assert.That(workout.Description, Is.Not.Empty, workout.Id);
                    Assert.That(workout.Author, Is.EqualTo("Zycle"), workout.Id);
                    Assert.That(workout.SportType, Is.EqualTo("bike"), workout.Id);
                    Assert.That(workout.Tags, Is.Not.Empty, workout.Id);
                    Assert.That(workout.Blocks, Is.Not.Empty, workout.Id);
                    Assert.That(workout.TotalDurationS, Is.InRange(30.0 * 60.0, 120.0 * 60.0), workout.Id);
                });
            }
        }

        [Test]
        public void IdsAndNamesAreUnique()
        {
            Assert.Multiple(() =>
            {
                Assert.That(WorkoutLibrary.All.Select(w => w.Id).Distinct().Count(), Is.EqualTo(34));
                Assert.That(WorkoutLibrary.All.Select(w => w.Name).Distinct().Count(), Is.EqualTo(34));
            });
        }

        [Test]
        public void WorkoutsCanBeLookedUpById()
        {
            Assert.Multiple(() =>
            {
                Assert.That(WorkoutLibrary.TryGet("vo2max-5x3", out Workout? found), Is.True);
                Assert.That(found!.Name, Is.EqualTo("VO2max 5x3"));
                Assert.That(WorkoutLibrary.Get("recovery-45").Name, Is.EqualTo("Recovery Spin 45"));
                Assert.That(WorkoutLibrary.TryGet("nothing", out Workout? missing), Is.False);
                Assert.That(missing, Is.Null);
                Assert.Throws<KeyNotFoundException>(() => WorkoutLibrary.Get("nothing"));
            });
        }

        // ---- what each one is ----------------------------------------------------------------------------------------

        [Test]
        public void EnduranceIsSixtyFivePercentForFortyMinutesBetweenWarmupAndCooldown()
        {
            Workout w = WorkoutLibrary.Get("endurance-60");
            WorkoutBlock main = w.Blocks.Single(b => b.Type == WorkoutBlockType.SteadyState);

            Assert.Multiple(() =>
            {
                Assert.That(w.Blocks.Select(b => b.Type), Is.EqualTo(new[] { WorkoutBlockType.Warmup, WorkoutBlockType.SteadyState, WorkoutBlockType.Cooldown }));
                Assert.That(main.DurationS, Is.EqualTo(2400.0));
                Assert.That(main.PowerStart, Is.EqualTo(F(0.65)));
                Assert.That(main.Cadence, Is.EqualTo(CadenceTarget.Range(85, 95)));
                Assert.That(main.TextEvents.Select(e => e.OffsetS), Is.EqualTo(new[] { 0.0, 1200.0 }));
            });
        }

        [Test]
        public void SweetSpotIsTwoTwentyMinuteBlocksAtNinetyPercent()
        {
            WorkoutBlock set = WorkoutLibrary.Get("sweet-spot-2x20").Blocks.Single(b => b.Type == WorkoutBlockType.IntervalsT);

            Assert.Multiple(() =>
            {
                Assert.That(set.Repeat, Is.EqualTo(2));
                Assert.That(set.OnDurationS, Is.EqualTo(1200.0));
                Assert.That(set.OnPower, Is.EqualTo(F(0.90)));
                Assert.That(set.OffDurationS, Is.EqualTo(300.0));
                Assert.That(set.OffPower, Is.EqualTo(F(0.55)));
            });
        }

        [Test]
        public void ThresholdIsThreeTenMinuteBlocksAtFtp()
        {
            WorkoutBlock set = WorkoutLibrary.Get("threshold-3x10").Blocks.Single(b => b.Type == WorkoutBlockType.IntervalsT);

            Assert.Multiple(() =>
            {
                Assert.That(set.Repeat, Is.EqualTo(3));
                Assert.That(set.OnDurationS, Is.EqualTo(600.0));
                Assert.That(set.OnPower, Is.EqualTo(F(1.00)));
                Assert.That(set.OffDurationS, Is.EqualTo(300.0));
            });
        }

        [Test]
        public void Vo2MaxIsFiveThreeMinuteEffortsAt115Percent()
        {
            WorkoutBlock set = WorkoutLibrary.Get("vo2max-5x3").Blocks.Single(b => b.Type == WorkoutBlockType.IntervalsT);

            Assert.Multiple(() =>
            {
                Assert.That(set.Repeat, Is.EqualTo(5));
                Assert.That(set.OnDurationS, Is.EqualTo(180.0));
                Assert.That(set.OnPower, Is.EqualTo(F(1.15)));
                Assert.That(set.OffDurationS, Is.EqualTo(180.0));
                Assert.That(set.OffPower, Is.EqualTo(F(0.50)));
                Assert.That(set.Cadence, Is.EqualTo(CadenceTarget.Range(95, 105)));
                Assert.That(set.OffCadence, Is.EqualTo(CadenceTarget.Range(80, 90)));
            });
        }

        [Test]
        public void SprintsAreSixFifteenSecondEffortsWithoutATarget()
        {
            Workout w = WorkoutLibrary.Get("sprints-6x15s");
            List<WorkoutBlock> sprints = w.Blocks.Where(b => b.Type == WorkoutBlockType.MaxEffort).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(sprints, Has.Count.EqualTo(6));
                Assert.That(sprints.Select(s => s.DurationS), Is.All.EqualTo(15.0));
                Assert.That(sprints, Has.All.Matches<WorkoutBlock>(s => !s.HasPowerTarget && s.Mode == WorkoutControlMode.Sim));
                Assert.That(sprints.SelectMany(s => s.TextEvents).Select(e => e.Message), Is.All.StartWith("Sprint!"));

                // After each sprint comes a recovery of 285 s, so a sprint starts every 5 minutes.
                for (int i = 0; i < w.Blocks.Count - 1; i++)
                {
                    if (w.Blocks[i].Type == WorkoutBlockType.MaxEffort)
                    {
                        Assert.That(w.Blocks[i + 1].Type, Is.EqualTo(WorkoutBlockType.SteadyState), "block " + (i + 1));
                        Assert.That(w.Blocks[i + 1].DurationS, Is.EqualTo(285.0), "block " + (i + 1));
                    }
                }
            });
        }

        [Test]
        public void RecoveryNeverAsksForMoreThanHalfOfFtp()
        {
            Workout w = WorkoutLibrary.Get("recovery-45");

            double highest = w.Blocks.SelectMany(b => new[] { b.PowerStart, b.PowerEnd }).Where(p => p.HasValue).Max(p => p!.Value.Value);

            Assert.That(highest, Is.EqualTo(0.50));
        }

        [Test]
        public void OverUndersAlternateNinetyTwoAndOneOhFivePercent()
        {
            Workout w = WorkoutLibrary.Get("over-unders-3x12");
            List<WorkoutBlock> steady = w.Blocks.Where(b => b.Type == WorkoutBlockType.SteadyState).ToList();
            List<WorkoutBlock> unders = steady.Where(b => b.PowerStart!.Value.Value == 0.92).ToList();
            List<WorkoutBlock> overs = steady.Where(b => b.PowerStart!.Value.Value == 1.05).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(unders, Has.Count.EqualTo(12));
                Assert.That(overs, Has.Count.EqualTo(12));
                Assert.That(unders.Select(b => b.DurationS), Is.All.EqualTo(120.0));
                Assert.That(overs.Select(b => b.DurationS), Is.All.EqualTo(60.0));
                Assert.That(steady.Count(b => b.DurationS == 300.0), Is.EqualTo(2), "two 5-minute recoveries between the three sets");

                // Each set is under, over, under, over ... : the blocks of a set alternate.
                int firstSetStart = w.Blocks.ToList().IndexOf(unders[0]);
                for (int i = 0; i < 24; i++)
                {
                    int index = firstSetStart + i + (i / 8);
                    Assert.That(w.Blocks[index].PowerStart!.Value.Value, Is.EqualTo(i % 2 == 0 ? 0.92 : 1.05), "step " + i);
                }
            });
        }

        [Test]
        public void TheRampTestStartsAt100WattsAndAddsTwentyEveryMinute()
        {
            Workout w = WorkoutLibrary.Get("ramp-test");
            List<WorkoutBlock> steps = w.Blocks.Where(b => b.Type == WorkoutBlockType.SteadyState).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(w.TestProtocol, Is.EqualTo(FtpTestKind.Ramp));
                Assert.That(steps, Has.Count.EqualTo(26));
                Assert.That(steps.Select(s => s.DurationS), Is.All.EqualTo(60.0));
                Assert.That(steps.Select(s => s.PowerStart!.Value.IsAbsolute), Is.All.True);
                Assert.That(steps.Select(s => s.PowerStart!.Value.Value), Is.EqualTo(Enumerable.Range(0, 26).Select(i => 100.0 + (20.0 * i))));
                Assert.That(w.Blocks[0].Type, Is.EqualTo(WorkoutBlockType.Warmup));
                Assert.That(w.Blocks[0].PowerEnd!.Value.Value, Is.EqualTo(100.0), "the warm-up arrives at the first step");
            });
        }

        [Test]
        public void TheTwentyMinuteTestIsWarmupOpenersBlowoutRecoveryAndTheEffort()
        {
            Workout w = WorkoutLibrary.Get("ftp-test-20min");

            Assert.Multiple(() =>
            {
                Assert.That(w.TestProtocol, Is.EqualTo(FtpTestKind.TwentyMinute));
                Assert.That(w.Blocks.Select(b => b.Type), Is.EqualTo(new[]
                {
                    WorkoutBlockType.Warmup,
                    WorkoutBlockType.IntervalsT,
                    WorkoutBlockType.SteadyState,
                    WorkoutBlockType.MaxEffort,
                    WorkoutBlockType.SteadyState,
                    WorkoutBlockType.FreeRide,
                    WorkoutBlockType.Cooldown,
                }));
                Assert.That(w.Blocks[3].DurationS, Is.EqualTo(300.0), "the 5-minute effort");
                Assert.That(w.Blocks[5].DurationS, Is.EqualTo(1200.0), "the 20-minute test");
                Assert.That(w.Blocks[1].Cadence, Is.EqualTo(CadenceTarget.Range(100, 110)), "fast pedalling openers");
            });
        }

        [Test]
        public void TheFreeRideIsOneBlockWithNoTarget()
        {
            Workout w = WorkoutLibrary.Get("free-ride-60");

            Assert.Multiple(() =>
            {
                Assert.That(w.Blocks.Single().Type, Is.EqualTo(WorkoutBlockType.FreeRide));
                Assert.That(w.Blocks.Single().DurationS, Is.EqualTo(3600.0));
                Assert.That(w.Blocks.Single().HasPowerTarget, Is.False);
            });
        }

        [Test]
        public void OnlyTheThreeTestsAreTestProtocols()
        {
            Assert.That(
                WorkoutLibrary.All.Where(w => w.TestProtocol != FtpTestKind.None).Select(w => (w.Id, w.TestProtocol)),
                Is.EquivalentTo(new[] { ("ramp-test", FtpTestKind.Ramp), ("ftp-test-20min", FtpTestKind.TwentyMinute), ("ftp-test-8min", FtpTestKind.EightMinute) }));
        }

        [Test]
        public void ThirtyTrainingSessionsSitOnSevenShelvesWithTheTestsAndTheFreeRideApart()
        {
            Assert.Multiple(() =>
            {
                Assert.That(WorkoutLibrary.InCategory(WorkoutCategory.Endurance), Has.Count.EqualTo(5));
                Assert.That(WorkoutLibrary.InCategory(WorkoutCategory.Tempo), Has.Count.EqualTo(4));
                Assert.That(WorkoutLibrary.InCategory(WorkoutCategory.SweetSpot), Has.Count.EqualTo(4));
                Assert.That(WorkoutLibrary.InCategory(WorkoutCategory.Threshold), Has.Count.EqualTo(5));
                Assert.That(WorkoutLibrary.InCategory(WorkoutCategory.Vo2Max), Has.Count.EqualTo(5));
                Assert.That(WorkoutLibrary.InCategory(WorkoutCategory.Sprint), Has.Count.EqualTo(3));
                Assert.That(WorkoutLibrary.InCategory(WorkoutCategory.Recovery), Has.Count.EqualTo(4));
                Assert.That(WorkoutLibrary.InCategory(WorkoutCategory.Tests).Select(w => w.Id), Is.EqualTo(new[] { "ramp-test", "ftp-test-20min", "ftp-test-8min" }));
                Assert.That(WorkoutLibrary.InCategory(WorkoutCategory.Other).Select(w => w.Id), Is.EqualTo(new[] { "free-ride-60" }));
                Assert.That(WorkoutLibrary.InCategory(WorkoutCategory.Imported), Is.Empty);
                Assert.That(WorkoutLibrary.Shelves.SelectMany(WorkoutLibrary.InCategory).Count(), Is.EqualTo(33), "every workout but the free ride is on a shelf");
                Assert.That(WorkoutLibrary.CategoryOf(new Workout("mine", "Mine", new[] { WorkoutBlock.SteadyState(600, PowerTarget.Fraction(0.6)) })), Is.EqualTo(WorkoutCategory.Other));
            });
        }

        [Test]
        public void TheEightMinuteTestIsTwoEffortsWithoutATargetTenMinutesApart()
        {
            Workout test = WorkoutLibrary.Get("ftp-test-8min");
            WorkoutBlock[] efforts = test.Blocks.Where(b => b.Type == WorkoutBlockType.FreeRide).ToArray();
            int first = test.Blocks.ToList().IndexOf(efforts[0]);
            Assert.Multiple(() =>
            {
                Assert.That(efforts, Has.Length.EqualTo(2));
                Assert.That(efforts.All(b => b.DurationS == 480.0 && !b.HasPowerTarget), Is.True);
                Assert.That(test.Blocks[first + 1].DurationS, Is.EqualTo(600.0), "10 minutes of recovery between the efforts");
                Assert.That(test.Blocks[first + 2], Is.SameAs(efforts[1]));
                Assert.That(test.Description, Does.Contain("90 %"));
            });
        }

        // ---- soundness of all of them --------------------------------------------------------------------------------

        [Test]
        public void EveryWorkoutSurvivesAWriteAndParseRoundTrip()
        {
            foreach (Workout workout in WorkoutLibrary.All)
            {
                string zwo = ZwoWriter.Write(workout, 250.0);

                Workout restored = ZwoParser.Parse(zwo, workout.Id);

                AssertSameWorkout(workout, restored, 250.0, workout.Id);
            }
        }

        [Test]
        public void TheLibraryFilesAreOrdinaryZwoFilesWithoutZSimExtensions()
        {
            foreach (Workout workout in WorkoutLibrary.All)
            {
                string zwo = ZwoWriter.Write(workout, 250.0);

                bool hasMaxEffort = workout.Blocks.Any(b => b.Type == WorkoutBlockType.MaxEffort);
                Assert.That(zwo.Contains("MaxEffort"), Is.EqualTo(hasMaxEffort), workout.Id);
                Assert.That(zwo.Contains("zsim_mode"), Is.False, workout.Id + ": the library needs no ZSim extension attribute");
                Assert.That(zwo.Contains("ftpOverride"), Is.False, workout.Id + ": written with the FTP, targets are fractions of it");
            }
        }

        [Test]
        public void TheRampTestCanBeWrittenWithoutAnFtpAsAFixedPowerWorkout()
        {
            Workout ramp = WorkoutLibrary.Get("ramp-test");

            string zwo = ZwoWriter.Write(ramp);
            Workout restored = ZwoParser.Parse(zwo, ramp.Id);

            Assert.Multiple(() =>
            {
                Assert.That(zwo, Does.Contain("<ftpOverride>100</ftpOverride>"));
                Assert.That(zwo, Does.Contain("Power=\"1\""), "100 W for the first step");
                Assert.That(zwo, Does.Contain("Power=\"6\""), "600 W for the last");
                AssertSameWorkout(ramp, restored, 150.0);
                AssertSameWorkout(ramp, restored, 350.0);
            });
        }

        [Test]
        public void TargetsStayWithinReasonableBounds()
        {
            foreach (Workout workout in WorkoutLibrary.All)
            {
                foreach (WorkoutBlock block in workout.Blocks)
                {
                    foreach (PowerTarget? power in new[] { block.PowerStart, block.PowerEnd, block.OnPower, block.OffPower })
                    {
                        if (!power.HasValue)
                        {
                            continue;
                        }

                        if (power.Value.IsAbsolute)
                        {
                            Assert.That(power.Value.Value, Is.InRange(40.0, 700.0), workout.Id);
                        }
                        else
                        {
                            // Up to 140 % of FTP: the anaerobic minutes; the 30/30s ask for 125 %.
                            Assert.That(power.Value.Value, Is.InRange(0.30, 1.40), workout.Id);
                        }
                    }
                }
            }
        }

        [Test]
        public void WorkoutsWithTextEventsHaveThemInsideTheirBlocks()
        {
            foreach (Workout workout in WorkoutLibrary.All)
            {
                foreach (WorkoutBlock block in workout.Blocks)
                {
                    Assert.That(block.TextEvents.All(e => e.OffsetS >= 0.0 && e.OffsetS <= block.DurationS), Is.True, workout.Id);
                    Assert.That(block.TextEvents.All(e => !string.IsNullOrWhiteSpace(e.Message)), Is.True, workout.Id);
                }
            }
        }

        [Test]
        public void TheTwoShortWorkoutsHaveTheTargetsTheirDescriptionsSay()
        {
            double ftp = 200.0;
            var tempo = new WorkoutTimeline(WorkoutLibrary.Get("tempo-intro-30"));
            var pyramid = new WorkoutTimeline(WorkoutLibrary.Get("pyramid-40"));

            // Tempo Intro: 6 min warm-up, then 3 x (4 min at 85 %, 2 min at 55 %), 6 min cool-down.
            // Pyramid: 10 min warm-up, then 3-minute steps 75-85-95-105-95-85-75 %, 9 min cool-down.
            Assert.Multiple(() =>
            {
                Assert.That(tempo.Intervals, Has.Count.EqualTo(8), "warm-up, 3 x (on + off), cool-down");
                Assert.That(tempo.TargetPowerW((6.0 * 60.0) + 1.0, ftp), Is.EqualTo(170.0).Within(1e-9));
                Assert.That(tempo.TargetPowerW((10.0 * 60.0) + 1.0, ftp), Is.EqualTo(110.0).Within(1e-9));
                Assert.That(tempo.TargetPowerW((18.0 * 60.0) + 1.0, ftp), Is.EqualTo(170.0).Within(1e-9), "third effort");
                Assert.That(pyramid.Intervals, Has.Count.EqualTo(9));
                Assert.That(pyramid.TargetPowerW((10.0 * 60.0) + 1.0, ftp), Is.EqualTo(150.0).Within(1e-9));
                Assert.That(pyramid.TargetPowerW((19.0 * 60.0) + 1.0, ftp), Is.EqualTo(210.0).Within(1e-9), "the top step");
                Assert.That(pyramid.TargetPowerW((28.0 * 60.0) + 1.0, ftp), Is.EqualTo(150.0).Within(1e-9), "last step");
            });
        }

        [Test]
        public void TheTargetsAtTheStartAreWhatTheDescriptionSays()
        {
            double ftp = 250.0;
            var sweetSpot = new WorkoutTimeline(WorkoutLibrary.Get("sweet-spot-2x20"));
            var vo2 = new WorkoutTimeline(WorkoutLibrary.Get("vo2max-5x3"));

            // Sweet spot: 10 min warm-up + 3 min easy, then the first 20 minutes at 90 % of 250 W.
            // VO2max: 12 + 2 minutes before the first 3-minute effort at 115 %.
            Assert.Multiple(() =>
            {
                Assert.That(sweetSpot.TargetPowerW((13.0 * 60.0) + 1.0, ftp), Is.EqualTo(225.0).Within(1e-9));
                Assert.That(sweetSpot.TargetPowerW((33.0 * 60.0) + 1.0, ftp), Is.EqualTo(137.5).Within(1e-9), "5 minutes at 55 %");
                Assert.That(sweetSpot.TargetPowerW((38.0 * 60.0) + 1.0, ftp), Is.EqualTo(225.0).Within(1e-9), "second block");
                Assert.That(vo2.TargetPowerW((14.0 * 60.0) + 1.0, ftp), Is.EqualTo(287.5).Within(1e-9));
                Assert.That(vo2.TargetPowerW((17.0 * 60.0) + 1.0, ftp), Is.EqualTo(125.0).Within(1e-9));
            });
        }
    }
}
