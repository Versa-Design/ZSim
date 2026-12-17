#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Session;

namespace ZSim.Core.Tests.Session
{
    [TestFixture]
    public class InProcessSessionTransportTests
    {
        private static readonly SessionId Ride = new SessionId("ride-1");

        [Test]
        public void SendingBeforeJoiningIsAnError()
        {
            InProcessSessionTransport transport = InProcessSessionTransport.CreateLoopback(new ManualClock());

            Assert.Throws<InvalidOperationException>(() => transport.Send(Snapshot("a", 0)));
            Assert.That(transport.Receive(), Is.Empty);
        }

        [Test]
        public void ALoopbackReceivesItsOwnSnapshotsThroughTheCodec()
        {
            var clock = new ManualClock();
            InProcessSessionTransport transport = InProcessSessionTransport.CreateLoopback(clock);
            transport.JoinAsync(Ride).Wait();
            RiderSnapshot sent = Snapshot("alice", 100);

            transport.Send(sent);
            List<RiderSnapshot> received = transport.Receive().ToList();

            Assert.That(received, Is.EqualTo(new[] { sent }));
            Assert.That(transport.Receive(), Is.Empty, "a snapshot is delivered once");
        }

        [Test]
        public void EndpointsOfOneSessionHearEachOtherButNotThemselvesNorOtherSessions()
        {
            var clock = new ManualClock();
            var hub = new InProcessSessionHub(clock);
            InProcessSessionTransport a = hub.CreateEndpoint();
            InProcessSessionTransport b = hub.CreateEndpoint();
            InProcessSessionTransport elsewhere = hub.CreateEndpoint();
            a.JoinAsync(Ride).Wait();
            b.JoinAsync(Ride).Wait();
            elsewhere.JoinAsync(new SessionId("ride-2")).Wait();

            a.Send(Snapshot("alice", 0));

            Assert.That(b.Receive().Select(s => s.RiderId), Is.EqualTo(new[] { "alice" }));
            Assert.That(a.Receive(), Is.Empty);
            Assert.That(elsewhere.Receive(), Is.Empty);
        }

        [Test]
        public void LatencyDelaysDelivery()
        {
            var clock = new ManualClock();
            InProcessSessionTransport transport = InProcessSessionTransport.CreateLoopback(clock, new NetworkConditions(120));
            transport.JoinAsync(Ride).Wait();
            transport.Send(Snapshot("alice", 0));

            clock.Advance(119);
            Assert.That(transport.Receive(), Is.Empty);
            clock.Advance(1);
            Assert.That(transport.Receive().Count(), Is.EqualTo(1));
        }

        [Test]
        public void LossDropsAboutItsShareAndReplaysWithTheSameSeed()
        {
            (int received, List<long> times) Run(ulong seed)
            {
                var clock = new ManualClock();
                InProcessSessionTransport transport = InProcessSessionTransport.CreateLoopback(clock, new NetworkConditions(40, 30, 0.25), seed);
                transport.JoinAsync(Ride).Wait();
                var times = new List<long>();
                for (int i = 0; i < 2000; i++)
                {
                    transport.Send(Snapshot("alice", i * 10L));
                    clock.Advance(10);
                    times.AddRange(transport.Receive().Select(s => s.TimeMs));
                }

                clock.Advance(1000);
                times.AddRange(transport.Receive().Select(s => s.TimeMs));
                Assert.That(transport.LostCount + times.Count, Is.EqualTo(2000));
                Assert.That(transport.CorruptCount, Is.Zero);
                return (times.Count, times);
            }

            (int received, List<long> times) first = Run(9);
            (int received, List<long> times) again = Run(9);
            (int received, List<long> times) other = Run(10);

            Assert.Multiple(() =>
            {
                Assert.That(first.received, Is.InRange(1500 - 97, 1500 + 97), "binomial(2000, 0.75) within 5 sd");
                Assert.That(again.times, Is.EqualTo(first.times), "same seed: same losses and same order");
                Assert.That(other.times, Is.Not.EqualTo(first.times), "another seed: other losses");
                Assert.That(first.times, Is.Not.Ordered, "30 ms of jitter on a 10 ms stream reorders it");
            });
        }

        private static RiderSnapshot Snapshot(string id, long timeMs)
        {
            return new RiderSnapshot(id, "w1", timeMs / 100f, 0f, 10f, 250, 90, 150, 9, RiderPose.Hoods, timeMs, RiderSnapshotFlags.Player);
        }
    }
}
