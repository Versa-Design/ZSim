#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Devices.Android;

namespace ZSim.Core.Tests.Devices.Android
{
    /// <summary>Android's (and Samsung's) five scan starts per 30 s.</summary>
    [TestFixture]
    public class AndroidScanThrottleTests
    {
        private static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

        [Test]
        public void FiveStartsPassTheSixthWaitsForTheOldestToLeaveTheWindow()
        {
            var throttle = new AndroidScanThrottle(5, Window);
            for (int second = 0; second < 5; second++)
            {
                TimeSpan now = TimeSpan.FromSeconds(second);
                Assert.That(throttle.NextAllowed(now), Is.EqualTo(now), "start " + (second + 1));
                throttle.Record(now);
            }

            Assert.Multiple(() =>
            {
                Assert.That(throttle.CountInWindow(TimeSpan.FromSeconds(5)), Is.EqualTo(5));
                Assert.That(throttle.NextAllowed(TimeSpan.FromSeconds(5)), Is.EqualTo(TimeSpan.FromSeconds(30)));
                Assert.That(throttle.NextAllowed(TimeSpan.FromSeconds(30)), Is.EqualTo(TimeSpan.FromSeconds(30)), "the first start has left the window");
                Assert.That(throttle.CountInWindow(TimeSpan.FromSeconds(30)), Is.EqualTo(4));
            });
        }

        [Test]
        public void TheWindowSlides()
        {
            var throttle = new AndroidScanThrottle(5, Window);
            TimeSpan[] starts = { TimeSpan.Zero, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(25), TimeSpan.FromSeconds(29) };
            foreach (TimeSpan start in starts)
            {
                throttle.Record(start);
            }

            Assert.Multiple(() =>
            {
                Assert.That(throttle.NextAllowed(TimeSpan.FromSeconds(29.5)), Is.EqualTo(TimeSpan.FromSeconds(30)));
                Assert.That(throttle.NextAllowed(TimeSpan.FromSeconds(35)), Is.EqualTo(TimeSpan.FromSeconds(35)));
            });

            throttle.Record(TimeSpan.FromSeconds(35));
            Assert.That(throttle.NextAllowed(TimeSpan.FromSeconds(36)), Is.EqualTo(TimeSpan.FromSeconds(40)), "now the start at 10 s is the oldest");
        }

        [Test]
        public void InvalidLimitsAreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new AndroidScanThrottle(0, Window));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AndroidScanThrottle(5, TimeSpan.Zero));
        }
    }
}
