#nullable enable
using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Workouts;
using ZSim.Core.Workouts.Zwo;
using static ZSim.Core.Tests.Workouts.WorkoutTestSupport;

namespace ZSim.Core.Tests.Workouts
{
    /// <summary>The .zwo writer: its exact output for a workout with every feature, and the round trip through the parser.</summary>
    [TestFixture]
    public class ZwoWriterTests
    {
        private static Workout EveryFeature()
        {
            return new Workout(
                "w1",
                "Mix & Match",
                new[]
                {
                    WorkoutBlock.Warmup(300.0, F(0.4), F(0.7), CadenceTarget.Exact(90), new[] { Say(0, "Hello \"you\"") }),
                    WorkoutBlock.SteadyState(600.0, F(0.8), CadenceTarget.Range(85, 95), mode: WorkoutControlMode.Sim),
                    WorkoutBlock.IntervalsT(2, 30.0, F(1.2), 60.0, F(0.5), CadenceTarget.Exact(100), CadenceTarget.Exact(80), new[] { new WorkoutTextEvent(15.0, "Go", 4.0) }),
                    WorkoutBlock.FreeRide(120.0),
                    WorkoutBlock.MaxEffort(15.0),
                    WorkoutBlock.Cooldown(180.0, F(0.6), F(0.3)),
                },
                "Me",
                "A \"test\" & more.",
                tags: new[] { "A", "B C" });
        }

        [Test]
        public void TheOutputIsPlainZwoXml()
        {
            string expected = string.Join(
                "\n",
                "<workout_file>",
                "  <author>Me</author>",
                "  <name>Mix &amp; Match</name>",
                "  <description>A \"test\" &amp; more.</description>",
                "  <sportType>bike</sportType>",
                "  <tags>",
                "    <tag name=\"A\" />",
                "    <tag name=\"B C\" />",
                "  </tags>",
                "  <workout>",
                "    <Warmup Duration=\"300\" PowerLow=\"0.4\" PowerHigh=\"0.7\" Cadence=\"90\">",
                "      <textevent timeoffset=\"0\" message=\"Hello &quot;you&quot;\" />",
                "    </Warmup>",
                "    <SteadyState Duration=\"600\" Power=\"0.8\" CadenceLow=\"85\" CadenceHigh=\"95\" zsim_mode=\"sim\" />",
                "    <IntervalsT Repeat=\"2\" OnDuration=\"30\" OffDuration=\"60\" OnPower=\"1.2\" OffPower=\"0.5\" Cadence=\"100\" CadenceResting=\"80\">",
                "      <textevent timeoffset=\"15\" message=\"Go\" duration=\"4\" />",
                "    </IntervalsT>",
                "    <FreeRide Duration=\"120\" />",
                "    <MaxEffort Duration=\"15\" />",
                "    <Cooldown Duration=\"180\" PowerLow=\"0.6\" PowerHigh=\"0.3\" />",
                "  </workout>",
                "</workout_file>",
                string.Empty);

            string actual = ZwoWriter.Write(EveryFeature());

            Assert.That(actual, Is.EqualTo(expected));
        }

        [Test]
        public void TheOutputHasNoDeclarationNoCarriageReturnsAndEndsWithANewline()
        {
            string text = ZwoWriter.Write(EveryFeature());

            Assert.Multiple(() =>
            {
                Assert.That(text, Does.StartWith("<workout_file>"));
                Assert.That(text, Does.Not.Contain("\r"));
                Assert.That(text, Does.EndWith("</workout_file>\n"));
            });
        }

        [Test]
        public void EverythingTheWriterWritesTheParserReadsBack()
        {
            Workout original = EveryFeature();

            Workout restored = ZwoParser.Parse(ZwoWriter.Write(original));

            AssertSameWorkout(original, restored, 250.0);
        }

        [Test]
        public void TheControlModeIsWrittenOnlyWhenItIsNotTheDefaultOfTheBlock()
        {
            var workout = new Workout(
                "modes",
                "Modes",
                new[]
                {
                    WorkoutBlock.SteadyState(60.0, F(0.5)),
                    WorkoutBlock.SteadyState(60.0, F(0.5), mode: WorkoutControlMode.Sim),
                    WorkoutBlock.FreeRide(60.0),
                    WorkoutBlock.MaxEffort(15.0),
                });

            string text = ZwoWriter.Write(workout);

            Assert.Multiple(() =>
            {
                Assert.That(text.Split(new[] { "zsim_mode" }, StringSplitOptions.None).Length - 1, Is.EqualTo(1));
                Assert.That(text, Does.Contain("<SteadyState Duration=\"60\" Power=\"0.5\" zsim_mode=\"sim\" />"));
                Assert.That(ZwoParser.Parse(text).Blocks.Select(b => b.Mode), Is.EqualTo(workout.Blocks.Select(b => b.Mode)));
            });
        }

        [Test]
        public void AbsolutePowerNeedsAnFtpAndBecomesAFractionOfIt()
        {
            var workout = new Workout(
                "abs",
                "Absolute",
                new[]
                {
                    WorkoutBlock.Warmup(300.0, PowerTarget.Absolute(60.0), PowerTarget.Absolute(100.0)),
                    WorkoutBlock.SteadyState(60.0, PowerTarget.Absolute(250.0)),
                    WorkoutBlock.IntervalsT(2, 30.0, PowerTarget.Absolute(300.0), 30.0, PowerTarget.Fraction(0.5)),
                });

            string text = ZwoWriter.Write(workout, 250.0);
            Workout restored = ZwoParser.Parse(text);

            Assert.Multiple(() =>
            {
                Assert.That(workout.UsesAbsolutePower, Is.True);
                Assert.Throws<InvalidOperationException>(() => ZwoWriter.Write(workout));
                Assert.Throws<InvalidOperationException>(() => ZwoWriter.Write(workout, 0.0));
                Assert.That(text, Does.Contain("PowerLow=\"0.24\" PowerHigh=\"0.4\""));
                Assert.That(text, Does.Contain("Power=\"1\""));
                Assert.That(text, Does.Contain("OnPower=\"1.2\" OffPower=\"0.5\""));
                Assert.That(restored.UsesAbsolutePower, Is.False, "a .zwo holds only fractions");
                AssertSameWorkout(workout, restored, 250.0);
            });
        }

        [Test]
        public void AWorkoutInWattsOnlyNeedsNoFtpBecauseItIsWrittenAsAFixedPowerWorkout()
        {
            var workout = new Workout(
                "fixed",
                "Fixed",
                new[]
                {
                    WorkoutBlock.Warmup(300.0, PowerTarget.Absolute(60.0), PowerTarget.Absolute(100.0)),
                    WorkoutBlock.SteadyState(60.0, PowerTarget.Absolute(250.0)),
                    WorkoutBlock.IntervalsT(2, 30.0, PowerTarget.Absolute(380.0), 30.0, PowerTarget.Absolute(125.0)),
                    WorkoutBlock.Cooldown(120.0, PowerTarget.Absolute(100.0), PowerTarget.Absolute(50.0)),
                    WorkoutBlock.FreeRide(60.0),
                });

            string text = ZwoWriter.Write(workout);
            Workout restored = ZwoParser.Parse(text);

            Assert.Multiple(() =>
            {
                Assert.That(text, Does.Contain("<ftpOverride>100</ftpOverride>"));
                Assert.That(text, Does.Contain("PowerLow=\"0.6\" PowerHigh=\"1\""));
                Assert.That(text, Does.Contain("Power=\"2.5\""));
                Assert.That(text, Does.Contain("OnPower=\"3.8\" OffPower=\"1.25\""));
                Assert.That(restored.UsesAbsolutePower, Is.True, "the override brings the watts back");
                AssertSameWorkout(workout, restored, 180.0);
                AssertSameWorkout(workout, restored, 400.0);
            });
        }

        [Test]
        public void GivingTheFtpWritesFractionsOfItEvenForAWorkoutInWattsOnly()
        {
            var workout = new Workout("fixed", "Fixed", new[] { WorkoutBlock.SteadyState(60.0, PowerTarget.Absolute(250.0)) });

            string text = ZwoWriter.Write(workout, 200.0);

            Assert.Multiple(() =>
            {
                Assert.That(text, Does.Not.Contain("ftpOverride"));
                Assert.That(text, Does.Contain("Power=\"1.25\""));
            });
        }

        [Test]
        public void AWorkoutWithoutWattsNeverGetsAnOverride()
        {
            Assert.That(ZwoWriter.Write(EveryFeature()), Does.Not.Contain("ftpOverride"));
        }

        [Test]
        public void AFractionWorkoutIgnoresTheFtp()
        {
            Workout workout = EveryFeature();

            Assert.That(ZwoWriter.Write(workout, 300.0), Is.EqualTo(ZwoWriter.Write(workout)));
        }

        [Test]
        public void FractionalDurationsKeepTheirDecimals()
        {
            var workout = new Workout("d", "D", new[] { WorkoutBlock.SteadyState(37.5, F(0.725), textEvents: new[] { new WorkoutTextEvent(12.25, "x", 7.5) }) });

            string text = ZwoWriter.Write(workout);

            Assert.Multiple(() =>
            {
                Assert.That(text, Does.Contain("Duration=\"37.5\" Power=\"0.725\""));
                Assert.That(text, Does.Contain("timeoffset=\"12.25\""));
                Assert.That(text, Does.Contain("duration=\"7.5\""));
                AssertSameWorkout(workout, ZwoParser.Parse(text), 250.0);
            });
        }

        [Test]
        public void ACadenceRangeOnTheRestingPartBecomesItsMiddle()
        {
            var workout = new Workout(
                "r",
                "R",
                new[] { WorkoutBlock.IntervalsT(2, 30.0, F(1.0), 30.0, F(0.5), null, CadenceTarget.Range(60, 70)) });

            Workout restored = ZwoParser.Parse(ZwoWriter.Write(workout));

            Assert.That(restored.Blocks[0].OffCadence, Is.EqualTo(CadenceTarget.Exact(65)));
        }

        [Test]
        public void EveryCorpusFileSurvivesAParseWriteParseRoundTrip()
        {
            foreach (string file in WorkoutCorpus())
            {
                Workout first = ZwoParser.ParseFile(file).Workout;

                Workout second = ZwoParser.Parse(ZwoWriter.Write(first), first.Id);

                AssertSameWorkout(first, second, 250.0, Path.GetFileName(file));
            }
        }

        [Test]
        public void FilesAreWrittenAsUtf8WithoutAByteOrderMarkAndReadBack()
        {
            string path = Path.Combine(Path.GetTempPath(), "zsim-" + Guid.NewGuid().ToString("N") + ".zwo");
            try
            {
                Workout workout = EveryFeature();
                ZwoWriter.WriteFile(workout, path);

                byte[] bytes = File.ReadAllBytes(path);
                ZwoParseResult result = ZwoParser.ParseFile(path);

                Assert.Multiple(() =>
                {
                    Assert.That(bytes[0], Is.EqualTo((byte)'<'), "no byte order mark");
                    Assert.That(result.Workout.Id, Is.EqualTo(Path.GetFileNameWithoutExtension(path)));
                    AssertSameWorkout(workout, result.Workout, 250.0);
                });
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void NonAsciiTextSurvives()
        {
            var workout = new Workout(
                "u",
                "Cuesta Álvarez — 中文",
                new[] { WorkoutBlock.SteadyState(60.0, F(0.5), textEvents: new[] { Say(0, "¡Vamos! ¿Qué tal?") }) },
                "María",
                "Cañón — épico");
            string path = Path.Combine(Path.GetTempPath(), "zsim-" + Guid.NewGuid().ToString("N") + ".zwo");
            try
            {
                ZwoWriter.WriteFile(workout, path);

                Workout restored = ZwoParser.ParseFile(path).Workout;

                AssertSameWorkout(workout, restored, 250.0);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void NullWorkoutIsAnArgumentError()
        {
            Assert.Throws<ArgumentNullException>(() => ZwoWriter.Write(null!));
        }

        private static string[] WorkoutCorpus()
        {
            return CorpusFiles().Where(f => !IsMalformed(f)).ToArray();
        }
    }
}
