#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Physics;

namespace ZSim.Core.Tests.Physics
{
    [TestFixture]
    public class RiderDynamicsTests
    {
        private const double Dt = 0.02;

        [Test]
        public void TheReferenceRiderHasTheAppendixBMassAndCda()
        {
            RiderDynamics rider = NewRider();

            Assert.Multiple(() =>
            {
                Assert.That(rider.TotalMassKg, Is.EqualTo(83.0));
                Assert.That(rider.EffectiveMassKg, Is.EqualTo(83.9).Within(1e-12));
                Assert.That(rider.RiderCdaM2, Is.EqualTo(0.320));
                Assert.That(rider.SpeedMps, Is.EqualTo(0.0));
                Assert.That(rider.InSupertuck, Is.False);
            });
        }

        [TestCase(100.0, 0.0, 26.1)]
        [TestCase(200.0, 0.0, 33.9)]
        [TestCase(300.0, 0.0, 39.4)]
        [TestCase(250.0, 5.0, 18.0)]
        public void ARideFromStandstillSettlesOnTheAppendixBSpeed(double power, double grade, double expectedKmh)
        {
            RiderDynamics rider = NewRider();
            Ride(rider, new RiderInputs { PedalPowerW = power, GradePercent = grade }, 240.0);

            double solved = RideForceModel.SteadyStateSpeed(rider.Config, power, 83.0, grade, 0.004, 0.32) * 3.6;
            Assert.Multiple(() =>
            {
                Assert.That(rider.SpeedKmh, Is.EqualTo(expectedKmh).Within(expectedKmh * 0.02), "reference speed +-2 %");
                Assert.That(rider.SpeedKmh, Is.EqualTo(solved).Within(0.01), "the integration settles where the forces balance");
                Assert.That(rider.AccelerationMps2, Is.EqualTo(0.0).Within(1e-4));
            });
        }

        [TestCase(0.0)]
        [TestCase(10.0)]
        [TestCase(25.0)]
        public void AtRestWithoutPowerTheRiderStaysPutAndNothingIsNaN(double grade)
        {
            RiderDynamics rider = NewRider();
            for (int i = 0; i < 1000; i++)
            {
                rider.Step(Dt, new RiderInputs { GradePercent = grade });
                AssertFinite(rider);
            }

            Assert.Multiple(() =>
            {
                Assert.That(rider.SpeedMps, Is.EqualTo(0.0));
                Assert.That(rider.DistanceM, Is.EqualTo(0.0));
                Assert.That(rider.AccelerationMps2, Is.EqualTo(0.0));
            });
        }

        [Test]
        public void AtRestOnADescentTheRiderRollsAwayUnlessBraking()
        {
            RiderDynamics rolling = NewRider();
            RiderDynamics braking = NewRider();
            Ride(rolling, new RiderInputs { GradePercent = -5.0 }, 5.0);
            Ride(braking, new RiderInputs { GradePercent = -10.0, Braking = true }, 5.0);

            Assert.Multiple(() =>
            {
                Assert.That(rolling.SpeedMps, Is.GreaterThan(1.0));
                Assert.That(braking.SpeedMps, Is.EqualTo(0.0), "the brake holds the bike on -10 %");
                Assert.That(braking.DistanceM, Is.EqualTo(0.0));
            });
        }

        [Test]
        public void NonFiniteInputsNeverPoisonTheState()
        {
            RiderDynamics rider = NewRider();
            rider.Reset(8.0);
            var inputs = new RiderInputs
            {
                PedalPowerW = double.NaN,
                GradePercent = double.NaN,
                HeadwindMps = double.PositiveInfinity,
                AltitudeM = double.NaN,
                DraftSaving = double.NegativeInfinity,
            };

            Ride(rider, inputs, 2.0);

            Assert.Multiple(() =>
            {
                AssertFinite(rider);
                Assert.That(rider.NoPowerData, Is.True, "a NaN power sample is no data");
                Assert.That(rider.PedalPowerW, Is.EqualTo(0.0));
                Assert.That(rider.DraftSaving, Is.EqualTo(0.0));
                Assert.That(rider.AirDensityKgM3, Is.EqualTo(1.225));
                Assert.That(rider.SpeedMps, Is.LessThan(8.0), "it coasts");
            });
        }

        [Test]
        public void NoPowerDataMeansZeroWattsAndAFlag()
        {
            RiderDynamics rider = NewRider();
            rider.Reset(10.0);
            rider.Step(Dt, new RiderInputs { PedalPowerW = 300.0, NoPowerData = true });

            Assert.Multiple(() =>
            {
                Assert.That(rider.NoPowerData, Is.True);
                Assert.That(rider.PedalPowerW, Is.EqualTo(0.0));
                Assert.That(rider.Forces.PropulsionN, Is.EqualTo(0.0));
            });

            rider.Step(Dt, new RiderInputs { PedalPowerW = 300.0 });
            Assert.That(rider.NoPowerData, Is.False);
            Assert.That(rider.PedalPowerW, Is.EqualTo(300.0));
        }

        [TestCase(0.0)]
        [TestCase(400.0)]
        public void ATwentyPercentDescentIsHeldAtOneHundredKilometresPerHour(double power)
        {
            RiderDynamics rider = NewRider();
            double top = 0.0;
            for (int i = 0; i < 6000; i++)
            {
                rider.Step(Dt, new RiderInputs { PedalPowerW = power, GradePercent = -20.0 });
                top = Math.Max(top, rider.SpeedKmh);
                AssertFinite(rider);
            }

            Assert.Multiple(() =>
            {
                Assert.That(top, Is.LessThanOrEqualTo(100.0 + 1e-9));
                Assert.That(rider.SpeedKmh, Is.EqualTo(100.0).Within(1e-9));
                Assert.That(rider.AccelerationMps2, Is.EqualTo(0.0).Within(1e-9), "held at the cap");
            });
        }

        [Test]
        public void AStandingStartIsLimitedToThreeMetresPerSecondSquared()
        {
            RiderDynamics rider = NewRider();
            var inputs = new RiderInputs { PedalPowerW = 1000.0 };

            rider.Step(Dt, inputs);
            Assert.Multiple(() =>
            {
                Assert.That(rider.Forces.PropulsionN, Is.EqualTo(0.975 * 1000.0 / 0.5).Within(1e-9), "P / max(v, 0.5) at v = 0");
                Assert.That(rider.AccelerationMps2, Is.EqualTo(3.0).Within(1e-9));
                Assert.That(rider.SpeedMps, Is.EqualTo(0.06).Within(1e-12));
            });

            Ride(rider, inputs, 1.0 - Dt);
            Assert.That(rider.SpeedMps, Is.EqualTo(3.0).Within(1e-9), "clamped for the whole first second");
        }

        [Test]
        public void HardBrakingIsLimitedToThreeMetresPerSecondSquared()
        {
            RiderDynamics rider = NewRider();
            rider.Reset(50.0 / 3.6);
            rider.Step(Dt, new RiderInputs { Braking = true });

            Assert.Multiple(() =>
            {
                Assert.That(rider.Forces.BrakeN, Is.EqualTo(0.4 * 83.0 * 9.81).Within(1e-9));
                Assert.That(rider.AccelerationMps2, Is.EqualTo(-3.0).Within(1e-9));
            });
        }

        [Test]
        public void BrakingOnASteepDescentUsesTheFullBrakeForce()
        {
            RiderDynamics rider = NewRider();
            rider.Reset(50.0 / 3.6);
            rider.Step(Dt, new RiderInputs { GradePercent = -20.0, Braking = true });

            double expected = rider.Forces.NetN / rider.EffectiveMassKg;
            Assert.Multiple(() =>
            {
                Assert.That(expected, Is.GreaterThan(-3.0), "below the clamp");
                Assert.That(rider.AccelerationMps2, Is.EqualTo(expected).Within(1e-9));
            });
        }

        [Test]
        public void CoastingDeceleratesByRollingAndAirDrag()
        {
            RiderDynamics rider = NewRider();
            rider.Reset(40.0 / 3.6);
            rider.Step(Dt, default);

            double expected = -(RideForceModel.RollingForce(rider.Config, 83.0, 0.0, 0.004) + RideForceModel.AeroForce(1.225, 0.32, 40.0 / 3.6, 0.0)) / 83.9;
            Assert.That(rider.AccelerationMps2, Is.EqualTo(expected).Within(1e-9));

            Ride(rider, default, 60.0);
            Assert.That(rider.SpeedKmh, Is.LessThan(20.0));
        }

        [Test]
        public void DraftWindAndAltitudeReachTheAeroForce()
        {
            RiderDynamics rider = NewRider();
            rider.Reset(10.0);
            rider.Step(Dt, new RiderInputs { DraftSaving = 0.3, HeadwindMps = 2.0, AltitudeM = 2000.0 });

            double rho = 1.225 * Math.Exp(-2000.0 / 8500.0);
            Assert.Multiple(() =>
            {
                Assert.That(rider.AirDensityKgM3, Is.EqualTo(rho).Within(1e-12));
                Assert.That(rider.CdaEffectiveM2, Is.EqualTo(0.32 * 0.7).Within(1e-12));
                Assert.That(rider.Forces.AeroN, Is.EqualTo(0.5 * rho * 0.32 * 0.7 * 12.0 * 12.0).Within(1e-9));
            });
        }

        [Test]
        public void TheDraftIsCappedAtTheBunchCap()
        {
            RiderDynamics rider = NewRider();
            rider.Reset(10.0);
            rider.Step(Dt, new RiderInputs { DraftSaving = 0.9 });

            Assert.That(rider.DraftSaving, Is.EqualTo(0.5));
            Assert.That(rider.CdaEffectiveM2, Is.EqualTo(0.16).Within(1e-12));
        }

        [Test]
        public void SurfaceWetnessAndTyresSelectTheRollingResistance()
        {
            RiderDynamics road = NewRider();
            RiderDynamics mtb = NewRider(new RiderSetup(75.0, 1.80, 12.0, RidingPosition.Mountain, tyres: TyreClass.Gravel));
            road.Step(Dt, new RiderInputs { Surface = SurfaceType.Gravel, Wet = true });
            mtb.Step(Dt, new RiderInputs { Surface = SurfaceType.Dirt });

            Assert.Multiple(() =>
            {
                Assert.That(road.Crr, Is.EqualTo(0.0154).Within(1e-12));
                Assert.That(mtb.Crr, Is.EqualTo(0.0100));
                Assert.That(mtb.RiderCdaM2, Is.EqualTo(0.400));
            });
        }

        [Test]
        public void ALongStepEqualsTheSameTimeInTwentyMillisecondSteps()
        {
            RiderDynamics coarse = NewRider();
            RiderDynamics fine = NewRider();
            var inputs = new RiderInputs { PedalPowerW = 280.0, GradePercent = 2.0 };
            for (int i = 0; i < 50; i++)
            {
                coarse.Step(0.1, inputs);
                for (int j = 0; j < 5; j++)
                {
                    fine.Step(Dt, inputs);
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(coarse.SpeedMps, Is.EqualTo(fine.SpeedMps).Within(1e-12));
                Assert.That(coarse.DistanceM, Is.EqualTo(fine.DistanceM).Within(1e-9));
            });
        }

        [Test]
        public void TheModelIsDeterministic()
        {
            RiderDynamics a = NewRider();
            RiderDynamics b = NewRider();
            for (int i = 0; i < 5000; i++)
            {
                double t = i * Dt;
                var inputs = new RiderInputs
                {
                    PedalPowerW = 200.0 + (150.0 * Math.Sin(t)),
                    GradePercent = 6.0 * Math.Cos(t / 20.0),
                    HeadwindMps = 1.5,
                    DraftSaving = (i / 100) % 2 == 0 ? 0.25 : 0.0,
                };
                a.Step(Dt, inputs);
                b.Step(Dt, inputs);
            }

            Assert.Multiple(() =>
            {
                Assert.That(BitConverter.DoubleToInt64Bits(a.SpeedMps), Is.EqualTo(BitConverter.DoubleToInt64Bits(b.SpeedMps)));
                Assert.That(BitConverter.DoubleToInt64Bits(a.DistanceM), Is.EqualTo(BitConverter.DoubleToInt64Bits(b.DistanceM)));
            });
        }

        [TestCase(0.0)]
        [TestCase(-0.02)]
        [TestCase(double.NaN)]
        [TestCase(61.0)]
        public void AStepMustLastBetweenZeroAndSixtySeconds(double dt)
        {
            RiderDynamics rider = NewRider();

            Assert.Throws<ArgumentOutOfRangeException>(() => rider.Step(dt, default));
        }

        [Test]
        public void ConfigureChangesTheRiderButKeepsTheMotion()
        {
            RiderDynamics rider = NewRider();
            rider.Reset(9.0, 1234.0);
            rider.Configure(new RiderSetup(70.0, 1.75, 7.0, RidingPosition.RoadDrops));

            Assert.Multiple(() =>
            {
                Assert.That(rider.TotalMassKg, Is.EqualTo(77.0));
                Assert.That(rider.RiderCdaM2, Is.EqualTo(0.290 * rider.Config.BodyFactor(1.75, 70.0)).Within(1e-12));
                Assert.That(rider.SpeedMps, Is.EqualTo(9.0));
                Assert.That(rider.DistanceM, Is.EqualTo(1234.0));
            });
        }

        [Test]
        public void ARiderSetupWithoutMassOrHeightIsRejected()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => NewRider(default));
                Assert.Throws<ArgumentOutOfRangeException>(() => NewRider(new RiderSetup(75.0, double.NaN, 8.0)));
                Assert.Throws<ArgumentOutOfRangeException>(() => NewRider(new RiderSetup(75.0, 1.80, -1.0)));
            });
        }

        [TestCase(0.0)]
        [TestCase(6.0)]
        public void TheRidersWorkMatchesTheEnergyItGains(double grade)
        {
            // eta x integral(P dt) = delta kinetic energy + m g delta h + integral((F_roll + F_aero) v dt),
            // with the forces computed here from the formulas, not taken from the dynamics.
            RidePhysicsConfig config = RidePhysicsConfig.Default;
            RiderDynamics rider = NewRider();
            double start = RideForceModel.SteadyStateSpeed(config, 220.0, 83.0, grade, 0.004, 0.32);
            rider.Reset(start);

            double pedalWork = 0.0;
            double dissipated = 0.0;
            double climbed = 0.0;
            double sinTheta = Math.Sin(Math.Atan(grade / 100.0));
            for (int i = 0; i < 30000; i++)
            {
                double t = i * Dt;
                double power = 220.0 + (90.0 * Math.Sin(2.0 * Math.PI * t / 60.0));
                double before = rider.SpeedMps;
                rider.Step(Dt, new RiderInputs { PedalPowerW = power, GradePercent = grade });
                double mean = 0.5 * (before + rider.SpeedMps);

                pedalWork += power * Dt;
                double drag = RideForceModel.RollingForce(config, 83.0, grade, 0.004) + RideForceModel.AeroForce(1.225, 0.32, before, 0.0);
                dissipated += drag * mean * Dt;
                climbed += mean * Dt * sinTheta;
            }

            double kinetic = 0.5 * 83.9 * ((rider.SpeedMps * rider.SpeedMps) - (start * start));
            double gained = kinetic + (83.0 * 9.81 * climbed) + dissipated;
            Assert.That(gained, Is.EqualTo(0.975 * pedalWork).Within(0.975 * pedalWork * 0.002), "10 minutes, energy within 0.2 %");
        }

        [Test]
        public void StepDoesNotAllocate()
        {
            RiderDynamics rider = NewRider();
            var inputs = new RiderInputs { PedalPowerW = 250.0, GradePercent = -4.0, DraftSaving = 0.2, AltitudeM = 300.0 };
            for (int i = 0; i < 1000; i++)
            {
                rider.Step(Dt, inputs);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++)
            {
                rider.Step(Dt, inputs);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.EqualTo(0));
        }

        internal static RiderDynamics NewRider()
        {
            return NewRider(RiderSetup.Reference);
        }

        internal static RiderDynamics NewRider(RiderSetup setup)
        {
            return new RiderDynamics(RidePhysicsConfig.Default, setup);
        }

        internal static void Ride(RiderDynamics rider, RiderInputs inputs, double seconds)
        {
            int steps = (int)Math.Round(seconds / Dt);
            for (int i = 0; i < steps; i++)
            {
                rider.Step(Dt, inputs);
            }
        }

        private static void AssertFinite(RiderDynamics rider)
        {
            Assert.That(double.IsFinite(rider.SpeedMps), Is.True, "speed");
            Assert.That(double.IsFinite(rider.DistanceM), Is.True, "distance");
            Assert.That(double.IsFinite(rider.AccelerationMps2), Is.True, "acceleration");
            Assert.That(double.IsFinite(rider.Forces.NetN), Is.True, "forces");
            Assert.That(double.IsFinite(rider.CdaEffectiveM2), Is.True, "CdA");
        }
    }
}
