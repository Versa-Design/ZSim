#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Workouts;

namespace ZSim.Core.Tests.Workouts
{
    /// <summary>The builder's totals: duration, NP, IF and TSS of a workout's targets (reference values from an independent calculation).</summary>
    [TestFixture]
    public class WorkoutEstimateTests
    {
        private static PowerTarget F(double fraction)
        {
            return PowerTarget.Fraction(fraction);
        }

        [Test]
        public void AnHourAtFtpIsIfOneAndTssHundred()
        {
            var workout = new Workout("ftp", "FTP hour", new[] { WorkoutBlock.SteadyState(3600, F(1.0)) });

            WorkoutEstimate estimate = WorkoutEstimate.Of(workout, 250);

            Assert.Multiple(() =>
            {
                Assert.That(estimate.DurationS, Is.EqualTo(3600));
                Assert.That(estimate.IntensityFactor, Is.EqualTo(1.0).Within(1e-9));
                Assert.That(estimate.Tss, Is.EqualTo(100.0).Within(1e-6));
                Assert.That(estimate.NormalizedPowerW, Is.EqualTo(250.0).Within(1e-6));
            });
        }

        [Test]
        public void TheMockupWorkoutMatchesTheReference()
        {
            // Saturday Over-Unders: 65 min, IF 0.8559, TSS 79.37, mean 0.7869.
            var workout = new Workout("sat", "Saturday Over-Unders", new[]
            {
                WorkoutBlock.Warmup(600, F(0.45), F(0.75)),
                WorkoutBlock.SteadyState(300, F(0.85)),
                WorkoutBlock.IntervalsT(4, 180, F(0.95), 60, F(1.05)),
                WorkoutBlock.SteadyState(300, F(0.55)),
                WorkoutBlock.IntervalsT(4, 180, F(0.95), 60, F(1.05)),
                WorkoutBlock.FreeRide(300),
                WorkoutBlock.Cooldown(480, F(0.65), F(0.40)),
            });

            WorkoutEstimate estimate = WorkoutEstimate.Of(workout, 220);

            Assert.Multiple(() =>
            {
                Assert.That(estimate.DurationS, Is.EqualTo(3900));
                Assert.That(estimate.IntensityFactor, Is.EqualTo(0.8559325647720185).Within(1e-9));
                Assert.That(estimate.Tss, Is.EqualTo(79.36722683903061).Within(1e-6));
                Assert.That(estimate.AverageFraction, Is.EqualTo(0.786923076923077).Within(1e-9));
            });
        }

        [Test]
        public void MaxEffortCountsAt120PercentAndRampsAtTheirMiddle()
        {
            var mixed = new Workout("m", "Mixed", new[] { WorkoutBlock.SteadyState(1800, F(0.5)), WorkoutBlock.MaxEffort(30) });
            var ramp = new Workout("r", "Ramp", new[] { WorkoutBlock.Ramp(1200, F(0.5), F(1.0)) });

            WorkoutEstimate a = WorkoutEstimate.Of(mixed, 200);
            WorkoutEstimate b = WorkoutEstimate.Of(ramp, 200);

            Assert.Multiple(() =>
            {
                Assert.That(a.IntensityFactor, Is.EqualTo(0.5210667793879991).Within(1e-9));
                Assert.That(a.Tss, Is.EqualTo(13.801788252907235).Within(1e-6));
                Assert.That(b.IntensityFactor, Is.EqualTo(0.7872316124309656).Within(1e-9));
                Assert.That(b.Tss, Is.EqualTo(20.657787053688605).Within(1e-6));
                Assert.That(b.AverageFraction, Is.EqualTo(0.75).Within(1e-9));
            });
        }

        [Test]
        public void WattsAreDividedByTheFtpAndShortWorkoutsUseTheMean()
        {
            var watts = new Workout("w", "Watts", new[] { WorkoutBlock.SteadyState(3600, PowerTarget.Absolute(200)) });
            var shortOne = new Workout("s", "Short", new[] { WorkoutBlock.SteadyState(10, F(1.0)), WorkoutBlock.SteadyState(10, F(0.5)) });

            Assert.That(WorkoutEstimate.Of(watts, 250).IntensityFactor, Is.EqualTo(0.8).Within(1e-9));
            Assert.That(WorkoutEstimate.Of(shortOne, 250).IntensityFactor, Is.EqualTo(0.75).Within(1e-9));
            Assert.Throws<ArgumentOutOfRangeException>(() => WorkoutEstimate.Of(watts, 0));
        }

        [Test]
        public void EveryLibraryWorkoutHasAPlausibleEstimate()
        {
            foreach (Workout workout in WorkoutLibrary.All)
            {
                WorkoutEstimate estimate = WorkoutEstimate.Of(workout, 250);
                Assert.That(estimate.DurationS, Is.EqualTo(Math.Round(workout.TotalDurationS)), workout.Id);
                if (workout.TestProtocol == FtpTestKind.None)
                {
                    // The ramp test climbs in watts until the rider stops; its estimate means nothing.
                    Assert.That(estimate.IntensityFactor, Is.InRange(0.3, 1.3), workout.Id);
                }

                Assert.That(estimate.IntensityFactor, Is.GreaterThanOrEqualTo(estimate.AverageFraction - 1e-9), workout.Id + ": NP is never below the mean");
            }
        }
    }
}
