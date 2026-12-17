#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Workouts;
using static ZSim.Core.Tests.Workouts.WorkoutTestSupport;

namespace ZSim.Core.Tests.Workouts
{
    /// <summary>Expanding blocks onto the workout clock, and the target power, cadence and mode at any time.</summary>
    [TestFixture]
    public class WorkoutTimelineTests
    {
        private const double Ftp = 250.0;

        [Test]
        public void BlocksAreExpandedIntoIntervalsWithAbsoluteTimes()
        {
            var timeline = new WorkoutTimeline(TimelineWorkout());

            Assert.Multiple(() =>
            {
                Assert.That(timeline.Intervals, Has.Count.EqualTo(9), "warm-up, 3 x (on + off), free ride, cool-down");
                Assert.That(timeline.Intervals.Select(i => i.StartS), Is.EqualTo(new[] { 0.0, 300.0, 360.0, 390.0, 450.0, 480.0, 540.0, 570.0, 690.0 }));
                Assert.That(timeline.Intervals.Select(i => i.EndS), Is.EqualTo(new[] { 300.0, 360.0, 390.0, 450.0, 480.0, 540.0, 570.0, 690.0, 750.0 }));
                Assert.That(timeline.TotalDurationS, Is.EqualTo(750.0));
                Assert.That(timeline.Intervals.Select(i => i.Index), Is.EqualTo(Enumerable.Range(0, 9)));
                Assert.That(timeline.Intervals.Select(i => i.BlockIndex), Is.EqualTo(new[] { 0, 1, 1, 1, 1, 1, 1, 2, 3 }));
                Assert.That(timeline.Intervals.Select(i => i.Phase), Is.EqualTo(new[]
                {
                    IntervalPhase.Block,
                    IntervalPhase.Work, IntervalPhase.Rest, IntervalPhase.Work, IntervalPhase.Rest, IntervalPhase.Work, IntervalPhase.Rest,
                    IntervalPhase.Block,
                    IntervalPhase.Block,
                }));
                Assert.That(timeline.Intervals.Select(i => i.RepeatIndex), Is.EqualTo(new[] { -1, 0, 0, 1, 1, 2, 2, -1, -1 }));
                Assert.That(timeline.Intervals.Select(i => i.RepeatCount), Is.EqualTo(new[] { 1, 3, 3, 3, 3, 3, 3, 1, 1 }));
                Assert.That(timeline.Intervals.Select(i => i.DurationS), Is.EqualTo(new[] { 300.0, 60.0, 30.0, 60.0, 30.0, 60.0, 30.0, 120.0, 60.0 }));
                Assert.That(timeline.Intervals.Select(i => i.BlockType), Is.EqualTo(new[]
                {
                    WorkoutBlockType.Warmup,
                    WorkoutBlockType.IntervalsT, WorkoutBlockType.IntervalsT, WorkoutBlockType.IntervalsT, WorkoutBlockType.IntervalsT, WorkoutBlockType.IntervalsT, WorkoutBlockType.IntervalsT,
                    WorkoutBlockType.FreeRide,
                    WorkoutBlockType.Cooldown,
                }));
            });
        }

        [Test]
        public void TheIntervalsTileTheWorkoutWithoutGapsOrOverlaps()
        {
            var timeline = new WorkoutTimeline(TimelineWorkout());

            Assert.Multiple(() =>
            {
                Assert.That(timeline.Intervals[0].StartS, Is.EqualTo(0.0));
                for (int i = 1; i < timeline.Intervals.Count; i++)
                {
                    Assert.That(timeline.Intervals[i].StartS, Is.EqualTo(timeline.Intervals[i - 1].EndS), "interval " + i);
                }

                Assert.That(timeline.Intervals[timeline.Intervals.Count - 1].EndS, Is.EqualTo(timeline.TotalDurationS));
            });
        }

        [Test]
        public void RepeatsWithAwkwardDurationsStillTileTheBlockExactly()
        {
            var workout = new Workout(
                "awkward",
                "Awkward",
                new[]
                {
                    WorkoutBlock.SteadyState(0.1, F(0.5)),
                    WorkoutBlock.IntervalsT(7, 0.1, F(1.0), 0.2, F(0.5)),
                    WorkoutBlock.IntervalsT(11, 17.3, F(1.0), 0.7, F(0.5)),
                    WorkoutBlock.SteadyState(0.3, F(0.5)),
                });

            var timeline = new WorkoutTimeline(workout);

            Assert.Multiple(() =>
            {
                for (int i = 1; i < timeline.Intervals.Count; i++)
                {
                    Assert.That(timeline.Intervals[i].StartS, Is.EqualTo(timeline.Intervals[i - 1].EndS), "interval " + i);
                    Assert.That(timeline.Intervals[i].DurationS, Is.GreaterThan(0.0), "interval " + i);
                }

                Assert.That(timeline.Intervals[timeline.Intervals.Count - 1].EndS, Is.EqualTo(timeline.TotalDurationS));
                Assert.That(timeline.TotalDurationS, Is.EqualTo(workout.TotalDurationS).Within(1e-9));
            });
        }

        [Test]
        public void TheIntervalAtATimeStartsExactlyAtItsStartTime()
        {
            var timeline = new WorkoutTimeline(TimelineWorkout());

            Assert.Multiple(() =>
            {
                Assert.That(timeline.IndexAt(0.0), Is.EqualTo(0));
                Assert.That(timeline.IndexAt(299.999), Is.EqualTo(0));
                Assert.That(timeline.IndexAt(300.0), Is.EqualTo(1), "the boundary belongs to the new interval");
                Assert.That(timeline.IndexAt(359.5), Is.EqualTo(1));
                Assert.That(timeline.IndexAt(360.0), Is.EqualTo(2));
                Assert.That(timeline.IndexAt(569.9), Is.EqualTo(6));
                Assert.That(timeline.IndexAt(570.0), Is.EqualTo(7));
                Assert.That(timeline.IndexAt(749.999), Is.EqualTo(8));
                Assert.That(timeline.IndexAt(750.0), Is.EqualTo(-1), "the end is outside");
                Assert.That(timeline.IndexAt(-0.001), Is.EqualTo(-1));
                Assert.That(timeline.IndexAt(double.NaN), Is.EqualTo(-1));
                Assert.That(timeline.IndexAt(1e9), Is.EqualTo(-1));
            });
        }

        [Test]
        public void TheCurrentAndNextIntervalFollowTheClock()
        {
            var timeline = new WorkoutTimeline(TimelineWorkout());

            Assert.Multiple(() =>
            {
                Assert.That(timeline.CurrentAt(10.0)!.Index, Is.EqualTo(0));
                Assert.That(timeline.NextAfter(10.0)!.Index, Is.EqualTo(1));
                Assert.That(timeline.CurrentAt(310.0)!.Phase, Is.EqualTo(IntervalPhase.Work));
                Assert.That(timeline.NextAfter(310.0)!.Phase, Is.EqualTo(IntervalPhase.Rest));
                Assert.That(timeline.NextAfter(-5.0)!.Index, Is.EqualTo(0), "before the start the next one is the first");
                Assert.That(timeline.CurrentAt(-5.0), Is.Null);
                Assert.That(timeline.CurrentAt(750.0), Is.Null);
                Assert.That(timeline.NextAfter(700.0), Is.Null, "nothing follows the last interval");
                Assert.That(timeline.NextAfter(750.0), Is.Null);
            });
        }

        // ---- targets -------------------------------------------------------------------------------------------------

        [Test]
        public void ARampIsInterpolatedLinearlyBetweenItsEnds()
        {
            var timeline = new WorkoutTimeline(TimelineWorkout());

            // Warm-up 40 % to 80 % of 250 W over 300 s: 100 W to 200 W.
            Assert.Multiple(() =>
            {
                Assert.That(timeline.TargetPowerW(0.0, Ftp), Is.EqualTo(100.0).Within(1e-9));
                Assert.That(timeline.TargetPowerW(75.0, Ftp), Is.EqualTo(125.0).Within(1e-9));
                Assert.That(timeline.TargetPowerW(150.0, Ftp), Is.EqualTo(150.0).Within(1e-9));
                Assert.That(timeline.TargetPowerW(225.0, Ftp), Is.EqualTo(175.0).Within(1e-9));
                Assert.That(timeline.TargetPowerW(299.999, Ftp), Is.EqualTo(200.0).Within(0.01));
            });
        }

        [Test]
        public void ARampFallsToo()
        {
            var timeline = new WorkoutTimeline(TimelineWorkout());

            // Cool-down 60 % to 30 % over 60 s from t = 690: 150 W to 75 W.
            Assert.Multiple(() =>
            {
                Assert.That(timeline.TargetPowerW(690.0, Ftp), Is.EqualTo(150.0).Within(1e-9));
                Assert.That(timeline.TargetPowerW(700.0, Ftp), Is.EqualTo(150.0 - (75.0 / 6.0)).Within(1e-9));
                Assert.That(timeline.TargetPowerW(720.0, Ftp), Is.EqualTo(112.5).Within(1e-9));
                Assert.That(timeline.TargetPowerW(749.0, Ftp)!.Value, Is.EqualTo(76.25).Within(1e-9));
            });
        }

        [Test]
        public void SteadyIntervalsHoldTheirPowerAndWorkAndRestDiffer()
        {
            var timeline = new WorkoutTimeline(TimelineWorkout());

            Assert.Multiple(() =>
            {
                Assert.That(timeline.TargetPowerW(300.0, Ftp), Is.EqualTo(300.0).Within(1e-9), "120 % on");
                Assert.That(timeline.TargetPowerW(359.0, Ftp), Is.EqualTo(300.0).Within(1e-9));
                Assert.That(timeline.TargetPowerW(360.0, Ftp), Is.EqualTo(125.0).Within(1e-9), "50 % off");
                Assert.That(timeline.TargetPowerW(389.9, Ftp), Is.EqualTo(125.0).Within(1e-9));
                Assert.That(timeline.TargetPowerW(390.0, Ftp), Is.EqualTo(300.0).Within(1e-9), "second repeat");
                Assert.That(timeline.TargetPowerW(480.0, Ftp), Is.EqualTo(300.0).Within(1e-9), "third repeat");
            });
        }

        [Test]
        public void TheTargetFollowsTheFtp()
        {
            var timeline = new WorkoutTimeline(TimelineWorkout());

            Assert.Multiple(() =>
            {
                Assert.That(timeline.TargetPowerW(300.0, 200.0), Is.EqualTo(240.0).Within(1e-9));
                Assert.That(timeline.TargetPowerW(300.0, 300.0), Is.EqualTo(360.0).Within(1e-9));
                Assert.That(timeline.TargetPowerW(150.0, 200.0), Is.EqualTo(120.0).Within(1e-9));
            });
        }

        [Test]
        public void AbsoluteTargetsIgnoreTheFtp()
        {
            var workout = new Workout(
                "abs",
                "Absolute",
                new[]
                {
                    WorkoutBlock.Warmup(60.0, PowerTarget.Absolute(60.0), PowerTarget.Absolute(100.0)),
                    WorkoutBlock.SteadyState(60.0, PowerTarget.Absolute(120.0)),
                });
            var timeline = new WorkoutTimeline(workout);

            Assert.Multiple(() =>
            {
                Assert.That(timeline.TargetPowerW(30.0, 150.0), Is.EqualTo(80.0).Within(1e-9));
                Assert.That(timeline.TargetPowerW(30.0, 400.0), Is.EqualTo(80.0).Within(1e-9));
                Assert.That(timeline.TargetPowerW(90.0, 150.0), Is.EqualTo(120.0));
                Assert.That(timeline.TargetPowerW(90.0, 400.0), Is.EqualTo(120.0));
            });
        }

        [Test]
        public void ThereIsNoTargetInAFreeRideOrOutsideTheWorkout()
        {
            var timeline = new WorkoutTimeline(TimelineWorkout());

            Assert.Multiple(() =>
            {
                Assert.That(timeline.TargetPowerW(600.0, Ftp), Is.Null, "free ride");
                Assert.That(timeline.TargetPowerW(-1.0, Ftp), Is.Null);
                Assert.That(timeline.TargetPowerW(750.0, Ftp), Is.Null);
                Assert.That(timeline.CurrentAt(600.0)!.HasPowerTarget, Is.False);
            });
        }

        [Test]
        public void AnIntervalClampsATimeOutsideItselfToItsEnds()
        {
            var timeline = new WorkoutTimeline(TimelineWorkout());
            TimelineInterval warmup = timeline.Intervals[0];

            Assert.Multiple(() =>
            {
                Assert.That(warmup.IsRamp, Is.True);
                Assert.That(warmup.TargetPowerW(-100.0, Ftp), Is.EqualTo(100.0));
                Assert.That(warmup.TargetPowerW(1000.0, Ftp), Is.EqualTo(200.0));
                Assert.That(timeline.Intervals[1].IsRamp, Is.False);
            });
        }

        [Test]
        public void CadenceAndModeFollowTheInterval()
        {
            var timeline = new WorkoutTimeline(TimelineWorkout());

            Assert.Multiple(() =>
            {
                Assert.That(timeline.TargetCadenceAt(10.0), Is.EqualTo(CadenceTarget.Exact(90)));
                Assert.That(timeline.TargetCadenceAt(310.0), Is.EqualTo(CadenceTarget.Range(95, 105)), "work");
                Assert.That(timeline.TargetCadenceAt(370.0), Is.EqualTo(CadenceTarget.Exact(80)), "rest");
                Assert.That(timeline.TargetCadenceAt(600.0), Is.Null);
                Assert.That(timeline.TargetCadenceAt(800.0), Is.Null);
                Assert.That(timeline.ModeAt(10.0), Is.EqualTo(WorkoutControlMode.Erg));
                Assert.That(timeline.ModeAt(310.0), Is.EqualTo(WorkoutControlMode.Erg));
                Assert.That(timeline.ModeAt(600.0), Is.EqualTo(WorkoutControlMode.Sim));
                Assert.That(timeline.ModeAt(800.0), Is.Null);
            });
        }

        [Test]
        public void ErgAndSimCanBeSetPerBlockAndTheTimelineKeepsThem()
        {
            var workout = new Workout(
                "modes",
                "Modes",
                new[]
                {
                    WorkoutBlock.SteadyState(60.0, F(0.5)),
                    WorkoutBlock.SteadyState(60.0, F(0.5), mode: WorkoutControlMode.Sim),
                    WorkoutBlock.IntervalsT(2, 30.0, F(1.0), 30.0, F(0.5), mode: WorkoutControlMode.Sim),
                });
            var timeline = new WorkoutTimeline(workout);

            Assert.That(timeline.Intervals.Select(i => i.Mode), Is.EqualTo(new[]
            {
                WorkoutControlMode.Erg,
                WorkoutControlMode.Sim,
                WorkoutControlMode.Sim, WorkoutControlMode.Sim, WorkoutControlMode.Sim, WorkoutControlMode.Sim,
            }));
        }

        // ---- text cues -----------------------------------------------------------------------------------------------

        [Test]
        public void TextEventsGetAbsoluteTimesAndTheirIntervals()
        {
            var workout = new Workout(
                "cues",
                "Cues",
                new[]
                {
                    WorkoutBlock.Warmup(120.0, F(0.4), F(0.6), textEvents: new[] { Say(0.0, "Welcome"), Say(60.0, "Halfway") }),
                    WorkoutBlock.IntervalsT(2, 60.0, F(1.0), 30.0, F(0.5), textEvents: new[] { Say(0.0, "Go"), Say(70.0, "Recover"), Say(90.0, "Again"), Say(180.0, "At the very end") }),
                    WorkoutBlock.MaxEffort(15.0, new[] { Say(5.0, "Push") }),
                });

            var timeline = new WorkoutTimeline(workout);

            // Intervals: 0 warm-up [0,120), 1 work [120,180), 2 rest [180,210), 3 work [210,270), 4 rest [270,300), 5 max effort [300,315).
            Assert.Multiple(() =>
            {
                Assert.That(timeline.TextCues.Select(c => c.Message), Is.EqualTo(new[] { "Welcome", "Halfway", "Go", "Recover", "Again", "At the very end", "Push" }));
                Assert.That(timeline.TextCues.Select(c => c.TimeS), Is.EqualTo(new[] { 0.0, 60.0, 120.0, 190.0, 210.0, 300.0, 305.0 }));
                Assert.That(timeline.TextCues.Select(c => c.IntervalIndex), Is.EqualTo(new[] { 0, 0, 1, 2, 3, 5, 5 }));
                Assert.That(timeline.TextCues.Select(c => c.BlockIndex), Is.EqualTo(new[] { 0, 0, 1, 1, 1, 1, 2 }));
                Assert.That(timeline.TextCues.Select(c => c.DisplayDurationS), Is.All.EqualTo(10.0));
            });
        }

        [Test]
        public void ACueAtTheEndOfTheWorkoutBelongsToTheLastInterval()
        {
            var workout = new Workout("end", "End", new[] { WorkoutBlock.SteadyState(60.0, F(0.5), textEvents: new[] { Say(60.0, "Finish line") }) });

            var timeline = new WorkoutTimeline(workout);

            Assert.That(timeline.TextCues.Single().IntervalIndex, Is.EqualTo(0));
        }

        [Test]
        public void CuesAreInTimeOrderAcrossBlocks()
        {
            foreach (Workout workout in WorkoutLibrary.All)
            {
                var timeline = new WorkoutTimeline(workout);

                for (int i = 1; i < timeline.TextCues.Count; i++)
                {
                    Assert.That(timeline.TextCues[i].TimeS, Is.GreaterThanOrEqualTo(timeline.TextCues[i - 1].TimeS), workout.Id + " cue " + i);
                }

                Assert.That(timeline.TextCues.All(c => c.TimeS >= 0.0 && c.TimeS <= timeline.TotalDurationS), Is.True, workout.Id);
            }
        }

        // ---- the library on the clock --------------------------------------------------------------------------------

        [Test]
        public void EveryLibraryWorkoutTilesItsClockAndSumsToItsDuration()
        {
            foreach (Workout workout in WorkoutLibrary.All)
            {
                var timeline = new WorkoutTimeline(workout);

                Assert.Multiple(() =>
                {
                    Assert.That(timeline.TotalDurationS, Is.EqualTo(workout.TotalDurationS).Within(1e-6), workout.Id);
                    Assert.That(timeline.Intervals[0].StartS, Is.EqualTo(0.0), workout.Id);
                    for (int i = 1; i < timeline.Intervals.Count; i++)
                    {
                        Assert.That(timeline.Intervals[i].StartS, Is.EqualTo(timeline.Intervals[i - 1].EndS), workout.Id + " interval " + i);
                    }

                    Assert.That(timeline.Intervals[timeline.Intervals.Count - 1].EndS, Is.EqualTo(timeline.TotalDurationS), workout.Id);
                });
            }
        }

        [Test]
        public void ANullWorkoutIsRejected()
        {
            Assert.Throws<ArgumentNullException>(() => new WorkoutTimeline(null!));
        }
    }
}
