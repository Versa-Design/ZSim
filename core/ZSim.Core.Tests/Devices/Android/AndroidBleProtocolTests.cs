#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Devices.Android;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Tests.Devices.Android
{
    /// <summary>
    /// The text forms the Java plugin writes and reads (eu.zycle.zsim.ble.ZsimBle): hex, addresses, UUID lists, service
    /// data, the service list of a discovery, and the meaning of the statuses it reports.
    /// </summary>
    [TestFixture]
    public class AndroidBleProtocolTests
    {
        // What ZsimBleLink.describe() writes for a ZBike Infinity (GAP, FTMS, Zycle): UUID.toString() and getProperties().
        internal const string InfinityServices =
            "00001800-0000-1000-8000-00805f9b34fb=00002a00-0000-1000-8000-00805f9b34fb/2,00002a01-0000-1000-8000-00805f9b34fb/2;"
            + "00001826-0000-1000-8000-00805f9b34fb=00002acc-0000-1000-8000-00805f9b34fb/2,00002ad2-0000-1000-8000-00805f9b34fb/16,"
            + "00002ad6-0000-1000-8000-00805f9b34fb/2,00002ad8-0000-1000-8000-00805f9b34fb/2,00002ada-0000-1000-8000-00805f9b34fb/16,"
            + "00002ad9-0000-1000-8000-00805f9b34fb/40;"
            + "db6dba4b-a18d-44ae-90f1-38d01dec8f51=db6d0001-a18d-44ae-90f1-38d01dec8f51/18,db6d0004-a18d-44ae-90f1-38d01dec8f51/16,"
            + "db6d0005-a18d-44ae-90f1-38d01dec8f51/20";

        [Test]
        public void HexIsLowerCaseWithoutSeparatorsAndParsesEitherCase()
        {
            byte[] frame = { 0x74, 0x08, 0xA8, 0x0C, 0xB4, 0x00, 0x95, 0x40, 0x00, 0x05, 0x00, 0xFA, 0x00, 0x2D, 0x07 };

            Assert.Multiple(() =>
            {
                Assert.That(AndroidBleProtocol.ToHex(frame), Is.EqualTo("7408a80cb4009540000500fa002d07"));
                Assert.That(AndroidBleProtocol.TryParseHex("7408A80cB4009540000500FA002D07", out byte[] parsed), Is.True);
                Assert.That(parsed, Is.EqualTo(frame));
                Assert.That(AndroidBleProtocol.ToHex(Array.Empty<byte>()), Is.Empty);
                Assert.That(AndroidBleProtocol.TryParseHex(string.Empty, out byte[] none) && none.Length == 0, Is.True);
                Assert.That(AndroidBleProtocol.TryParseHex(null, out byte[] alsoNone) && alsoNone.Length == 0, Is.True);
            });
        }

        [TestCase("123")]
        [TestCase("zz")]
        [TestCase("01 02")]
        [TestCase("0x01")]
        public void MalformedHexIsRejected(string text)
        {
            Assert.That(AndroidBleProtocol.TryParseHex(text, out _), Is.False);
        }

        [TestCase("C8:10:2E:00:00:01", "C8:10:2E:00:00:01")]
        [TestCase("c8:10:2e:00:00:01", "C8:10:2E:00:00:01")]
        [TestCase("c8-10-2e-00-00-01", "C8:10:2E:00:00:01")]
        [TestCase(" E4:5F:01:AA:BB:CC ", "E4:5F:01:AA:BB:CC")]
        public void AddressesAreNormalisedToAndroidsForm(string text, string expected)
        {
            Assert.That(AndroidBleProtocol.TryNormalizeAddress(text, out string address), Is.True);
            Assert.That(address, Is.EqualTo(expected));
        }

        [TestCase("")]
        [TestCase("C8:10:2E:00:00")]
        [TestCase("C8:10:2E:00:00:0G")]
        [TestCase("C8.10.2E.00.00.01")]
        [TestCase("4f1b3c9e-0000-4000-8000-000000000001")]
        public void MalformedAddressesAreRejected(string text)
        {
            Assert.That(AndroidBleProtocol.TryNormalizeAddress(text, out _), Is.False);
        }

        [Test]
        public void AdvertisedServiceListsRoundTripAndMatchTheSigAliases()
        {
            const string Advertised = "00001826-0000-1000-8000-00805f9b34fb,00001818-0000-1000-8000-00805f9b34fb,0000fff0-0000-1000-8000-00805f9b34fb";

            Assert.That(AndroidBleProtocol.TryParseUuidList(Advertised, out List<BleUuid> uuids), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(uuids, Is.EqualTo(new[] { BleUuid.FromUInt16(0x1826), BleUuid.FromUInt16(0x1818), BleUuid.FromUInt16(0xFFF0) }));
                Assert.That(AndroidBleProtocol.FormatUuidList(uuids), Is.EqualTo(Advertised));
                Assert.That(AndroidBleProtocol.TryParseUuidList(string.Empty, out List<BleUuid> none) && none.Count == 0, Is.True);
                Assert.That(AndroidBleProtocol.TryParseUuidList("00001826-0000-1000-8000-00805f9b34fb,nonsense", out List<BleUuid> partial), Is.False);
                Assert.That(partial, Is.Empty, "a malformed list yields nothing");
            });
        }

        [Test]
        public void ServiceDataEntriesCarryTheirUuidAndOctets()
        {
            const string Text = "0000fff0-0000-1000-8000-00805f9b34fb=0102,0000180d-0000-1000-8000-00805f9b34fb=";

            Assert.That(AndroidBleProtocol.TryParseServiceData(Text, out List<BleServiceData> data), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(data, Has.Count.EqualTo(2));
                Assert.That(data[0].Uuid, Is.EqualTo(BleUuid.FromUInt16(0xFFF0)));
                Assert.That(data[0].Data.ToArray(), Is.EqualTo(new byte[] { 0x01, 0x02 }));
                Assert.That(data[1].Data.Length, Is.Zero);
                Assert.That(AndroidBleProtocol.FormatServiceData(data), Is.EqualTo(Text));
            });
        }

        [TestCase("0102")]
        [TestCase("=0102")]
        [TestCase("0000fff0-0000-1000-8000-00805f9b34fb=012")]
        [TestCase("not-a-uuid=01")]
        public void MalformedServiceDataIsRejected(string text)
        {
            Assert.That(AndroidBleProtocol.TryParseServiceData(text, out List<BleServiceData> data), Is.False);
            Assert.That(data, Is.Empty);
        }

        [Test]
        public void TheDiscoveryServiceListBecomesTheGattDatabase()
        {
            Assert.That(AndroidBleProtocol.TryParseServices(InfinityServices, out GattServiceCollection services, out string? error), Is.True, error);

            GattCharacteristic? controlPoint = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsControlPoint);
            GattCharacteristic? command = services.FindCharacteristic(KnownUuids.ZycleService, KnownUuids.ZycleCommand);
            GattCharacteristic? bikeData = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData);
            Assert.Multiple(() =>
            {
                Assert.That(services.Select(service => service.Uuid), Is.EqualTo(new[] { BleUuid.FromUInt16(0x1800), KnownUuids.FtmsService, KnownUuids.ZycleService }));
                Assert.That(services.Find(KnownUuids.FtmsService)!.Characteristics, Has.Count.EqualTo(6));
                Assert.That(controlPoint!.Properties, Is.EqualTo(GattCharacteristicProperties.Write | GattCharacteristicProperties.Indicate));
                Assert.That(controlPoint.ServiceUuid, Is.EqualTo(KnownUuids.FtmsService));
                Assert.That(command!.Properties, Is.EqualTo(GattCharacteristicProperties.WriteWithoutResponse | GattCharacteristicProperties.Notify));
                Assert.That(bikeData!.CanNotify, Is.True);
                Assert.That(services.Contains(KnownUuids.DeviceInformationService), Is.False);
            });
        }

        [Test]
        public void ServiceListsRoundTripIncludingServicesWithoutCharacteristics()
        {
            Assert.That(AndroidBleProtocol.TryParseServices(InfinityServices + ";0000180f-0000-1000-8000-00805f9b34fb=", out GattServiceCollection services, out _), Is.True);
            string formatted = AndroidBleProtocol.FormatServices(services);

            Assert.That(formatted, Is.EqualTo(InfinityServices + ";0000180f-0000-1000-8000-00805f9b34fb="));
            Assert.That(AndroidBleProtocol.TryParseServices("0000180f-0000-1000-8000-00805f9b34fb", out GattServiceCollection bare, out _), Is.True);
            Assert.That(bare.Single().Characteristics, Is.Empty);
            Assert.That(AndroidBleProtocol.TryParseServices(string.Empty, out GattServiceCollection empty, out _) && empty.Count == 0, Is.True);
        }

        [TestCase("00001826-0000-1000-8000-00805f9b34fb=00002ad2-0000-1000-8000-00805f9b34fb", "malformed characteristic")]
        [TestCase("00001826-0000-1000-8000-00805f9b34fb=00002ad2-0000-1000-8000-00805f9b34fb/x", "malformed characteristic")]
        [TestCase("00001826-0000-1000-8000-00805f9b34fb=00002ad2-0000-1000-8000-00805f9b34fb/-1", "malformed characteristic")]
        [TestCase("not-a-service=00002ad2-0000-1000-8000-00805f9b34fb/16", "malformed service UUID")]
        public void MalformedServiceListsAreRejectedWithAReason(string text, string reason)
        {
            Assert.That(AndroidBleProtocol.TryParseServices(text, out GattServiceCollection services, out string? error), Is.False);
            Assert.That(error, Does.Contain(reason));
            Assert.That(services.Count, Is.Zero);
        }

        [TestCase(133, "GATT_ERROR (133)")]
        [TestCase(0, "GATT_SUCCESS (0)")]
        [TestCase(8, "GATT_CONN_TIMEOUT (8)")]
        [TestCase(19, "GATT_CONN_TERMINATE_PEER_USER (19)")]
        [TestCase(62, "GATT_CONN_FAIL_ESTABLISH (62)")]
        [TestCase(147, "GATT_CONNECTION_TIMEOUT (147)")]
        [TestCase(3, "GATT_WRITE_NOT_PERMITTED (3)")]
        [TestCase(-10, "timeout (plugin -10)")]
        [TestCase(-6, "permission missing (plugin -6)")]
        [TestCase(201, "status (201)")]
        public void StatusesAreNamedForTheLog(int status, string expected)
        {
            Assert.That(AndroidBleProtocol.DescribeStatus(status), Is.EqualTo(expected));
        }

        [TestCase(8, false, BleDisconnectReason.LinkLoss)]
        [TestCase(0x22, false, BleDisconnectReason.LinkLoss)]
        [TestCase(19, false, BleDisconnectReason.RemoteRequest)]
        [TestCase(0, false, BleDisconnectReason.Unknown)]
        [TestCase(133, false, BleDisconnectReason.Error)]
        [TestCase(22, false, BleDisconnectReason.Error)]
        [TestCase(-2, false, BleDisconnectReason.Error)]
        [TestCase(22, true, BleDisconnectReason.LocalRequest)]
        [TestCase(0, true, BleDisconnectReason.LocalRequest)]
        [TestCase(8, true, BleDisconnectReason.LocalRequest)]
        public void DisconnectionStatusesMapToTheCoreReasons(int status, bool requested, BleDisconnectReason expected)
        {
            Assert.That(AndroidBleProtocol.ToDisconnectReason(status, requested), Is.EqualTo(expected));
        }

        [TestCase(AndroidBlePluginCodes.Timeout, AndroidBleError.Timeout)]
        [TestCase(AndroidBlePluginCodes.Permission, AndroidBleError.PermissionDenied)]
        [TestCase(AndroidBlePluginCodes.AdapterOff, AndroidBleError.AdapterOff)]
        [TestCase(AndroidBlePluginCodes.NotFound, AndroidBleError.NotFound)]
        [TestCase(AndroidBlePluginCodes.NotPermitted, AndroidBleError.NotPermitted)]
        [TestCase(AndroidBlePluginCodes.Busy, AndroidBleError.Busy)]
        [TestCase(AndroidBlePluginCodes.Disconnected, AndroidBleError.Disconnected)]
        [TestCase(AndroidBlePluginCodes.Duplicate, AndroidBleError.Internal)]
        [TestCase(-99, AndroidBleError.Internal)]
        [TestCase(133, AndroidBleError.ConnectFailed)]
        public void ConnectFailuresMapToErrors(int status, AndroidBleError expected)
        {
            AndroidBleException exception = AndroidBleException.ForConnect(status, "C8:10:2E:00:00:01");

            Assert.That(exception.Error, Is.EqualTo(expected));
            Assert.That(exception.Status, Is.EqualTo(status));
            Assert.That(exception.Message, Does.StartWith("Connection to C8:10:2E:00:00:01 failed: "));
        }

        [Test]
        public void GattErrorsOfOperationsKeepTheirStatus()
        {
            AndroidBleException write = AndroidBleException.ForOperation(0x03, "write 2ad9");
            AndroidBleException gatt133 = AndroidBleException.ForOperation(133, "read 2ad6");

            Assert.Multiple(() =>
            {
                Assert.That(write.Error, Is.EqualTo(AndroidBleError.GattError));
                Assert.That(write.Message, Is.EqualTo("write 2ad9 failed: GATT_WRITE_NOT_PERMITTED (3)."));
                Assert.That(gatt133.IsGattError133, Is.True);
                Assert.That(write.IsGattError133, Is.False);
            });
        }

        [TestCase(6, "SCAN_FAILED_SCANNING_TOO_FREQUENTLY (6)")]
        [TestCase(2, "SCAN_FAILED_APPLICATION_REGISTRATION_FAILED (2)")]
        [TestCase(-2, "Bluetooth off (plugin -2)")]
        public void ScanErrorsAreNamed(int code, string expected)
        {
            Assert.That(AndroidBleProtocol.DescribeScanError(code), Is.EqualTo(expected));
        }
    }
}
