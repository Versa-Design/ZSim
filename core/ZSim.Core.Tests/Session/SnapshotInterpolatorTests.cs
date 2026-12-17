#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Session
{
    [TestFixture]
    public class SnapshotInterpolatorTests
    {
        [Test]
        public void BufferedSamplesLieOnTheSnapshotsAndBetweenThemLinearly()
        {
            var interpolator = new SnapshotInterpolator();
            interpolator.Push(At("npc", 1000, 100f, 10f));
            interpolator.Push(At("npc", 1100, 101f, 10f, lane: 1f, power: 300));

            Assert.That(interpolator.TrySample("npc", 1150, InterpolationMode.Buffered, out InterpolatedRiderState exact), Is.True);
            Assert.That(interpolator.TrySample("npc", 1200, InterpolationMode.Buffered, out InterpolatedRiderState middle), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(exact.Kind, Is.EqualTo(InterpolationKind.Exact));
                Assert.That(exact.DistanceM, Is.EqualTo(100.0));
                Assert.That(exact.SampleTimeMs, Is.EqualTo(1000));
                Assert.That(middle.Kind, Is.EqualTo(InterpolationKind.Interpolated));
                Assert.That(middle.SampleTimeMs, Is.EqualTo(1050));
                Assert.That(middle.DistanceM, Is.EqualTo(100.5).Within(1e-9));
                Assert.That(middle.LaneM, Is.EqualTo(0.5).Within(1e-9));
                Assert.That(middle.PowerW, Is.EqualTo(250));
            });
        }

        [Test]
        public void A10HzStreamSampledAt60HzIsContinuous()
        {
            var interpolator = new SnapshotInterpolator();
            const double speed = 11.0;
            double previous = double.NaN;
            long previousTime = 0;
            int pushed = 0;
            for (long render = 0; render <= 6000; render += 16)
            {
                // Snapshots arrive when they are produced, every 100 ms (s = speed x t).
                while (pushed * 100L <= render)
                {
                    interpolator.Push(At("npc", pushed * 100L, (float)(speed * pushed * 0.1), (float)speed));
                    pushed++;
                }

                Assert.That(interpolator.TrySample("npc", render, InterpolationMode.Buffered, out InterpolatedRiderState state), Is.True);
                if (!double.IsNaN(previous) && render >= 150 + 16)
                {
                    double expectedStep = speed * (render - previousTime) / 1000.0;
                    Assert.That(state.DistanceM - previous, Is.EqualTo(expectedStep).Within(1e-3), "render " + render);
                    Assert.That(state.Kind, Is.EqualTo(InterpolationKind.Interpolated).Or.EqualTo(InterpolationKind.Exact));
                }

                previous = state.DistanceM;
                previousTime = render;
            }
        }

        [Test]
        public void LateAndOutOfOrderSnapshotsGiveTheSameTrack()
        {
            var ordered = new SnapshotInterpolator();
            var shuffled = new SnapshotInterpolator();
            long[] arrival = { 0, 200, 100, 300, 500, 400, 600 };
            for (int i = 0; i <= 6; i++)
            {
                ordered.Push(At("r", i * 100L, i * 1.0f, 10f));
            }

            foreach (long t in arrival)
            {
                shuffled.Push(At("r", t, t / 100f, 10f));
            }

            for (long render = 150; render <= 750; render += 10)
            {
                ordered.TrySample("r", render, InterpolationMode.Buffered, out InterpolatedRiderState a);
                shuffled.TrySample("r", render, InterpolationMode.Buffered, out InterpolatedRiderState b);
                Assert.That(b.DistanceM, Is.EqualTo(a.DistanceM).Within(1e-9), "render " + render);
            }
        }

        [Test]
        public void ExtrapolationIsBoundedTo200Milliseconds()
        {
            var interpolator = new SnapshotInterpolator();
            interpolator.Push(At("p", 900, 90f, 10f));
            interpolator.Push(At("p", 1000, 91f, 10f));

            interpolator.TrySample("p", 1100, InterpolationMode.Direct, out InterpolatedRiderState ahead);
            interpolator.TrySample("p", 1200, InterpolationMode.Direct, out InterpolatedRiderState bound);
            interpolator.TrySample("p", 5000, InterpolationMode.Direct, out InterpolatedRiderState stale);
            interpolator.TrySample("p", 1350, InterpolationMode.Buffered, out InterpolatedRiderState buffered);

            Assert.Multiple(() =>
            {
                Assert.That(ahead.Kind, Is.EqualTo(InterpolationKind.Extrapolated));
                Assert.That(ahead.DistanceM, Is.EqualTo(92.0).Within(1e-6));
                Assert.That(bound.Kind, Is.EqualTo(InterpolationKind.Extrapolated));
                Assert.That(bound.DistanceM, Is.EqualTo(93.0).Within(1e-6));
                Assert.That(stale.Kind, Is.EqualTo(InterpolationKind.Stale));
                Assert.That(stale.DistanceM, Is.EqualTo(93.0).Within(1e-6), "frozen at the bound");
                Assert.That(stale.DataAgeMs, Is.EqualTo(4000));
                Assert.That(buffered.Kind, Is.EqualTo(InterpolationKind.Extrapolated));
                Assert.That(buffered.DistanceM, Is.EqualTo(93.0).Within(1e-6));
            });
        }

        [Test]
        public void RidersAreIndependent()
        {
            var interpolator = new SnapshotInterpolator();
            interpolator.Push(At("a", 0, 0f, 10f));
            interpolator.Push(At("a", 100, 1f, 10f));
            interpolator.Push(At("b", 0, 500f, 5f));
            interpolator.Push(At("b", 100, 500.5f, 5f));

            interpolator.TrySample("a", 200, InterpolationMode.Buffered, out InterpolatedRiderState a);
            interpolator.TrySample("b", 200, InterpolationMode.Buffered, out InterpolatedRiderState b);

            Assert.Multiple(() =>
            {
                Assert.That(a.DistanceM, Is.EqualTo(0.5).Within(1e-9));
                Assert.That(b.DistanceM, Is.EqualTo(500.25).Within(1e-4));
                Assert.That(interpolator.TrySample("c", 200, InterpolationMode.Buffered, out _), Is.False);
                Assert.That(interpolator.RiderCount, Is.EqualTo(2));
                Assert.That(interpolator.Remove("a"), Is.True);
                Assert.That(interpolator.Contains("a"), Is.False);
            });
        }

        [Test]
        public void ARouteChangeOrATeleportIsNotInterpolated()
        {
            var interpolator = new SnapshotInterpolator();
            interpolator.Push(At("r", 0, 8110f, 10f, route: "loop"));
            interpolator.Push(At("r", 100, 1f, 10f, route: "loop"));
            interpolator.Push(At("r", 200, 2f, 10f, route: "climb"));

            interpolator.TrySample("r", 200, InterpolationMode.Buffered, out InterpolatedRiderState wrap);
            interpolator.TrySample("r", 300, InterpolationMode.Buffered, out InterpolatedRiderState change);

            Assert.Multiple(() =>
            {
                Assert.That(wrap.Kind, Is.EqualTo(InterpolationKind.Held));
                Assert.That(wrap.DistanceM, Is.EqualTo(8110.0));
                Assert.That(change.Kind, Is.EqualTo(InterpolationKind.Held));
                Assert.That(change.RouteId, Is.EqualTo("loop"));
            });
        }

        [Test]
        public void TheHistoryIsBoundedAndKeepsTheNewest()
        {
            var interpolator = new SnapshotInterpolator(new SnapshotInterpolatorOptions { HistoryLength = 4 });
            for (int i = 0; i < 10; i++)
            {
                Assert.That(interpolator.Push(At("r", i * 100L, i, 10f)), Is.True);
            }

            Assert.That(interpolator.Push(At("r", 100, 1f, 10f)), Is.False, "older than everything held");
            Assert.That(interpolator.Push(At("r", 900, 9.5f, 10f)), Is.True, "same time replaces");
            interpolator.TrySample("r", 0, InterpolationMode.Direct, out InterpolatedRiderState oldest);
            interpolator.TryGetLatest("r", out RiderSnapshot latest);

            Assert.That(oldest.Kind, Is.EqualTo(InterpolationKind.Held));
            Assert.That(oldest.DistanceM, Is.EqualTo(6.0));
            Assert.That(latest.DistanceM, Is.EqualTo(9.5f));
            Assert.Throws<ArgumentException>(() => new SnapshotInterpolator(new SnapshotInterpolatorOptions { HistoryLength = 1 }));
        }

        private static RiderSnapshot At(string id, long timeMs, float distance, float speed, float lane = 0f, ushort power = 200, string route = "w1")
        {
            return new RiderSnapshot(id, route, distance, lane, speed, power, 90, 140, 5, RiderPose.Hoods, timeMs, RiderSnapshotFlags.Npc);
        }
    }
}
