#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Session
{
    [TestFixture]
    public class DeterminismPrimitivesTests
    {
        [Test]
        public void TheSameSeedGivesTheSameSequence()
        {
            var a = new XorShiftRandom(42);
            var b = new XorShiftRandom(42);
            for (int i = 0; i < 1000; i++)
            {
                Assert.That(a.NextUInt64(), Is.EqualTo(b.NextUInt64()), "draw " + i);
            }
        }

        [Test]
        public void DifferentSeedsGiveDifferentSequences()
        {
            var a = new XorShiftRandom(1);
            var b = new XorShiftRandom(2);
            int equal = 0;
            for (int i = 0; i < 100; i++)
            {
                if (a.NextUInt64() == b.NextUInt64())
                {
                    equal++;
                }
            }

            Assert.That(equal, Is.Zero);
        }

        [Test]
        public void SeedZeroIsAValidSeed()
        {
            var random = new XorShiftRandom(0);
            ulong first = random.NextUInt64();
            ulong second = random.NextUInt64();

            Assert.That(first, Is.Not.EqualTo(0UL));
            Assert.That(second, Is.Not.EqualTo(first));
        }

        [Test]
        public void StreamsAreStableAndIndependent()
        {
            XorShiftRandom a1 = XorShiftRandom.ForStream(7, "pacer_carmen");
            XorShiftRandom a2 = XorShiftRandom.ForStream(7, "pacer_carmen");
            XorShiftRandom b = XorShiftRandom.ForStream(7, "pacer_noah");
            XorShiftRandom c = XorShiftRandom.ForStream(8, "pacer_carmen");
            ulong a1First = a1.NextUInt64();

            Assert.Multiple(() =>
            {
                Assert.That(a2.NextUInt64(), Is.EqualTo(a1First));
                Assert.That(b.NextUInt64(), Is.Not.EqualTo(a1First));
                Assert.That(c.NextUInt64(), Is.Not.EqualTo(a1First));
            });
        }

        [Test]
        public void StableHashIsFnv1a64()
        {
            Assert.Multiple(() =>
            {
                Assert.That(XorShiftRandom.StableHash(string.Empty), Is.EqualTo(0xCBF29CE484222325UL));
                Assert.That(XorShiftRandom.StableHash("a"), Is.EqualTo(0xAF63DC4C8601EC8CUL));
                Assert.That(XorShiftRandom.StableHash("abc"), Is.EqualTo(0xE71FA2190541574BUL));
            });
        }

        [Test]
        public void DerivedDrawsHaveTheRightRangesAndMoments()
        {
            var random = new XorShiftRandom(123);
            const int n = 100000;
            double sum = 0.0;
            double gaussianSum = 0.0;
            double gaussianSquares = 0.0;
            int minInt = int.MaxValue;
            int maxInt = int.MinValue;
            for (int i = 0; i < n; i++)
            {
                double u = random.NextDouble();
                Assert.That(u, Is.GreaterThanOrEqualTo(0.0).And.LessThan(1.0));
                sum += u;
                int k = random.NextInt(-3, 4);
                minInt = Math.Min(minInt, k);
                maxInt = Math.Max(maxInt, k);
                double g = random.NextGaussian();
                gaussianSum += g;
                gaussianSquares += g * g;
            }

            double gaussianMean = gaussianSum / n;
            Assert.Multiple(() =>
            {
                Assert.That(sum / n, Is.EqualTo(0.5).Within(0.01));
                Assert.That(minInt, Is.EqualTo(-3));
                Assert.That(maxInt, Is.EqualTo(3));
                Assert.That(gaussianMean, Is.EqualTo(0.0).Within(0.02));
                Assert.That(Math.Sqrt((gaussianSquares / n) - (gaussianMean * gaussianMean)), Is.EqualTo(1.0).Within(0.02));
                Assert.That(random.NextRange(2.0, 2.0), Is.EqualTo(2.0));
                Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(5, 5));
                Assert.Throws<ArgumentOutOfRangeException>(() => random.NextRange(1.0, 0.0));
            });
        }

        [Test]
        public void ValueNoiseIsBoundedContinuousAndSeeded()
        {
            var noise = new ValueNoise1D(99);
            var same = new ValueNoise1D(99);
            var other = new ValueNoise1D(100);
            double previous = noise.Sample(0.0);
            int differences = 0;
            for (int i = 1; i <= 20000; i++)
            {
                double x = i * 0.001;
                double value = noise.Sample(x);
                Assert.That(value, Is.InRange(-1.0, 1.0));
                Assert.That(Math.Abs(value - previous), Is.LessThan(0.0035), "step at x = " + x);
                Assert.That(same.Sample(x), Is.EqualTo(value));
                if (Math.Abs(other.Sample(x) - value) > 1e-9)
                {
                    differences++;
                }

                previous = value;
            }

            Assert.That(differences, Is.GreaterThan(19000));
            Assert.That(noise.Sample(double.NaN), Is.EqualTo(0.0));
        }

        [Test]
        public void ValueNoiseHasNoKinkAtLatticePoints()
        {
            var noise = new ValueNoise1D(5);
            for (int k = -5; k <= 5; k++)
            {
                double left = (noise.Sample(k) - noise.Sample(k - 1e-5)) / 1e-5;
                double right = (noise.Sample(k + 1e-5) - noise.Sample(k)) / 1e-5;
                Assert.That(left, Is.EqualTo(0.0).Within(1e-3), "smoothstep has a zero slope at the lattice");
                Assert.That(right, Is.EqualTo(0.0).Within(1e-3));
            }
        }

        [Test]
        public void ManualClockOnlyMovesForward()
        {
            var clock = new ManualClock(100);
            clock.Advance(50);
            clock.Set(200);

            Assert.That(clock.NowMs, Is.EqualTo(200));
            Assert.Throws<ArgumentOutOfRangeException>(() => clock.Advance(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => clock.Set(199));
        }
    }
}
