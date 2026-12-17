#nullable enable
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Session
{
    [TestFixture]
    public class SessionHostTests
    {
        [Test]
        public void TicksFallOnA100MillisecondGridWhateverTheUpdateRate()
        {
            var clock = new ManualClock(5000);
            var host = new SessionHost(clock);
            var ticks = new List<long>();
            host.Ticked += h => ticks.Add(h.LastTickMs);

            for (int frame = 0; frame <= 62; frame++)
            {
                host.Update();
                clock.Advance(16);
            }

            Assert.That(ticks, Is.EqualTo(Enumerable.Range(0, 10).Select(i => 5000L + (i * 100L))));
            Assert.That(host.TickCount, Is.EqualTo(10));
            Assert.That(host.SkippedTickCount, Is.Zero);
            Assert.That(host.NextTickMs, Is.EqualTo(6000));
        }

        [Test]
        public void ALateUpdateRunsOnlyTheLatestDueTick()
        {
            var clock = new ManualClock();
            var host = new SessionHost(clock);
            var player = new SnapshotBuffer();
            host.SetPlayerSource(player);
            player.Set(Snapshot("me", 0f));

            Assert.That(host.Update(), Is.True);
            clock.Set(350);
            Assert.That(host.Update(), Is.True);
            Assert.That(host.Update(), Is.False, "nothing more is due at 350");

            Assert.Multiple(() =>
            {
                Assert.That(host.LastTickMs, Is.EqualTo(300));
                Assert.That(host.SkippedTickCount, Is.EqualTo(2), "100 and 200 were missed");
                Assert.That(host.TickCount, Is.EqualTo(2));
                Assert.That(host.NextTickMs, Is.EqualTo(400));
                Assert.That(host.LastTickSnapshots.Single().TimeMs, Is.EqualTo(300), "the state is stamped once, at the tick it was read");
            });
        }

        [Test]
        public void ATickPublishesThePlayerThenTheNpcSourcesInOrder()
        {
            var clock = new ManualClock();
            var host = new SessionHost(clock);
            var player = new SnapshotBuffer();
            var groupA = new SnapshotBuffer();
            var groupB = new SnapshotBuffer();
            groupB.Set(Snapshot("b1", 30f));
            groupA.Set(Snapshot("a1", 10f, RiderSnapshotFlags.Drafting | RiderSnapshotFlags.Player));
            groupA.Set(Snapshot("a2", 20f));
            player.Set(Snapshot("me", 0f, RiderSnapshotFlags.Npc));
            host.AddNpcSource(groupA);
            host.AddNpcSource(groupB);
            host.SetPlayerSource(player);

            clock.Advance(40);
            host.Update();

            IReadOnlyList<RiderSnapshot> published = host.LastTickSnapshots;
            Assert.Multiple(() =>
            {
                Assert.That(published.Select(s => s.RiderId), Is.EqualTo(new[] { "me", "a1", "a2", "b1" }));
                Assert.That(published.All(s => s.TimeMs == 0), Is.True, "stamped with the tick time, not the update time");
                Assert.That(published[0].Flags, Is.EqualTo(RiderSnapshotFlags.Player), "origin bits are the host's");
                Assert.That(published[1].Flags, Is.EqualTo(RiderSnapshotFlags.Npc | RiderSnapshotFlags.Drafting), "producer bits are kept");
                Assert.That(host.Riders.Select(r => r.Origin), Is.EqualTo(new[] { RiderOrigin.Player, RiderOrigin.Npc, RiderOrigin.Npc, RiderOrigin.Npc }));
            });
        }

        [Test]
        public void DuplicateIdsAreRejectedAndVanishedRidersLeave()
        {
            var clock = new ManualClock();
            var host = new SessionHost(clock);
            var player = new SnapshotBuffer();
            var npcs = new SnapshotBuffer();
            player.Set(Snapshot("me", 0f));
            npcs.Set(Snapshot("me", 5f));
            npcs.Set(Snapshot("n1", 10f));
            host.SetPlayerSource(player);
            host.AddNpcSource(npcs);

            host.Update();
            Assert.That(host.LastTickSnapshots.Select(s => s.RiderId), Is.EqualTo(new[] { "me", "n1" }));
            Assert.That(host.RejectedSnapshotCount, Is.EqualTo(1));

            npcs.Remove("n1");
            clock.Advance(100);
            host.Update();

            Assert.That(host.Riders.Select(r => r.RiderId), Is.EqualTo(new[] { "me" }));
            Assert.That(host.Interpolator.Contains("n1"), Is.False);
        }

        [Test]
        public void TwoHostsSeeEachOthersRidersThroughTheTransport()
        {
            var clock = new ManualClock();
            var hub = new InProcessSessionHub(clock, new NetworkConditions(30));
            var ride = new SessionId("group-ride");
            InProcessSessionTransport linkA = hub.CreateEndpoint();
            InProcessSessionTransport linkB = hub.CreateEndpoint();
            linkA.JoinAsync(ride).Wait();
            linkB.JoinAsync(ride).Wait();

            var hostA = new SessionHost(clock);
            var hostB = new SessionHost(clock);
            var alice = new SnapshotBuffer();
            var aliceNpcs = new SnapshotBuffer();
            var bob = new SnapshotBuffer();
            hostA.SetPlayerSource(alice);
            hostA.AddNpcSource(aliceNpcs);
            hostA.AttachTransport(linkA);
            hostB.SetPlayerSource(bob);
            hostB.AttachTransport(linkB);

            for (int frame = 0; frame < 60; frame++)
            {
                float t = clock.NowMs / 1000f;
                alice.Set(Snapshot("alice", 10f * t));
                aliceNpcs.Set(Snapshot("pacer_carmen", 5f + (10f * t)));
                bob.Set(Snapshot("bob", 2f + (9f * t)));
                hostA.Update();
                hostB.Update();
                clock.Advance(20);
            }

            IReadOnlyList<InterpolatedRiderState> seenByB = hostB.SampleInterpolatedStates();
            IReadOnlyList<InterpolatedRiderState> seenByA = hostA.SampleInterpolatedStates();

            Assert.Multiple(() =>
            {
                Assert.That(seenByB.Select(s => s.RiderId), Is.EqualTo(new[] { "bob", "alice", "pacer_carmen" }));
                Assert.That(seenByA.Select(s => s.RiderId), Is.EqualTo(new[] { "alice", "pacer_carmen", "bob" }));
                Assert.That(hostB.Riders.Select(r => r.Origin), Is.EqualTo(new[] { RiderOrigin.Player, RiderOrigin.Remote, RiderOrigin.Remote }));
                Assert.That(seenByB[0].SampleTimeMs, Is.EqualTo(clock.NowMs), "the local player is sampled directly");
                Assert.That(seenByB[1].SampleTimeMs, Is.EqualTo(clock.NowMs - 150), "remote riders through the 150 ms buffer");
                Assert.That(seenByB[1].Flags & RiderSnapshotFlags.OriginMask, Is.EqualTo(RiderSnapshotFlags.Remote));
                Assert.That(seenByB[1].DistanceM, Is.EqualTo(10.0 * (clock.NowMs - 150) / 1000.0).Within(0.02));
            });
        }

        [Test]
        public void ARemoteSnapshotCannotImpersonateALocalRiderAndSilentRemotesExpire()
        {
            var clock = new ManualClock();
            var hub = new InProcessSessionHub(clock);
            var ride = new SessionId("r");
            InProcessSessionTransport local = hub.CreateEndpoint();
            InProcessSessionTransport intruder = hub.CreateEndpoint();
            local.JoinAsync(ride).Wait();
            intruder.JoinAsync(ride).Wait();
            var host = new SessionHost(clock, new SessionHostOptions { RemoteTimeoutMs = 1000 });
            var me = new SnapshotBuffer();
            me.Set(Snapshot("me", 0f));
            host.SetPlayerSource(me);
            host.AttachTransport(local);
            host.Update();

            intruder.Send(Snapshot("me", 500f));
            intruder.Send(Snapshot("stranger", 50f));
            clock.Advance(10);
            host.Update();

            Assert.That(host.RejectedSnapshotCount, Is.EqualTo(1));
            Assert.That(host.TryGetRider("me", out SessionRider? meRider) && meRider.Origin == RiderOrigin.Player, Is.True);
            Assert.That(host.TryGetRider("stranger", out SessionRider? stranger) && stranger.Origin == RiderOrigin.Remote, Is.True);

            clock.Advance(1001);
            host.Update();

            Assert.That(host.TryGetRider("stranger", out _), Is.False, "no snapshot for more than the timeout");
            Assert.That(host.Riders.Select(r => r.RiderId), Is.EqualTo(new[] { "me" }));
        }

        private static RiderSnapshot Snapshot(string id, float distance, RiderSnapshotFlags flags = RiderSnapshotFlags.None)
        {
            return new RiderSnapshot(id, "w1", distance, 0f, 10f, 200, 90, 140, 6, RiderPose.Hoods, 0, flags);
        }
    }
}
