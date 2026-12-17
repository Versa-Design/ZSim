#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Workouts;
using ZSim.Core.Workouts.Zwo;
using static ZSim.Core.Tests.Workouts.WorkoutTestSupport;

namespace ZSim.Core.Tests.Workouts
{
    /// <summary>Seeded random workouts through the writer, the parser, the timeline and the session.</summary>
    [TestFixture]
    public class WorkoutFuzzTests
    {
        private static double HalfSeconds(Random random, int minHalves, int maxHalves)
        {
            return 0.5 * random.Next(minHalves, maxHalves + 1);
        }

        private static PowerTarget RandomFraction(Random random)
        {
            return PowerTarget.Fraction(random.Next(30, 151) / 100.0);
        }

        private static CadenceTarget? RandomCadence(Random random)
        {
            switch (random.Next(0, 4))
            {
                case 0:
                    return CadenceTarget.Exact(random.Next(60, 121));
                case 1:
                    int low = random.Next(60, 100);
                    return CadenceTarget.Range(low, low + random.Next(1, 20));
                default:
                    return null;
            }
        }

        private static List<WorkoutTextEvent> RandomTexts(Random random, double durationS)
        {
            var events = new List<WorkoutTextEvent>();
            int count = random.Next(0, 4);
            for (int i = 0; i < count; i++)
            {
                double offset = Math.Min(durationS, 0.5 * random.Next(0, (int)(durationS * 2.0) + 1));
                events.Add(new WorkoutTextEvent(offset, "Message " + i.ToString(CultureInfo.InvariantCulture) + " \"quoted\" & <tagged>", random.Next(0, 2) == 0 ? 10.0 : 0.5 * random.Next(2, 40)));
            }

            return events;
        }

        private static Workout RandomWorkout(Random random, int index)
        {
            var blocks = new List<WorkoutBlock>();
            int count = random.Next(1, 13);
            for (int i = 0; i < count; i++)
            {
                double duration = HalfSeconds(random, 2, 1200);
                WorkoutControlMode mode = random.Next(0, 4) == 0 ? WorkoutControlMode.Sim : WorkoutControlMode.Erg;
                switch (random.Next(0, 7))
                {
                    case 0:
                        blocks.Add(WorkoutBlock.Warmup(duration, RandomFraction(random), RandomFraction(random), RandomCadence(random), RandomTexts(random, duration), mode));
                        break;
                    case 1:
                        blocks.Add(WorkoutBlock.SteadyState(duration, RandomFraction(random), RandomCadence(random), RandomTexts(random, duration), mode));
                        break;
                    case 2:
                        int repeat = random.Next(1, 7);
                        double on = HalfSeconds(random, 2, 600);
                        double off = random.Next(0, 5) == 0 ? 0.0 : HalfSeconds(random, 1, 600);
                        CadenceTarget? offCadence = random.Next(0, 3) == 0 ? CadenceTarget.Exact(random.Next(50, 100)) : (CadenceTarget?)null;
                        blocks.Add(WorkoutBlock.IntervalsT(repeat, on, RandomFraction(random), off, RandomFraction(random), RandomCadence(random), offCadence, RandomTexts(random, repeat * (on + off)), mode));
                        break;
                    case 3:
                        blocks.Add(WorkoutBlock.Ramp(duration, RandomFraction(random), RandomFraction(random), RandomCadence(random), RandomTexts(random, duration), mode));
                        break;
                    case 4:
                        blocks.Add(WorkoutBlock.FreeRide(duration, RandomCadence(random), RandomTexts(random, duration)));
                        break;
                    case 5:
                        blocks.Add(WorkoutBlock.Cooldown(duration, RandomFraction(random), RandomFraction(random), RandomCadence(random), RandomTexts(random, duration), mode));
                        break;
                    default:
                        blocks.Add(WorkoutBlock.MaxEffort(duration, RandomTexts(random, duration)));
                        break;
                }
            }

            return new Workout("fuzz-" + index.ToString(CultureInfo.InvariantCulture), "Fuzz " + index.ToString(CultureInfo.InvariantCulture), blocks, "Author & Co", "Description with <markup> & \"quotes\".", tags: new[] { "A", "B" });
        }

        private static string Describe(WorkoutSessionEvent e)
        {
            string cue = e.Cue == null ? string.Empty : ":" + e.Cue.Message;
            return e.Kind + "@" + e.TimeS.ToString("R", CultureInfo.InvariantCulture) + "#" + e.IntervalIndex + cue + (e.Kind == WorkoutSessionEventKind.Finished ? e.Completed.ToString() : string.Empty);
        }

        [Test]
        public void RandomWorkoutsSurviveTheZwoRoundTrip()
        {
            var random = new Random(31);
            for (int trial = 0; trial < 200; trial++)
            {
                Workout original = RandomWorkout(random, trial);

                Workout restored = ZwoParser.Parse(ZwoWriter.Write(original), original.Id);

                AssertSameWorkout(original, restored, 250.0, "workout " + trial);
            }
        }

        [Test]
        public void TheTimelineSearchAgreesWithALinearScan()
        {
            var random = new Random(32);
            for (int trial = 0; trial < 100; trial++)
            {
                var timeline = new WorkoutTimeline(RandomWorkout(random, trial));
                for (int q = 0; q < 200; q++)
                {
                    double t = (random.NextDouble() * (timeline.TotalDurationS + 20.0)) - 10.0;

                    int expected = -1;
                    for (int i = 0; i < timeline.Intervals.Count; i++)
                    {
                        if (timeline.Intervals[i].StartS <= t && t < timeline.Intervals[i].EndS)
                        {
                            expected = i;
                        }
                    }

                    Assert.That(timeline.IndexAt(t), Is.EqualTo(expected), "workout " + trial + ", t = " + t);
                }
            }
        }

        [Test]
        public void TheTimelineTilesAndKeepsItsCuesInsideTheWorkout()
        {
            var random = new Random(33);
            for (int trial = 0; trial < 200; trial++)
            {
                Workout workout = RandomWorkout(random, trial);
                var timeline = new WorkoutTimeline(workout);

                Assert.That(timeline.Intervals[0].StartS, Is.EqualTo(0.0));
                for (int i = 1; i < timeline.Intervals.Count; i++)
                {
                    Assert.That(timeline.Intervals[i].StartS, Is.EqualTo(timeline.Intervals[i - 1].EndS), "workout " + trial + ", interval " + i);
                    Assert.That(timeline.Intervals[i].DurationS, Is.GreaterThan(0.0), "workout " + trial + ", interval " + i);
                }

                Assert.That(timeline.Intervals.Last().EndS, Is.EqualTo(timeline.TotalDurationS));
                Assert.That(timeline.TotalDurationS, Is.EqualTo(workout.TotalDurationS).Within(1e-6));
                Assert.That(timeline.TextCues.All(c => c.TimeS >= 0.0 && c.TimeS <= timeline.TotalDurationS && c.IntervalIndex >= 0 && c.IntervalIndex < timeline.Intervals.Count), Is.True);
                Assert.That(timeline.TextCues.Count, Is.EqualTo(workout.Blocks.Sum(b => b.TextEvents.Count)));
            }
        }

        [Test]
        public void ATargetNeverLeavesTheRangeOfItsIntervalsEnds()
        {
            var random = new Random(34);
            for (int trial = 0; trial < 100; trial++)
            {
                var timeline = new WorkoutTimeline(RandomWorkout(random, trial));
                double ftp = 150.0 + (random.NextDouble() * 200.0);
                foreach (TimelineInterval interval in timeline.Intervals)
                {
                    for (int k = 0; k <= 10; k++)
                    {
                        double t = interval.StartS + (interval.DurationS * k / 10.0);
                        double? target = interval.TargetPowerW(t, ftp);
                        if (!interval.HasPowerTarget)
                        {
                            Assert.That(target, Is.Null);
                            continue;
                        }

                        double start = interval.PowerStart!.Value.ToWatts(ftp);
                        double end = interval.PowerEnd!.Value.ToWatts(ftp);
                        Assert.That(target!.Value, Is.InRange(Math.Min(start, end) - 1e-9, Math.Max(start, end) + 1e-9));
                    }
                }
            }
        }

        [Test]
        public void TheEventsDoNotDependOnHowTheClockIsStepped()
        {
            var random = new Random(35);
            for (int trial = 0; trial < 60; trial++)
            {
                Workout workout = RandomWorkout(random, trial);

                List<string> reference = Run(workout, new[] { workout.TotalDurationS + 100.0 });
                List<string> fineSteps = Run(workout, Enumerable.Repeat(0.02, 4000).ToArray());
                List<string> randomSteps = Run(workout, Enumerable.Range(0, 400).Select(_ => random.NextDouble() * workout.TotalDurationS / 40.0).ToArray());

                // The stepped runs end when the clock does; compare what they report so far with the same prefix of the reference.
                Assert.That(fineSteps, Is.EqualTo(reference.Take(fineSteps.Count)), "workout " + trial + " (20 ms steps)");
                Assert.That(randomSteps, Is.EqualTo(reference.Take(randomSteps.Count)), "workout " + trial + " (random steps)");
                Assert.That(reference.Last(), Does.StartWith("Finished"));
            }
        }

        [Test]
        public void EveryIntervalStartsOnceAndEveryCueIsDeliveredOnceInTimeOrder()
        {
            var random = new Random(36);
            for (int trial = 0; trial < 100; trial++)
            {
                Workout workout = RandomWorkout(random, trial);
                var session = new WorkoutSession(workout, 250.0);
                var starts = new List<int>();
                var cueTimes = new List<double>();
                var times = new List<double>();
                session.EventRaised += e =>
                {
                    times.Add(e.TimeS);
                    if (e.Kind == WorkoutSessionEventKind.IntervalStarted)
                    {
                        starts.Add(e.IntervalIndex);
                    }
                    else if (e.Kind == WorkoutSessionEventKind.TextCue)
                    {
                        cueTimes.Add(e.TimeS);
                    }
                };

                session.Start();
                while (session.State == WorkoutSessionState.Running)
                {
                    session.Advance(random.NextDouble() * 30.0);
                }

                Assert.That(starts, Is.EqualTo(Enumerable.Range(0, session.Timeline.Intervals.Count)), "workout " + trial);
                Assert.That(cueTimes, Is.EqualTo(session.Timeline.TextCues.Select(c => c.TimeS)), "workout " + trial);
                for (int i = 1; i < times.Count; i++)
                {
                    Assert.That(times[i], Is.GreaterThanOrEqualTo(times[i - 1]), "events are in time order, workout " + trial);
                }
            }
        }

        private static List<string> Run(Workout workout, double[] steps)
        {
            var session = new WorkoutSession(workout, 250.0);
            var events = new List<string>();
            session.EventRaised += e => events.Add(Describe(e));
            session.Start();
            foreach (double step in steps)
            {
                if (session.State != WorkoutSessionState.Running)
                {
                    break;
                }

                session.Advance(step);
            }

            return events;
        }
    }
}
