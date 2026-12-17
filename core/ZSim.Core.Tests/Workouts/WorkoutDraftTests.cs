#nullable enable
using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Workouts;
using ZSim.Core.Workouts.Builder;
using ZSim.Core.Workouts.Zwo;

namespace ZSim.Core.Tests.Workouts
{
    /// <summary>The builder's editable workout: operations, steps and limits, undo, round trips and file names.</summary>
    [TestFixture]
    public class WorkoutDraftTests
    {
        private const double Ftp = 250.0;

        private static readonly WorkoutBlockType[] AllTypes = (WorkoutBlockType[])Enum.GetValues(typeof(WorkoutBlockType));

        /// <summary>Warm-up, steady, intervals, ramp, free ride, max effort, cool-down; the first block selected.</summary>
        private static WorkoutDraft EveryType()
        {
            WorkoutDraft draft = WorkoutDraft.CreateNew("Every type");
            draft.Remove(1);
            draft.Select(0);
            foreach (WorkoutBlockType type in new[] { WorkoutBlockType.SteadyState, WorkoutBlockType.IntervalsT, WorkoutBlockType.Ramp, WorkoutBlockType.FreeRide, WorkoutBlockType.MaxEffort, WorkoutBlockType.Cooldown })
            {
                Assert.That(draft.Add(type), Is.True);
            }

            draft.Select(0);
            return draft;
        }

        private static Workout RoundTrip(Workout workout)
        {
            return ZwoParser.Parse(ZwoWriter.Write(workout), workout.Id);
        }

        // ---- creating -------------------------------------------------------------------------------------------------

        [Test]
        public void ANewWorkoutHasAWarmUpAndACoolDownAndIsUnchanged()
        {
            WorkoutDraft draft = WorkoutDraft.CreateNew("  Tuesday  ");

            Assert.Multiple(() =>
            {
                Assert.That(draft.Name, Is.EqualTo("Tuesday"));
                Assert.That(draft.Blocks.Select(b => b.Type), Is.EqualTo(new[] { WorkoutBlockType.Warmup, WorkoutBlockType.Cooldown }));
                Assert.That(draft.TotalS, Is.EqualTo(900.0));
                Assert.That(draft.Selected, Is.EqualTo(0));
                Assert.That(draft.Changed, Is.False);
                Assert.That(draft.CanUndo, Is.False);
                Assert.That(WorkoutDraft.CreateNew("   ").Name, Is.EqualTo("My workout"));
            });
        }

        [Test]
        public void EveryDefaultBlockMakesAValidWorkout()
        {
            foreach (WorkoutBlockType type in AllTypes)
            {
                WorkoutDraft draft = WorkoutDraft.CreateNew("One");
                draft.Insert(type, 1);
                Workout workout = draft.ToWorkout("one");
                Assert.That(workout.Blocks[1].Type, Is.EqualTo(type), type.ToString());
                Assert.That(workout.Blocks[1].Mode, Is.EqualTo(type == WorkoutBlockType.FreeRide || type == WorkoutBlockType.MaxEffort ? WorkoutControlMode.Sim : WorkoutControlMode.Erg), type.ToString());
            }
        }

        // ---- insert, move, duplicate, remove ---------------------------------------------------------------------------

        [Test]
        public void AddGoesAfterTheSelectedBlockAndInsertClampsItsIndex()
        {
            WorkoutDraft draft = WorkoutDraft.CreateNew("Order");
            draft.Select(0);
            draft.Add(WorkoutBlockType.SteadyState);
            draft.Insert(WorkoutBlockType.MaxEffort, -5);
            draft.Insert(WorkoutBlockType.FreeRide, 99);

            Assert.Multiple(() =>
            {
                Assert.That(draft.Blocks.Select(b => b.Type), Is.EqualTo(new[] { WorkoutBlockType.MaxEffort, WorkoutBlockType.Warmup, WorkoutBlockType.SteadyState, WorkoutBlockType.Cooldown, WorkoutBlockType.FreeRide }));
                Assert.That(draft.Selected, Is.EqualTo(4));
                Assert.That(draft.Changed, Is.True);
            });
        }

        [Test]
        public void MoveDuplicateAndRemoveKeepASensibleSelection()
        {
            WorkoutDraft draft = EveryType();

            Assert.That(draft.Move(0, 99), Is.True);
            Assert.That(draft.Selected, Is.EqualTo(6));
            Assert.That(draft[6].Type, Is.EqualTo(WorkoutBlockType.Warmup));
            Assert.That(draft.Move(6, 6), Is.False);
            Assert.That(draft.Move(6, -3), Is.True);
            Assert.That(draft[0].Type, Is.EqualTo(WorkoutBlockType.Warmup));

            Assert.That(draft.Duplicate(2), Is.True);
            Assert.That(draft.Selected, Is.EqualTo(3));
            Assert.That(draft[3], Is.EqualTo(draft[2]));

            draft.Remove(7);
            Assert.That(draft.Selected, Is.EqualTo(6));
            while (draft.Count > 0)
            {
                draft.Remove(0);
            }

            Assert.That(draft.Selected, Is.EqualTo(-1));
            Assert.Throws<InvalidOperationException>(() => draft.ToWorkout("empty"));
            Assert.Throws<ArgumentOutOfRangeException>(() => draft.Remove(0));
        }

        [Test]
        public void TheDraftStopsAtAHundredBlocksAndSixHours()
        {
            WorkoutDraft draft = WorkoutDraft.CreateNew("Full");
            while (draft.Add(WorkoutBlockType.MaxEffort))
            {
            }

            Assert.That(draft.Count, Is.EqualTo(WorkoutDraft.MaxBlocks));
            Assert.That(draft.Duplicate(0), Is.False);

            WorkoutDraft longOne = WorkoutDraft.CreateNew("Long");
            longOne.Set(0, DraftField.Duration, 10 * 3600);
            Assert.That(longOne.TotalS, Is.EqualTo(WorkoutDraft.MaxTotalS));
            Assert.That(longOne.Add(WorkoutBlockType.SteadyState), Is.False);

            WorkoutDraft intervals = WorkoutDraft.CreateNew("Intervals");
            intervals.Set(0, DraftField.Duration, 5.5 * 3600);
            intervals.Add(WorkoutBlockType.IntervalsT);
            intervals.Set(1, DraftField.Repeat, 50);
            Assert.That(intervals.TotalS, Is.LessThanOrEqualTo(WorkoutDraft.MaxTotalS));
            Assert.That(intervals.ToWorkout("x").TotalDurationS, Is.LessThanOrEqualTo(WorkoutDraft.MaxTotalS));
        }

        // ---- steps and limits --------------------------------------------------------------------------------------------

        [TestCase(60.0, 1, 75.0)]
        [TestCase(285.0, 1, 300.0)]
        [TestCase(300.0, 1, 330.0)]
        [TestCase(300.0, -1, 285.0)]
        [TestCase(1200.0, -1, 1170.0)]
        [TestCase(1200.0, 1, 1260.0)]
        [TestCase(101.0, 1, 105.0)]
        [TestCase(101.0, -1, 90.0)]
        [TestCase(15.0, -1, 10.0)]
        public void TimeStepsLandOnTheGrid(double start, int direction, double expected)
        {
            WorkoutDraft draft = WorkoutDraft.CreateNew("Steps");
            draft.Set(0, DraftField.Duration, start);

            draft.Step(0, DraftField.Duration, direction);

            Assert.That(draft[0].DurationS, Is.EqualTo(expected));
        }

        [Test]
        public void PowerStepsAreFivePercentOnTheGridInsideTheLimits()
        {
            WorkoutDraft draft = WorkoutDraft.CreateNew("Power");
            draft.Insert(WorkoutBlockType.SteadyState, 1);
            draft.Set(1, DraftField.Power, 0.83);
            draft.Step(1, DraftField.Power, 1);
            Assert.That(draft[1].Power, Is.EqualTo(0.85).Within(1e-9));
            Assert.That(draft[1].PowerEnd, Is.EqualTo(0.85).Within(1e-9), "a steady block keeps one power");

            draft.Set(1, DraftField.Power, 0.83);
            draft.Step(1, DraftField.Power, -1);
            Assert.That(draft[1].Power, Is.EqualTo(0.80).Within(1e-9));

            draft.Set(1, DraftField.Power, 5.0);
            Assert.That(draft[1].Power, Is.EqualTo(WorkoutDraft.MaxPower));
            draft.Step(1, DraftField.Power, 1);
            Assert.That(draft[1].Power, Is.EqualTo(WorkoutDraft.MaxPower));
            draft.Set(1, DraftField.Power, 0.0);
            Assert.That(draft[1].Power, Is.EqualTo(WorkoutDraft.MinPower));
        }

        [Test]
        public void CadenceGoesFromOffToNinetyAndBackBelowFifty()
        {
            WorkoutDraft draft = WorkoutDraft.CreateNew("Cadence");
            draft.Step(0, DraftField.Cadence, 1);
            Assert.That(draft[0].Cadence, Is.EqualTo(CadenceTarget.Exact(WorkoutDraft.CadenceFromOffRpm)));

            draft.Set(0, DraftField.Cadence, 52);
            draft.Step(0, DraftField.Cadence, -1);
            Assert.That(draft[0].Cadence, Is.EqualTo(CadenceTarget.Exact(50)));
            draft.Step(0, DraftField.Cadence, -1);
            Assert.That(draft[0].Cadence, Is.Null);
            draft.Step(0, DraftField.Cadence, -1);
            Assert.That(draft[0].Cadence, Is.Null);

            draft.Set(0, DraftField.Cadence, 250);
            Assert.That(draft[0].Cadence, Is.EqualTo(CadenceTarget.Exact(WorkoutDraft.MaxCadenceRpm)));
        }

        [Test]
        public void IntervalValuesAreClampedAndTheSixHourLimitTakesRepeatsOff()
        {
            WorkoutDraft draft = WorkoutDraft.CreateNew("Intervals");
            draft.Insert(WorkoutBlockType.IntervalsT, 1);
            draft.Set(1, DraftField.Repeat, 80);
            draft.Set(1, DraftField.OnDuration, 2);
            draft.Set(1, DraftField.OffDuration, 4000);
            draft.Step(1, DraftField.Repeat, -1);

            DraftBlock block = draft[1];
            Assert.Multiple(() =>
            {
                // 50 x (10 s + 30 min) is more than the 5 h 45 min left beside the warm-up and cool-down: 11 repeats fit, then one off.
                Assert.That(block.Repeat, Is.EqualTo(10));
                Assert.That(block.OnDurationS, Is.EqualTo(WorkoutDraft.MinPartS));
                Assert.That(block.OffDurationS, Is.EqualTo(WorkoutDraft.MaxPartS));
                Assert.That(block.TotalS, Is.EqualTo(10 * (10 + 1800)));
                Assert.That(draft.TotalS, Is.LessThanOrEqualTo(WorkoutDraft.MaxTotalS));
            });
        }

        [Test]
        public void FieldsABlockDoesNotHaveAreIgnoredAndTargetlessBlocksStaySim()
        {
            WorkoutDraft draft = EveryType();
            DraftBlock before = draft[4];
            draft.Set(4, DraftField.Power, 1.5);
            draft.SetMode(4, WorkoutControlMode.Erg);
            draft.Set(5, DraftField.Cadence, 100);
            draft.SetMode(1, WorkoutControlMode.Sim);

            Assert.Multiple(() =>
            {
                Assert.That(draft[4], Is.EqualTo(before), "free ride has no power and stays SIM");
                Assert.That(draft[5].Cadence, Is.Null, "max effort has no cadence");
                Assert.That(draft[1].Mode, Is.EqualTo(WorkoutControlMode.Sim));
                Assert.That(draft[2].Has(DraftField.Duration), Is.False, "intervals take their time from repeats");
            });
        }

        [Test]
        public void TheMessageIsTrimmedAndCut()
        {
            WorkoutDraft draft = WorkoutDraft.CreateNew("Message");
            draft.SetMessage(0, "  Spin easy  ");
            Assert.That(draft[0].Message, Is.EqualTo("Spin easy"));
            draft.SetMessage(0, new string('x', 300));
            Assert.That(draft[0].Message.Length, Is.EqualTo(WorkoutDraft.MaxMessageLength));
        }

        // ---- undo and the changed flag --------------------------------------------------------------------------------

        [Test]
        public void UndoRestoresEveryStepExactly()
        {
            WorkoutDraft draft = EveryType();
            Workout start = draft.ToWorkout("s");
            draft.MarkSaved();
            draft.SetName("Renamed");
            draft.Step(1, DraftField.Power, 1);
            draft.Move(2, 5);
            draft.Duplicate(0);
            draft.Remove(3);
            draft.SetMessage(0, "Go");
            draft.SetMode(1, WorkoutControlMode.Sim);
            Assert.That(draft.Changed, Is.True);

            for (int i = 0; i < 7; i++)
            {
                Assert.That(draft.Undo(), Is.True);
            }

            WorkoutTestSupport.AssertSameWorkout(start, draft.ToWorkout("s"), Ftp);
            Assert.That(draft.Changed, Is.False);
            Assert.That(draft.Name, Is.EqualTo("Every type"));
        }

        [Test]
        public void UndoKeepsTheLastFiftyChangesAndNoOpsAreNotRemembered()
        {
            WorkoutDraft draft = WorkoutDraft.CreateNew("Deep");
            draft.Set(0, DraftField.Duration, 600);
            Assert.That(draft.CanUndo, Is.False, "setting the same value is no change");
            for (int i = 0; i < 60; i++)
            {
                draft.Step(0, DraftField.Duration, 1);
            }

            int undone = 0;
            while (draft.Undo())
            {
                undone++;
            }

            Assert.That(undone, Is.EqualTo(WorkoutDraft.UndoDepth));
            Assert.That(draft.Changed, Is.True, "the first ten steps are beyond the undo depth");
        }

        // ---- round trips -------------------------------------------------------------------------------------------------

        [Test]
        public void EveryBlockTypeModeCadenceAndMessageSurvivesTheZwoFile()
        {
            WorkoutDraft draft = EveryType();
            for (int i = 0; i < draft.Count; i++)
            {
                draft.SetMessage(i, "Block " + i);
                draft.Set(i, DraftField.Cadence, 80 + i * 5);
            }

            draft.Set(2, DraftField.OffCadence, 70);
            draft.SetMode(1, WorkoutControlMode.Sim);
            draft.SetMode(3, WorkoutControlMode.Sim);
            Workout built = draft.ToWorkout("built", "Rider");

            Workout back = RoundTrip(built);

            WorkoutTestSupport.AssertSameWorkout(built, back, Ftp);
            Assert.That(back.Blocks.Select(b => b.Mode), Is.EqualTo(built.Blocks.Select(b => b.Mode)));
        }

        [Test]
        public void EveryLibraryWorkoutOpensAndSavesUnchanged()
        {
            foreach (Workout workout in WorkoutLibrary.All)
            {
                WorkoutDraft draft = WorkoutDraft.FromWorkout(workout, Ftp);
                Assert.That(draft.Changed, Is.False, workout.Id);
                Workout saved = draft.ToWorkout(workout.Id, workout.Author);

                // What the builder saves is the .zwo file: it must be the file of the original.
                WorkoutTestSupport.AssertSameWorkout(RoundTrip(workout), RoundTrip(saved), Ftp, workout.Id);
                Assert.That(saved.Blocks.Select(b => b.OffCadence), Is.EqualTo(workout.Blocks.Select(b => b.OffCadence)), workout.Id + ": the draft keeps cadence ranges");
            }
        }

        [Test]
        public void EveryValidCorpusFileOpensAndSavesUnchanged()
        {
            foreach (string file in WorkoutTestSupport.CorpusFiles().Where(f => !WorkoutTestSupport.IsMalformed(f)))
            {
                Workout workout = ZwoParser.ParseFile(file).Workout;
                WorkoutDraft draft = WorkoutDraft.FromWorkout(workout, Ftp);
                Workout saved = draft.ToWorkout(workout.Id, workout.Author);
                WorkoutTestSupport.AssertSameWorkout(workout, saved, Ftp, Path.GetFileName(file));
                WorkoutTestSupport.AssertSameWorkout(workout, RoundTrip(saved), Ftp, Path.GetFileName(file) + " via .zwo");
            }
        }

        [Test]
        public void WattsBecomeFractionsAtTheRidersFtp()
        {
            var workout = new Workout("watts", "Watts", new[]
            {
                WorkoutBlock.SteadyState(600, PowerTarget.Absolute(200)),
                WorkoutBlock.IntervalsT(3, 60, PowerTarget.Absolute(300), 60, PowerTarget.Fraction(0.5)),
            });

            WorkoutDraft draft = WorkoutDraft.FromWorkout(workout, Ftp);

            Assert.Multiple(() =>
            {
                Assert.That(draft.ConvertedFromWatts, Is.True);
                Assert.That(draft[0].Power, Is.EqualTo(0.8).Within(1e-9));
                Assert.That(draft[1].OnPower, Is.EqualTo(1.2).Within(1e-9));
                Assert.That(draft[1].OffPower, Is.EqualTo(0.5).Within(1e-9));
                Assert.That(draft.ToWorkout("w").UsesAbsolutePower, Is.False);
                Assert.That(WorkoutDraft.FromWorkout(WorkoutLibrary.All[0], Ftp).ConvertedFromWatts, Is.False);
            });
        }

        [Test]
        public void ACopyTakesItsTextsThroughTheMapAndANewName()
        {
            Workout source = WorkoutLibrary.All.First(w => w.Blocks.Any(b => b.TextEvents.Count > 0));

            WorkoutDraft copy = WorkoutDraft.FromWorkout(source, Ftp, s => "[" + s + "]", "Copy");
            Workout saved = copy.ToWorkout("copy");

            Assert.Multiple(() =>
            {
                Assert.That(copy.Name, Is.EqualTo("Copy"));
                Assert.That(saved.Description, Is.EqualTo("[" + source.Description + "]"));
                Assert.That(saved.Blocks.SelectMany(b => b.TextEvents).All(e => e.Message.StartsWith("[", StringComparison.Ordinal)), Is.True);
                Assert.That(saved.Blocks.SelectMany(b => b.TextEvents).Count(), Is.EqualTo(source.Blocks.SelectMany(b => b.TextEvents).Count()));
            });
        }

        [Test]
        public void TextEventsBeyondAShortenedBlockAreLeftOut()
        {
            var workout = new Workout("cues", "Cues", new[]
            {
                WorkoutBlock.SteadyState(600, PowerTarget.Fraction(0.7), null, new[] { new WorkoutTextEvent(0, "Start"), new WorkoutTextEvent(300, "Half"), new WorkoutTextEvent(550, "Nearly") }),
            });
            WorkoutDraft draft = WorkoutDraft.FromWorkout(workout, Ftp);

            draft.Set(0, DraftField.Duration, 400);

            Assert.That(draft.ToWorkout("c").Blocks[0].TextEvents.Select(e => e.Message), Is.EqualTo(new[] { "Start", "Half" }));
            Assert.That(draft[0].Message, Is.EqualTo("Start"));
        }

        // ---- file names ---------------------------------------------------------------------------------------------------

        [Test]
        public void FileNamesAreUniqueAndAWorkoutKeepsItsOwnFile()
        {
            string folder = Path.Combine(Path.GetTempPath(), "zsim-builder-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string first = WorkoutFolderImporter.FileNameFor("Tuesday Sweet Spot", folder);
                Assert.That(Path.GetFileName(first), Is.EqualTo("tuesday-sweet-spot.zwo"));
                File.WriteAllText(first, "x");

                string second = WorkoutFolderImporter.FileNameFor("Tuesday sweet-spot!", folder);
                Assert.That(Path.GetFileName(second), Is.EqualTo("tuesday-sweet-spot-2.zwo"));
                File.WriteAllText(second, "x");
                Assert.That(Path.GetFileName(WorkoutFolderImporter.FileNameFor("Tuesday Sweet Spot", folder)), Is.EqualTo("tuesday-sweet-spot-3.zwo"));

                Assert.That(WorkoutFolderImporter.FileNameFor("Tuesday Sweet Spot", folder, first), Is.EqualTo(first), "saving over its own file");
                Assert.That(WorkoutFolderImporter.FileNameFor("Tuesday Sweet Spot", folder, second), Is.EqualTo(second), "the -2 file's own name is free to it");

                string longName = WorkoutFolderImporter.FileNameFor(string.Join(" ", Enumerable.Repeat("interval", 20)), folder);
                File.WriteAllText(longName, "x");
                string longSecond = WorkoutFolderImporter.FileNameFor(string.Join(" ", Enumerable.Repeat("interval", 20)), folder);
                Assert.That(WorkoutFolderImporter.IdForFile(longSecond), Is.Not.EqualTo(WorkoutFolderImporter.IdForFile(longName)), "the suffix survives in the id");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // ---- typing and showing values ---------------------------------------------------------------------------------

        [TestCase(DraftField.Duration, "3:00", 180.0)]
        [TestCase(DraftField.Duration, "1:02:03", 3723.0)]
        [TestCase(DraftField.OnDuration, "5", 300.0)]
        [TestCase(DraftField.OffDuration, "4,5", 270.0)]
        [TestCase(DraftField.Duration, " 0:45 ", 45.0)]
        [TestCase(DraftField.Power, "95", 0.95)]
        [TestCase(DraftField.PowerEnd, "105 %", 1.05)]
        [TestCase(DraftField.OnPower, "87,5", 0.875)]
        [TestCase(DraftField.Repeat, "6", 6.0)]
        [TestCase(DraftField.Cadence, "95 rpm", 95.0)]
        [TestCase(DraftField.Cadence, "off", 0.0)]
        [TestCase(DraftField.OffCadence, "NO", 0.0)]
        [TestCase(DraftField.OffCadence, "", 0.0)]
        public void TypedValuesAreRead(DraftField field, string text, double expected)
        {
            Assert.That(DraftText.TryParse(field, text, out double value), Is.True);
            Assert.That(value, Is.EqualTo(expected).Within(1e-9));
        }

        [TestCase(DraftField.Duration, "")]
        [TestCase(DraftField.Duration, "abc")]
        [TestCase(DraftField.Duration, "1:75")]
        [TestCase(DraftField.Duration, "1:2:3:4")]
        [TestCase(DraftField.Duration, "0")]
        [TestCase(DraftField.Power, "-5")]
        [TestCase(DraftField.Power, "x")]
        [TestCase(DraftField.Repeat, "0")]
        [TestCase(DraftField.Cadence, "-3")]
        public void NonsenseIsRefused(DraftField field, string text)
        {
            Assert.That(DraftText.TryParse(field, text, out _), Is.False);
        }

        [Test]
        public void ValuesAreShownAsTheBuilderShowsThem()
        {
            WorkoutDraft draft = EveryType();
            draft.Set(2, DraftField.Cadence, 95);

            Assert.Multiple(() =>
            {
                Assert.That(DraftText.Format(draft[0], DraftField.Duration), Is.EqualTo("10:00"));
                Assert.That(DraftText.Format(draft[0], DraftField.Power), Is.EqualTo("45"));
                Assert.That(DraftText.Format(draft[2], DraftField.Repeat), Is.EqualTo("4"));
                Assert.That(DraftText.Format(draft[2], DraftField.Cadence), Is.EqualTo("95"));
                Assert.That(DraftText.Format(draft[2], DraftField.OffCadence), Is.Null);
                Assert.That(DraftText.Clock(3723), Is.EqualTo("1:02:03"));
                Assert.That(DraftText.Clock(59.6), Is.EqualTo("1:00"));
            });
        }

        // ---- power in watts ------------------------------------------------------------------------------------------------

        [Test]
        public void WattsAndPercentAreTwoViewsOfOneTarget()
        {
            WorkoutDraft draft = WorkoutDraft.CreateNew("Watts");
            draft.Insert(WorkoutBlockType.SteadyState, 1);

            draft.SetWatts(1, DraftField.Power, 230, 220);
            Assert.That(DraftText.FormatWatts(draft[1], DraftField.Power, 220), Is.EqualTo("230"));
            Assert.That(DraftText.Format(draft[1], DraftField.Power), Is.EqualTo("105"));
            Assert.That(draft[1].PowerEnd, Is.EqualTo(draft[1].Power), "a steady block keeps one power");

            draft.Set(1, DraftField.Power, 0.90);
            Assert.That(DraftText.FormatWatts(draft[1], DraftField.Power, 220), Is.EqualTo("198"));

            Workout saved = ZwoParser.Parse(ZwoWriter.Write(draft.ToWorkout("w")), "w");
            Assert.That(saved.Blocks[1].PowerStart!.Value.ToWatts(220), Is.EqualTo(198.0).Within(0.05), "the file keeps the fraction");
        }

        [Test]
        public void WattStepsAreFiveWattsOnTheGridAndClampedToTheLimits()
        {
            WorkoutDraft draft = WorkoutDraft.CreateNew("Watts");
            draft.Insert(WorkoutBlockType.IntervalsT, 1);
            draft.SetWatts(1, DraftField.OnPower, 231, 220);

            draft.StepWatts(1, DraftField.OnPower, 1, 220);
            Assert.That(DraftText.FormatWatts(draft[1], DraftField.OnPower, 220), Is.EqualTo("235"));
            draft.StepWatts(1, DraftField.OnPower, -1, 220);
            draft.StepWatts(1, DraftField.OnPower, -1, 220);
            Assert.That(DraftText.FormatWatts(draft[1], DraftField.OnPower, 220), Is.EqualTo("225"));

            draft.SetWatts(1, DraftField.OffPower, 2000, 220);
            Assert.That(draft[1].OffPower, Is.EqualTo(WorkoutDraft.MaxPower));
            draft.SetWatts(1, DraftField.OffPower, 10, 220);
            Assert.That(draft[1].OffPower, Is.EqualTo(WorkoutDraft.MinPower));

            Assert.Throws<ArgumentException>(() => draft.SetWatts(1, DraftField.Repeat, 5, 220));
            Assert.Throws<ArgumentOutOfRangeException>(() => draft.SetWatts(1, DraftField.OnPower, 200, 0));
            Assert.That(DraftText.FormatWatts(draft[1], DraftField.Repeat, 220), Is.Null);
        }

        [TestCase("230", 230.0)]
        [TestCase("230 W", 230.0)]
        [TestCase(" 187,5w ", 187.5)]
        public void TypedWattsAreRead(string text, double expected)
        {
            Assert.That(DraftText.TryParseWatts(text, out double watts), Is.True);
            Assert.That(watts, Is.EqualTo(expected).Within(1e-9));
        }

        [TestCase("")]
        [TestCase("0")]
        [TestCase("-20")]
        [TestCase("lots")]
        public void NonsenseWattsAreRefused(string text)
        {
            Assert.That(DraftText.TryParseWatts(text, out _), Is.False);
        }
    }
}
