#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.HeartRate;
using ZSim.Core.Protocol.HeartRate;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    [TestFixture]
    public class HeartRateDeviceControllerTests
    {
        private const string SensorId = "F0:0D:00:00:00:01";

        private ManualClock clock = null!;
        private FakeBleConnector connector = null!;
        private FakeBleScanner scanner = null!;
        private List<FakeGattClient> connections = null!;
        private HeartRateDeviceController controller = null!;
        private List<HeartRateSample> samples = null!;
        private bool withBattery;
        private bool batteryNotifies;

        private FakeGattClient Link
        {
            get { return connections.Last(); }
        }

        [SetUp]
        public void SetUp()
        {
            clock = new ManualClock();
            connections = new List<FakeGattClient>();
            withBattery = true;
            batteryNotifies = true;
            connector = new FakeBleConnector(clock, CreateSensor);
            scanner = new FakeBleScanner();
            controller = new HeartRateDeviceController(connector, scanner, ImmediateDispatcher.Instance, clock);
            samples = new List<HeartRateSample>();
            controller.SampleReceived += samples.Add;
        }

        [Test]
        public void SubscribesToTheMeasurementAndReadsTheBattery()
        {
            controller.Connect(SensorId, "Strap");

            Assert.Multiple(() =>
            {
                Assert.That(controller.State, Is.EqualTo(ConnectionState.Ready));
                Assert.That(Link.Log, Is.EqualTo(new[]
                {
                    "discover",
                    "read 2a29",
                    "read 2a24",
                    "subscribe 2a37 notify",
                    "read 2a19",
                    "subscribe 2a19 notify",
                }));
                Assert.That(controller.HasBatteryService, Is.True);
                Assert.That(controller.BatteryLevelPercent, Is.EqualTo(87));
                Assert.That(controller.DeviceInformation!.ManufacturerName, Is.EqualTo("Acme"));
                Assert.That(controller.NegotiatedMtu, Is.Null, "a heart-rate sensor needs no MTU request");
            });
        }

        [Test]
        public void MeasurementsArePublishedAndCached()
        {
            controller.Connect(SensorId);
            clock.Advance(TimeSpan.FromSeconds(1));

            Link.Notify(KnownUuids.HeartRateMeasurement, new byte[] { 0x16, 0x8C, 0x00, 0x04, 0x20, 0x04 });

            Assert.That(controller.TryGetLatest(out HeartRateSample sample), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(samples, Has.Count.EqualTo(1));
                Assert.That(sample.HeartRateBpm, Is.EqualTo(140));
                Assert.That(sample.SensorContact, Is.EqualTo(HeartRateSensorContact.Detected));
                Assert.That(sample.Measurement.RrIntervalCount, Is.EqualTo(2));
                Assert.That(sample.ArrivalTime, Is.EqualTo(TimeSpan.FromSeconds(1)));
            });
        }

        [Test]
        public void HeartRateGoesStaleAfterFiveSeconds()
        {
            controller.Connect(SensorId);
            Assert.That(controller.IsStale, Is.True, "no sample yet");

            Link.Notify(KnownUuids.HeartRateMeasurement, new byte[] { 0x00, 0x48 });
            clock.Advance(TimeSpan.FromSeconds(5));
            Assert.That(controller.IsStale, Is.False);

            clock.Advance(TimeSpan.FromMilliseconds(1));
            Assert.That(controller.IsStale, Is.True);
        }

        [Test]
        public void BatteryNotificationsUpdateTheLevel()
        {
            var levels = new List<int>();
            controller.BatteryLevelChanged += levels.Add;
            controller.Connect(SensorId);

            Link.Notify(KnownUuids.BatteryLevel, new byte[] { 86 });
            Link.Notify(KnownUuids.BatteryLevel, new byte[] { 86 });
            Link.Notify(KnownUuids.BatteryLevel, new byte[] { 200 });

            Assert.That(levels, Is.EqualTo(new[] { 87, 86 }), "repeats and invalid values are not changes");
            Assert.That(controller.BatteryLevelPercent, Is.EqualTo(86));
        }

        [Test]
        public void ASensorWithoutBatteryServiceIsFine()
        {
            withBattery = false;

            controller.Connect(SensorId);

            Assert.That(controller.State, Is.EqualTo(ConnectionState.Ready));
            Assert.That(controller.HasBatteryService, Is.False);
            Assert.That(controller.BatteryLevelPercent, Is.Null);
        }

        [Test]
        public void ABatteryWithoutNotificationsIsOnlyRead()
        {
            batteryNotifies = false;

            controller.Connect(SensorId);

            Assert.That(Link.Log, Does.Not.Contain("subscribe 2a19 notify"));
            Assert.That(controller.BatteryLevelPercent, Is.EqualTo(87));
        }

        [Test]
        public void ADeviceWithoutHeartRateServiceIsRefused()
        {
            connector = new FakeBleConnector(clock, id => new FakeGattClient(id, Array.Empty<GattService>()));
            controller = new HeartRateDeviceController(connector, scanner, ImmediateDispatcher.Instance, clock);

            controller.Connect(SensorId);

            Assert.That(controller.State, Is.EqualTo(ConnectionState.Disconnected));
            Assert.That(controller.LastError, Does.Contain("Heart Rate Measurement"));
        }

        [Test]
        public void ALostSensorReconnectsAndResubscribes()
        {
            controller.Connect(SensorId);
            Link.DropLink();
            Assert.That(controller.State, Is.EqualTo(ConnectionState.Lost));

            clock.Advance(TimeSpan.FromSeconds(1));
            controller.Tick();

            Assert.That(controller.State, Is.EqualTo(ConnectionState.Ready));
            Assert.That(connections, Has.Count.EqualTo(2));
            Assert.That(Link.IsSubscribed(KnownUuids.HeartRateMeasurement), Is.True);
            Link.Notify(KnownUuids.HeartRateMeasurement, new byte[] { 0x00, 0x50 });
            Assert.That(samples.Last().HeartRateBpm, Is.EqualTo(80));
        }

        [Test]
        public void ScanningReportsHeartRateSensors()
        {
            var found = new List<string>();
            controller.SensorDiscovered += advertisement => found.Add(advertisement.PlatformId);

            controller.StartScan();
            scanner.Advertise(new BleAdvertisement("hr", "Strap", new[] { KnownUuids.HeartRateService }, null, -50));
            scanner.Advertise(new BleAdvertisement("bike", "ZInfinity", new[] { KnownUuids.FtmsService }, null, -50));
            scanner.Advertise(new BleAdvertisement("other", "HR Strap 7A1B2C3D", new[] { KnownUuids.HeartRateService }, null, -50));

            Assert.That(found, Is.EqualTo(new[] { "hr", "other" }), "straps of every brand");
            Assert.That(scanner.Filter!.ServiceUuids, Is.EqualTo(new[] { KnownUuids.HeartRateService }));
            Assert.That(scanner.Filter!.Names, Is.Null.Or.Empty);
        }

        [Test]
        public void UserDisconnectClosesTheLinkWithoutReconnecting()
        {
            controller.Connect(SensorId);

            controller.DisconnectAsync();
            clock.Advance(TimeSpan.FromSeconds(10));
            controller.Tick();

            Assert.That(controller.State, Is.EqualTo(ConnectionState.Disconnected));
            Assert.That(Link.Log.Last(), Is.EqualTo("disconnect"));
            Assert.That(connector.Attempts, Is.EqualTo(1));
        }

        private IGattClient CreateSensor(string id)
        {
            BleUuid hr = KnownUuids.HeartRateService;
            BleUuid battery = KnownUuids.BatteryService;
            BleUuid dis = KnownUuids.DeviceInformationService;
            var services = new List<GattService>
            {
                new GattService(dis, new[]
                {
                    new GattCharacteristic(dis, KnownUuids.ManufacturerName, GattCharacteristicProperties.Read),
                    new GattCharacteristic(dis, KnownUuids.ModelNumber, GattCharacteristicProperties.Read),
                }),
                new GattService(hr, new[]
                {
                    new GattCharacteristic(hr, KnownUuids.HeartRateMeasurement, GattCharacteristicProperties.Notify),
                    new GattCharacteristic(hr, BleUuid.FromUInt16(HeartRateUuids.BodySensorLocation), GattCharacteristicProperties.Read),
                }),
            };
            if (withBattery)
            {
                GattCharacteristicProperties properties = GattCharacteristicProperties.Read | (batteryNotifies ? GattCharacteristicProperties.Notify : GattCharacteristicProperties.None);
                services.Add(new GattService(battery, new[] { new GattCharacteristic(battery, KnownUuids.BatteryLevel, properties) }));
            }

            var client = new FakeGattClient(id, services);
            client.ReadValues[KnownUuids.ManufacturerName] = System.Text.Encoding.UTF8.GetBytes("Acme");
            client.ReadValues[KnownUuids.ModelNumber] = System.Text.Encoding.UTF8.GetBytes("Strap 2");
            client.ReadValues[KnownUuids.BatteryLevel] = new byte[] { 87 };
            connections.Add(client);
            return client;
        }
    }
}
