#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Physics;

namespace ZSim.Core.Tests.Physics
{
    [TestFixture]
    public class RideForceModelTests
    {
        private const double Mass = 83.0;
        private const double G = 9.81;

        private static RidePhysicsConfig Config
        {
            get { return RidePhysicsConfig.Default; }
        }

        [TestCase(5.0)]
        [TestCase(-8.0)]
        [TestCase(20.0)]
        public void GravityIsTheWeightComponentAlongTheRoad(double grade)
        {
            double x = grade / 100.0;
            double sinTheta = x / Math.Sqrt(1.0 + (x * x));

            Assert.That(RideForceModel.GravityForce(Config, Mass, grade), Is.EqualTo(Mass * G * sinTheta).Within(1e-9));
        }

        [Test]
        public void GravityHoldsBackUphillPushesDownhillAndVanishesOnTheFlat()
        {
            Assert.Multiple(() =>
            {
                Assert.That(RideForceModel.GravityForce(Config, Mass, 5.0), Is.EqualTo(40.66).Within(0.01));
                Assert.That(RideForceModel.GravityForce(Config, Mass, -5.0), Is.EqualTo(-40.66).Within(0.01));
                Assert.That(RideForceModel.GravityForce(Config, Mass, 0.0), Is.EqualTo(0.0));
            });
        }

        [TestCase(0.0)]
        [TestCase(10.0)]
        [TestCase(-15.0)]
        public void RollingResistanceUsesTheNormalForce(double grade)
        {
            double x = grade / 100.0;
            double cosTheta = 1.0 / Math.Sqrt(1.0 + (x * x));

            Assert.That(RideForceModel.RollingForce(Config, Mass, grade, 0.004), Is.EqualTo(Mass * G * 0.004 * cosTheta).Within(1e-12));
        }

        [Test]
        public void AeroDragGrowsWithTheSquareOfTheRelativeAirSpeedAndKeepsItsSign()
        {
            Assert.Multiple(() =>
            {
                Assert.That(RideForceModel.AeroForce(1.225, 0.32, 10.0, 0.0), Is.EqualTo(19.6).Within(1e-9), "still air");
                Assert.That(RideForceModel.AeroForce(1.225, 0.32, 10.0, 5.0), Is.EqualTo(44.1).Within(1e-9), "5 m/s head wind");
                Assert.That(RideForceModel.AeroForce(1.225, 0.32, 10.0, -15.0), Is.EqualTo(-4.9).Within(1e-9), "a tail wind faster than the rider pushes");
                Assert.That(RideForceModel.AeroForce(1.225, 0.32, 0.0, 0.0), Is.EqualTo(0.0));
            });
        }

        [Test]
        public void PropulsionIsEfficiencyTimesPowerOverSpeedWithAFloorAtHalfAMetrePerSecond()
        {
            Assert.Multiple(() =>
            {
                Assert.That(RideForceModel.PropulsiveForce(Config, 300.0, 10.0), Is.EqualTo(29.25).Within(1e-12));
                Assert.That(RideForceModel.PropulsiveForce(Config, 300.0, 0.2), Is.EqualTo(585.0).Within(1e-9));
                Assert.That(RideForceModel.PropulsiveForce(Config, 300.0, 0.0), Is.EqualTo(585.0).Within(1e-9));
                Assert.That(RideForceModel.PropulsiveForce(Config, 0.0, 0.0), Is.EqualTo(0.0));
            });
        }

        [Test]
        public void BrakeForceIsFourTenthsOfTheWeight()
        {
            Assert.That(RideForceModel.BrakeForce(Config, Mass), Is.EqualTo(0.4 * Mass * G).Within(1e-12));
        }

        [Test]
        public void EvaluateCombinesEveryTerm()
        {
            RideForces f = RideForceModel.Evaluate(Config, Mass, 8.0, 250.0, 4.0, 0.005, 0.30, 2.0, 1.1, braking: true);

            Assert.Multiple(() =>
            {
                Assert.That(f.PropulsionN, Is.EqualTo(RideForceModel.PropulsiveForce(Config, 250.0, 8.0)));
                Assert.That(f.GravityN, Is.EqualTo(RideForceModel.GravityForce(Config, Mass, 4.0)));
                Assert.That(f.RollingN, Is.EqualTo(RideForceModel.RollingForce(Config, Mass, 4.0, 0.005)));
                Assert.That(f.AeroN, Is.EqualTo(RideForceModel.AeroForce(1.1, 0.30, 8.0, 2.0)));
                Assert.That(f.BrakeN, Is.EqualTo(RideForceModel.BrakeForce(Config, Mass)));
                Assert.That(f.NetN, Is.EqualTo(f.PropulsionN - f.GravityN - f.RollingN - f.AeroN - f.BrakeN).Within(1e-9));
                Assert.That(RideForceModel.Evaluate(Config, Mass, 8.0, 250.0, 4.0, 0.005, 0.30, 2.0, 1.1, braking: false).BrakeN, Is.EqualTo(0.0));
            });
        }

        [TestCase(100.0, 0.0)]
        [TestCase(250.0, 5.0)]
        [TestCase(400.0, -6.0)]
        [TestCase(150.0, 12.0)]
        public void TheSteadyStateSpeedBalancesTheForces(double power, double grade)
        {
            double v = RideForceModel.SteadyStateSpeed(Config, power, Mass, grade, 0.004, 0.32);
            double resistance = RideForceModel.GravityForce(Config, Mass, grade)
                + RideForceModel.RollingForce(Config, Mass, grade, 0.004)
                + RideForceModel.AeroForce(1.225, 0.32, v, 0.0);

            Assert.That(0.975 * power, Is.EqualTo(v * resistance).Within(1e-6));
        }

        [Test]
        public void SteadyStatePowerInvertsSteadyStateSpeed()
        {
            for (double grade = -2.0; grade <= 10.0; grade += 3.0)
            {
                for (double power = 100.0; power <= 400.0; power += 75.0)
                {
                    double v = RideForceModel.SteadyStateSpeed(Config, power, Mass, grade, 0.004, 0.32);
                    double back = RideForceModel.SteadyStatePower(Config, v, Mass, grade, 0.004, 0.32);
                    Assert.That(back, Is.EqualTo(power).Within(1e-6), "grade " + grade + " %, " + power + " W");
                }
            }
        }

        [Test]
        public void APowerThatCannotMoveTheRiderGivesZero()
        {
            Assert.Multiple(() =>
            {
                Assert.That(RideForceModel.SteadyStateSpeed(Config, 50.0, 100.0, 30.0, 0.004, 0.32), Is.EqualTo(0.0), "50 W on 30 %");
                Assert.That(RideForceModel.SteadyStateSpeed(Config, 0.0, Mass, 0.0, 0.004, 0.32), Is.EqualTo(0.0), "no power on the flat");
            });
        }

        [Test]
        public void CoastingDownhillSettlesAtTheTerminalSpeed()
        {
            double v = RideForceModel.SteadyStateSpeed(Config, 0.0, Mass, -5.0, 0.004, 0.32);
            double resistance = RideForceModel.GravityForce(Config, Mass, -5.0)
                + RideForceModel.RollingForce(Config, Mass, -5.0, 0.004)
                + RideForceModel.AeroForce(1.225, 0.32, v, 0.0);

            Assert.Multiple(() =>
            {
                Assert.That(v * 3.6, Is.EqualTo(49.7).Within(0.1));
                Assert.That(resistance, Is.EqualTo(0.0).Within(1e-6));
            });
        }

        [Test]
        public void TheSteadyStateSpeedIsCappedAtTheSpeedLimit()
        {
            Assert.That(RideForceModel.SteadyStateSpeed(Config, 0.0, 100.0, -25.0, 0.004, 0.32), Is.EqualTo(100.0 / 3.6).Within(1e-12));
        }

        [Test]
        public void HeadwindSlowsAndAltitudeSpeedsUp()
        {
            double still = RideForceModel.SteadyStateSpeed(Config, 200.0, Mass, 0.0, 0.004, 0.32);

            Assert.Multiple(() =>
            {
                Assert.That(RideForceModel.SteadyStateSpeed(Config, 200.0, Mass, 0.0, 0.004, 0.32, headwindMps: 5.0), Is.LessThan(still));
                Assert.That(RideForceModel.SteadyStateSpeed(Config, 200.0, Mass, 0.0, 0.004, 0.32, headwindMps: -5.0), Is.GreaterThan(still));
                Assert.That(RideForceModel.SteadyStateSpeed(Config, 200.0, Mass, 0.0, 0.004, 0.32, altitudeM: 2000.0), Is.GreaterThan(still));
            });
        }

        [Test]
        public void TheSolverRejectsMeaninglessArguments()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => RideForceModel.SteadyStateSpeed(Config, double.NaN, Mass, 0.0, 0.004, 0.32));
                Assert.Throws<ArgumentOutOfRangeException>(() => RideForceModel.SteadyStateSpeed(Config, 200.0, 0.0, 0.0, 0.004, 0.32));
                Assert.Throws<ArgumentOutOfRangeException>(() => RideForceModel.SteadyStateSpeed(Config, 200.0, Mass, 0.0, -0.004, 0.32));
                Assert.Throws<ArgumentOutOfRangeException>(() => RideForceModel.SteadyStatePower(Config, -1.0, Mass, 0.0, 0.004, 0.32));
            });
        }
    }
}
