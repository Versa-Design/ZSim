#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices.Android;
using ZSim.Core.Diagnostics;

namespace ZSim.Core.Tests.Devices.Android
{
    /// <summary>The ring buffer of the last 200 Android Bluetooth events the Devices screen shows.</summary>
    [TestFixture]
    public class AndroidBleLogTests
    {
        private static readonly DateTime Start = new DateTime(2026, 10, 16, 10, 21, 5, 123, DateTimeKind.Utc);

        [Test]
        public void KeepsTheLast200EntriesOldestFirst()
        {
            var log = new AndroidBleLog();
            for (int i = 1; i <= 250; i++)
            {
                log.Add(LogLevel.Info, AndroidBleLogSource.Transport, "event " + i);
            }

            AndroidBleLogEntry[] entries = log.Snapshot();
            Assert.Multiple(() =>
            {
                Assert.That(log.Capacity, Is.EqualTo(200));
                Assert.That(log.Count, Is.EqualTo(200));
                Assert.That(entries.First().Message, Is.EqualTo("event 51"));
                Assert.That(entries.Last().Message, Is.EqualTo("event 250"));
                Assert.That(entries.Select(entry => entry.Sequence), Is.Ordered.Ascending);
                Assert.That(entries.Last().Sequence, Is.EqualTo(250));
                Assert.That(log.Version, Is.EqualTo(250));
            });
        }

        [Test]
        public void EntriesAreTimestampedAndFormattedForTheScreen()
        {
            DateTime now = Start;
            var log = new AndroidBleLog(utcNow: () => now);
            log.Add(LogLevel.Warning, AndroidBleLogSource.Plugin, "GATT 133 connecting to C8:10:2E:00:00:01: closed, retry in 300 ms");
            now = now.AddMilliseconds(250);
            log.Add(LogLevel.Info, AndroidBleLogSource.Transport, "connected to C8:10:2E:00:00:01 at attempt 2");

            AndroidBleLogEntry[] entries = log.Snapshot();
            Assert.Multiple(() =>
            {
                Assert.That(entries[0].TimestampUtc, Is.EqualTo(Start));
                Assert.That(entries[1].TimestampUtc - entries[0].TimestampUtc, Is.EqualTo(TimeSpan.FromMilliseconds(250)));
                Assert.That(entries[0].Format(), Is.EqualTo("10:21:05.123Z WARN  plugin    GATT 133 connecting to C8:10:2E:00:00:01: closed, retry in 300 ms"));
                Assert.That(entries[1].Format(), Is.EqualTo("10:21:05.373Z INFO  transport connected to C8:10:2E:00:00:01 at attempt 2"));
            });
        }

        [Test]
        public void TheVersionMovesWithEveryChangeIncludingClear()
        {
            var log = new AndroidBleLog(capacity: 3);
            long empty = log.Version;
            log.Add(LogLevel.Info, AndroidBleLogSource.Transport, "a");
            long one = log.Version;
            log.Clear();

            Assert.Multiple(() =>
            {
                Assert.That(empty, Is.Zero);
                Assert.That(one, Is.EqualTo(1));
                Assert.That(log.Version, Is.GreaterThan(one));
                Assert.That(log.Count, Is.Zero);
                Assert.That(log.Snapshot(), Is.Empty);
            });

            log.Add(LogLevel.Info, AndroidBleLogSource.Transport, "b");
            Assert.That(log.Snapshot().Single().Sequence, Is.GreaterThan(one));
        }

        [Test]
        public void ManyThreadsCanWriteWhileTheScreenReads()
        {
            var log = new AndroidBleLog();
            Parallel.For(0, 8, thread =>
            {
                for (int i = 0; i < 500; i++)
                {
                    log.Add(LogLevel.Debug, AndroidBleLogSource.Plugin, "thread " + thread + " event " + i);
                    if (i % 50 == 0)
                    {
                        Assert.That(log.Snapshot().Length, Is.LessThanOrEqualTo(200));
                    }
                }
            });

            AndroidBleLogEntry[] entries = log.Snapshot();
            Assert.Multiple(() =>
            {
                Assert.That(log.Version, Is.EqualTo(4000));
                Assert.That(entries, Has.Length.EqualTo(200));
                Assert.That(entries.Select(entry => entry.Sequence), Is.EqualTo(Enumerable.Range(3801, 200).Select(n => (long)n)));
            });
        }

        [Test]
        public void ACapacityMustBePositive()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new AndroidBleLog(capacity: 0));
        }
    }
}
