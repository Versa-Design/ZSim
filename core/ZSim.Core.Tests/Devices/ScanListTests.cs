#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Devices;

namespace ZSim.Core.Tests.Devices
{
    /// <summary>
    /// The Devices scan list: rows keep their place while adverts arrive, the connected or connecting device
    /// goes first and stays, and each row's button follows the rider's connection attempt.
    /// </summary>
    [TestFixture]
    public class ScanListTests
    {
        [Test]
        public void RowsKeepTheirPlaceWhileTheSameDevicesAdvertise()
        {
            var list = new ScanListOrder();
            Assert.That(list.Update(new[] { "A", "B" }, null), Is.True);
            Assert.That(list.Update(new[] { "B", "A" }, null), Is.False, "a re-advert (new signal strength) moves nothing");
            Assert.That(list.Ids, Is.EqualTo(new[] { "A", "B" }));
        }

        [Test]
        public void ANewDeviceGoesLastAndAGoneOneLeaves()
        {
            var list = new ScanListOrder();
            list.Update(new[] { "A", "B" }, null);
            Assert.That(list.Update(new[] { "C", "A", "B" }, null), Is.True);
            Assert.That(list.Ids, Is.EqualTo(new[] { "A", "B", "C" }));
            Assert.That(list.Update(new[] { "A", "C" }, null), Is.True);
            Assert.That(list.Ids, Is.EqualTo(new[] { "A", "C" }));
        }

        [Test]
        public void TheConnectedDeviceGoesFirstAndStaysWhenItStopsAdvertising()
        {
            var list = new ScanListOrder();
            list.Update(new[] { "A", "B", "C" }, null);
            Assert.That(list.Update(new[] { "A", "B", "C" }, "B"), Is.True);
            Assert.That(list.Ids, Is.EqualTo(new[] { "B", "A", "C" }));
            Assert.That(list.Update(new[] { "A", "C" }, "B"), Is.False, "a connected bike no longer advertises");
            Assert.That(list.Ids, Is.EqualTo(new[] { "B", "A", "C" }));
        }

        [Test]
        public void ClearEmptiesTheList()
        {
            var list = new ScanListOrder();
            list.Update(new[] { "A" }, null);
            list.Clear();
            Assert.That(list.Ids, Is.Empty);
            Assert.That(list.Update(Array.Empty<string>(), null), Is.False);
        }

        [Test]
        public void TheTappedRowShowsConnectingAndTheOthersWait()
        {
            var attempts = new ConnectAttempts();
            attempts.Started("A");
            Assert.That(attempts.RowState("A", ConnectionState.Connecting, "A", false), Is.EqualTo(ScanRowState.Connecting));
            Assert.That(attempts.RowState("A", ConnectionState.Configuring, "A", false), Is.EqualTo(ScanRowState.Connecting));
            Assert.That(attempts.RowState("A", ConnectionState.Lost, "A", false), Is.EqualTo(ScanRowState.Connecting), "retrying");
            Assert.That(attempts.RowState("B", ConnectionState.Connecting, "A", false), Is.EqualTo(ScanRowState.ConnectDisabled));
            Assert.That(ConnectAttempts.Pinned(ConnectionState.Connecting, "A"), Is.EqualTo("A"));
        }

        [Test]
        public void TheConnectedRowHasNoButton()
        {
            var attempts = new ConnectAttempts();
            attempts.Started("A");
            attempts.Observe(ConnectionState.Ready, null);
            Assert.That(attempts.RowState("A", ConnectionState.Ready, "A", false), Is.EqualTo(ScanRowState.Connected));
            Assert.That(attempts.RowState("B", ConnectionState.Ready, "A", false), Is.EqualTo(ScanRowState.ConnectDisabled));
            Assert.That(ConnectAttempts.Pinned(ConnectionState.Ready, "A"), Is.EqualTo("A"));
        }

        [Test]
        public void AnAttemptThatGivesUpOffersTryAgainWithTheReason()
        {
            var attempts = new ConnectAttempts();
            attempts.Started("A");
            attempts.Observe(ConnectionState.Connecting, null);
            attempts.Observe(ConnectionState.Lost, "GATT 133");
            attempts.Observe(ConnectionState.Disconnected, "GATT 133");
            Assert.That(attempts.FailedId, Is.EqualTo("A"));
            Assert.That(attempts.FailedReason, Is.EqualTo("GATT 133"));
            Assert.That(attempts.RowState("A", ConnectionState.Disconnected, "A", false), Is.EqualTo(ScanRowState.Failed));
            Assert.That(attempts.RowState("B", ConnectionState.Disconnected, "A", false), Is.EqualTo(ScanRowState.Connect));
            Assert.That(ConnectAttempts.Pinned(ConnectionState.Disconnected, "A"), Is.Null);

            attempts.Started("A");
            Assert.That(attempts.FailedId, Is.Null, "a new attempt clears the failure");
        }

        [Test]
        public void ACancelledAttemptIsNotAFailure()
        {
            var attempts = new ConnectAttempts();
            attempts.Started("A");
            attempts.Cancelled();
            attempts.Observe(ConnectionState.Disconnected, null);
            Assert.That(attempts.FailedId, Is.Null);
            Assert.That(attempts.RowState("A", ConnectionState.Disconnected, "A", false), Is.EqualTo(ScanRowState.Connect));
        }

        [Test]
        public void ADropAfterReadyIsNotAFailedAttempt()
        {
            var attempts = new ConnectAttempts();
            attempts.Started("A");
            attempts.Observe(ConnectionState.Ready, null);
            attempts.Observe(ConnectionState.Lost, "link lost");
            attempts.Observe(ConnectionState.Disconnected, "link lost");
            Assert.That(attempts.FailedId, Is.Null);
        }

        [Test]
        public void ARefusedTrainerStaysDimmed()
        {
            var attempts = new ConnectAttempts();
            attempts.Started("K");
            attempts.Observe(ConnectionState.Disconnected, "not a Zycle device");
            Assert.That(attempts.RowState("K", ConnectionState.Disconnected, "K", true), Is.EqualTo(ScanRowState.Refused));
        }
    }
}
