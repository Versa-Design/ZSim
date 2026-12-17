#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Workouts;
using ZSim.Core.Workouts.Zwo;

namespace ZSim.Core.Tests.Workouts
{
    /// <summary>The .zwo parser against the corpus in testdata/workouts and against small documents for each rule and error.</summary>
    [TestFixture]
    public class ZwoParserTests
    {
        private static string Zwo(string workoutBody, string header = "<name>Test</name>")
        {
            return "<workout_file>" + header + "<workout>" + workoutBody + "</workout></workout_file>";
        }

        // ---- the corpus ----------------------------------------------------------------------------------------------

        [Test]
        public void TheCorpusHasValidFilesAndAMalformedOne()
        {
            string[] files = WorkoutTestSupport.CorpusFiles();

            Assert.Multiple(() =>
            {
                Assert.That(files.Length, Is.GreaterThanOrEqualTo(5));
                Assert.That(files.Count(f => !WorkoutTestSupport.IsMalformed(f)), Is.GreaterThanOrEqualTo(4));
                Assert.That(files.Count(WorkoutTestSupport.IsMalformed), Is.GreaterThanOrEqualTo(1));
            });
        }

        [Test]
        public void EveryValidCorpusFileParsesWithoutWarnings()
        {
            foreach (string file in WorkoutTestSupport.CorpusFiles().Where(f => !WorkoutTestSupport.IsMalformed(f)))
            {
                ZwoParseResult result = ZwoParser.ParseFile(file);

                Assert.Multiple(() =>
                {
                    Assert.That(result.Warnings, Is.Empty, Path.GetFileName(file));
                    Assert.That(result.Workout.Blocks, Is.Not.Empty, Path.GetFileName(file));
                    Assert.That(result.Workout.Id, Is.EqualTo(Path.GetFileNameWithoutExtension(file)));
                    Assert.That(result.Workout.Name, Is.Not.Empty);
                    Assert.That(result.Workout.TotalDurationS, Is.GreaterThan(0.0));
                });
            }
        }

        [Test]
        public void EveryMalformedCorpusFileIsRefusedWithAClearError()
        {
            foreach (string file in WorkoutTestSupport.CorpusFiles().Where(WorkoutTestSupport.IsMalformed))
            {
                var ex = Assert.Throws<WorkoutFormatException>(() => ZwoParser.ParseFile(file), Path.GetFileName(file));

                Assert.That(ex!.Message, Does.Contain("not well-formed XML"), Path.GetFileName(file));
            }
        }

        [Test]
        public void TheValidCorpusUsesEveryBlockTypeAndTextEventsAndRepeats()
        {
            List<Workout> workouts = WorkoutTestSupport.CorpusFiles()
                .Where(f => !WorkoutTestSupport.IsMalformed(f))
                .Select(f => ZwoParser.ParseFile(f).Workout)
                .ToList();

            Assert.Multiple(() =>
            {
                foreach (WorkoutBlockType type in Enum.GetValues(typeof(WorkoutBlockType)))
                {
                    Assert.That(WorkoutTestSupport.BlocksOfType(workouts, type), Is.Not.Empty, "no " + type + " block in the corpus");
                }

                Assert.That(workouts.SelectMany(w => w.Blocks).SelectMany(b => b.TextEvents), Is.Not.Empty);
                Assert.That(workouts.SelectMany(w => w.Blocks).Any(b => b.Repeat > 1), Is.True);
                Assert.That(workouts.SelectMany(w => w.Blocks).Any(b => b.Cadence.HasValue && b.Cadence.Value.IsRange), Is.True, "a cadence range");
                Assert.That(workouts.SelectMany(w => w.Blocks).Any(b => b.OffCadence.HasValue), Is.True, "a resting cadence");
                Assert.That(workouts.SelectMany(w => w.Blocks).Any(b => b.IsRamp && b.PowerEnd!.Value.Value < b.PowerStart!.Value.Value), Is.True, "a falling ramp");
            });
        }

        [Test]
        public void TheSweetSpotFileIsAnOrdinaryExport()
        {
            Workout w = ZwoParser.ParseFile(WorkoutTestSupport.CorpusFile("sweet-spot-2x20.zwo")).Workout;

            Assert.Multiple(() =>
            {
                Assert.That(w.Name, Is.EqualTo("Sweet Spot 2x20 (corpus)"));
                Assert.That(w.Author, Is.EqualTo("ZSim test corpus"));
                Assert.That(w.SportType, Is.EqualTo("bike"));
                Assert.That(w.Tags, Is.EqualTo(new[] { "SWEET SPOT", "INTERVALS" }));
                Assert.That(w.Blocks.Select(b => b.Type), Is.EqualTo(new[]
                {
                    WorkoutBlockType.Warmup,
                    WorkoutBlockType.SteadyState,
                    WorkoutBlockType.SteadyState,
                    WorkoutBlockType.SteadyState,
                    WorkoutBlockType.Cooldown,
                }));
                Assert.That(w.Blocks.Select(b => b.DurationS), Is.EqualTo(new[] { 600.0, 1200.0, 300.0, 1200.0, 600.0 }));
                Assert.That(w.TotalDurationS, Is.EqualTo(3900.0));
                Assert.That(w.Blocks[0].PowerStart, Is.EqualTo(PowerTarget.Fraction(0.5)));
                Assert.That(w.Blocks[0].PowerEnd, Is.EqualTo(PowerTarget.Fraction(0.75)));
                Assert.That(w.Blocks[1].PowerStart, Is.EqualTo(PowerTarget.Fraction(0.9)));
                Assert.That(w.Blocks[1].PowerEnd, Is.EqualTo(PowerTarget.Fraction(0.9)));
                Assert.That(w.Blocks[4].PowerStart, Is.EqualTo(PowerTarget.Fraction(0.75)), "a cooldown starts at PowerLow ...");
                Assert.That(w.Blocks[4].PowerEnd, Is.EqualTo(PowerTarget.Fraction(0.4)), "... and falls to PowerHigh");
                Assert.That(w.Blocks.Select(b => b.Mode), Is.All.EqualTo(WorkoutControlMode.Erg));
            });
        }

        [Test]
        public void TheRepeatsFileHasAnIntervalsBlockAndTextEvents()
        {
            Workout w = ZwoParser.ParseFile(WorkoutTestSupport.CorpusFile("intervals-repeats-textevents.zwo")).Workout;
            WorkoutBlock warmup = w.Blocks[0];
            WorkoutBlock set = w.Blocks[1];

            Assert.Multiple(() =>
            {
                Assert.That(w.Blocks.Select(b => b.Type), Is.EqualTo(new[] { WorkoutBlockType.Warmup, WorkoutBlockType.IntervalsT, WorkoutBlockType.Cooldown }));
                Assert.That(warmup.Cadence, Is.EqualTo(CadenceTarget.Exact(90)));
                Assert.That(warmup.TextEvents.Select(e => (e.OffsetS, e.Message)), Is.EqualTo(new[] { (0.0, "Welcome! Warm up gently."), (240.0, "Halfway through the warm-up.") }));
                Assert.That(set.Repeat, Is.EqualTo(4));
                Assert.That(set.OnDurationS, Is.EqualTo(120.0));
                Assert.That(set.OffDurationS, Is.EqualTo(120.0));
                Assert.That(set.DurationS, Is.EqualTo(960.0), "4 x (120 + 120)");
                Assert.That(set.OnPower, Is.EqualTo(PowerTarget.Fraction(1.2)));
                Assert.That(set.OffPower, Is.EqualTo(PowerTarget.Fraction(0.5)));
                Assert.That(set.Cadence, Is.EqualTo(CadenceTarget.Exact(95)));
                Assert.That(set.OffCadence, Is.EqualTo(CadenceTarget.Exact(80)));
                Assert.That(set.TextEvents.Select(e => e.OffsetS), Is.EqualTo(new[] { 0.0, 115.0, 720.0 }));
                Assert.That(set.TextEvents[1].Message, Is.EqualTo("Ease off for the recovery."));
                Assert.That(set.TextEvents[1].DisplayDurationS, Is.EqualTo(5.0));
                Assert.That(set.TextEvents[0].DisplayDurationS, Is.EqualTo(WorkoutTextEvent.DefaultDisplayS));
                Assert.That(w.TotalDurationS, Is.EqualTo(480.0 + 960.0 + 300.0));
            });
        }

        [Test]
        public void TheRepeatsExpandIntoTenIntervalsOnTheTimeline()
        {
            Workout w = ZwoParser.ParseFile(WorkoutTestSupport.CorpusFile("intervals-repeats-textevents.zwo")).Workout;

            var timeline = new WorkoutTimeline(w);

            Assert.Multiple(() =>
            {
                Assert.That(timeline.Intervals, Has.Count.EqualTo(10), "warm-up, 4 x (on + off), cool-down");
                Assert.That(timeline.Intervals.Select(i => i.Phase), Is.EqualTo(new[]
                {
                    IntervalPhase.Block,
                    IntervalPhase.Work, IntervalPhase.Rest, IntervalPhase.Work, IntervalPhase.Rest,
                    IntervalPhase.Work, IntervalPhase.Rest, IntervalPhase.Work, IntervalPhase.Rest,
                    IntervalPhase.Block,
                }));
                Assert.That(timeline.Intervals.Select(i => i.StartS), Is.EqualTo(new[] { 0.0, 480.0, 600.0, 720.0, 840.0, 960.0, 1080.0, 1200.0, 1320.0, 1440.0 }));
                Assert.That(timeline.Intervals[7].RepeatIndex, Is.EqualTo(3));
                Assert.That(timeline.Intervals[7].RepeatCount, Is.EqualTo(4));
                Assert.That(timeline.TotalDurationS, Is.EqualTo(1740.0));
                Assert.That(timeline.TextCues.Select(c => c.TimeS), Is.EqualTo(new[] { 0.0, 240.0, 480.0, 595.0, 1200.0 }));
                Assert.That(timeline.TextCues.Select(c => c.IntervalIndex), Is.EqualTo(new[] { 0, 0, 1, 1, 7 }));
            });
        }

        [Test]
        public void TheRampFileHasRisingAndFallingRampsAFreeRideAndNoCadence()
        {
            Workout w = ZwoParser.ParseFile(WorkoutTestSupport.CorpusFile("ramp-freeride-cadence.zwo")).Workout;

            Assert.Multiple(() =>
            {
                Assert.That(w.Blocks.Select(b => b.Type), Is.EqualTo(new[]
                {
                    WorkoutBlockType.Warmup,
                    WorkoutBlockType.Ramp,
                    WorkoutBlockType.Ramp,
                    WorkoutBlockType.FreeRide,
                    WorkoutBlockType.SteadyState,
                    WorkoutBlockType.Cooldown,
                }));
                Assert.That(w.Blocks[1].PowerStart, Is.EqualTo(PowerTarget.Fraction(0.6)));
                Assert.That(w.Blocks[1].PowerEnd, Is.EqualTo(PowerTarget.Fraction(1.0)));
                Assert.That(w.Blocks[1].Cadence, Is.EqualTo(CadenceTarget.Range(85, 95)));
                Assert.That(w.Blocks[2].PowerStart, Is.EqualTo(PowerTarget.Fraction(1.0)));
                Assert.That(w.Blocks[2].PowerEnd, Is.EqualTo(PowerTarget.Fraction(0.5)));
                Assert.That(w.Blocks[2].IsRamp, Is.True);
                Assert.That(w.Blocks[3].HasPowerTarget, Is.False);
                Assert.That(w.Blocks[3].Mode, Is.EqualTo(WorkoutControlMode.Sim), "a free ride is never ERG");
                Assert.That(w.Blocks[3].TextEvents.Single().Message, Is.EqualTo("Free ride: pedal as you like."));
                Assert.That(w.Blocks[4].Cadence, Is.Null, "Cadence=\"0\" means no target");
                Assert.That(w.TotalDurationS, Is.EqualTo(300.0 + 600.0 + 300.0 + 600.0 + 60.0 + 300.0));
            });
        }

        [Test]
        public void TheMaxEffortFileHasEffortsWithoutTargetsAndABlockInSimMode()
        {
            Workout w = ZwoParser.ParseFile(WorkoutTestSupport.CorpusFile("max-effort-sprints.zwo")).Workout;
            List<WorkoutBlock> efforts = w.Blocks.Where(b => b.Type == WorkoutBlockType.MaxEffort).ToList();

            Assert.Multiple(() =>
            {
                Assert.That(efforts.Select(b => b.DurationS), Is.EqualTo(new[] { 15.0, 15.0, 30.0 }));
                Assert.That(efforts, Has.All.Matches<WorkoutBlock>(b => !b.HasPowerTarget && b.Mode == WorkoutControlMode.Sim));
                Assert.That(efforts[0].TextEvents.Single().Message, Is.EqualTo("SPRINT!"));
                Assert.That(efforts[2].TextEvents.Select(e => e.OffsetS), Is.EqualTo(new[] { 0.0, 20.0 }));
                Assert.That(w.Blocks[5].Type, Is.EqualTo(WorkoutBlockType.SteadyState));
                Assert.That(w.Blocks[5].Mode, Is.EqualTo(WorkoutControlMode.Sim), "zsim_mode=\"sim\"");
                Assert.That(w.Blocks[3].Mode, Is.EqualTo(WorkoutControlMode.Erg));
                Assert.That(w.TotalDurationS, Is.EqualTo(1440.0));
            });
        }

        [Test]
        public void TheFixedPowerFileTurnsItsFractionsIntoWatts()
        {
            Workout w = ZwoParser.ParseFile(WorkoutTestSupport.CorpusFile("fixed-power-ftpoverride.zwo")).Workout;

            Assert.Multiple(() =>
            {
                Assert.That(w.UsesAbsolutePower, Is.True);
                Assert.That(w.Blocks[0].PowerStart, Is.EqualTo(PowerTarget.Absolute(60.0)));
                Assert.That(w.Blocks[0].PowerEnd, Is.EqualTo(PowerTarget.Absolute(100.0)));
                Assert.That(w.Blocks.Skip(1).Take(3).Select(b => b.PowerStart!.Value.Value), Is.EqualTo(new[] { 100.0, 120.0, 140.0 }));
                Assert.That(w.Blocks[4].OnPower, Is.EqualTo(PowerTarget.Absolute(200.0)));
                Assert.That(w.Blocks[4].OffPower, Is.EqualTo(PowerTarget.Absolute(100.0)));
                Assert.That(w.Blocks[5].PowerStart, Is.EqualTo(PowerTarget.Absolute(100.0)));
                Assert.That(w.Blocks[5].PowerEnd, Is.EqualTo(PowerTarget.Absolute(50.0)));
                Assert.That(new WorkoutTimeline(w).TargetPowerW(330.0, 123.0), Is.EqualTo(100.0), "whatever the rider's FTP");
                Assert.That(new WorkoutTimeline(w).TargetPowerW(330.0, 456.0), Is.EqualTo(100.0));
            });
        }

        [Test]
        public void TheFixedFtpIsWhateverTheFileSays()
        {
            string xml = "<workout_file><name>Fixed</name><ftpOverride>200</ftpOverride><workout>"
                + "<SteadyState Duration=\"60\" Power=\"1.5\"/><Warmup Duration=\"60\" PowerLow=\"0.55\" PowerHigh=\"0.57\"/></workout></workout_file>";

            IReadOnlyList<WorkoutBlock> blocks = ZwoParser.Parse(xml).Blocks;

            Assert.Multiple(() =>
            {
                Assert.That(blocks[0].PowerStart, Is.EqualTo(PowerTarget.Absolute(300.0)));
                Assert.That(blocks[1].PowerStart, Is.EqualTo(PowerTarget.Absolute(110.0)), "0.55 x 200 W, free of floating point dust");
                Assert.That(blocks[1].PowerEnd, Is.EqualTo(PowerTarget.Absolute(114.0)));
            });
        }

        [TestCase("0")]
        [TestCase("-100")]
        [TestCase("abc")]
        [TestCase("3500")]
        public void ABadFtpOverrideIsRefused(string overrideText)
        {
            string xml = "<workout_file><name>x</name><ftpOverride>" + overrideText + "</ftpOverride><workout><SteadyState Duration=\"60\" Power=\"1\"/></workout></workout_file>";

            var ex = Assert.Throws<WorkoutFormatException>(() => ZwoParser.Parse(xml));

            Assert.That(ex!.Message, Does.Contain("ftpOverride").And.Contain("fixed FTP"));
        }

        [Test]
        public void AFixedPowerWorkoutCannotAskForMoreThanThePowerLimit()
        {
            string xml = "<workout_file><name>x</name><ftpOverride>500</ftpOverride><workout><SteadyState Duration=\"60\" Power=\"7\"/></workout></workout_file>";

            var ex = Assert.Throws<WorkoutFormatException>(() => ZwoParser.Parse(xml));

            Assert.That(ex!.Message, Does.Contain("3500 W").And.Contain("3000 W limit"));
        }

        [Test]
        public void AnEmptyFtpOverrideMeansNone()
        {
            string xml = "<workout_file><name>x</name><ftpOverride/><workout><SteadyState Duration=\"60\" Power=\"0.8\"/></workout></workout_file>";

            Assert.That(ZwoParser.Parse(xml).Blocks.Single().PowerStart, Is.EqualTo(PowerTarget.Fraction(0.8)));
        }

        [Test]
        public void GenderSpecificFtpOverridesAreIgnoredWithAWarning()
        {
            string xml = "<workout_file><name>x</name><ftpMaleOverride>250</ftpMaleOverride><ftpFemaleOverride>180</ftpFemaleOverride><workout><SteadyState Duration=\"60\" Power=\"0.8\"/></workout></workout_file>";

            ZwoParseResult result = ZwoParser.ParseWithWarnings(xml);

            Assert.Multiple(() =>
            {
                Assert.That(result.Workout.Blocks.Single().PowerStart, Is.EqualTo(PowerTarget.Fraction(0.8)));
                Assert.That(result.Warnings, Has.Some.Contain("ftpMaleOverride and ftpFemaleOverride are ignored"));
            });
        }

        [Test]
        public void TextEventsPlacedByDistanceAreDroppedWithAWarning()
        {
            string xml = Zwo("<SteadyState Duration=\"60\" Power=\"0.5\"><textevent distoffset=\"500\" message=\"At 500 m\"/><textevent timeoffset=\"5\" message=\"At 5 s\"/></SteadyState>");

            ZwoParseResult result = ZwoParser.ParseWithWarnings(xml);

            Assert.Multiple(() =>
            {
                Assert.That(result.Workout.Blocks.Single().TextEvents.Select(e => e.Message), Is.EqualTo(new[] { "At 5 s" }));
                Assert.That(result.Warnings, Has.Some.Contain("distoffset"));
            });
        }

        [Test]
        public void TheCapitalisedTextEventSpellingIsAccepted()
        {
            string xml = Zwo("<SteadyState Duration=\"60\" Power=\"0.5\"><TextEvent TimeOffset=\"12\" message=\"Hi\" Duration=\"3\"/></SteadyState>");

            WorkoutTextEvent textEvent = ZwoParser.Parse(xml).Blocks.Single().TextEvents.Single();

            Assert.Multiple(() =>
            {
                Assert.That(textEvent.OffsetS, Is.EqualTo(12.0));
                Assert.That(textEvent.Message, Is.EqualTo("Hi"));
                Assert.That(textEvent.DisplayDurationS, Is.EqualTo(3.0));
            });
        }

        // ---- what the parser accepts ---------------------------------------------------------------------------------

        [Test]
        public void NamesAreMatchedIgnoringCaseAndNamespaces()
        {
            string xml = "<Workout_File xmlns=\"http://example.com/zwo\"><NAME>Shouty</NAME><WORKOUT>"
                + "<STEADYSTATE DURATION=\"60\" POWER=\"0.5\"/><warmup duration=\"30\" powerlow=\"0.3\" powerhigh=\"0.5\"/></WORKOUT></Workout_File>";

            Workout w = ZwoParser.Parse(xml);

            Assert.Multiple(() =>
            {
                Assert.That(w.Name, Is.EqualTo("Shouty"));
                Assert.That(w.Blocks.Select(b => b.Type), Is.EqualTo(new[] { WorkoutBlockType.SteadyState, WorkoutBlockType.Warmup }));
            });
        }

        [Test]
        public void UnknownAttributesAndElementsInsideBlocksAreIgnored()
        {
            string xml = Zwo("<SteadyState Duration=\"60\" Power=\"0.5\" pace=\"0\" show_avg=\"1\" FlatRoad=\"1\" ftptest=\"1\" units=\"0\"><note>hi</note></SteadyState>");

            ZwoParseResult result = ZwoParser.ParseWithWarnings(xml);

            Assert.Multiple(() =>
            {
                Assert.That(result.Warnings, Is.Empty);
                Assert.That(result.Workout.Blocks.Single().PowerStart, Is.EqualTo(PowerTarget.Fraction(0.5)));
            });
        }

        [Test]
        public void NumbersMayCarryDecimalsExponentsAndSurroundingSpaces()
        {
            string xml = Zwo("<IntervalsT Repeat=\"3.0\" OnDuration=\" 30.5 \" OffDuration=\"1.5e1\" OnPower=\"1.0500\" OffPower=\".5\"/>");

            WorkoutBlock block = ZwoParser.Parse(xml).Blocks.Single();

            Assert.Multiple(() =>
            {
                Assert.That(block.Repeat, Is.EqualTo(3));
                Assert.That(block.OnDurationS, Is.EqualTo(30.5));
                Assert.That(block.OffDurationS, Is.EqualTo(15.0));
                Assert.That(block.OnPower, Is.EqualTo(PowerTarget.Fraction(1.05)));
                Assert.That(block.OffPower, Is.EqualTo(PowerTarget.Fraction(0.5)));
                Assert.That(block.DurationS, Is.EqualTo(3.0 * 45.5));
            });
        }

        [Test]
        public void ParsingDoesNotDependOnTheCurrentCulture()
        {
            CultureInfo original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("es-ES");

                Workout w = ZwoParser.Parse(Zwo("<SteadyState Duration=\"60\" Power=\"0.75\"/>"));

                Assert.That(w.Blocks.Single().PowerStart, Is.EqualTo(PowerTarget.Fraction(0.75)));
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }

        [Test]
        public void AnIntervalsBlockMayHaveNoRecovery()
        {
            WorkoutBlock block = ZwoParser.Parse(Zwo("<IntervalsT Repeat=\"2\" OnDuration=\"60\" OffDuration=\"0\" OnPower=\"1\" OffPower=\"0.5\"/>")).Blocks.Single();

            var timeline = new WorkoutTimeline(new Workout("x", "x", new[] { block }));

            Assert.Multiple(() =>
            {
                Assert.That(block.DurationS, Is.EqualTo(120.0));
                Assert.That(timeline.Intervals, Has.Count.EqualTo(2));
                Assert.That(timeline.Intervals.Select(i => i.Phase), Is.All.EqualTo(IntervalPhase.Work));
            });
        }

        [Test]
        public void CadenceCanBeASingleValueOrARangeAndZeroMeansNone()
        {
            string xml = Zwo(
                "<SteadyState Duration=\"60\" Power=\"0.5\" Cadence=\"92.4\"/>"
                + "<SteadyState Duration=\"60\" Power=\"0.5\" CadenceLow=\"80\" CadenceHigh=\"90\"/>"
                + "<SteadyState Duration=\"60\" Power=\"0.5\" Cadence=\"70\" CadenceLow=\"0\" CadenceHigh=\"0\"/>"
                + "<SteadyState Duration=\"60\" Power=\"0.5\" CadenceLow=\"80\"/>"
                + "<SteadyState Duration=\"60\" Power=\"0.5\" Cadence=\"0\"/>"
                + "<SteadyState Duration=\"60\" Power=\"0.5\" Cadence=\"\"/>");

            IReadOnlyList<WorkoutBlock> blocks = ZwoParser.Parse(xml).Blocks;

            Assert.Multiple(() =>
            {
                Assert.That(blocks[0].Cadence, Is.EqualTo(CadenceTarget.Exact(92)));
                Assert.That(blocks[1].Cadence, Is.EqualTo(CadenceTarget.Range(80, 90)));
                Assert.That(blocks[2].Cadence, Is.EqualTo(CadenceTarget.Exact(70)), "a zero range falls back to Cadence");
                Assert.That(blocks[3].Cadence, Is.Null, "half a range is nothing");
                Assert.That(blocks[4].Cadence, Is.Null);
                Assert.That(blocks[5].Cadence, Is.Null);
            });
        }

        [Test]
        public void DescriptionsKeepTheirTextEntitiesAndLineBreaks()
        {
            string xml = "<workout_file><name>A &amp; B</name><description>Line one.\nLine two with &lt;angle&gt; &amp; \"quotes\".</description><workout><SteadyState Duration=\"60\" Power=\"0.5\"/></workout></workout_file>";

            Workout w = ZwoParser.Parse(xml);

            Assert.Multiple(() =>
            {
                Assert.That(w.Name, Is.EqualTo("A & B"));
                Assert.That(w.Description, Is.EqualTo("Line one.\nLine two with <angle> & \"quotes\"."));
                Assert.That(w.Id, Is.EqualTo("a-b"));
            });
        }

        [Test]
        public void TheIdComesFromTheArgumentOrTheName()
        {
            string xml = Zwo("<SteadyState Duration=\"60\" Power=\"0.5\"/>", "<name>Tempo 3 x 12 — hard!</name>");

            Assert.Multiple(() =>
            {
                Assert.That(ZwoParser.Parse(xml).Id, Is.EqualTo("tempo-3-x-12-hard"));
                Assert.That(ZwoParser.Parse(xml, "my_id").Id, Is.EqualTo("my_id"));
            });
        }

        // ---- warnings ------------------------------------------------------------------------------------------------

        [Test]
        public void AMissingNameGetsADefaultAndAWarning()
        {
            ZwoParseResult result = ZwoParser.ParseWithWarnings(Zwo("<SteadyState Duration=\"60\" Power=\"0.5\"/>", string.Empty));

            Assert.Multiple(() =>
            {
                Assert.That(result.Workout.Name, Is.EqualTo("Untitled workout"));
                Assert.That(result.Workout.Id, Is.EqualTo("untitled-workout"));
                Assert.That(result.Warnings, Has.Some.Contain("no name"));
            });
        }

        [Test]
        public void ARunningWorkoutIsReadButFlagged()
        {
            ZwoParseResult result = ZwoParser.ParseWithWarnings(Zwo("<SteadyState Duration=\"60\" Power=\"0.5\"/>", "<name>Run</name><sportType>run</sportType>"));

            Assert.Multiple(() =>
            {
                Assert.That(result.Workout.SportType, Is.EqualTo("run"));
                Assert.That(result.Warnings, Has.Some.Contain("not bike"));
            });
        }

        [Test]
        public void TextEventsThatCannotBeShownAreDroppedWithAWarning()
        {
            string xml = Zwo(
                "<textevent timeoffset=\"5\" message=\"Stray\"/>"
                + "<SteadyState Duration=\"60\" Power=\"0.5\">"
                + "<textevent timeoffset=\"10\" message=\"Kept\"/>"
                + "<textevent timeoffset=\"20\" message=\"  \"/>"
                + "<textevent timeoffset=\"90\" message=\"Too late\"/>"
                + "<textevent message=\"No offset means the start\"/>"
                + "</SteadyState>");

            ZwoParseResult result = ZwoParser.ParseWithWarnings(xml);

            Assert.Multiple(() =>
            {
                Assert.That(result.Workout.Blocks.Single().TextEvents.Select(e => e.Message), Is.EqualTo(new[] { "No offset means the start", "Kept" }), "sorted by time");
                Assert.That(result.Warnings, Has.Count.EqualTo(3));
                Assert.That(result.Warnings, Has.Some.Contain("directly under <workout>"));
                Assert.That(result.Warnings, Has.Some.Contain("no message"));
                Assert.That(result.Warnings, Has.Some.Contain("after the end"));
            });
        }

        // ---- errors --------------------------------------------------------------------------------------------------

        [TestCase("", "not well-formed XML")]
        [TestCase("not xml at all", "not well-formed XML")]
        [TestCase("<workout_file><workout></workout_file>", "not well-formed XML")]
        [TestCase("<workout_file><workout><Warmup Duration=\"60\" PowerLow=\"0.5\" PowerHigh=\"0.7\"></workout></workout_file>", "not well-formed XML")]
        [TestCase("<?xml version=\"1.0\"?><!DOCTYPE workout_file [<!ENTITY x \"y\">]><workout_file><workout/></workout_file>", "not well-formed XML")]
        [TestCase("<other><workout/></other>", "root element must be 'workout_file'")]
        [TestCase("<workout_file><name>x</name></workout_file>", "no <workout> element")]
        [TestCase("<workout_file><workout/></workout_file>", "no blocks")]
        [TestCase("<workout_file><workout><Intervals Duration=\"60\"/></workout></workout_file>", "unknown block <Intervals>")]
        public void BrokenDocumentsAreRefusedWithAClearMessage(string xml, string expectedFragment)
        {
            var ex = Assert.Throws<WorkoutFormatException>(() => ZwoParser.Parse(xml));

            Assert.That(ex!.Message, Does.Contain(expectedFragment));
        }

        [TestCase("<SteadyState Power=\"0.5\"/>", "attribute Duration is missing")]
        [TestCase("<SteadyState Duration=\"60\"/>", "attribute Power is missing")]
        [TestCase("<Warmup Duration=\"60\" PowerHigh=\"0.7\"/>", "attribute PowerLow is missing")]
        [TestCase("<Cooldown Duration=\"60\" PowerLow=\"0.7\"/>", "attribute PowerHigh is missing")]
        [TestCase("<FreeRide/>", "attribute Duration is missing")]
        [TestCase("<MaxEffort/>", "attribute Duration is missing")]
        [TestCase("<IntervalsT OnDuration=\"60\" OffDuration=\"60\" OnPower=\"1\" OffPower=\"0.5\"/>", "attribute Repeat is missing")]
        [TestCase("<IntervalsT Repeat=\"2\" OffDuration=\"60\" OnPower=\"1\" OffPower=\"0.5\"/>", "attribute OnDuration is missing")]
        [TestCase("<IntervalsT Repeat=\"2\" OnDuration=\"60\" OnPower=\"1\" OffPower=\"0.5\"/>", "attribute OffDuration is missing")]
        [TestCase("<IntervalsT Repeat=\"2\" OnDuration=\"60\" OffDuration=\"60\" OffPower=\"0.5\"/>", "attribute OnPower is missing")]
        [TestCase("<IntervalsT Repeat=\"2\" OnDuration=\"60\" OffDuration=\"60\" OnPower=\"1\"/>", "attribute OffPower is missing")]
        [TestCase("<SteadyState Duration=\"abc\" Power=\"0.5\"/>", "Duration is not a number ('abc')")]
        [TestCase("<SteadyState Duration=\"60\" Power=\"NaN\"/>", "Power is not a number")]
        [TestCase("<SteadyState Duration=\"0\" Power=\"0.5\"/>", "Duration must be more than 0 s")]
        [TestCase("<SteadyState Duration=\"-60\" Power=\"0.5\"/>", "Duration must be more than 0 s")]
        [TestCase("<SteadyState Duration=\"100000\" Power=\"0.5\"/>", "at most 24 hours")]
        [TestCase("<SteadyState Duration=\"60\" Power=\"-0.1\"/>", "fraction of FTP between 0 and 10")]
        [TestCase("<SteadyState Duration=\"60\" Power=\"250\"/>", "fraction of FTP between 0 and 10")]
        [TestCase("<IntervalsT Repeat=\"0\" OnDuration=\"60\" OffDuration=\"60\" OnPower=\"1\" OffPower=\"0.5\"/>", "Repeat must be a whole number")]
        [TestCase("<IntervalsT Repeat=\"2.5\" OnDuration=\"60\" OffDuration=\"60\" OnPower=\"1\" OffPower=\"0.5\"/>", "Repeat must be a whole number")]
        [TestCase("<IntervalsT Repeat=\"5000\" OnDuration=\"60\" OffDuration=\"60\" OnPower=\"1\" OffPower=\"0.5\"/>", "Repeat must be a whole number")]
        [TestCase("<IntervalsT Repeat=\"2\" OnDuration=\"0\" OffDuration=\"60\" OnPower=\"1\" OffPower=\"0.5\"/>", "OnDuration must be more than 0 s")]
        [TestCase("<IntervalsT Repeat=\"2\" OnDuration=\"60\" OffDuration=\"-1\" OnPower=\"1\" OffPower=\"0.5\"/>", "OffDuration must be 0 s or more")]
        [TestCase("<IntervalsT Repeat=\"1000\" OnDuration=\"80000\" OffDuration=\"0\" OnPower=\"1\" OffPower=\"0.5\"/>", "more than 24 hours")]
        [TestCase("<SteadyState Duration=\"60\" Power=\"0.5\" Cadence=\"300\"/>", "Cadence must be a cadence from 0 to 250")]
        [TestCase("<SteadyState Duration=\"60\" Power=\"0.5\" Cadence=\"-5\"/>", "Cadence must be a cadence from 0 to 250")]
        [TestCase("<SteadyState Duration=\"60\" Power=\"0.5\" CadenceLow=\"95\" CadenceHigh=\"85\"/>", "CadenceLow (95) is above CadenceHigh (85)")]
        [TestCase("<SteadyState Duration=\"60\" Power=\"0.5\" zsim_mode=\"turbo\"/>", "zsim_mode must be 'erg' or 'sim'")]
        [TestCase("<FreeRide Duration=\"60\" zsim_mode=\"erg\"/>", "cannot run in ERG mode")]
        [TestCase("<MaxEffort Duration=\"60\" zsim_mode=\"erg\"/>", "cannot run in ERG mode")]
        [TestCase("<SteadyState Duration=\"60\" Power=\"0.5\"><textevent timeoffset=\"-3\" message=\"x\"/></SteadyState>", "timeoffset must be a number of seconds, 0 or more")]
        [TestCase("<SteadyState Duration=\"60\" Power=\"0.5\"><textevent timeoffset=\"soon\" message=\"x\"/></SteadyState>", "timeoffset must be a number of seconds")]
        [TestCase("<SteadyState Duration=\"60\" Power=\"0.5\"><textevent timeoffset=\"3\" message=\"x\" duration=\"0\"/></SteadyState>", "duration must be a positive number of seconds")]
        public void InvalidBlocksAreRefusedAndTheMessageNamesTheElement(string block, string expectedFragment)
        {
            var ex = Assert.Throws<WorkoutFormatException>(() => ZwoParser.Parse(Zwo(block)));

            Assert.That(ex!.Message, Does.Contain(expectedFragment));
            Assert.That(ex.Message, Does.StartWith("<" + block.Substring(1, block.IndexOfAny(new[] { ' ', '/', '>' }, 1) - 1)).Or.StartWith("<textevent"));
        }

        [Test]
        public void ErrorsNameTheLine()
        {
            string xml = "<workout_file>\n<name>x</name>\n<workout>\n<SteadyState Duration=\"60\" Power=\"0.5\"/>\n<SteadyState Duration=\"sixty\" Power=\"0.5\"/>\n</workout>\n</workout_file>";

            var ex = Assert.Throws<WorkoutFormatException>(() => ZwoParser.Parse(xml));

            Assert.That(ex!.Message, Does.Contain("line 5"));
        }

        [Test]
        public void XmlSyntaxErrorsKeepTheirInnerException()
        {
            var ex = Assert.Throws<WorkoutFormatException>(() => ZwoParser.Parse("<workout_file><oops></workout_file>"));

            Assert.That(ex!.InnerException, Is.InstanceOf<System.Xml.XmlException>());
        }

        [Test]
        public void NullTextIsAnArgumentError()
        {
            Assert.Throws<ArgumentNullException>(() => ZwoParser.Parse(null!));
        }
    }
}
