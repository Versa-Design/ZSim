#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Devices.Android;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Tests.Devices.Android
{
    /// <summary>
    /// The event lines of the Java plugin, written exactly as ZsimBle builds them (kind, then fields separated by
    /// U+001F), parsed into <see cref="AndroidBleEvent"/>; and the C# formatters the fakes use, which must produce the same.
    /// </summary>
    [TestFixture]
    public class AndroidBleEventTests
    {
        private const char S = AndroidBleProtocol.FieldSeparator;

        [Test]
        public void AScanLineOfAZBikeInfinityBecomesAnAdvertisement()
        {
            string line = "scan" + S + "C8:10:2E:00:00:01" + S + "-58" + S + "1" + S + "ZInfinity" + S
                + "00001826-0000-1000-8000-00805f9b34fb,00001818-0000-1000-8000-00805f9b34fb,0000fff0-0000-1000-8000-00805f9b34fb" + S
                + "0000fff0-0000-1000-8000-00805f9b34fb=0102";

            AndroidBleEvent parsed = Parse(line);
            BleAdvertisement advertisement = parsed.Advertisement!;
            Assert.Multiple(() =>
            {
                Assert.That(parsed.Kind, Is.EqualTo(AndroidBleEventKind.Scan));
                Assert.That(advertisement.PlatformId, Is.EqualTo("C8:10:2E:00:00:01"));
                Assert.That(advertisement.LocalName, Is.EqualTo("ZInfinity"));
                Assert.That(advertisement.Rssi, Is.EqualTo(-58));
                Assert.That(parsed.Connectable, Is.True);
                Assert.That(advertisement.HasService(KnownUuids.FtmsService), Is.True);
                Assert.That(advertisement.TryGetServiceData(BleUuid.FromUInt16(0xFFF0), out ReadOnlyMemory<byte> data) && data.ToArray().SequenceEqual(new byte[] { 1, 2 }), Is.True);
            });
        }

        [Test]
        public void AScanLineWithoutNameOrListsHasNullNameAndEmptyLists()
        {
            AndroidBleEvent parsed = Parse("scan" + S + "E4:5F:01:AA:BB:CC" + S + "-91" + S + "0" + S + S + S);

            Assert.Multiple(() =>
            {
                Assert.That(parsed.Advertisement!.LocalName, Is.Null);
                Assert.That(parsed.Advertisement.ServiceUuids, Is.Empty);
                Assert.That(parsed.Advertisement.ServiceData, Is.Empty);
                Assert.That(parsed.Connectable, Is.False);
            });
        }

        [Test]
        public void NamesKeepUnicodeAndLoseControlCharactersWhenFormatted()
        {
            string line = AndroidBleEvent.FormatScan("C8:10:2E:00:00:01", -60, true, "Pulsómetro\u001fdel\nRider", new[] { KnownUuids.HeartRateService }, null);

            AndroidBleEvent parsed = Parse(line);
            Assert.That(parsed.Advertisement!.LocalName, Is.EqualTo("Pulsómetro del Rider"));
            Assert.That(parsed.Advertisement.ServiceUuids, Is.EqualTo(new[] { KnownUuids.HeartRateService }));
        }

        [Test]
        public void ConnectionEventsCarryTheirNumbersAndFlags()
        {
            AndroidBleEvent connected = Parse("connected" + S + "3" + S + "12" + S + "2");
            AndroidBleEvent disconnected = Parse("disconnected" + S + "3" + S + "133" + S + "0" + S + "0");
            AndroidBleEvent requested = Parse(AndroidBleEvent.FormatDisconnected(4, 22, requested: true, wasConnected: true));

            Assert.Multiple(() =>
            {
                Assert.That(connected.Connection, Is.EqualTo(3));
                Assert.That(connected.BondState, Is.EqualTo(AndroidBleProtocol.BondBonded));
                Assert.That(connected.Attempts, Is.EqualTo(2));
                Assert.That(disconnected.Status, Is.EqualTo(133));
                Assert.That(disconnected.Requested, Is.False);
                Assert.That(disconnected.WasConnected, Is.False);
                Assert.That(requested.Requested && requested.WasConnected, Is.True);
                Assert.That(requested.Status, Is.EqualTo(22));
            });
        }

        [Test]
        public void DoneLinesCarryTheValueOrTheText()
        {
            AndroidBleEvent mtu = Parse("done" + S + "1" + S + "7" + S + "0" + S + "185" + S);
            AndroidBleEvent read = Parse("done" + S + "1" + S + "8" + S + "0" + S + "0" + S + "000014000100");
            AndroidBleEvent discovery = Parse(AndroidBleEvent.FormatDone(1, 9, 0, 3, AndroidBleProtocolTests.InfinityServices));
            AndroidBleEvent failed = Parse("done" + S + "1" + S + "10" + S + "-11" + S + "0" + S);

            Assert.Multiple(() =>
            {
                Assert.That(mtu.Operation, Is.EqualTo(7));
                Assert.That(mtu.Value, Is.EqualTo(185));
                Assert.That(mtu.Text, Is.Empty);
                Assert.That(read.Text, Is.EqualTo("000014000100"));
                Assert.That(discovery.Text, Is.EqualTo(AndroidBleProtocolTests.InfinityServices));
                Assert.That(failed.Status, Is.EqualTo(AndroidBlePluginCodes.Disconnected));
            });
        }

        [Test]
        public void NotifyLinesCarryServiceCharacteristicAndValue()
        {
            AndroidBleEvent parsed = Parse("notify" + S + "2" + S + "00001826-0000-1000-8000-00805f9b34fb" + S
                + "00002ad2-0000-1000-8000-00805f9b34fb" + S + "7408a80cb4009540000500fa002d07");
            AndroidBleEvent withoutService = Parse("notify" + S + "2" + S + S + "00002ad2-0000-1000-8000-00805f9b34fb" + S + "00");

            Assert.Multiple(() =>
            {
                Assert.That(parsed.Connection, Is.EqualTo(2));
                Assert.That(parsed.Service, Is.EqualTo(KnownUuids.FtmsService));
                Assert.That(parsed.Characteristic, Is.EqualTo(KnownUuids.FtmsIndoorBikeData));
                Assert.That(parsed.Payload, Has.Length.EqualTo(15));
                Assert.That(parsed.Payload[0], Is.EqualTo(0x74));
                Assert.That(withoutService.Service, Is.Null);
            });
        }

        [Test]
        public void AdapterBondMtuScanFailedAndLogLinesParse()
        {
            Assert.Multiple(() =>
            {
                Assert.That(Parse("adapter" + S + "3").AdapterState, Is.EqualTo(AndroidAdapterState.On));
                Assert.That(Parse(AndroidBleEvent.FormatAdapter(AndroidAdapterState.TurningOff)).AdapterState, Is.EqualTo(AndroidAdapterState.TurningOff));
                Assert.That(Parse("scanFailed" + S + "6").Status, Is.EqualTo(6));
                Assert.That(Parse("mtu" + S + "1" + S + "247").Value, Is.EqualTo(247));
                AndroidBleEvent bond = Parse("bond" + S + "c8:10:2e:00:00:01" + S + "11" + S + "10");
                Assert.That(bond.Address, Is.EqualTo("C8:10:2E:00:00:01"));
                Assert.That(bond.BondState, Is.EqualTo(AndroidBleProtocol.BondBonding));
                Assert.That(bond.PreviousBondState, Is.EqualTo(AndroidBleProtocol.BondNone));
                AndroidBleEvent log = Parse("log" + S + "2" + S + "GATT 133 connecting to C8:10:2E:00:00:01: closed, retry in 300 ms");
                Assert.That(log.LogLevel, Is.EqualTo(2));
                Assert.That(log.Text, Does.StartWith("GATT 133"));
                Assert.That(Parse("log" + S + "1" + S + "a" + S + "b").Text, Is.EqualTo("a b"), "a stray separator only splits the message");
            });
        }

        [Test]
        public void TheFormattersWriteWhatTheParserReads()
        {
            AndroidBleEvent notify = Parse(AndroidBleEvent.FormatNotify(5, KnownUuids.ZycleService, KnownUuids.ZycleInformation, new byte[] { 0x00, 0xFA }));
            AndroidBleEvent connected = Parse(AndroidBleEvent.FormatConnected(5, AndroidBleProtocol.BondNone, 1));
            AndroidBleEvent scanFailed = Parse(AndroidBleEvent.FormatScanFailed(AndroidBlePluginCodes.Permission));

            Assert.Multiple(() =>
            {
                Assert.That(notify.Service, Is.EqualTo(KnownUuids.ZycleService));
                Assert.That(notify.Characteristic, Is.EqualTo(KnownUuids.ZycleInformation));
                Assert.That(notify.Payload, Is.EqualTo(new byte[] { 0x00, 0xFA }));
                Assert.That(connected.Connection, Is.EqualTo(5));
                Assert.That(scanFailed.Status, Is.EqualTo(AndroidBlePluginCodes.Permission));
                Assert.That(AndroidBleEvent.FormatMtu(5, 185), Is.EqualTo("mtu" + S + "5" + S + "185"));
                Assert.That(AndroidBleEvent.FormatDone(1, 2, 0, 0, null), Is.EqualTo("done" + S + "1" + S + "2" + S + "0" + S + "0" + S));
            });
        }

        [TestCase("", "empty line")]
        [TestCase("hello", "unknown event 'hello'")]
        [TestCase("adapter", "adapter with 1 fields (2 expected)")]
        [TestCase("adapter\u001f9", "out of range")]
        [TestCase("scan\u001fC8:10:2E:00:00:01\u001f-58\u001f1\u001fZInfinity", "scan with 5 fields (7 expected)")]
        [TestCase("scan\u001fnot-an-address\u001f-58\u001f1\u001f\u001f\u001f", "malformed address")]
        [TestCase("scan\u001fC8:10:2E:00:00:01\u001floud\u001f1\u001f\u001f\u001f", "malformed rssi")]
        [TestCase("scan\u001fC8:10:2E:00:00:01\u001f-58\u001fyes\u001f\u001f\u001f", "malformed connectable flag")]
        [TestCase("scan\u001fC8:10:2E:00:00:01\u001f-58\u001f1\u001f\u001fbad-uuid\u001f", "malformed service UUID list")]
        [TestCase("connected\u001f0\u001f10\u001f1", "connection number 0")]
        [TestCase("done\u001f1\u001f0\u001f0\u001f0\u001f", "done with operation 0")]
        [TestCase("done\u001f1\u001f2\u001fok\u001f0\u001f", "malformed status")]
        [TestCase("notify\u001f1\u001f\u001f00002ad2-0000-1000-8000-00805f9b34fb\u001f7", "malformed value")]
        [TestCase("notify\u001f1\u001f\u001fxyz\u001f00", "malformed characteristic UUID")]
        [TestCase("bond\u001fnowhere\u001f12\u001f10", "malformed address")]
        public void MalformedLinesAreRejectedWithAReason(string line, string reason)
        {
            Assert.That(AndroidBleEvent.TryParse(line, out AndroidBleEvent? parsed, out string? error), Is.False);
            Assert.That(parsed, Is.Null);
            Assert.That(error, Does.Contain(reason));
        }

        private static AndroidBleEvent Parse(string line)
        {
            Assert.That(AndroidBleEvent.TryParse(line, out AndroidBleEvent? parsed, out string? error), Is.True, error);
            return parsed!;
        }
    }
}
