#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    [TestFixture]
    public class TelemetryCacheTests
    {
        [Test]
        public void IsStaleWithoutAValue()
        {
            var cache = new TelemetryCache<int>(TimeSpan.FromSeconds(1));

            Assert.That(cache.IsStale(TimeSpan.Zero), Is.True);
            Assert.That(cache.TryGetLatest(out _), Is.False);
            Assert.That(cache.Age(TimeSpan.Zero), Is.Null);
        }

        [Test]
        public void IsStaleOnlyOnceOlderThanTheLimit()
        {
            var cache = new TelemetryCache<int>(TimeSpan.FromMilliseconds(500));
            cache.Update(42, TimeSpan.FromSeconds(10));

            Assert.Multiple(() =>
            {
                Assert.That(cache.IsStale(TimeSpan.FromSeconds(10.5)), Is.False);
                Assert.That(cache.IsStale(TimeSpan.FromSeconds(10.5) + TimeSpan.FromTicks(1)), Is.True);
                Assert.That(cache.TryGetLatest(out int value), Is.True);
                Assert.That(value, Is.EqualTo(42));
                Assert.That(cache.Age(TimeSpan.FromSeconds(10.25)), Is.EqualTo(TimeSpan.FromMilliseconds(250)));
            });
        }

        [Test]
        public void TheLimitIsTwoAndAHalfNominalPeriods()
        {
            Assert.That(TelemetryCache<int>.StaleAfterFor(TimeSpan.FromSeconds(1)), Is.EqualTo(TimeSpan.FromSeconds(2.5)));
            Assert.That(TelemetryCache<int>.StaleAfterFor(TimeSpan.FromMilliseconds(200)), Is.EqualTo(TimeSpan.FromMilliseconds(500)));
        }

        [Test]
        public void ClearForgetsTheValue()
        {
            var cache = new TelemetryCache<int>(TimeSpan.FromSeconds(1));
            cache.Update(1, TimeSpan.Zero);

            cache.Clear();

            Assert.That(cache.HasValue, Is.False);
        }
    }

    [TestFixture]
    public class TimerQueueTests
    {
        [Test]
        public void RunsDueTimersInOrderOfDueTime()
        {
            var clock = new ManualClock();
            var timers = new TimerQueue(clock);
            var fired = new List<string>();
            timers.Schedule(TimeSpan.FromSeconds(2), () => fired.Add("b"));
            timers.Schedule(TimeSpan.FromSeconds(1), () => fired.Add("a"));
            timers.Schedule(TimeSpan.FromSeconds(2), () => fired.Add("c"));

            clock.Advance(TimeSpan.FromSeconds(1.5));
            timers.RunDue();
            Assert.That(fired, Is.EqualTo(new[] { "a" }));

            clock.Advance(TimeSpan.FromSeconds(1));
            timers.RunDue();
            Assert.That(fired, Is.EqualTo(new[] { "a", "b", "c" }));
            Assert.That(timers.Count, Is.EqualTo(0));
        }

        [Test]
        public void CancelledTimersNeverFire()
        {
            var clock = new ManualClock();
            var timers = new TimerQueue(clock);
            bool fired = false;
            ScheduledTimer timer = timers.Schedule(TimeSpan.FromSeconds(1), () => fired = true);

            timer.Cancel();
            clock.Advance(TimeSpan.FromSeconds(2));
            timers.RunDue();

            Assert.That(fired, Is.False);
            Assert.That(timer.HasFired, Is.False);
        }

        [Test]
        public void ATimerScheduledByACallbackRunsInTheSamePassWhenAlreadyDue()
        {
            var clock = new ManualClock();
            var timers = new TimerQueue(clock);
            var fired = new List<string>();
            timers.Schedule(TimeSpan.FromSeconds(1), () =>
            {
                fired.Add("first");
                timers.Schedule(TimeSpan.Zero, () => fired.Add("second"));
            });

            clock.Advance(TimeSpan.FromSeconds(1));
            int count = timers.RunDue();

            Assert.That(fired, Is.EqualTo(new[] { "first", "second" }));
            Assert.That(count, Is.EqualTo(2));
        }
    }

    [TestFixture]
    public class BleUuidTests
    {
        [Test]
        public void SixteenBitAliasesExpandOnTheBluetoothBase()
        {
            BleUuid indoorBikeData = BleUuid.FromUInt16(0x2AD2);

            Assert.That(indoorBikeData.ToString(), Is.EqualTo("00002ad2-0000-1000-8000-00805f9b34fb"));
            Assert.That(indoorBikeData.ToShortString(), Is.EqualTo("2ad2"));
        }

        [TestCase("2AD2")]
        [TestCase("0x2ad2")]
        [TestCase("00002AD2")]
        [TestCase("00002ad2-0000-1000-8000-00805f9b34fb")]
        [TestCase("{00002AD2-0000-1000-8000-00805F9B34FB}")]
        public void EveryNotationParsesToTheSameUuid(string text)
        {
            Assert.That(BleUuid.Parse(text), Is.EqualTo(BleUuid.FromUInt16(0x2AD2)));
            Assert.That(BleUuid.Parse(text).GetHashCode(), Is.EqualTo(BleUuid.FromUInt16(0x2AD2).GetHashCode()));
        }

        [Test]
        public void VendorUuidsAreNotSixteenBit()
        {
            BleUuid information = BleUuid.Parse("DB6D0001-A18D-44AE-90F1-38D01DEC8F51");

            Assert.That(information.TryGetUInt16(out _), Is.False);
            Assert.That(information.ToShortString(), Is.EqualTo("db6d0001-a18d-44ae-90f1-38d01dec8f51"));
            Assert.That(information == KnownUuids.ZycleInformation, Is.True);
        }

        [Test]
        public void ThirtyTwoBitAliasesAreNotSixteenBit()
        {
            Assert.That(BleUuid.FromUInt32(0x00012AD2).TryGetUInt16(out _), Is.False);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("2AD")]
        [TestCase("not a uuid")]
        public void GarbageDoesNotParse(string? text)
        {
            Assert.That(BleUuid.TryParse(text, out _), Is.False);
        }

        [Test]
        public void ParseThrowsOnGarbage()
        {
            Assert.Throws<FormatException>(() => BleUuid.Parse("xyz"));
        }
    }

    [TestFixture]
    public class GattAndAdvertisementTests
    {
        [Test]
        public void ServicesAndCharacteristicsAreFoundByUuid()
        {
            var characteristic = new GattCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsControlPoint, GattCharacteristicProperties.Write | GattCharacteristicProperties.Indicate);
            var services = new GattServiceCollection(new[] { new GattService(KnownUuids.FtmsService, new[] { characteristic }) });

            Assert.Multiple(() =>
            {
                Assert.That(services.Contains(KnownUuids.FtmsService), Is.True);
                Assert.That(services.Contains(KnownUuids.ZycleService), Is.False);
                Assert.That(services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsControlPoint), Is.SameAs(characteristic));
                Assert.That(services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsStatus), Is.Null);
                Assert.That(services.FindCharacteristic(KnownUuids.ZycleService, KnownUuids.ZycleCommand), Is.Null);
                Assert.That(characteristic.CanIndicate, Is.True);
                Assert.That(characteristic.CanNotify, Is.False);
            });
        }

        [Test]
        public void AScanFilterMatchesAServiceOrAName()
        {
            var filter = new BleScanFilter(new[] { KnownUuids.FtmsService }, new[] { "ZInfinity" });
            var byService = new BleAdvertisement("a", "KICK", new[] { KnownUuids.FtmsService }, null, -60);
            var byName = new BleAdvertisement("b", "zinfinity", null, null, -60);
            var neither = new BleAdvertisement("c", "Watch", new[] { KnownUuids.HeartRateService }, null, -60);

            Assert.Multiple(() =>
            {
                Assert.That(filter.Matches(byService), Is.True);
                Assert.That(filter.Matches(byName), Is.True);
                Assert.That(filter.Matches(neither), Is.False);
                Assert.That(new BleScanFilter(null, null).Matches(neither), Is.True);
            });
        }

        [Test]
        public void AdvertisementServiceDataIsCopiedAndFoundByUuid()
        {
            byte[] payload = { 0x01, 0x02 };
            BleUuid sample = BleUuid.FromUInt16(0xFFF0);
            var advertisement = new BleAdvertisement("a", "ZInfinity", null, new[] { new BleServiceData(sample, payload) }, -50);
            payload[0] = 0xFF;

            Assert.That(advertisement.TryGetServiceData(sample, out ReadOnlyMemory<byte> data), Is.True);
            Assert.That(data.ToArray(), Is.EqualTo(new byte[] { 0x01, 0x02 }));
            Assert.That(advertisement.TryGetServiceData(KnownUuids.FtmsService, out _), Is.False);
        }
    }
}
