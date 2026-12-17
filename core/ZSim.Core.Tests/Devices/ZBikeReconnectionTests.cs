#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    [TestFixture]
    public class ZBikeReconnectionTests
    {
        private static readonly string[] InfinitySequence =
        {
            "mtu 185",
            "discover",
            "read 2a29",
            "read 2a24",
            "read 2a26",
            "read 2a25",
            "read 2a27",
            "read 2ad6",
            "read 2ad8",
            "subscribe 2ad9 indicate",
            "subscribe 2ad2 notify",
            "subscribe 2ada notify",
            "subscribe db6d0001 notify",
            "subscribe db6d0005 notify",
            "write db6d0005 30 07 (no rsp)",
            "write db6d0005 00 01 (no rsp)",
            "write db6d0005 11 00 (no rsp)",
            "write 2ad9 00",
        };

        [Test]
        public void ADisconnectDuringConfigurationGoesLostAndReconfiguresFromScratch()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            FakeGattClient.Hold? hold = null;
            rig.Bike.OnConnectionCreated = client => hold ??= client.HoldNext("read 2ad6");

            rig.Controller.Connect(BikeRig.PlatformId, "ZInfinity");
            rig.Pump();
            Assert.That(hold!.Reached, Is.True);
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Configuring));

            FakeGattClient first = rig.Link;
            TimeSpan lostAt = rig.Clock.Now;
            first.DropLink();

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Lost));
                Assert.That(rig.Controller.ReconnectAttempt, Is.EqualTo(1));
                Assert.That(rig.Controller.NextReconnectAt, Is.EqualTo(lostAt + TimeSpan.FromSeconds(1)));
                Assert.That(rig.Controller.LastError, Does.Contain("Link lost"));
            });

            hold.Release();
            rig.Pump();
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Lost), "a late answer of the dead link is ignored");

            rig.WaitReady();

            FakeGattClient second = rig.Link;
            Assert.Multiple(() =>
            {
                Assert.That(second, Is.Not.SameAs(first));
                Assert.That(rig.Connector.AttemptTimes, Is.EqualTo(new[] { TimeSpan.Zero, lostAt + TimeSpan.FromSeconds(1) }));
                Assert.That(second.Log, Is.EqualTo(InfinitySequence), "the whole sequence runs again");
                Assert.That(rig.Controller.Capabilities!.ResistanceMax, Is.EqualTo(20));
                Assert.That(rig.Controller.ReconnectAttempt, Is.EqualTo(0));
                Assert.That(rig.Controller.LastError, Is.Null);
            });
        }

        [Test]
        public void ALinkLossWhileWaitingForAZycleResponseAlsoRecovers()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.Controller.Connect(BikeRig.PlatformId, "ZInfinity");
            bool waitingForCogs = rig.RunUntil(() => rig.Link.Log.Contains("write db6d0005 11 00 (no rsp)"), TimeSpan.FromSeconds(10));
            Assert.That(waitingForCogs, Is.True);

            rig.Link.DropLink();
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Lost));
            Assert.That(rig.Controller.ZycleResponses.Version.IsEmpty, Is.True, "nothing half-collected is published");

            rig.WaitReady();

            Assert.That(rig.Bike.Connections, Has.Count.EqualTo(2));
            Assert.That(rig.Controller.ZycleResponses.RawCogTeeth.ToArray(), Is.EqualTo(rig.Bike.Cogs));
        }

        [Test]
        public void ALinkLossWhenReadyReconnectsAfterOneSecond()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();
            rig.States.Clear();
            TimeSpan lostAt = rig.Clock.Now;

            rig.Link.DropLink();
            rig.Advance(TimeSpan.FromMilliseconds(990));
            Assert.That(rig.Connector.Attempts, Is.EqualTo(1));
            rig.Advance(TimeSpan.FromMilliseconds(20));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Connector.AttemptTimes.Last(), Is.EqualTo(lostAt + TimeSpan.FromSeconds(1)));
                Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Ready));
                Assert.That(rig.States, Is.EqualTo(new[]
                {
                    ConnectionState.Lost,
                    ConnectionState.Connecting,
                    ConnectionState.Discovering,
                    ConnectionState.Configuring,
                    ConnectionState.Ready,
                }));
            });
        }

        [Test]
        public void TheBackoffScheduleIsOneTwoFourEightThenEight()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();
            rig.Controller.IsRideActive = true;
            rig.Connector.FailAll = true;
            TimeSpan lostAt = rig.Clock.Now;

            rig.Link.DropLink();
            rig.Advance(TimeSpan.FromSeconds(48));

            double[] offsets = rig.Connector.AttemptTimes.Skip(1).Select(t => (t - lostAt).TotalSeconds).ToArray();
            Assert.That(offsets, Is.EqualTo(new[] { 1.0, 3.0, 7.0, 15.0, 23.0, 31.0, 39.0, 47.0 }));
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Lost));
        }

        [Test]
        public void OutsideARideReconnectionGivesUpAfterTheAttemptLimit()
        {
            var rig = new BikeRig(BikeProfile.ZBike20(), policy: new ReconnectPolicy(maxAttemptsOutsideRide: 4));
            rig.ConnectReady();
            rig.Connector.FailAll = true;
            TimeSpan lostAt = rig.Clock.Now;

            rig.Link.DropLink();
            rig.Advance(TimeSpan.FromSeconds(60));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Connector.AttemptTimes.Skip(1).Select(t => (t - lostAt).TotalSeconds), Is.EqualTo(new[] { 1.0, 3.0, 7.0, 15.0 }));
                Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Disconnected));
                Assert.That(rig.Controller.LastError, Does.Contain("abandoned after 4 attempts"));
            });
        }

        [Test]
        public void DuringARideReconnectionNeverGivesUp()
        {
            var rig = new BikeRig(BikeProfile.ZBike20(), policy: new ReconnectPolicy(maxAttemptsOutsideRide: 2));
            rig.ConnectReady();
            rig.Controller.IsRideActive = true;
            rig.Connector.FailAll = true;

            rig.Link.DropLink();
            rig.Advance(TimeSpan.FromSeconds(120));

            Assert.That(rig.Connector.Attempts - 1, Is.GreaterThanOrEqualTo(15));
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Lost));

            rig.Connector.FailAll = false;
            rig.Advance(TimeSpan.FromSeconds(8.1));
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Ready));
            Assert.That(rig.Controller.ReconnectAttempt, Is.EqualTo(0));
        }

        [Test]
        public void ASuccessfulReconnectionResetsTheBackoff()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();
            rig.Connector.FailAll = true;
            rig.Link.DropLink();
            rig.Advance(TimeSpan.FromSeconds(7.5));
            Assert.That(rig.Controller.ReconnectAttempt, Is.EqualTo(4), "attempts at 1, 3 and 7 s failed; the fourth is scheduled");

            rig.Connector.FailAll = false;
            rig.WaitReady();
            TimeSpan lostAgainAt = rig.Clock.Now;
            rig.Link.DropLink();

            Assert.That(rig.Controller.NextReconnectAt, Is.EqualTo(lostAgainAt + TimeSpan.FromSeconds(1)));
        }

        [Test]
        public void AConnectAttemptThatHangsTimesOutIntoLost()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.Connector.HangNext = true;

            rig.Controller.Connect(BikeRig.PlatformId, "ZBike2.0");
            rig.Advance(TimeSpan.FromSeconds(9.99));
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Connecting));
            rig.Advance(TimeSpan.FromMilliseconds(20));

            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Lost));
            Assert.That(rig.Controller.LastError, Does.Contain("timed out"));
            rig.WaitReady();
        }

        [Test]
        public void UserDisconnectWhileLostCancelsTheReconnection()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();
            rig.Link.DropLink();
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Lost));

            Task disconnect = rig.Controller.DisconnectAsync();
            rig.Advance(TimeSpan.FromSeconds(10));

            Assert.That(disconnect.IsCompleted, Is.True);
            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Disconnected));
            Assert.That(rig.Connector.Attempts, Is.EqualTo(1));
            Assert.That(rig.Controller.NextReconnectAt, Is.Null);
        }

        [Test]
        public void UserDisconnectDuringConfigurationClosesTheLinkWithoutReleasingTheBrake()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.Bike.OnConnectionCreated = client => client.HoldNext("read 2ad6");
            rig.Controller.Connect(BikeRig.PlatformId, "ZInfinity");
            rig.Pump();

            Task disconnect = rig.Controller.DisconnectAsync();
            rig.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(disconnect.IsCompleted, Is.True);
                Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Disconnected));
                Assert.That(rig.Link.Log.Last(), Is.EqualTo("disconnect"));
                Assert.That(rig.Link.Log, Has.None.StartsWith("write 2ad9"));
            });

            rig.Advance(TimeSpan.FromSeconds(10));
            Assert.That(rig.Connector.Attempts, Is.EqualTo(1));
        }

        [Test]
        public void AManualConnectWhileLostRetriesAtOnce()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();
            rig.Connector.FailAll = true;
            rig.Link.DropLink();
            rig.Advance(TimeSpan.FromSeconds(1.5));
            rig.Connector.FailAll = false;

            rig.Controller.Connect(BikeRig.PlatformId);
            rig.Pump();

            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Ready));
            Assert.That(rig.Controller.AdvertisedName, Is.EqualTo("ZBike2.0"), "the name is kept for the same device");
        }

        [Test]
        public void ConnectWhileConnectedIsRefused()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());
            rig.ConnectReady();

            Assert.Throws<InvalidOperationException>(() => rig.Controller.Connect("another"));
        }
    }
}
