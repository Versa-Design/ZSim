#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Devices;

namespace ZSim.Core.Tests.Devices
{
    [TestFixture]
    public class ReconnectPolicyTests
    {
        [Test]
        public void TheScheduleIsOneTwoFourEightCapped()
        {
            var policy = new ReconnectPolicy();

            double[] delays = Enumerable.Range(1, 8).Select(attempt => policy.GetBaseDelay(attempt).TotalSeconds).ToArray();

            Assert.That(delays, Is.EqualTo(new[] { 1.0, 2.0, 4.0, 8.0, 8.0, 8.0, 8.0, 8.0 }));
        }

        [Test]
        public void TheCapHoldsForVeryLateAttempts()
        {
            var policy = new ReconnectPolicy();

            Assert.That(policy.GetBaseDelay(100000), Is.EqualTo(TimeSpan.FromSeconds(8)));
        }

        [Test]
        public void OutsideARideItGivesUpAfterTheLimit()
        {
            var policy = new ReconnectPolicy(maxAttemptsOutsideRide: 3);

            Assert.Multiple(() =>
            {
                Assert.That(policy.TryGetDelay(3, rideActive: false, out TimeSpan third), Is.True);
                Assert.That(third, Is.EqualTo(TimeSpan.FromSeconds(4)));
                Assert.That(policy.TryGetDelay(4, rideActive: false, out _), Is.False);
            });
        }

        [Test]
        public void DuringARideItNeverGivesUp()
        {
            var policy = new ReconnectPolicy(maxAttemptsOutsideRide: 3);

            Assert.That(policy.TryGetDelay(500, rideActive: true, out TimeSpan delay), Is.True);
            Assert.That(delay, Is.EqualTo(TimeSpan.FromSeconds(8)));
        }

        [TestCase(0.0, 0.8)]
        [TestCase(0.5, 1.0)]
        [TestCase(0.75, 1.1)]
        public void JitterSpreadsTheDelaySymmetrically(double random, double factor)
        {
            var policy = new ReconnectPolicy(jitterFraction: 0.2, random: () => random);

            policy.TryGetDelay(4, rideActive: true, out TimeSpan delay);

            Assert.That(delay.TotalSeconds, Is.EqualTo(8.0 * factor).Within(1e-6));
        }

        [Test]
        public void WithoutJitterTheRandomSourceIsNotUsed()
        {
            var policy = new ReconnectPolicy(random: () => throw new InvalidOperationException("must not be called"));

            Assert.That(policy.TryGetDelay(2, rideActive: false, out TimeSpan delay), Is.True);
            Assert.That(delay, Is.EqualTo(TimeSpan.FromSeconds(2)));
        }

        [Test]
        public void InvalidSettingsAreRejected()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => new ReconnectPolicy(initialDelay: TimeSpan.Zero));
                Assert.Throws<ArgumentOutOfRangeException>(() => new ReconnectPolicy(initialDelay: TimeSpan.FromSeconds(4), maxDelay: TimeSpan.FromSeconds(2)));
                Assert.Throws<ArgumentOutOfRangeException>(() => new ReconnectPolicy(maxAttemptsOutsideRide: -1));
                Assert.Throws<ArgumentOutOfRangeException>(() => new ReconnectPolicy(jitterFraction: 1.5));
                Assert.Throws<ArgumentOutOfRangeException>(() => new ReconnectPolicy().GetBaseDelay(0));
            });
        }
    }
}
