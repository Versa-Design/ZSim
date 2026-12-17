#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Workouts;
using static ZSim.Core.Tests.Workouts.WorkoutTestSupport;

namespace ZSim.Core.Tests.Workouts
{
    /// <summary>Power and cadence targets, text events, blocks and workouts: construction rules and conversions.</summary>
    [TestFixture]
    public class WorkoutModelTests
    {
        // ---- power ---------------------------------------------------------------------------------------------------

        [Test]
        public void PowerCanBeAFractionOfFtpOrWatts()
        {
            PowerTarget fraction = PowerTarget.Fraction(0.75);
            PowerTarget percent = PowerTarget.Percent(75.0);
            PowerTarget watts = PowerTarget.Absolute(180.0);

            Assert.Multiple(() =>
            {
                Assert.That(fraction.Unit, Is.EqualTo(PowerUnit.FractionOfFtp));
                Assert.That(fraction.IsAbsolute, Is.False);
                Assert.That(percent, Is.EqualTo(fraction));
                Assert.That(fraction.ToWatts(240.0), Is.EqualTo(180.0).Within(1e-9));
                Assert.That(watts.Unit, Is.EqualTo(PowerUnit.Watts));
                Assert.That(watts.IsAbsolute, Is.True);
                Assert.That(watts.ToWatts(240.0), Is.EqualTo(180.0), "watts ignore the FTP");
                Assert.That(watts.ToWatts(400.0), Is.EqualTo(180.0));
                Assert.That(fraction.ToFraction(240.0), Is.EqualTo(0.75));
                Assert.That(watts.ToFraction(240.0), Is.EqualTo(0.75).Within(1e-9));
                Assert.Throws<ArgumentOutOfRangeException>(() => watts.ToFraction(0.0));
                Assert.That(fraction.ToFraction(0.0), Is.EqualTo(0.75), "a fraction needs no FTP");
            });
        }

        [Test]
        public void PowerTargetsCompareByValueAndUnit()
        {
            Assert.Multiple(() =>
            {
                Assert.That(PowerTarget.Fraction(1.0) == PowerTarget.Fraction(1.0), Is.True);
                Assert.That(PowerTarget.Fraction(1.0) != PowerTarget.Absolute(1.0), Is.True, "1 W is not 100 % FTP");
                Assert.That(PowerTarget.Fraction(1.0).Equals((object)PowerTarget.Fraction(1.0)), Is.True);
                Assert.That(PowerTarget.Fraction(1.0).Equals("1"), Is.False);
                Assert.That(PowerTarget.Fraction(0.9).GetHashCode(), Is.EqualTo(PowerTarget.Fraction(0.9).GetHashCode()));
                Assert.That(PowerTarget.Fraction(0.755).ToString(), Is.EqualTo("75.5 % FTP"));
                Assert.That(PowerTarget.Absolute(250.0).ToString(), Is.EqualTo("250 W"));
            });
        }

        // ---- cadence -------------------------------------------------------------------------------------------------

        [Test]
        public void CadenceIsAValueOrARange()
        {
            CadenceTarget exact = CadenceTarget.Exact(90);
            CadenceTarget range = CadenceTarget.Range(85, 95);

            Assert.Multiple(() =>
            {
                Assert.That(exact.IsRange, Is.False);
                Assert.That(exact.LowRpm, Is.EqualTo(90));
                Assert.That(exact.HighRpm, Is.EqualTo(90));
                Assert.That(exact.MidRpm, Is.EqualTo(90.0));
                Assert.That(range.IsRange, Is.True);
                Assert.That(range.MidRpm, Is.EqualTo(90.0));
                Assert.That(range.Contains(85.0), Is.True);
                Assert.That(range.Contains(95.4), Is.True);
                Assert.That(range.Contains(96.0), Is.False);
                Assert.That(range.Contains(84.0), Is.False);
                Assert.That(exact.Contains(90.3), Is.True);
                Assert.That(exact.Contains(91.0), Is.False);
                Assert.That(exact.ToString(), Is.EqualTo("90 rpm"));
                Assert.That(range.ToString(), Is.EqualTo("85-95 rpm"));
                Assert.That(range == CadenceTarget.Range(85, 95), Is.True);
                Assert.That(range != exact, Is.True);
                Assert.That(range.Equals((object)CadenceTarget.Range(85, 95)), Is.True);
            });
        }

        [TestCase(0, 90)]
        [TestCase(-5, 90)]
        [TestCase(90, 251)]
        [TestCase(95, 85)]
        public void ImpossibleCadencesAreRejected(int low, int high)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => CadenceTarget.Range(low, high));
        }

        // ---- text events ---------------------------------------------------------------------------------------------

        [Test]
        public void ATextEventHasATimeAMessageAndADisplayTime()
        {
            var shown = new WorkoutTextEvent(30.0, "Go!", 4.0);
            var standard = new WorkoutTextEvent(0.0, "Hello");

            Assert.Multiple(() =>
            {
                Assert.That(shown.OffsetS, Is.EqualTo(30.0));
                Assert.That(shown.Message, Is.EqualTo("Go!"));
                Assert.That(shown.DisplayDurationS, Is.EqualTo(4.0));
                Assert.That(standard.DisplayDurationS, Is.EqualTo(10.0));
            });
        }

        [Test]
        public void ImpossibleTextEventsAreRejected()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutTextEvent(-1.0, "x"));
                Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutTextEvent(double.NaN, "x"));
                Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutTextEvent(double.PositiveInfinity, "x"));
                Assert.Throws<ArgumentNullException>(() => new WorkoutTextEvent(0.0, null!));
                Assert.Throws<ArgumentException>(() => new WorkoutTextEvent(0.0, "   "));
                Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutTextEvent(0.0, "x", 0.0));
                Assert.Throws<ArgumentOutOfRangeException>(() => new WorkoutTextEvent(0.0, "x", -3.0));
            });
        }

        // ---- blocks --------------------------------------------------------------------------------------------------

        [Test]
        public void AWarmupRampsFromItsStartToItsEnd()
        {
            WorkoutBlock block = WorkoutBlock.Warmup(300.0, F(0.4), F(0.7), CadenceTarget.Exact(90));

            Assert.Multiple(() =>
            {
                Assert.That(block.Type, Is.EqualTo(WorkoutBlockType.Warmup));
                Assert.That(block.DurationS, Is.EqualTo(300.0));
                Assert.That(block.PowerStart, Is.EqualTo(F(0.4)));
                Assert.That(block.PowerEnd, Is.EqualTo(F(0.7)));
                Assert.That(block.IsRamp, Is.True);
                Assert.That(block.HasPowerTarget, Is.True);
                Assert.That(block.Cadence, Is.EqualTo(CadenceTarget.Exact(90)));
                Assert.That(block.Repeat, Is.EqualTo(1));
                Assert.That(block.Mode, Is.EqualTo(WorkoutControlMode.Erg));
                Assert.That(block.TextEvents, Is.Empty);
            });
        }

        [Test]
        public void ASteadyStateHoldsOnePower()
        {
            WorkoutBlock block = WorkoutBlock.SteadyState(600.0, F(0.9));

            Assert.Multiple(() =>
            {
                Assert.That(block.Type, Is.EqualTo(WorkoutBlockType.SteadyState));
                Assert.That(block.PowerStart, Is.EqualTo(block.PowerEnd));
                Assert.That(block.IsRamp, Is.False);
                Assert.That(block.Cadence, Is.Null);
            });
        }

        [Test]
        public void RampsAndCooldownsMayRiseOrFall()
        {
            WorkoutBlock ramp = WorkoutBlock.Ramp(120.0, F(1.0), F(0.5));
            WorkoutBlock cooldown = WorkoutBlock.Cooldown(120.0, F(0.7), F(0.3));
            WorkoutBlock flatWarmup = WorkoutBlock.Warmup(120.0, F(0.6), F(0.6));

            Assert.Multiple(() =>
            {
                Assert.That(ramp.Type, Is.EqualTo(WorkoutBlockType.Ramp));
                Assert.That(ramp.IsRamp, Is.True);
                Assert.That(cooldown.Type, Is.EqualTo(WorkoutBlockType.Cooldown));
                Assert.That(cooldown.PowerStart, Is.EqualTo(F(0.7)));
                Assert.That(cooldown.PowerEnd, Is.EqualTo(F(0.3)));
                Assert.That(flatWarmup.IsRamp, Is.False, "start equals end");
            });
        }

        [Test]
        public void AnIntervalsBlockLastsRepeatTimesOnPlusOff()
        {
            WorkoutBlock block = WorkoutBlock.IntervalsT(5, 180.0, F(1.15), 120.0, F(0.5), CadenceTarget.Exact(100), CadenceTarget.Exact(80));

            Assert.Multiple(() =>
            {
                Assert.That(block.Type, Is.EqualTo(WorkoutBlockType.IntervalsT));
                Assert.That(block.DurationS, Is.EqualTo(5 * 300.0));
                Assert.That(block.Repeat, Is.EqualTo(5));
                Assert.That(block.OnDurationS, Is.EqualTo(180.0));
                Assert.That(block.OffDurationS, Is.EqualTo(120.0));
                Assert.That(block.OnPower, Is.EqualTo(F(1.15)));
                Assert.That(block.OffPower, Is.EqualTo(F(0.5)));
                Assert.That(block.Cadence, Is.EqualTo(CadenceTarget.Exact(100)));
                Assert.That(block.OffCadence, Is.EqualTo(CadenceTarget.Exact(80)));
                Assert.That(block.PowerStart, Is.Null);
                Assert.That(block.PowerEnd, Is.Null);
                Assert.That(block.HasPowerTarget, Is.True);
                Assert.That(block.IsRamp, Is.False);
            });
        }

        [Test]
        public void FreeRideAndMaxEffortHaveNoTargetAndAreNeverErg()
        {
            WorkoutBlock free = WorkoutBlock.FreeRide(600.0, CadenceTarget.Exact(85));
            WorkoutBlock max = WorkoutBlock.MaxEffort(15.0);

            Assert.Multiple(() =>
            {
                Assert.That(free.Type, Is.EqualTo(WorkoutBlockType.FreeRide));
                Assert.That(free.HasPowerTarget, Is.False);
                Assert.That(free.PowerStart, Is.Null);
                Assert.That(free.Mode, Is.EqualTo(WorkoutControlMode.Sim));
                Assert.That(free.Cadence, Is.EqualTo(CadenceTarget.Exact(85)));
                Assert.That(max.Type, Is.EqualTo(WorkoutBlockType.MaxEffort));
                Assert.That(max.HasPowerTarget, Is.False);
                Assert.That(max.Mode, Is.EqualTo(WorkoutControlMode.Sim));
                Assert.That(max.DurationS, Is.EqualTo(15.0));
            });
        }

        [Test]
        public void TheControlModeCanBeSetPerBlock()
        {
            WorkoutBlock sim = WorkoutBlock.SteadyState(60.0, F(0.5), mode: WorkoutControlMode.Sim);
            WorkoutBlock intervalsInSim = WorkoutBlock.IntervalsT(2, 30.0, F(1.0), 30.0, F(0.5), mode: WorkoutControlMode.Sim);

            Assert.Multiple(() =>
            {
                Assert.That(sim.Mode, Is.EqualTo(WorkoutControlMode.Sim));
                Assert.That(intervalsInSim.Mode, Is.EqualTo(WorkoutControlMode.Sim));
                Assert.That(WorkoutBlock.Warmup(60.0, F(0.4), F(0.5), mode: WorkoutControlMode.Sim).Mode, Is.EqualTo(WorkoutControlMode.Sim));
            });
        }

        [Test]
        public void TextEventsAreSortedByTime()
        {
            WorkoutBlock block = WorkoutBlock.SteadyState(
                600.0,
                F(0.8),
                textEvents: new[] { Say(300.0, "middle"), Say(0.0, "first"), Say(600.0, "end of the block"), Say(120.0, "early") });

            Assert.That(block.TextEvents.Select(e => e.Message), Is.EqualTo(new[] { "first", "early", "middle", "end of the block" }));
        }

        [Test]
        public void AnAbsolutePowerMarksTheBlock()
        {
            Assert.Multiple(() =>
            {
                Assert.That(WorkoutBlock.SteadyState(60.0, PowerTarget.Absolute(200.0)).UsesAbsolutePower, Is.True);
                Assert.That(WorkoutBlock.Warmup(60.0, PowerTarget.Absolute(60.0), F(0.5)).UsesAbsolutePower, Is.True);
                Assert.That(WorkoutBlock.IntervalsT(2, 30.0, F(1.0), 30.0, PowerTarget.Absolute(100.0)).UsesAbsolutePower, Is.True);
                Assert.That(WorkoutBlock.SteadyState(60.0, F(0.5)).UsesAbsolutePower, Is.False);
                Assert.That(WorkoutBlock.FreeRide(60.0).UsesAbsolutePower, Is.False);
            });
        }

        [Test]
        public void ImpossibleBlocksAreRejected()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.SteadyState(0.0, F(0.5)), "zero duration");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.SteadyState(-1.0, F(0.5)), "negative duration");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.SteadyState(double.NaN, F(0.5)), "NaN duration");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.SteadyState(86401.0, F(0.5)), "longer than a day");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.SteadyState(60.0, F(-0.1)), "negative power");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.SteadyState(60.0, F(11.0)), "1100 % of FTP");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.SteadyState(60.0, PowerTarget.Absolute(3500.0)), "3500 W");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.SteadyState(60.0, F(double.NaN)), "NaN power");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.Ramp(60.0, F(0.5), F(-1.0)), "negative end");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.IntervalsT(0, 30.0, F(1.0), 30.0, F(0.5)), "no repeats");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.IntervalsT(1001, 30.0, F(1.0), 30.0, F(0.5)), "too many repeats");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.IntervalsT(2, 0.0, F(1.0), 30.0, F(0.5)), "no on time");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.IntervalsT(2, 30.0, F(1.0), -1.0, F(0.5)), "negative off time");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.FreeRide(0.0), "free ride of no time");
                Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutBlock.MaxEffort(-5.0), "max effort of negative time");
                Assert.That(WorkoutBlock.IntervalsT(2, 30.0, F(1.0), 0.0, F(0.5)).DurationS, Is.EqualTo(60.0), "no recovery is allowed");
            });
        }

        [Test]
        public void ATextEventAfterTheEndOfItsBlockIsRejected()
        {
            Assert.Throws<ArgumentException>(() => WorkoutBlock.SteadyState(60.0, F(0.5), textEvents: new[] { Say(61.0, "late") }));
            Assert.DoesNotThrow(() => WorkoutBlock.SteadyState(60.0, F(0.5), textEvents: new[] { Say(60.0, "at the very end") }));

            // The offset of an intervals block counts over the whole set.
            Assert.DoesNotThrow(() => WorkoutBlock.IntervalsT(3, 60.0, F(1.0), 30.0, F(0.5), textEvents: new[] { Say(269.0, "last repeat, last seconds") }));
            Assert.Throws<ArgumentException>(() => WorkoutBlock.IntervalsT(3, 60.0, F(1.0), 30.0, F(0.5), textEvents: new[] { Say(271.0, "after the set") }));
        }

        // ---- workouts ------------------------------------------------------------------------------------------------

        [Test]
        public void AWorkoutSumsItsBlocks()
        {
            Workout workout = TimelineWorkout();

            Assert.Multiple(() =>
            {
                Assert.That(workout.Id, Is.EqualTo("timeline-workout"));
                Assert.That(workout.Name, Is.EqualTo("Timeline workout"));
                Assert.That(workout.Blocks, Has.Count.EqualTo(4));
                Assert.That(workout.TotalDurationS, Is.EqualTo(750.0));
                Assert.That(workout.Author, Is.Empty);
                Assert.That(workout.Description, Is.Empty);
                Assert.That(workout.SportType, Is.EqualTo("bike"));
                Assert.That(workout.Tags, Is.Empty);
                Assert.That(workout.TestProtocol, Is.EqualTo(FtpTestKind.None));
                Assert.That(workout.UsesAbsolutePower, Is.False);
            });
        }

        [Test]
        public void AWorkoutKeepsItsMetadata()
        {
            var workout = new Workout(
                "id",
                "Name",
                new[] { WorkoutBlock.FreeRide(60.0) },
                "Author",
                "Description",
                "bike",
                new[] { "A", "B" },
                FtpTestKind.Ramp);

            Assert.Multiple(() =>
            {
                Assert.That(workout.Author, Is.EqualTo("Author"));
                Assert.That(workout.Description, Is.EqualTo("Description"));
                Assert.That(workout.Tags, Is.EqualTo(new[] { "A", "B" }));
                Assert.That(workout.TestProtocol, Is.EqualTo(FtpTestKind.Ramp));
            });
        }

        [Test]
        public void ABadWorkoutIsRejected()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentException>(() => new Workout("id", "Name", Array.Empty<WorkoutBlock>()));
                Assert.Throws<ArgumentNullException>(() => new Workout("id", "Name", null!));
                Assert.Throws<ArgumentNullException>(() => new Workout(null!, "Name", new[] { WorkoutBlock.FreeRide(60.0) }));
                Assert.Throws<ArgumentNullException>(() => new Workout("id", null!, new[] { WorkoutBlock.FreeRide(60.0) }));
                Assert.Throws<ArgumentException>(() => new Workout("id", "Name", new WorkoutBlock[] { WorkoutBlock.FreeRide(60.0), null! }));
            });
        }

        [Test]
        public void TheBlockListIsACopy()
        {
            var blocks = new List<WorkoutBlock> { WorkoutBlock.FreeRide(60.0) };
            var workout = new Workout("id", "Name", blocks);

            blocks.Add(WorkoutBlock.FreeRide(60.0));

            Assert.That(workout.Blocks, Has.Count.EqualTo(1));
        }
    }
}
