#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Physics;

namespace ZSim.Core.Tests.Physics
{
    /// <summary>Draft model: cone, per-wheel saving, stacking, bunch cap, TT bikes.</summary>
    [TestFixture]
    public class DraftModelTests
    {
        private static readonly DraftModel Model = new DraftModel(RidePhysicsConfig.Default);

        [TestCase(0.6, 0.0, 0.33)]
        [TestCase(2.45, 0.5, 0.2475)]
        [TestCase(4.3, -0.3, 0.165)]
        [TestCase(8.0, 0.0, 0.0)]
        [TestCase(3.0, 0.8, 0.22297297297297297)]
        [TestCase(3.0, -0.8, 0.22297297297297297)]
        public void PerWheelSavingFallsLinearlyAcrossTheCone(double gap, double lateral, double expected)
        {
            Assert.That(Model.WheelSaving(gap, lateral), Is.EqualTo(expected).Within(1e-12));
        }

        [TestCase(0.59, 0.0)]
        [TestCase(8.01, 0.0)]
        [TestCase(-2.0, 0.0)]
        [TestCase(3.0, 0.81)]
        [TestCase(3.0, -0.81)]
        [TestCase(double.NaN, 0.0)]
        [TestCase(3.0, double.NaN)]
        [TestCase(double.PositiveInfinity, 0.0)]
        public void OutsideTheConeThereIsNoSaving(double gap, double lateral)
        {
            Assert.That(Model.WheelSaving(gap, lateral), Is.EqualTo(0.0));
        }

        [Test]
        public void OneWheelGivesItsFullSaving()
        {
            Assert.That(Model.CombinedSaving(new[] { new DraftNeighbour(0.6, 0.0) }, false), Is.EqualTo(0.33).Within(1e-12));
        }

        [Test]
        public void TheBestWheelCountsInFullAndTheOthersStackAtTheFactor()
        {
            DraftNeighbour[] two = { new DraftNeighbour(0.6, 0.0), new DraftNeighbour(4.3, 0.2) };
            double expected = 1.0 - ((1.0 - 0.33) * (1.0 - (0.75 * 0.165)));

            Assert.Multiple(() =>
            {
                Assert.That(Model.CombinedSaving(two, false), Is.EqualTo(expected).Within(1e-12));
                Assert.That(Model.CombinedSaving(new[] { two[1], two[0] }, false), Is.EqualTo(expected).Within(1e-12), "the best wheel is found whatever the order");
            });
        }

        [Test]
        public void ABunchIsCappedAtFiftyPercent()
        {
            DraftNeighbour[] three = { new DraftNeighbour(0.6, 0.0), new DraftNeighbour(0.6, 0.5), new DraftNeighbour(0.6, -0.5) };
            DraftAccumulator bunch = Model.Begin(false);
            foreach (DraftNeighbour rider in three)
            {
                bunch.Add(rider);
            }

            Assert.Multiple(() =>
            {
                Assert.That(bunch.UncappedSaving, Is.EqualTo(1.0 - ((1.0 - 0.33) * Math.Pow(1.0 - (0.75 * 0.33), 2))).Within(1e-12));
                Assert.That(bunch.UncappedSaving, Is.GreaterThan(0.5));
                Assert.That(bunch.Saving, Is.EqualTo(0.5));
                Assert.That(Model.CombinedSaving(three, false), Is.EqualTo(0.5));
                Assert.That(bunch.WheelCount, Is.EqualTo(3));
            });
        }

        [Test]
        public void TheOrderOfTheRidersDoesNotMatter()
        {
            DraftNeighbour[] forwards = { new DraftNeighbour(1.0, 0.1), new DraftNeighbour(3.5, -0.4), new DraftNeighbour(6.0, 0.7) };
            DraftNeighbour[] backwards = { forwards[2], forwards[1], forwards[0] };

            Assert.That(Model.CombinedSaving(backwards, false), Is.EqualTo(Model.CombinedSaving(forwards, false)).Within(1e-15));
        }

        [Test]
        public void RidersOutsideTheConeAddNothing()
        {
            DraftAccumulator draft = Model.Begin(false);
            draft.Add(0.6, 0.0);
            draft.Add(9.0, 0.0);
            draft.Add(2.0, 1.5);
            draft.Add(0.3, 0.0);

            Assert.Multiple(() =>
            {
                Assert.That(draft.WheelCount, Is.EqualTo(1));
                Assert.That(draft.Saving, Is.EqualTo(0.33).Within(1e-12));
            });
        }

        [Test]
        public void ATimeTrialBikeGetsNoDraft()
        {
            DraftNeighbour[] bunch = { new DraftNeighbour(0.6, 0.0), new DraftNeighbour(1.0, 0.0) };
            DraftAccumulator tt = Model.Begin(true);
            tt.Add(0.6, 0.0);

            Assert.Multiple(() =>
            {
                Assert.That(Model.CombinedSaving(bunch, true), Is.EqualTo(0.0));
                Assert.That(tt.Saving, Is.EqualTo(0.0));
                Assert.That(tt.UncappedSaving, Is.EqualTo(0.0));
            });
        }

        [Test]
        public void NobodyAheadMeansNoDraft()
        {
            Assert.Multiple(() =>
            {
                Assert.That(Model.CombinedSaving(ReadOnlySpan<DraftNeighbour>.Empty, false), Is.EqualTo(0.0));
                Assert.That(default(DraftAccumulator).Saving, Is.EqualTo(0.0));
            });

            DraftAccumulator unset = default;
            unset.Add(0.6, 0.0);
            Assert.That(unset.Saving, Is.EqualTo(0.0), "a default accumulator adds nothing");
        }

        [Test]
        public void TheConeAndTheFactorsComeFromTheConfig()
        {
            RidePhysicsConfig config = RidePhysicsConfig.Default;
            config.DraftMaxGapM = 10.0;
            config.DraftStackingFactor = 1.0;
            var model = new DraftModel(config);

            Assert.Multiple(() =>
            {
                Assert.That(model.WheelSaving(9.0, 0.0), Is.GreaterThan(0.0));
                Assert.That(model.CombinedSaving(new[] { new DraftNeighbour(0.6, 0.0) }, false), Is.EqualTo(0.33).Within(1e-12));
            });
        }

        [Test]
        public void CombiningDoesNotAllocate()
        {
            DraftNeighbour[] riders = { new DraftNeighbour(0.8, 0.1), new DraftNeighbour(2.5, -0.2), new DraftNeighbour(5.0, 0.4) };
            double sink = 0.0;
            for (int i = 0; i < 1000; i++)
            {
                sink += Model.CombinedSaving(riders, false);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++)
            {
                sink += Model.CombinedSaving(riders, false);
                DraftAccumulator acc = Model.Begin(false);
                acc.Add(1.0, 0.0);
                sink += acc.Saving;
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.EqualTo(0));
            Assert.That(sink, Is.GreaterThan(0.0));
        }
    }
}
