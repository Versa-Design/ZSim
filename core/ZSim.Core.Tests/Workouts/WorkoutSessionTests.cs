#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Workouts;
using static ZSim.Core.Tests.Workouts.WorkoutTestSupport;

namespace ZSim.Core.Tests.Workouts
{
    /// <summary>The workout state machine: not started, running, paused, finished, and the interval and cue events between.</summary>
    [TestFixture]
    public class WorkoutSessionTests
    {
        private const double Ftp = 200.0;

        /// <summary>
        /// A 210 s workout. Intervals: 0 warm-up [0, 60) 50 % to 100 %; 1 work [60, 90) 100 %; 2 rest [90, 120) 50 %; 3 work [120, 150);
        /// 4 rest [150, 180); 5 cool-down [180, 210) in SIM mode. Text: "Go" at 60 (start of the set), "Last one" at 120, "Finish" at 210.
        /// </summary>
        private static Workout SmallWorkout()
        {
            return new Workout(
                "small",
                "Small",
                new[]
                {
                    WorkoutBlock.Warmup(60.0, F(0.5), F(1.0), CadenceTarget.Exact(90)),
                    WorkoutBlock.IntervalsT(
                        2,
                        30.0,
                        F(1.0),
                        30.0,
                        F(0.5),
                        CadenceTarget.Exact(100),
                        CadenceTarget.Exact(80),
                        new[] { Say(0.0, "Go"), Say(60.0, "Last one") }),
                    WorkoutBlock.Cooldown(30.0, F(0.5), F(0.25), textEvents: new[] { Say(30.0, "Finish") }, mode: WorkoutControlMode.Sim),
                });
        }

        private static (WorkoutSession Session, List<WorkoutSessionEvent> Events) NewSession()
        {
            var session = new WorkoutSession(SmallWorkout(), Ftp);
            var events = new List<WorkoutSessionEvent>();
            session.EventRaised += events.Add;
            return (session, events);
        }

        private static string Describe(WorkoutSessionEvent e)
        {
            string cue = e.Cue == null ? string.Empty : ":" + e.Cue.Message;
            return e.Kind + "@" + e.TimeS + "#" + e.IntervalIndex + cue;
        }

        // ---- before the start ----------------------------------------------------------------------------------------

        [Test]
        public void ASessionStartsNotStartedAtTimeZero()
        {
            var (session, events) = NewSession();

            Assert.Multiple(() =>
            {
                Assert.That(session.State, Is.EqualTo(WorkoutSessionState.NotStarted));
                Assert.That(session.ElapsedS, Is.EqualTo(0.0));
                Assert.That(session.TotalDurationS, Is.EqualTo(210.0));
                Assert.That(session.RemainingS, Is.EqualTo(210.0));
                Assert.That(session.Progress, Is.EqualTo(0.0));
                Assert.That(session.CurrentInterval, Is.Null);
                Assert.That(session.NextInterval!.Index, Is.EqualTo(0), "up next: the first interval");
                Assert.That(session.TargetPowerW, Is.Null);
                Assert.That(session.TargetCadence, Is.Null);
                Assert.That(session.Mode, Is.Null);
                Assert.That(session.IntervalElapsedS, Is.EqualTo(0.0));
                Assert.That(session.IntervalRemainingS, Is.EqualTo(0.0));
                Assert.That(session.FtpW, Is.EqualTo(Ftp));
                Assert.That(session.Workout.Id, Is.EqualTo("small"));
                Assert.That(events, Is.Empty);
            });
        }

        [Test]
        public void AdvancingBeforeTheStartDoesNothing()
        {
            var (session, events) = NewSession();

            session.Advance(30.0);

            Assert.Multiple(() =>
            {
                Assert.That(session.ElapsedS, Is.EqualTo(0.0));
                Assert.That(session.State, Is.EqualTo(WorkoutSessionState.NotStarted));
                Assert.That(events, Is.Empty);
            });
        }

        [Test]
        public void PauseResumeAndStopMeanNothingBeforeTheStart()
        {
            var (session, events) = NewSession();

            Assert.Multiple(() =>
            {
                Assert.That(session.Pause(), Is.False);
                Assert.That(session.Resume(), Is.False);
                Assert.That(session.Stop(), Is.False);
                Assert.That(session.State, Is.EqualTo(WorkoutSessionState.NotStarted));
                Assert.That(events, Is.Empty);
            });
        }

        // ---- starting ------------------------------------------------------------------------------------------------

        [Test]
        public void StartingBeginsTheFirstIntervalAtTimeZero()
        {
            var (session, events) = NewSession();

            bool started = session.Start();

            Assert.Multiple(() =>
            {
                Assert.That(started, Is.True);
                Assert.That(session.State, Is.EqualTo(WorkoutSessionState.Running));
                Assert.That(events.Select(Describe), Is.EqualTo(new[] { "Started@0#0", "IntervalStarted@0#0" }));
                Assert.That(session.CurrentInterval!.Index, Is.EqualTo(0));
                Assert.That(session.NextInterval!.Index, Is.EqualTo(1));
                Assert.That(session.TargetPowerW, Is.EqualTo(100.0).Within(1e-9), "50 % of 200 W");
                Assert.That(session.TargetCadence, Is.EqualTo(CadenceTarget.Exact(90)));
                Assert.That(session.Mode, Is.EqualTo(WorkoutControlMode.Erg));
                Assert.That(session.Start(), Is.False, "a session starts once");
                Assert.That(events, Has.Count.EqualTo(2));
            });
        }

        [Test]
        public void ACueAtTimeZeroIsDeliveredWithTheStart()
        {
            var workout = new Workout("z", "Z", new[] { WorkoutBlock.SteadyState(60.0, F(0.5), textEvents: new[] { Say(0.0, "Welcome") }) });
            var session = new WorkoutSession(workout, Ftp);
            var events = new List<WorkoutSessionEvent>();
            session.EventRaised += events.Add;

            session.Start();

            Assert.That(events.Select(Describe), Is.EqualTo(new[] { "Started@0#0", "IntervalStarted@0#0", "TextCue@0#0:Welcome" }));
        }

        // ---- running -------------------------------------------------------------------------------------------------

        [Test]
        public void TheClockAndTheTargetFollowAdvance()
        {
            var (session, events) = NewSession();
            session.Start();
            events.Clear();

            session.Advance(15.0);

            Assert.Multiple(() =>
            {
                Assert.That(session.ElapsedS, Is.EqualTo(15.0));
                Assert.That(session.RemainingS, Is.EqualTo(195.0));
                Assert.That(session.Progress, Is.EqualTo(15.0 / 210.0).Within(1e-12));
                Assert.That(session.IntervalElapsedS, Is.EqualTo(15.0));
                Assert.That(session.IntervalRemainingS, Is.EqualTo(45.0));
                Assert.That(session.TargetPowerW, Is.EqualTo(125.0).Within(1e-9), "ramp: 100 W + 15/60 x 100 W");
                Assert.That(events, Is.Empty, "no boundary crossed");
            });
        }

        [Test]
        public void CrossingABoundaryStartsTheNextIntervalAtItsOwnTime()
        {
            var (session, events) = NewSession();
            session.Start();
            events.Clear();

            session.Advance(70.0);

            Assert.Multiple(() =>
            {
                Assert.That(events.Select(Describe), Is.EqualTo(new[] { "IntervalStarted@60#1", "TextCue@60#1:Go" }), "the time is the boundary, not the end of the step");
                Assert.That(session.CurrentInterval!.Index, Is.EqualTo(1));
                Assert.That(session.CurrentInterval.Phase, Is.EqualTo(IntervalPhase.Work));
                Assert.That(session.IntervalElapsedS, Is.EqualTo(10.0));
                Assert.That(session.TargetPowerW, Is.EqualTo(200.0));
                Assert.That(session.TargetCadence, Is.EqualTo(CadenceTarget.Exact(100)));
                Assert.That(session.NextInterval!.Phase, Is.EqualTo(IntervalPhase.Rest));
            });
        }

        [Test]
        public void ABoundaryHitExactlyBelongsToTheNewInterval()
        {
            var (session, events) = NewSession();
            session.Start();
            events.Clear();

            session.Advance(60.0);

            Assert.Multiple(() =>
            {
                Assert.That(session.CurrentInterval!.Index, Is.EqualTo(1));
                Assert.That(session.IntervalElapsedS, Is.EqualTo(0.0));
                Assert.That(events.Select(Describe), Is.EqualTo(new[] { "IntervalStarted@60#1", "TextCue@60#1:Go" }));
            });
        }

        [Test]
        public void AnIntervalStartComesBeforeACueAtTheSameInstant()
        {
            var (session, events) = NewSession();
            session.Start();
            events.Clear();

            session.Advance(60.0);

            Assert.That(events[0].Kind, Is.EqualTo(WorkoutSessionEventKind.IntervalStarted));
            Assert.That(events[1].Kind, Is.EqualTo(WorkoutSessionEventKind.TextCue));
        }

        [Test]
        public void ABigStepReportsEveryBoundaryAndCueInTimeOrder()
        {
            var (session, events) = NewSession();
            session.Start();
            events.Clear();

            session.Advance(125.0);

            Assert.Multiple(() =>
            {
                Assert.That(events.Select(Describe), Is.EqualTo(new[]
                {
                    "IntervalStarted@60#1", "TextCue@60#1:Go",
                    "IntervalStarted@90#2",
                    "IntervalStarted@120#3", "TextCue@120#3:Last one",
                }));
                Assert.That(session.ElapsedS, Is.EqualTo(125.0));
                Assert.That(session.CurrentInterval!.Index, Is.EqualTo(3));
            });
        }

        [Test]
        public void ARepeatedZeroStepDoesNotRepeatEvents()
        {
            var (session, events) = NewSession();
            session.Start();
            session.Advance(60.0);
            int count = events.Count;

            for (int i = 0; i < 5; i++)
            {
                session.Advance(0.0);
            }

            Assert.That(events, Has.Count.EqualTo(count));
        }

        [Test]
        public void TheModeFollowsTheInterval()
        {
            var (session, _) = NewSession();
            session.Start();

            session.Advance(185.0);

            Assert.Multiple(() =>
            {
                Assert.That(session.CurrentInterval!.BlockType, Is.EqualTo(WorkoutBlockType.Cooldown));
                Assert.That(session.Mode, Is.EqualTo(WorkoutControlMode.Sim), "the cool-down was set to SIM");
                Assert.That(session.TargetPowerW, Is.EqualTo(100.0 - (50.0 * 5.0 / 30.0)).Within(1e-9), "still shown: 100 W falling to 50 W over 30 s");
                Assert.That(session.NextInterval, Is.Null, "nothing follows the last interval");
            });
        }

        [Test]
        public void ChangingTheFtpChangesTheTargets()
        {
            var (session, _) = NewSession();
            session.Start();
            session.Advance(70.0);

            session.FtpW = 300.0;

            Assert.Multiple(() =>
            {
                Assert.That(session.TargetPowerW, Is.EqualTo(300.0));
                Assert.Throws<ArgumentOutOfRangeException>(() => session.FtpW = 0.0);
                Assert.Throws<ArgumentOutOfRangeException>(() => session.FtpW = -10.0);
                Assert.Throws<ArgumentOutOfRangeException>(() => session.FtpW = double.NaN);
                Assert.That(session.FtpW, Is.EqualTo(300.0), "a refused value changes nothing");
            });
        }

        // ---- pausing -------------------------------------------------------------------------------------------------

        [Test]
        public void ThePausedClockDoesNotMove()
        {
            var (session, events) = NewSession();
            session.Start();
            session.Advance(50.0);
            events.Clear();

            bool paused = session.Pause();
            session.Advance(100.0);

            Assert.Multiple(() =>
            {
                Assert.That(paused, Is.True);
                Assert.That(session.State, Is.EqualTo(WorkoutSessionState.Paused));
                Assert.That(session.ElapsedS, Is.EqualTo(50.0), "no workout time passes while paused");
                Assert.That(events.Select(Describe), Is.EqualTo(new[] { "Paused@50#0" }));
                Assert.That(session.CurrentInterval!.Index, Is.EqualTo(0), "the interval and its target stay on display");
                Assert.That(session.TargetPowerW, Is.EqualTo(100.0 + (50.0 / 60.0 * 100.0)).Within(1e-9));
                Assert.That(session.Pause(), Is.False, "already paused");
            });
        }

        [Test]
        public void ResumingContinuesFromWhereItStopped()
        {
            var (session, events) = NewSession();
            session.Start();
            session.Advance(50.0);
            session.Pause();
            session.Advance(100.0);
            events.Clear();

            bool resumed = session.Resume();
            session.Advance(20.0);

            Assert.Multiple(() =>
            {
                Assert.That(resumed, Is.True);
                Assert.That(session.State, Is.EqualTo(WorkoutSessionState.Running));
                Assert.That(session.ElapsedS, Is.EqualTo(70.0));
                Assert.That(events.Select(Describe), Is.EqualTo(new[] { "Resumed@50#0", "IntervalStarted@60#1", "TextCue@60#1:Go" }));
                Assert.That(session.Resume(), Is.False, "already running");
            });
        }

        // ---- finishing -----------------------------------------------------------------------------------------------

        [Test]
        public void TheSessionFinishesWhenTheLastIntervalEnds()
        {
            var (session, events) = NewSession();
            session.Start();
            events.Clear();

            session.Advance(1000.0);

            Assert.Multiple(() =>
            {
                Assert.That(session.State, Is.EqualTo(WorkoutSessionState.Finished));
                Assert.That(session.ElapsedS, Is.EqualTo(210.0), "the clock stops at the end");
                Assert.That(session.RemainingS, Is.EqualTo(0.0));
                Assert.That(session.Progress, Is.EqualTo(1.0));
                Assert.That(events.Select(Describe), Is.EqualTo(new[]
                {
                    "IntervalStarted@60#1", "TextCue@60#1:Go",
                    "IntervalStarted@90#2",
                    "IntervalStarted@120#3", "TextCue@120#3:Last one",
                    "IntervalStarted@150#4",
                    "IntervalStarted@180#5",
                    "TextCue@210#5:Finish",
                    "Finished@210#-1",
                }));
                Assert.That(events.Last().Completed, Is.True);
                Assert.That(session.CurrentInterval, Is.Null);
                Assert.That(session.NextInterval, Is.Null);
                Assert.That(session.TargetPowerW, Is.Null);
                Assert.That(session.Mode, Is.Null);
            });
        }

        [Test]
        public void AFinishedSessionIgnoresEverythingExceptReset()
        {
            var (session, events) = NewSession();
            session.Start();
            session.Advance(1000.0);
            int count = events.Count;

            session.Advance(10.0);

            Assert.Multiple(() =>
            {
                Assert.That(session.Start(), Is.False);
                Assert.That(session.Pause(), Is.False);
                Assert.That(session.Resume(), Is.False);
                Assert.That(session.Stop(), Is.False);
                Assert.That(events, Has.Count.EqualTo(count));
            });
        }

        [Test]
        public void StoppingEndsTheWorkoutEarlyAndSaysSo()
        {
            var (session, events) = NewSession();
            session.Start();
            session.Advance(100.0);
            events.Clear();

            bool stopped = session.Stop();

            Assert.Multiple(() =>
            {
                Assert.That(stopped, Is.True);
                Assert.That(session.State, Is.EqualTo(WorkoutSessionState.Finished));
                Assert.That(session.ElapsedS, Is.EqualTo(100.0));
                Assert.That(events.Select(Describe), Is.EqualTo(new[] { "Finished@100#2" }));
                Assert.That(events.Single().Completed, Is.False);
                Assert.That(session.Stop(), Is.False);
            });
        }

        [Test]
        public void ASessionCanBeStoppedWhilePaused()
        {
            var (session, events) = NewSession();
            session.Start();
            session.Advance(10.0);
            session.Pause();
            events.Clear();

            Assert.Multiple(() =>
            {
                Assert.That(session.Stop(), Is.True);
                Assert.That(events.Single().Kind, Is.EqualTo(WorkoutSessionEventKind.Finished));
                Assert.That(session.State, Is.EqualTo(WorkoutSessionState.Finished));
            });
        }

        [Test]
        public void ResetGoesBackToTheStartAndTheSameWorkoutRunsAgain()
        {
            var (session, events) = NewSession();
            session.Start();
            session.Advance(1000.0);
            List<string> firstRun = events.Select(Describe).ToList();
            events.Clear();

            session.Reset();
            session.Start();
            session.Advance(1000.0);

            Assert.Multiple(() =>
            {
                Assert.That(session.State, Is.EqualTo(WorkoutSessionState.Finished));
                Assert.That(events.Select(Describe), Is.EqualTo(firstRun), "the second run is the first run again");
            });
        }

        [Test]
        public void ResetRaisesNoEventAndClearsTheClock()
        {
            var (session, events) = NewSession();
            session.Start();
            session.Advance(100.0);
            events.Clear();

            session.Reset();

            Assert.Multiple(() =>
            {
                Assert.That(events, Is.Empty);
                Assert.That(session.State, Is.EqualTo(WorkoutSessionState.NotStarted));
                Assert.That(session.ElapsedS, Is.EqualTo(0.0));
                Assert.That(session.CurrentInterval, Is.Null);
            });
        }

        // ---- stepping like the ride engine ---------------------------------------------------------------------------

        [Test]
        public void TwentyMillisecondStepsReportTheSameEventsAsOneBigStep()
        {
            var (fine, fineEvents) = NewSession();
            var (coarse, coarseEvents) = NewSession();
            fine.Start();
            coarse.Start();

            int steps = 0;
            while (fine.State == WorkoutSessionState.Running && steps < 100000)
            {
                fine.Advance(0.02);
                steps++;
            }

            coarse.Advance(1000.0);

            Assert.Multiple(() =>
            {
                Assert.That(fine.State, Is.EqualTo(WorkoutSessionState.Finished));
                Assert.That(steps, Is.InRange(10500, 10502), "210 s at 50 Hz, give or take rounding");
                Assert.That(fineEvents.Select(Describe), Is.EqualTo(coarseEvents.Select(Describe)));
                Assert.That(fine.ElapsedS, Is.EqualTo(210.0));
            });
        }

        [Test]
        public void IntervalStartsAreNeverAStepLateBecauseOfRounding()
        {
            // 0.02 does not add up exactly: after 3000 steps the clock reads a hair under 60 s. The interval must still start on that step.
            var (session, events) = NewSession();
            session.Start();
            events.Clear();

            for (int i = 0; i < 3000; i++)
            {
                session.Advance(0.02);
            }

            Assert.Multiple(() =>
            {
                Assert.That(events.Select(Describe), Is.EqualTo(new[] { "IntervalStarted@60#1", "TextCue@60#1:Go" }));
                Assert.That(session.CurrentInterval!.Index, Is.EqualTo(1));
                Assert.That(session.ElapsedS, Is.EqualTo(60.0));
            });
        }

        [Test]
        public void TwoSessionsDoTheSameThing()
        {
            var (a, eventsA) = NewSession();
            var (b, eventsB) = NewSession();

            foreach (WorkoutSession session in new[] { a, b })
            {
                session.Start();
                session.Advance(33.3);
                session.Pause();
                session.Advance(10.0);
                session.Resume();
                session.Advance(77.7);
                session.Advance(500.0);
            }

            Assert.Multiple(() =>
            {
                Assert.That(eventsA.Select(Describe), Is.EqualTo(eventsB.Select(Describe)));
                Assert.That(a.ElapsedS, Is.EqualTo(b.ElapsedS));
            });
        }

        // ---- handlers ------------------------------------------------------------------------------------------------

        [Test]
        public void EventsAreRaisedAfterTheStateOfTheStepIsComplete()
        {
            var (session, _) = NewSession();
            var seen = new List<(WorkoutSessionEventKind Kind, double Elapsed, int Interval)>();
            session.EventRaised += e => seen.Add((e.Kind, session.ElapsedS, session.CurrentInterval == null ? -1 : session.CurrentInterval.Index));
            session.Start();
            seen.Clear();

            session.Advance(70.0);

            Assert.That(seen.Select(s => (s.Elapsed, s.Interval)), Is.All.EqualTo((70.0, 1)), "handlers see the state after the whole step");
        }

        [Test]
        public void AHandlerMayCallBackIntoTheSession()
        {
            var (session, events) = NewSession();
            session.EventRaised += e =>
            {
                if (e.Kind == WorkoutSessionEventKind.TextCue && e.Cue!.Message == "Go")
                {
                    session.Pause();
                }
            };
            session.Start();
            events.Clear();

            session.Advance(70.0);

            Assert.Multiple(() =>
            {
                Assert.That(session.State, Is.EqualTo(WorkoutSessionState.Paused));
                Assert.That(events.Select(Describe), Is.EqualTo(new[] { "IntervalStarted@60#1", "TextCue@60#1:Go", "Paused@70#1" }), "the new event follows the ones being delivered");
                Assert.That(session.ElapsedS, Is.EqualTo(70.0), "the step already happened");
            });
        }

        [Test]
        public void ThereIsNoNeedForAHandler()
        {
            var session = new WorkoutSession(SmallWorkout(), Ftp);

            Assert.DoesNotThrow(() =>
            {
                session.Start();
                session.Advance(100.0);
                session.Pause();
                session.Resume();
                session.Stop();
            });
        }

        // ---- bad input -----------------------------------------------------------------------------------------------

        [Test]
        public void ANegativeOrNonNumericStepIsAnArgumentError()
        {
            var (session, _) = NewSession();
            session.Start();

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => session.Advance(-0.01));
                Assert.Throws<ArgumentOutOfRangeException>(() => session.Advance(double.NaN));
                Assert.Throws<ArgumentOutOfRangeException>(() => session.Advance(double.PositiveInfinity));
                Assert.That(session.ElapsedS, Is.EqualTo(0.0));
            });
        }

        [Test]
        public void ASessionNeedsAWorkoutOrATimelineAndAnFtp()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentNullException>(() => new WorkoutSession((Workout)null!, Ftp));
                Assert.Throws<ArgumentNullException>(() => new WorkoutSession((WorkoutTimeline)null!, Ftp));
                Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutSession(SmallWorkout(), 0.0));
                Assert.DoesNotThrow(() => new WorkoutSession(new WorkoutTimeline(SmallWorkout()), Ftp));
            });
        }

        // ---- a whole library workout ---------------------------------------------------------------------------------

        [Test]
        public void EveryLibraryWorkoutRunsFromStartToFinishAtOneSecondSteps()
        {
            foreach (Workout workout in WorkoutLibrary.All)
            {
                var session = new WorkoutSession(workout, 250.0);
                var started = new List<int>();
                int cues = 0;
                bool finished = false;
                session.EventRaised += e =>
                {
                    if (e.Kind == WorkoutSessionEventKind.IntervalStarted)
                    {
                        started.Add(e.IntervalIndex);
                    }
                    else if (e.Kind == WorkoutSessionEventKind.TextCue)
                    {
                        cues++;
                    }
                    else if (e.Kind == WorkoutSessionEventKind.Finished)
                    {
                        finished = e.Completed;
                    }
                };

                session.Start();
                int seconds = 0;
                while (session.State == WorkoutSessionState.Running && seconds < 20000)
                {
                    session.Advance(1.0);
                    seconds++;
                }

                Assert.Multiple(() =>
                {
                    Assert.That(finished, Is.True, workout.Id);
                    Assert.That(seconds, Is.EqualTo((int)Math.Ceiling(workout.TotalDurationS)), workout.Id);
                    Assert.That(started, Is.EqualTo(Enumerable.Range(0, session.Timeline.Intervals.Count)), workout.Id + ": every interval starts once, in order");
                    Assert.That(cues, Is.EqualTo(session.Timeline.TextCues.Count), workout.Id + ": every cue is delivered once");
                });
            }
        }
    }
}
