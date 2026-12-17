#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Npc;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Npc
{
    [TestFixture]
    public class WPrimeBalanceTests
    {
        [Test]
        public void WorkAboveCriticalPowerDepletesOneJoulePerJoule()
        {
            var model = new WPrimeBalance(250.0, 20000.0);
            for (int i = 0; i < 500; i++)
            {
                model.Update(350.0, 0.02);
            }

            Assert.That(model.BalanceJ, Is.EqualTo(20000.0 - (100.0 * 10.0)).Within(1e-6));
        }

        [Test]
        public void RecoveryBelowCriticalPowerIsExponentialWithTheSkibaTimeConstant()
        {
            var model = new WPrimeBalance(250.0, 20000.0);
            model.Update(1250.0, 10.0); // spend 10 kJ
            Assert.That(model.BalanceJ, Is.EqualTo(10000.0).Within(1e-9));

            // 100 W below CP: tau = W' / (CP - P) = 200 s.
            for (int i = 0; i < 10000; i++)
            {
                model.Update(150.0, 0.02);
            }

            Assert.That(model.BalanceJ, Is.EqualTo(20000.0 - (10000.0 * Math.Exp(-1.0))).Within(1e-6));
        }

        [Test]
        public void TheRecoveryScaleSlowsRecoveryAndFollowsFatigueResistance()
        {
            var slow = new WPrimeBalance(250.0, 20000.0, recoveryScale: 0.6);
            slow.Update(1250.0, 10.0);
            slow.Update(150.0, 200.0);

            Assert.Multiple(() =>
            {
                Assert.That(slow.BalanceJ, Is.EqualTo(20000.0 - (10000.0 * Math.Exp(-0.6))).Within(1e-6));
                Assert.That(WPrimeBalance.RecoveryScaleFor(0.0), Is.EqualTo(0.6));
                Assert.That(WPrimeBalance.RecoveryScaleFor(1.0), Is.EqualTo(1.0));
                Assert.Throws<ArgumentOutOfRangeException>(() => new WPrimeBalance(250.0, 20000.0, 1.5));
            });
        }

        [Test]
        public void TheBalanceStaysBetweenZeroAndCapacity()
        {
            var model = new WPrimeBalance(200.0, 10000.0);
            model.Update(2000.0, 100.0);
            Assert.That(model.BalanceJ, Is.EqualTo(0.0));
            Assert.That(model.MinimumBalanceJ, Is.EqualTo(0.0));
            model.Update(0.0, 100000.0);
            Assert.That(model.BalanceJ, Is.EqualTo(10000.0).Within(1e-6));
            model.Update(200.0, 10.0);
            Assert.That(model.BalanceJ, Is.EqualTo(10000.0).Within(1e-6), "at CP nothing changes");
            Assert.That(model.MaxPowerFor(0.02), Is.EqualTo(200.0 + (10000.0 / 0.02)).Within(1e-6));
        }

        [Test]
        public void WorkAboveCriticalPowerNeverExceedsWPrimeMinusTheFinalBalance()
        {
            var random = new XorShiftRandom(31);
            var model = new WPrimeBalance(250.0, 18000.0, 0.8);
            double excessJ = 0.0;
            for (int i = 0; i < 60000; i++)
            {
                double power = Math.Min(random.NextRange(0.0, 700.0), model.MaxPowerFor(0.02));
                excessJ += (power - 250.0) * 0.02;
                model.Update(power, 0.02);
            }

            Assert.That(excessJ, Is.LessThanOrEqualTo(18000.0 - model.BalanceJ + 1e-6));
            Assert.That(model.MinimumBalanceJ, Is.GreaterThanOrEqualTo(0.0));
        }
    }
}
