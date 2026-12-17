#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.Bridge;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices.Bridge
{
    /// <summary>
    /// The core side of the bridge protocol against a scripted link (tools/ble-bridge/PROTOCOL.md): handshake, scan,
    /// connect, GATT round trips, indications, disconnection, malformed lines, bridge exit and timeouts, with every
    /// callback going through a queued dispatcher.
    /// </summary>
    [TestFixture]
    public class BridgeClientTests
    {
        private const string Address = "C8:10:2E:00:00:01";
        private const string Ftms = "00001826-0000-1000-8000-00805f9b34fb";
        private const string IndoorBikeData = "00002ad2-0000-1000-8000-00805f9b34fb";
        private const string ControlPoint = "00002ad9-0000-1000-8000-00805f9b34fb";
        private const string ResistanceRange = "00002ad6-0000-1000-8000-00805f9b34fb";
        private const string ZycleService = "db6dba4b-a18d-44ae-90f1-38d01dec8f51";
        private const string ZycleInformation = "db6d0001-a18d-44ae-90f1-38d01dec8f51";

        private const string Services =
            "\"services\":[{\"uuid\":\"" + Ftms + "\",\"characteristics\":["
            + "{\"uuid\":\"" + IndoorBikeData + "\",\"properties\":16},"
            + "{\"uuid\":\"" + ResistanceRange + "\",\"properties\":2},"
            + "{\"uuid\":\"" + ControlPoint + "\",\"properties\":40}]},"
            + "{\"uuid\":\"" + ZycleService + "\",\"characteristics\":[{\"uuid\":\"" + ZycleInformation + "\",\"properties\":18}]}]";

        [Test]
        public void HandshakeSendsHelloWhenTheBridgeStartsAndBecomesReady()
        {
            var f = new Fixture();
            Assert.That(f.Client.State, Is.EqualTo(BridgeClientState.Stopped));

            f.Link.Open();
            Assert.That(f.Link.Sent, Is.Empty, "the link event is handled through the dispatcher");
            f.Pump();

            JObject hello = f.Link.Last("hello");
            Assert.Multiple(() =>
            {
                Assert.That((int)hello["protocol"]!, Is.EqualTo(BridgeProtocol.Version));
                Assert.That((string?)hello["client"], Is.EqualTo("ZSim.Core"));
                Assert.That(f.Client.State, Is.EqualTo(BridgeClientState.Starting));
            });

            f.Link.Ok(hello, "\"protocol\":1,\"bridge\":\"0.1.0\",\"os\":\"Windows 10.0.26200\",\"radio\":\"on\",\"ts\":42");
            Assert.That(f.Client.State, Is.EqualTo(BridgeClientState.Starting), "nothing happens before the dispatcher runs");
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(f.Client.State, Is.EqualTo(BridgeClientState.Ready));
                Assert.That(f.States, Is.EqualTo(new[] { BridgeClientState.Starting, BridgeClientState.Ready }));
                Assert.That(f.Client.Info!.BridgeVersion, Is.EqualTo("0.1.0"));
                Assert.That(f.Client.Info.OsDescription, Is.EqualTo("Windows 10.0.26200"));
                Assert.That(f.Client.Info.Radio, Is.EqualTo(BridgeRadioState.On));
                Assert.That(f.Client.Info.TimestampUs, Is.EqualTo(42));
            });
        }

        [Test]
        public void HandshakeRunsWhenTheLinkIsAlreadyOpen()
        {
            var link = new ScriptedBridgeLink();
            link.Open();
            var dispatcher = new QueuedDispatcher();
            var client = new BridgeClient(link, dispatcher, new ManualClock());
            dispatcher.Pump();

            Assert.That(link.Count("hello"), Is.EqualTo(1));
            Assert.That(client.State, Is.EqualTo(BridgeClientState.Starting));
        }

        [Test]
        public void AProtocolMismatchFailsTheHandshakeAndLaterRequests()
        {
            var f = new Fixture();
            f.Link.Open();
            f.Pump();
            f.Link.Fail(f.Link.Last("hello"), "protocolMismatch", "This bridge speaks protocol 2, the client 1.");
            f.Pump();

            Task<IGattClient> connect = f.Client.Connector.ConnectAsync(Address, CancellationToken.None);

            Assert.Multiple(() =>
            {
                Assert.That(f.Client.State, Is.EqualTo(BridgeClientState.Failed));
                Assert.That(f.Diagnostics.Any(d => d.Contains("protocol 2")), Is.True, string.Join(" | ", f.Diagnostics));
                Assert.That(Error(connect).Code, Is.EqualTo(BridgeProtocol.Errors.ProtocolMismatch));
                Assert.That(f.Link.Count("connect"), Is.Zero);
            });
        }

        [Test]
        public void AnUnansweredHelloFailsTheHandshake()
        {
            var f = new Fixture();
            f.Link.Open();
            f.Pump();

            f.Advance(TimeSpan.FromSeconds(5.1));

            Assert.That(f.Client.State, Is.EqualTo(BridgeClientState.Failed));
            Assert.That(f.Link.Last("cancel")["request"]!.Value<long>(), Is.EqualTo(f.Link.Last("hello")["id"]!.Value<long>()));
        }

        [Test]
        public void EveryCallbackWaitsForTheDispatcher()
        {
            var f = Fixture.Ready();
            var seen = new List<BleAdvertisement>();
            f.Client.Scanner.StartScan(new BleScanFilter(null, null), seen.Add);
            f.Link.Ok(f.Link.Last("scan.start"));
            Task<IGattClient> connect = f.Client.Connector.ConnectAsync(Address, CancellationToken.None);

            f.Link.Receive(AdvertisementLine(Address, "ZInfinity", Ftms));
            f.Link.Ok(f.Link.Last("connect"), ConnectFields(1));

            Assert.That(seen, Is.Empty);
            Assert.That(connect.IsCompleted, Is.False);
            f.Pump();
            Assert.That(seen, Has.Count.EqualTo(1));
            Assert.That(connect.IsCompleted, Is.True);
        }

        [Test]
        public void ScanSendsTheFilterDeliversMatchingAdvertisementsAndStopsOnDispose()
        {
            var f = Fixture.Ready();
            var seen = new List<BleAdvertisement>();
            IDisposable scan = f.Client.Scanner.StartScan(new BleScanFilter(new[] { KnownUuids.FtmsService }, new[] { "ZInfinity" }), seen.Add);

            JObject start = f.Link.Last("scan.start");
            Assert.That(start["services"]!.Values<string>(), Is.EqualTo(new[] { Ftms }));
            Assert.That(start["namePrefixes"]!.Values<string>(), Is.EqualTo(new[] { "ZInfinity" }));
            f.Link.Ok(start);

            f.Link.Receive(
                "{\"event\":\"advertisement\",\"address\":\"" + Address + "\",\"addressType\":\"random\",\"name\":\"ZInfinity\",\"rssi\":-58,"
                + "\"services\":[\"" + Ftms + "\",\"00001818-0000-1000-8000-00805f9b34fb\",\"0000fff0-0000-1000-8000-00805f9b34fb\"],"
                + "\"serviceData\":[{\"uuid\":\"0000fff0-0000-1000-8000-00805f9b34fb\",\"hex\":\"0102\"}],\"appearance\":1156,\"connectable\":true,\"ts\":123}");
            f.Link.Receive(AdvertisementLine("E4:5F:01:AA:BB:CC", "MX Master 3", "00001812-0000-1000-8000-00805f9b34fb"));
            f.Pump();

            Assert.That(seen, Has.Count.EqualTo(1), "the subscriber's own filter applies on delivery");
            BleAdvertisement bike = seen[0];
            Assert.Multiple(() =>
            {
                Assert.That(bike.PlatformId, Is.EqualTo(Address));
                Assert.That(bike.LocalName, Is.EqualTo("ZInfinity"));
                Assert.That(bike.Rssi, Is.EqualTo(-58));
                Assert.That(bike.HasService(KnownUuids.FtmsService), Is.True);
                Assert.That(bike.TryGetServiceData(BleUuid.FromUInt16(0xFFF0), out ReadOnlyMemory<byte> data), Is.True);
                Assert.That(data.ToArray(), Is.EqualTo(new byte[] { 0x01, 0x02 }));
                Assert.That(f.Advertisements.Select(a => a.Name), Is.EqualTo(new[] { "ZInfinity", "MX Master 3" }), "the rich event sees everything");
                Assert.That(f.Advertisements[0].Appearance, Is.EqualTo(0x0484), "and keeps the appearance");
                Assert.That(f.Advertisements[0].AddressType, Is.EqualTo("random"));
                Assert.That(f.Advertisements[0].TimestampUs, Is.EqualTo(123));
            });

            scan.Dispose();
            Assert.That(f.Link.Count("scan.stop"), Is.EqualTo(1));
            f.Link.Receive(AdvertisementLine(Address, "ZInfinity", Ftms));
            f.Pump();
            Assert.That(seen, Has.Count.EqualTo(1), "nothing after the scan was disposed");
        }

        [Test]
        public void TwoScansShareTheBridgeScanWithTheUnionOfTheirFilters()
        {
            var f = Fixture.Ready();
            var bikes = new List<BleAdvertisement>();
            var straps = new List<BleAdvertisement>();
            IDisposable bikeScan = f.Client.Scanner.StartScan(new BleScanFilter(new[] { KnownUuids.FtmsService }, null), bikes.Add);
            f.Link.Ok(f.Link.Last("scan.start"));
            IDisposable strapScan = f.Client.Scanner.StartScan(new BleScanFilter(new[] { KnownUuids.HeartRateService }, null), straps.Add);
            JObject merged = f.Link.Last("scan.start");
            f.Link.Ok(merged);

            f.Link.Receive(AdvertisementLine(Address, "ZInfinity", Ftms));
            f.Link.Receive(AdvertisementLine("D1:22:33:44:55:66", "HR Watch", "0000180d-0000-1000-8000-00805f9b34fb"));
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(merged["services"]!.Values<string>(), Is.EquivalentTo(new[] { Ftms, "0000180d-0000-1000-8000-00805f9b34fb" }));
                Assert.That(bikes.Select(a => a.LocalName), Is.EqualTo(new[] { "ZInfinity" }));
                Assert.That(straps.Select(a => a.LocalName), Is.EqualTo(new[] { "HR Watch" }));
            });

            bikeScan.Dispose();
            Assert.That(f.Link.Last("scan.start")["services"]!.Values<string>(), Is.EqualTo(new[] { "0000180d-0000-1000-8000-00805f9b34fb" }));
            strapScan.Dispose();
            Assert.That(f.Link.Count("scan.stop"), Is.EqualTo(1));
            Assert.That(f.Link.Count("scan.start"), Is.EqualTo(3));
        }

        [Test]
        public void AScanStoppedOrRefusedByTheBridgeIsStartedAgainAfterTheRetryDelay()
        {
            var f = Fixture.Ready();
            f.Client.Scanner.StartScan(new BleScanFilter(null, null), _ => { });
            f.Link.Ok(f.Link.Last("scan.start"));
            f.Link.Receive("{\"event\":\"scan.stopped\",\"reason\":\"radioNotAvailable\",\"ts\":9}");
            f.Pump();

            f.Advance(TimeSpan.FromSeconds(1.9));
            Assert.That(f.Link.Count("scan.start"), Is.EqualTo(1));
            f.Advance(TimeSpan.FromSeconds(0.2));
            Assert.That(f.Link.Count("scan.start"), Is.EqualTo(2));

            f.Link.Fail(f.Link.Last("scan.start"), "radioOff", "Bluetooth is switched off.");
            f.Pump();
            f.Advance(TimeSpan.FromSeconds(2.1));

            Assert.That(f.Link.Count("scan.start"), Is.EqualTo(3));
            Assert.That(f.Diagnostics.Any(d => d.Contains("radioNotAvailable")), Is.True);
            Assert.That(f.Diagnostics.Any(d => d.Contains("switched off")), Is.True);
        }

        [Test]
        public void ConnectSendsTheAddressAndTimeoutAndReturnsAGattClient()
        {
            var f = Fixture.Ready();
            Task<IGattClient> connect = f.Client.Connector.ConnectAsync("c8:10:2e:00:00:01", CancellationToken.None);
            JObject request = f.Link.Last("connect");

            Assert.Multiple(() =>
            {
                Assert.That((string?)request["address"], Is.EqualTo(Address), "addresses travel upper case");
                Assert.That((long)request["timeoutMs"]!, Is.EqualTo(10000));
                Assert.That(connect.IsCompleted, Is.False);
            });

            f.Link.Ok(request, ConnectFields(3));
            f.Pump();

            var gatt = (BridgeGattClient)connect.Result;
            Assert.Multiple(() =>
            {
                Assert.That(gatt.Handle, Is.EqualTo(3));
                Assert.That(gatt.PlatformId, Is.EqualTo("c8:10:2e:00:00:01"), "the platform id the caller gave");
                Assert.That(gatt.Name, Is.EqualTo("ZInfinity"));
                Assert.That(gatt.Mtu, Is.EqualTo(23));
                Assert.That(gatt.IsPairedInWindows, Is.False);
                Assert.That(gatt.IsConnected, Is.True);
                Assert.That(f.Client.ConnectionCount, Is.EqualTo(1));
            });
        }

        [Test]
        public void ADevicePairedInWindowsIsReported()
        {
            var f = Fixture.Ready();
            Task<IGattClient> connect = f.Client.Connector.ConnectAsync(Address, CancellationToken.None);
            f.Link.Ok(f.Link.Last("connect"), "\"conn\":1,\"address\":\"" + Address + "\",\"mtu\":23,\"paired\":true");
            f.Pump();

            Assert.That(((BridgeGattClient)connect.Result).IsPairedInWindows, Is.True);
            Assert.That(f.Diagnostics.Any(d => d.Contains("paired in Windows Settings")), Is.True);
        }

        [Test]
        public void ConnectErrorsCarryTheBridgeCode()
        {
            var f = Fixture.Ready();
            Task<IGattClient> denied = f.Client.Connector.ConnectAsync(Address, CancellationToken.None);
            f.Link.Fail(f.Link.Last("connect"), "accessDenied", "Windows denied GATT access.");
            Task<IGattClient> missing = f.Client.Connector.ConnectAsync("C8:10:2E:00:00:02", CancellationToken.None);
            f.Link.Fail(f.Link.Last("connect"), "timeout", "ZInfinity did not answer within 10000 ms.");
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(Error(denied).IsAccessDenied, Is.True);
                Assert.That(Error(denied).Message, Is.EqualTo("Windows denied GATT access."));
                Assert.That(Error(missing).Code, Is.EqualTo(BridgeProtocol.Errors.Timeout));
                Assert.That(f.Client.ConnectionCount, Is.Zero);
            });
        }

        [Test]
        public void ACancelledConnectSendsCancelAndALateConnectionIsClosedAgain()
        {
            var f = Fixture.Ready();
            var cancellation = new CancellationTokenSource();
            Task<IGattClient> connect = f.Client.Connector.ConnectAsync(Address, cancellation.Token);
            JObject request = f.Link.Last("connect");

            cancellation.Cancel();
            JObject cancel = f.Link.Last("cancel");
            f.Pump();

            Assert.That(connect.IsCanceled, Is.True);
            Assert.That((long)cancel["request"]!, Is.EqualTo((long)request["id"]!));

            f.Link.Ok(request, ConnectFields(7));
            f.Link.Ok(cancel, "\"found\":true");
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That((int)f.Link.Last("disconnect")["conn"]!, Is.EqualTo(7), "the connection nobody waits for is closed");
                Assert.That(f.Client.ConnectionCount, Is.Zero);
                Assert.That(f.Diagnostics.Where(d => d.Contains("unknown request")), Is.Empty);
            });
        }

        [Test]
        public void ConnectFailsAtOnceWithoutABridgeOrWithABadAddress()
        {
            var f = new Fixture();
            Task<IGattClient> early = f.Client.Connector.ConnectAsync(Address, CancellationToken.None);
            Assert.That(Error(early).Code, Is.EqualTo(BridgeProtocol.Errors.BridgeUnavailable));

            f = Fixture.Ready();
            Task<IGattClient> bad = f.Client.Connector.ConnectAsync("ZInfinity", CancellationToken.None);
            Assert.That(bad.IsFaulted, Is.True);
            Assert.That(bad.Exception!.InnerException, Is.InstanceOf<ArgumentException>());
            Assert.That(f.Link.Count("connect"), Is.Zero);
        }

        [Test]
        public void MtuDiscoveryReadAndWriteRoundTrip()
        {
            var f = Fixture.Ready();
            BridgeGattClient gatt = f.Connect();

            Task<int> mtu = gatt.RequestMtuAsync(185, CancellationToken.None);
            JObject mtuRequest = f.Link.Last("mtu.request");
            f.Link.Ok(mtuRequest, "\"mtu\":185");
            Task<GattServiceCollection> discover = gatt.DiscoverAsync(CancellationToken.None);
            f.Link.Ok(f.Link.Last("discover"), Services);
            f.Pump();

            GattServiceCollection services = discover.Result;
            GattCharacteristic range = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsSupportedResistanceLevelRange)!;
            GattCharacteristic controlPoint = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsControlPoint)!;

            Task<byte[]> read = gatt.ReadAsync(range, CancellationToken.None);
            JObject readRequest = f.Link.Last("read");
            f.Link.Ok(readRequest, "\"hex\":\"000014000100\"");
            Task write = gatt.WriteAsync(controlPoint, new byte[] { 0x04, 0x00 }, withResponse: true, CancellationToken.None);
            JObject writeRequest = f.Link.Last("write");
            f.Link.Ok(writeRequest);
            Task command = gatt.WriteAsync(services.FindCharacteristic(KnownUuids.ZycleService, KnownUuids.ZycleInformation)!, new byte[] { 0x00, 0x01 }, withResponse: false, CancellationToken.None);
            JObject commandRequest = f.Link.Last("write");
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That((int)mtuRequest["conn"]!, Is.EqualTo(1));
                Assert.That((int)mtuRequest["mtu"]!, Is.EqualTo(185));
                Assert.That(mtu.Result, Is.EqualTo(185));
                Assert.That(gatt.Mtu, Is.EqualTo(185));
                Assert.That(services.Select(s => s.Uuid), Is.EqualTo(new[] { KnownUuids.FtmsService, KnownUuids.ZycleService }));
                Assert.That(controlPoint.Properties, Is.EqualTo(GattCharacteristicProperties.Write | GattCharacteristicProperties.Indicate));
                Assert.That(range.CanRead, Is.True);
                Assert.That((string?)readRequest["service"], Is.EqualTo(Ftms));
                Assert.That((string?)readRequest["characteristic"], Is.EqualTo(ResistanceRange));
                Assert.That(read.Result, Is.EqualTo(new byte[] { 0x00, 0x00, 0x14, 0x00, 0x01, 0x00 }));
                Assert.That((string?)writeRequest["hex"], Is.EqualTo("0400"));
                Assert.That((bool)writeRequest["withResponse"]!, Is.True);
                Assert.That(write.IsCompletedSuccessfully, Is.True);
                Assert.That((bool)commandRequest["withResponse"]!, Is.False);
                Assert.That(command.IsCompleted, Is.False, "still waiting for its answer");
            });
        }

        [Test]
        public void AnIndicationAnswersAControlPointWrite()
        {
            var f = Fixture.Ready();
            BridgeGattClient gatt = f.Connect();
            GattServiceCollection services = f.Discover(gatt);
            GattCharacteristic controlPoint = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsControlPoint)!;
            var values = new List<byte[]>();

            Task subscribed = gatt.SubscribeAsync(controlPoint, indicate: true, values.Add, CancellationToken.None);
            JObject subscribe = f.Link.Last("subscribe");
            f.Link.Ok(subscribe);
            f.Pump();
            Task write = gatt.WriteAsync(controlPoint, new byte[] { 0x00 }, withResponse: true, CancellationToken.None);
            f.Link.Ok(f.Link.Last("write"));
            f.Link.Receive(NotificationLine(1, Ftms, ControlPoint, "800001"));
            f.Link.Receive(NotificationLine(1, Ftms, ControlPoint, "800001"));
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That((bool)subscribe["indicate"]!, Is.True);
                Assert.That((string?)subscribe["characteristic"], Is.EqualTo(ControlPoint));
                Assert.That(subscribed.IsCompletedSuccessfully, Is.True);
                Assert.That(write.IsCompletedSuccessfully, Is.True);
                Assert.That(values, Has.Count.EqualTo(2));
                Assert.That(values[0], Is.EqualTo(new byte[] { 0x80, 0x00, 0x01 }));
                Assert.That(values[0], Is.Not.SameAs(values[1]), "each value is a fresh array");
            });
        }

        [Test]
        public void ANotificationArrivingBeforeTheSubscribeAnswerIsDelivered()
        {
            var f = Fixture.Ready();
            BridgeGattClient gatt = f.Connect();
            GattCharacteristic data = f.Discover(gatt).FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData)!;
            var values = new List<byte[]>();

            Task subscribed = gatt.SubscribeAsync(data, indicate: false, values.Add, CancellationToken.None);
            f.Link.Receive(NotificationLine(1, Ftms, IndoorBikeData, "7408a80cb40095400005"));
            f.Link.Ok(f.Link.Last("subscribe"));
            f.Link.Receive(NotificationLine(1, Ftms, ResistanceRange, "00"));
            f.Link.Receive(NotificationLine(9, Ftms, IndoorBikeData, "00"));
            f.Pump();

            Assert.That(subscribed.IsCompletedSuccessfully, Is.True);
            Assert.That(values, Has.Count.EqualTo(1), "only the subscribed characteristic of this connection");
            Assert.That(f.Diagnostics, Is.Empty);
        }

        [Test]
        public void UnsubscribeStopsDeliveryAtOnce()
        {
            var f = Fixture.Ready();
            BridgeGattClient gatt = f.Connect();
            GattServiceCollection services = f.Discover(gatt);
            GattCharacteristic data = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData)!;
            var values = new List<byte[]>();
            gatt.SubscribeAsync(data, indicate: false, values.Add, CancellationToken.None);
            f.Link.Ok(f.Link.Last("subscribe"));
            f.Pump();

            Task unsubscribed = gatt.UnsubscribeAsync(data, CancellationToken.None);
            f.Link.Receive(NotificationLine(1, Ftms, IndoorBikeData, "74"));
            f.Link.Ok(f.Link.Last("unsubscribe"));
            f.Pump();
            int sent = f.Link.Sent.Count;
            Task notSubscribed = gatt.UnsubscribeAsync(services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsControlPoint)!, CancellationToken.None);

            Assert.Multiple(() =>
            {
                Assert.That(values, Is.Empty);
                Assert.That(unsubscribed.IsCompletedSuccessfully, Is.True);
                Assert.That(notSubscribed.IsCompletedSuccessfully, Is.True);
                Assert.That(f.Link.Sent, Has.Count.EqualTo(sent), "nothing to undo, nothing sent");
            });
        }

        [Test]
        public void ALocalDisconnectRaisesDisconnectedOnceAndClosesTheClient()
        {
            var f = Fixture.Ready();
            BridgeGattClient gatt = f.Connect();
            var reasons = new List<BleDisconnectReason>();
            gatt.Disconnected += reasons.Add;

            Task disconnect = gatt.DisconnectAsync();
            JObject request = f.Link.Last("disconnect");
            f.Link.Receive("{\"event\":\"disconnected\",\"conn\":1,\"address\":\"" + Address + "\",\"reason\":\"local\",\"ts\":5}");
            f.Link.Ok(request);
            f.Pump();
            int sent = f.Link.Sent.Count;
            Task<byte[]> read = gatt.ReadAsync(new GattCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsSupportedPowerRange, GattCharacteristicProperties.Read), CancellationToken.None);

            Assert.Multiple(() =>
            {
                Assert.That((int)request["conn"]!, Is.EqualTo(1));
                Assert.That(disconnect.IsCompletedSuccessfully, Is.True);
                Assert.That(reasons, Is.EqualTo(new[] { BleDisconnectReason.LocalRequest }));
                Assert.That(gatt.IsConnected, Is.False);
                Assert.That(f.Client.ConnectionCount, Is.Zero);
                Assert.That(Error(read).Code, Is.EqualTo(BridgeProtocol.Errors.NotConnected));
                Assert.That(f.Link.Sent, Has.Count.EqualTo(sent));
            });
        }

        [Test]
        public void ALinkLossFailsPendingRequestsAndRaisesDisconnected()
        {
            var f = Fixture.Ready();
            BridgeGattClient gatt = f.Connect();
            GattCharacteristic range = f.Discover(gatt).FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsSupportedResistanceLevelRange)!;
            var reasons = new List<BleDisconnectReason>();
            gatt.Disconnected += reasons.Add;
            Task<byte[]> read = gatt.ReadAsync(range, CancellationToken.None);
            JObject readRequest = f.Link.Last("read");

            f.Link.Receive("{\"event\":\"disconnected\",\"conn\":1,\"address\":\"" + Address + "\",\"reason\":\"linkLoss\",\"ts\":5}");
            f.Pump();
            f.Link.Fail(readRequest, "notConnected", "Connection 1 closed.");
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(reasons, Is.EqualTo(new[] { BleDisconnectReason.LinkLoss }));
                Assert.That(Error(read).Code, Is.EqualTo(BridgeProtocol.Errors.NotConnected));
                Assert.That(f.Diagnostics, Is.Empty, "the late answer of the failed read is expected and silent");
            });
        }

        [Test]
        public void MalformedLinesAreReportedAndIgnored()
        {
            var f = Fixture.Ready();
            BridgeGattClient gatt = f.Connect();
            GattCharacteristic range = f.Discover(gatt).FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsSupportedResistanceLevelRange)!;
            string[] garbage =
            {
                "not json at all",
                "[1,2,3]",
                "{\"foo\":1}",
                "{\"id\":1,\"ok\":true}{\"id\":2}",
                "{\"event\":\"teleport\"}",
                "{\"id\":999,\"ok\":true}",
                "{\"event\":\"notification\",\"conn\":1,\"service\":\"" + Ftms + "\",\"characteristic\":\"zz\",\"hex\":\"12\"}",
                "{\"event\":\"notification\",\"conn\":1,\"service\":\"" + Ftms + "\",\"characteristic\":\"" + IndoorBikeData + "\",\"hex\":\"123\"}",
                "{\"event\":\"advertisement\",\"rssi\":-50}",
                "{\"event\":\"advertisement\",\"address\":\"" + Address + "\",\"rssi\":-50,\"services\":[\"nope\"]}",
                "{\"event\":\"disconnected\"}",
                string.Empty,
            };

            foreach (string line in garbage)
            {
                f.Link.Receive(line);
            }

            f.Pump();
            Task<byte[]> read = gatt.ReadAsync(range, CancellationToken.None);
            f.Link.Ok(f.Link.Last("read"), "\"hex\":\"01\"");
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(f.Diagnostics, Has.Count.EqualTo(garbage.Length), string.Join(Environment.NewLine, f.Diagnostics));
                Assert.That(read.Result, Is.EqualTo(new byte[] { 0x01 }), "the client keeps working");
                Assert.That(gatt.IsConnected, Is.True);
            });
        }

        [Test]
        public void ABridgeExitFailsPendingRequestsDropsConnectionsAndTheRestartHandshakesAgain()
        {
            var f = Fixture.Ready();
            var seen = new List<BleAdvertisement>();
            f.Client.Scanner.StartScan(new BleScanFilter(new[] { KnownUuids.FtmsService }, null), seen.Add);
            f.Link.Ok(f.Link.Last("scan.start"));
            BridgeGattClient gatt = f.Connect();
            var reasons = new List<BleDisconnectReason>();
            gatt.Disconnected += reasons.Add;
            Task<GattServiceCollection> discover = gatt.DiscoverAsync(CancellationToken.None);

            f.Link.Close("exit code 3");
            f.Pump();
            Task<IGattClient> whileDown = f.Client.Connector.ConnectAsync(Address, CancellationToken.None);

            Assert.Multiple(() =>
            {
                Assert.That(Error(discover).Code, Is.EqualTo(BridgeProtocol.Errors.BridgeExited));
                Assert.That(reasons, Is.EqualTo(new[] { BleDisconnectReason.Error }));
                Assert.That(f.Client.State, Is.EqualTo(BridgeClientState.Stopped));
                Assert.That(f.Client.ConnectionCount, Is.Zero);
                Assert.That(Error(whileDown).Code, Is.EqualTo(BridgeProtocol.Errors.BridgeUnavailable));
                Assert.That(f.Diagnostics.Any(d => d.Contains("exit code 3")), Is.True);
            });

            f.Link.Open();
            f.Pump();
            f.Link.Ok(f.Link.Last("hello"), "\"protocol\":1,\"bridge\":\"0.1.0\",\"radio\":\"on\"");
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(f.Link.Count("hello"), Is.EqualTo(2));
                Assert.That(f.Client.State, Is.EqualTo(BridgeClientState.Ready));
                Assert.That(f.Link.Count("scan.start"), Is.EqualTo(2), "the scan resumes on the new bridge");
            });
        }

        [Test]
        public void AnOverdueRequestTimesOutAndAsksTheBridgeToCancelIt()
        {
            var f = Fixture.Ready();
            BridgeGattClient gatt = f.Connect();
            GattCharacteristic range = f.Discover(gatt).FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsSupportedResistanceLevelRange)!;
            Task<byte[]> read = gatt.ReadAsync(range, CancellationToken.None);
            JObject request = f.Link.Last("read");

            f.Advance(TimeSpan.FromSeconds(14.9));
            Assert.That(read.IsCompleted, Is.False);
            f.Advance(TimeSpan.FromSeconds(0.2));

            Assert.That(read.IsFaulted, Is.True);
            Assert.That(read.Exception!.InnerException, Is.InstanceOf<TimeoutException>());
            Assert.That((long)f.Link.Last("cancel")["request"]!, Is.EqualTo((long)request["id"]!));

            f.Link.Ok(request, "\"hex\":\"00\"");
            f.Pump();
            Assert.That(f.Diagnostics, Is.Empty, "a late answer of a request given up on is dropped silently");
        }

        [Test]
        public void DisposeFailsPendingRequestsClosesConnectionsAndThenStaysSilent()
        {
            var f = Fixture.Ready();
            BridgeGattClient gatt = f.Connect();
            GattServiceCollection services = f.Discover(gatt);
            var values = new List<byte[]>();
            gatt.SubscribeAsync(services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData)!, false, values.Add, CancellationToken.None);
            f.Link.Ok(f.Link.Last("subscribe"));
            f.Pump();
            var reasons = new List<BleDisconnectReason>();
            gatt.Disconnected += reasons.Add;
            Task<int> mtu = gatt.RequestMtuAsync(185, CancellationToken.None);

            f.Client.Dispose();
            f.Link.Receive(NotificationLine(1, Ftms, IndoorBikeData, "74"));
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(mtu.IsFaulted, Is.True);
                Assert.That(mtu.Exception!.InnerException, Is.InstanceOf<ObjectDisposedException>());
                Assert.That(reasons, Is.EqualTo(new[] { BleDisconnectReason.LocalRequest }));
                Assert.That((int)f.Link.Last("disconnect")["conn"]!, Is.EqualTo(1));
                Assert.That(values, Is.Empty);
                Assert.That(f.Client.State, Is.EqualTo(BridgeClientState.Disposed));
            });
        }

        private static BridgeException Error(Task task)
        {
            Assert.That(task.IsFaulted, Is.True, "expected a faulted task, got " + task.Status);
            Assert.That(task.Exception!.InnerException, Is.InstanceOf<BridgeException>());
            return (BridgeException)task.Exception.InnerException!;
        }

        private static string ConnectFields(int connection)
        {
            return "\"conn\":" + connection + ",\"address\":\"" + Address + "\",\"name\":\"ZInfinity\",\"mtu\":23,\"paired\":false";
        }

        private static string AdvertisementLine(string address, string name, string service)
        {
            return "{\"event\":\"advertisement\",\"address\":\"" + address + "\",\"name\":\"" + name + "\",\"rssi\":-60,\"services\":[\"" + service + "\"],\"ts\":1}";
        }

        private static string NotificationLine(int connection, string service, string characteristic, string hex)
        {
            return "{\"event\":\"notification\",\"conn\":" + connection + ",\"service\":\"" + service + "\",\"characteristic\":\"" + characteristic + "\",\"hex\":\"" + hex + "\",\"ts\":7}";
        }

        private sealed class Fixture
        {
            public Fixture()
            {
                Client = new BridgeClient(Link, Dispatcher, Clock);
                Client.Diagnostic += Diagnostics.Add;
                Client.StateChanged += States.Add;
                Client.AdvertisementReceived += Advertisements.Add;
            }

            public ManualClock Clock { get; } = new ManualClock();

            public QueuedDispatcher Dispatcher { get; } = new QueuedDispatcher();

            public ScriptedBridgeLink Link { get; } = new ScriptedBridgeLink();

            public BridgeClient Client { get; }

            public List<string> Diagnostics { get; } = new List<string>();

            public List<BridgeClientState> States { get; } = new List<BridgeClientState>();

            public List<BridgeAdvertisement> Advertisements { get; } = new List<BridgeAdvertisement>();

            public static Fixture Ready()
            {
                var fixture = new Fixture();
                fixture.Link.Open();
                fixture.Pump();
                fixture.Link.Ok(fixture.Link.Last("hello"), "\"protocol\":1,\"bridge\":\"0.1.0\",\"radio\":\"on\",\"ts\":1");
                fixture.Pump();
                Assert.That(fixture.Client.State, Is.EqualTo(BridgeClientState.Ready));
                return fixture;
            }

            public void Pump()
            {
                Dispatcher.Pump();
            }

            public void Advance(TimeSpan duration)
            {
                Clock.Advance(duration);
                Client.Tick();
                Pump();
            }

            public BridgeGattClient Connect()
            {
                Task<IGattClient> connect = Client.Connector.ConnectAsync(Address, CancellationToken.None);
                Link.Ok(Link.Last("connect"), ConnectFields(1));
                Pump();
                return (BridgeGattClient)connect.Result;
            }

            public GattServiceCollection Discover(BridgeGattClient gatt)
            {
                Task<GattServiceCollection> discover = gatt.DiscoverAsync(CancellationToken.None);
                Link.Ok(Link.Last("discover"), Services);
                Pump();
                return discover.Result;
            }
        }
    }
}
