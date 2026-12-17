#nullable enable
using NUnit.Framework;
using ZSim.Core.Physics;

namespace ZSim.Core.Tests.Physics
{
    /// <summary>Supertuck state machine: grade &lt;= -3 %, speed &gt;= 58 km/h, power &lt; 10 W for 2 s.</summary>
    [TestFixture]
    public class SupertuckTests
    {
        private const double Dt = 0.02;
        private const int TwoSeconds = 100;

        [Test]
        public void EntersAfterTwoSecondsOfFastPowerlessDescent()
        {
            RiderDynamics rider = Descending(60.0);
            var coasting = new RiderInputs { GradePercent = -8.0 };

            Steps(rider, coasting, TwoSeconds - 1);
            Assert.That(rider.InSupertuck, Is.False, "1.98 s");
            Assert.That(rider.CdaEffectiveM2, Is.EqualTo(0.320).Within(1e-12));

            Steps(rider, coasting, 1);
            Assert.Multiple(() =>
            {
                Assert.That(rider.InSupertuck, Is.True, "2.00 s");
                Assert.That(rider.CdaEffectiveM2, Is.EqualTo(0.320 * 0.65).Within(1e-12), "CdA x 0.65 from the step that enters");
                Assert.That(rider.CdaWithoutDraftM2, Is.EqualTo(0.320 * 0.65).Within(1e-12));
            });
        }

        [Test]
        public void ExitsAsSoonAsTheRiderPedals()
        {
            RiderDynamics rider = Descending(60.0);
            Steps(rider, new RiderInputs { GradePercent = -8.0 }, TwoSeconds);
            Assert.That(rider.InSupertuck, Is.True);

            Steps(rider, new RiderInputs { GradePercent = -8.0, PedalPowerW = 9.9 }, 10);
            Assert.That(rider.InSupertuck, Is.True, "9.9 W is not pedalling");

            Steps(rider, new RiderInputs { GradePercent = -8.0, PedalPowerW = 10.0 }, 1);
            Assert.Multiple(() =>
            {
                Assert.That(rider.InSupertuck, Is.False);
                Assert.That(rider.CdaEffectiveM2, Is.EqualTo(0.320).Within(1e-12));
            });
        }

        [Test]
        public void TheTwoSecondsStartAgainWhenAConditionBreaks()
        {
            RiderDynamics rider = Descending(60.0);
            Steps(rider, new RiderInputs { GradePercent = -8.0 }, 75);
            Steps(rider, new RiderInputs { GradePercent = -8.0, PedalPowerW = 20.0 }, 1);
            Steps(rider, new RiderInputs { GradePercent = -8.0 }, TwoSeconds - 1);
            Assert.That(rider.InSupertuck, Is.False, "1.5 s + a pedal stroke + 1.98 s");

            Steps(rider, new RiderInputs { GradePercent = -8.0 }, 1);
            Assert.That(rider.InSupertuck, Is.True);
        }

        [TestCase(-2.9, 65.0, 0.0, TestName = "Grade -2.9 % is not steep enough")]
        [TestCase(-3.0, 57.0, 0.0, TestName = "57 km/h on -3 % is too slow")]
        [TestCase(-8.0, 65.0, 10.0, TestName = "10 W is pedalling")]
        public void DoesNotEnterUnlessAllThreeConditionsHold(double grade, double startKmh, double power)
        {
            RiderDynamics rider = Descending(startKmh);
            Steps(rider, new RiderInputs { GradePercent = grade, PedalPowerW = power }, 5 * TwoSeconds);

            Assert.That(rider.InSupertuck, Is.False);
        }

        [Test]
        public void TheTuckMakesTheDescentFaster()
        {
            RiderDynamics tucked = Descending(60.0);
            RiderDynamics upright = Descending(60.0);
            Steps(tucked, new RiderInputs { GradePercent = -8.0 }, 3000);
            Steps(upright, new RiderInputs { GradePercent = -8.0, PedalPowerW = 10.0 }, 3000);

            Assert.Multiple(() =>
            {
                Assert.That(tucked.InSupertuck, Is.True);
                Assert.That(upright.InSupertuck, Is.False);
                Assert.That(tucked.SpeedKmh, Is.GreaterThan(upright.SpeedKmh + 5.0), "less drag beats 10 W");
            });
        }

        [Test]
        public void ResetLeavesTheTuck()
        {
            RiderDynamics rider = Descending(60.0);
            Steps(rider, new RiderInputs { GradePercent = -8.0 }, TwoSeconds);
            rider.Reset(5.0);

            Assert.That(rider.InSupertuck, Is.False);
        }

        private static RiderDynamics Descending(double startKmh)
        {
            RiderDynamics rider = RiderDynamicsTests.NewRider();
            rider.Reset(startKmh / 3.6);
            return rider;
        }

        private static void Steps(RiderDynamics rider, RiderInputs inputs, int count)
        {
            for (int i = 0; i < count; i++)
            {
                rider.Step(Dt, inputs);
            }
        }
    }
}
