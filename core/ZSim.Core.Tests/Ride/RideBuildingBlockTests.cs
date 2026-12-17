#nullable enable
using NUnit.Framework;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Trainer;

namespace ZSim.Core.Tests.Ride
{
    /// <summary>The small types of the ride package: command queue, telemetry buffer, personal bests, route catalogue.</summary>
    [TestFixture]
    public class RideBuildingBlockTests
    {
        [Test]
        public void TheCommandQueueKeepsOrderAndDropsTheOldestWhenFull()
        {
            var queue = new TrainerCommandQueue(3);
            queue.Enqueue(TrainerCommand.None);
            for (int w = 100; w < 105; w++)
            {
                queue.Enqueue(TrainerCommand.ForTargetPower(w));
            }

            Assert.Multiple(() =>
            {
                Assert.That(queue.Count, Is.EqualTo(3));
                Assert.That(queue.EnqueuedCount, Is.EqualTo(5), "a None command is not queued");
                Assert.That(queue.DroppedCount, Is.EqualTo(2));
                Assert.That(queue.TryPeek(out TrainerCommand peek) && peek.TargetPowerW == 102, Is.True);
                Assert.That(queue.TryDequeue(out TrainerCommand a) && a.TargetPowerW == 102, Is.True);
                Assert.That(queue.TryDequeue(out TrainerCommand b) && b.TargetPowerW == 103, Is.True);
                Assert.That(queue.TryDequeue(out TrainerCommand c) && c.TargetPowerW == 104, Is.True);
                Assert.That(queue.TryDequeue(out TrainerCommand none), Is.False);
                Assert.That(none.IsNone, Is.True);
            });
        }

        [Test]
        public void TheTelemetryBufferReportsTheLatestSampleAndItsStaleness()
        {
            var buffer = new PlayerTelemetryBuffer(0.2);
            Assert.That(buffer.TryGetLatest(0, out _), Is.False);

            buffer.PushBike(1000, 210.0, 88.0, 7, 2.0);
            buffer.PushHeartRate(1000, 150);
            Assert.Multiple(() =>
            {
                Assert.That(buffer.TryGetLatest(1500, out PlayerTelemetry fresh), Is.True);
                Assert.That(fresh.Sequence, Is.EqualTo(1));
                Assert.That(fresh.PowerW, Is.EqualTo(210.0));
                Assert.That(fresh.GearIndex, Is.EqualTo(7));
                Assert.That(fresh.IsStale, Is.False);
                Assert.That(fresh.PeriodS, Is.EqualTo(0.2));
                Assert.That(buffer.TryGetLatest(4000, out PlayerTelemetry held) && !held.IsStale, Is.True, "not stale before 3 s");
                Assert.That(buffer.TryGetLatest(4001, out PlayerTelemetry stale) && stale.IsStale, Is.True);
                Assert.That(buffer.TryGetHeartRate(5999, out int bpm) && bpm == 150, Is.True);
                Assert.That(buffer.TryGetHeartRate(6001, out _), Is.False, "heart rate is stale after 5 s");
            });

            buffer.PushHeartRate(7000, 0);
            buffer.Clear();
            Assert.Multiple(() =>
            {
                Assert.That(buffer.TryGetHeartRate(7000, out _), Is.False);
                Assert.That(buffer.TryGetLatest(7000, out _), Is.False);
            });
        }

        [Test]
        public void PersonalBestsKeepTheFastestTime()
        {
            var bests = new PersonalBestStore();
            bests.SetSegmentBest("r", "kom", 120.0);
            bests.SetRouteBest("r", 2, 900.0);

            Assert.Multiple(() =>
            {
                Assert.That(bests.TryGetSegmentBest("r", "kom", out double kom) && kom == 120.0, Is.True);
                Assert.That(bests.TryGetRouteBest("r", 2, out double route) && route == 900.0, Is.True);
                Assert.That(bests.TryGetRouteBest("r", 1, out _), Is.False, "per number of laps");
                Assert.That(bests.Count, Is.EqualTo(2));
                Assert.That(PersonalBestStore.SegmentKey("r", "kom"), Is.Not.EqualTo(PersonalBestStore.RouteKey("r", 1)));
                Assert.That(() => bests.SetSegmentBest("r", "kom", double.NaN), Throws.TypeOf<System.ArgumentOutOfRangeException>());
            });
        }

        [Test]
        public void TheRouteCatalogFindsRoutesById()
        {
            RouteTrack a = RideTestSupport.Straight("a", 100.0);
            RouteTrack b = RideTestSupport.Straight("b", 100.0);
            var catalog = new RouteCatalog(new[] { a });
            catalog.Add(b);

            Assert.Multiple(() =>
            {
                Assert.That(catalog.Count, Is.EqualTo(2));
                Assert.That(catalog.TryGetRoute("b", out RouteTrack? found) && ReferenceEquals(found, b), Is.True);
                Assert.That(catalog.TryGetRoute("c", out _), Is.False);
            });
        }
    }
}
