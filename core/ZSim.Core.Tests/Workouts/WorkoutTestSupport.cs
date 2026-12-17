#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Tests.Routes;
using ZSim.Core.Workouts;

namespace ZSim.Core.Tests.Workouts
{
    /// <summary>Helpers shared by the workout tests: the corpus folder, small workouts and a structural comparison.</summary>
    internal static class WorkoutTestSupport
    {
        public static string CorpusDirectory
        {
            get { return TestRoutes.TestDataPath("workouts"); }
        }

        public static string CorpusFile(string name)
        {
            return Path.Combine(CorpusDirectory, name);
        }

        /// <summary>Every .zwo of the corpus, valid and malformed, sorted by name.</summary>
        public static string[] CorpusFiles()
        {
            string[] files = Directory.GetFiles(CorpusDirectory, "*.zwo");
            Array.Sort(files, StringComparer.Ordinal);
            return files;
        }

        public static bool IsMalformed(string path)
        {
            return Path.GetFileName(path).StartsWith("malformed", StringComparison.Ordinal);
        }

        public static WorkoutTextEvent Say(double offsetS, string message)
        {
            return new WorkoutTextEvent(offsetS, message);
        }

        public static PowerTarget F(double fraction)
        {
            return PowerTarget.Fraction(fraction);
        }

        /// <summary>
        /// A 750 s workout used by the timeline tests: warm-up 0-300 s (40 % to 80 %), three repeats of 60 s at 120 % and 30 s at 50 %
        /// (300-570 s), a free ride 570-690 s and a cool-down 690-750 s (60 % to 30 %).
        /// </summary>
        public static Workout TimelineWorkout()
        {
            return new Workout(
                "timeline-workout",
                "Timeline workout",
                new[]
                {
                    WorkoutBlock.Warmup(300.0, F(0.4), F(0.8), CadenceTarget.Exact(90)),
                    WorkoutBlock.IntervalsT(3, 60.0, F(1.2), 30.0, F(0.5), CadenceTarget.Range(95, 105), CadenceTarget.Exact(80)),
                    WorkoutBlock.FreeRide(120.0),
                    WorkoutBlock.Cooldown(60.0, F(0.6), F(0.3)),
                });
        }

        /// <summary>Compares two workouts block by block; powers are compared in watts for a rider with FTP <paramref name="ftpW"/>.</summary>
        public static void AssertSameWorkout(Workout expected, Workout actual, double ftpW, string label = "")
        {
            string at = label.Length == 0 ? string.Empty : label + ": ";
            Assert.Multiple(() =>
            {
                Assert.That(actual.Name, Is.EqualTo(expected.Name), at + "name");
                Assert.That(actual.Author, Is.EqualTo(expected.Author), at + "author");
                Assert.That(actual.Description, Is.EqualTo(expected.Description), at + "description");
                Assert.That(actual.SportType, Is.EqualTo(expected.SportType), at + "sport");
                Assert.That(actual.Tags, Is.EqualTo(expected.Tags), at + "tags");
                Assert.That(actual.Blocks, Has.Count.EqualTo(expected.Blocks.Count), at + "block count");
                Assert.That(actual.TotalDurationS, Is.EqualTo(expected.TotalDurationS).Within(1e-6), at + "total duration");
                for (int i = 0; i < Math.Min(expected.Blocks.Count, actual.Blocks.Count); i++)
                {
                    AssertSameBlock(expected.Blocks[i], actual.Blocks[i], ftpW, at + "block " + i);
                }
            });
        }

        private static void AssertSameBlock(WorkoutBlock e, WorkoutBlock a, double ftpW, string at)
        {
            Assert.That(a.Type, Is.EqualTo(e.Type), at + " type");
            Assert.That(a.DurationS, Is.EqualTo(e.DurationS).Within(1e-6), at + " duration");
            Assert.That(a.Mode, Is.EqualTo(e.Mode), at + " mode");
            Assert.That(a.Repeat, Is.EqualTo(e.Repeat), at + " repeat");
            Assert.That(a.OnDurationS, Is.EqualTo(e.OnDurationS).Within(1e-6), at + " on duration");
            Assert.That(a.OffDurationS, Is.EqualTo(e.OffDurationS).Within(1e-6), at + " off duration");
            AssertSamePower(e.PowerStart, a.PowerStart, ftpW, at + " start power");
            AssertSamePower(e.PowerEnd, a.PowerEnd, ftpW, at + " end power");
            AssertSamePower(e.OnPower, a.OnPower, ftpW, at + " on power");
            AssertSamePower(e.OffPower, a.OffPower, ftpW, at + " off power");
            Assert.That(a.Cadence, Is.EqualTo(e.Cadence), at + " cadence");
            if (e.OffCadence.HasValue && e.OffCadence.Value.IsRange)
            {
                // The file format holds one resting cadence: a range keeps its middle.
                Assert.That(a.OffCadence, Is.EqualTo(CadenceTarget.Exact((int)Math.Round(e.OffCadence.Value.MidRpm))), at + " off cadence");
            }
            else
            {
                Assert.That(a.OffCadence, Is.EqualTo(e.OffCadence), at + " off cadence");
            }

            Assert.That(a.TextEvents, Has.Count.EqualTo(e.TextEvents.Count), at + " text events");
            for (int i = 0; i < Math.Min(e.TextEvents.Count, a.TextEvents.Count); i++)
            {
                Assert.That(a.TextEvents[i].OffsetS, Is.EqualTo(e.TextEvents[i].OffsetS).Within(1e-6), at + " event " + i + " offset");
                Assert.That(a.TextEvents[i].Message, Is.EqualTo(e.TextEvents[i].Message), at + " event " + i + " message");
                Assert.That(a.TextEvents[i].DisplayDurationS, Is.EqualTo(e.TextEvents[i].DisplayDurationS).Within(1e-6), at + " event " + i + " display");
            }
        }

        private static void AssertSamePower(PowerTarget? expected, PowerTarget? actual, double ftpW, string at)
        {
            Assert.That(actual.HasValue, Is.EqualTo(expected.HasValue), at + " present");
            if (expected.HasValue && actual.HasValue)
            {
                Assert.That(actual.Value.ToWatts(ftpW), Is.EqualTo(expected.Value.ToWatts(ftpW)).Within(1e-3), at);
            }
        }

        /// <summary>All blocks of the given type across a set of workouts.</summary>
        public static IEnumerable<WorkoutBlock> BlocksOfType(IEnumerable<Workout> workouts, WorkoutBlockType type)
        {
            return workouts.SelectMany(w => w.Blocks).Where(b => b.Type == type);
        }
    }
}
