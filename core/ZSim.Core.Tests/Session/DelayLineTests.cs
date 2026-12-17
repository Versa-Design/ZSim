#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Session
{
    [TestFixture]
    public class DelayLineTests
    {
        [Test]
        public void APerfectLineDeliversAtOnceInOrder()
        {
            var line = new DelayLine<int>(new XorShiftRandom(1));
            line.Enqueue(1, 10);
            line.Enqueue(2, 10);
            line.Enqueue(3, 11);

            Assert.That(Drain(line, 9), Is.Empty);
            Assert.That(Drain(line, 11), Is.EqualTo(new[] { 1, 2, 3 }));
        }

        [Test]
        public void LatencyHoldsEveryItemForItsDuration()
        {
            var line = new DelayLine<int>(new XorShiftRandom(1), new NetworkConditions(300));
            line.Enqueue(7, 1000);

            Assert.That(line.TryDequeue(1299, out _), Is.False);
            Assert.That(line.TryDequeue(1300, out int item), Is.True);
            Assert.That(item, Is.EqualTo(7));
        }

        [Test]
        public void JitterStaysWithinItsBoundAndDeliveryFollowsDeliveryTime()
        {
            var line = new DelayLine<int>(new XorShiftRandom(5), new NetworkConditions(100, 50));
            for (int i = 0; i < 200; i++)
            {
                line.Enqueue(i, i * 10);
            }

            Assert.That(Drain(line, 99 + 0), Is.Empty);
            var delivered = new List<int>();
            var deliveryTimes = new List<long>();
            for (long now = 0; now <= 200 * 10 + 200; now++)
            {
                while (line.TryDequeue(now, out int item))
                {
                    delivered.Add(item);
                    deliveryTimes.Add(now);
                    long sent = item * 10;
                    Assert.That(now - sent, Is.InRange(100, 150), "item " + item);
                }
            }

            Assert.That(delivered.Count, Is.EqualTo(200));
            Assert.That(deliveryTimes, Is.Ordered);
        }

        [Test]
        public void LossIsSeededAndNearItsProbability()
        {
            int Run()
            {
                var line = new DelayLine<int>(new XorShiftRandom(77), new NetworkConditions(0, 0, 0.3));
                int delivered = 0;
                for (int i = 0; i < 5000; i++)
                {
                    if (line.Enqueue(i, i))
                    {
                        delivered++;
                    }
                }

                Assert.That(line.DroppedCount + delivered, Is.EqualTo(5000));
                return delivered;
            }

            int first = Run();
            int second = Run();
            Assert.That(second, Is.EqualTo(first), "same seed, same losses");
            Assert.That(first, Is.InRange(3500 - 160, 3500 + 160), "binomial(5000, 0.7) within 5 sd");
        }

        [Test]
        public void ConditionsAreValidated()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new NetworkConditions(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new NetworkConditions(0, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new NetworkConditions(0, 0, 1.5));
        }

        private static List<int> Drain(DelayLine<int> line, long now)
        {
            var items = new List<int>();
            while (line.TryDequeue(now, out int item))
            {
                items.Add(item);
            }

            return items;
        }
    }
}
