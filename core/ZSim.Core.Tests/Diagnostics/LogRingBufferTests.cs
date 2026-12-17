#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Diagnostics;

namespace ZSim.Core.Tests.Diagnostics
{
    [TestFixture]
    public class LogRingBufferTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 10, 15, 23, 20, 1, 123, DateTimeKind.Utc);

        private static LogEntry Entry(long sequence, string message = "m")
        {
            return new LogEntry(sequence, T0.AddMilliseconds(sequence), LogLevel.Info, "Test", message, null, 1);
        }

        [Test]
        public void KeepsTheLastEntriesOldestFirst()
        {
            var buffer = new LogRingBuffer(3);
            for (int i = 1; i <= 5; i++)
            {
                buffer.Write(Entry(i));
            }

            Assert.Multiple(() =>
            {
                Assert.That(buffer.Count, Is.EqualTo(3));
                Assert.That(buffer.Capacity, Is.EqualTo(3));
                Assert.That(buffer.Snapshot().Select(e => e.Sequence), Is.EqualTo(new long[] { 3, 4, 5 }));
            });
        }

        [Test]
        public void CountGrowsUpToTheCapacityAndClearResetsIt()
        {
            var buffer = new LogRingBuffer(4);
            Assert.That(buffer.Snapshot(), Is.Empty);

            buffer.Write(Entry(1));
            buffer.Write(Entry(2));
            Assert.Multiple(() =>
            {
                Assert.That(buffer.Count, Is.EqualTo(2));
                Assert.That(buffer.Snapshot().Select(e => e.Sequence), Is.EqualTo(new long[] { 1, 2 }));
            });

            buffer.Clear();
            Assert.Multiple(() =>
            {
                Assert.That(buffer.Count, Is.Zero);
                Assert.That(buffer.Snapshot(), Is.Empty);
            });

            buffer.Write(Entry(3));
            Assert.That(buffer.Snapshot().Select(e => e.Sequence), Is.EqualTo(new long[] { 3 }), "writing restarts cleanly after Clear");
        }

        [Test]
        public void TheDefaultCapacityIsTheCrashHandlerWindow()
        {
            Assert.That(new LogRingBuffer().Capacity, Is.EqualTo(200), "the crash handler flushes the last 200 lines");
        }

        [Test]
        public void CapacityMustBePositive()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => new LogRingBuffer(0));
                Assert.Throws<ArgumentOutOfRangeException>(() => new LogRingBuffer(-1));
            });
        }

        [Test]
        public void WriteToWritesOneFormattedLinePerEntry()
        {
            var buffer = new LogRingBuffer(2);
            buffer.Write(Entry(1, "first"));
            buffer.Write(Entry(2, "second"));
            buffer.Write(Entry(3, "third"));
            var text = new StringWriter();

            buffer.WriteTo(text);

            Assert.That(text.ToString(), Is.EqualTo(
                "2026-10-15T23:20:01.125Z INFO  [Test] (t1) second\n"
                + "2026-10-15T23:20:01.126Z INFO  [Test] (t1) third\n"));
            Assert.Throws<ArgumentNullException>(() => buffer.WriteTo(null!));
        }

        [Test]
        public void ConcurrentWritersKeepItConsistent()
        {
            const int Writers = 4;
            const int EntriesPerWriter = 1000;
            var buffer = new LogRingBuffer(100);
            long sequence = 0;
            var tasks = Enumerable.Range(0, Writers).Select(_ => Task.Run(() =>
            {
                for (int i = 0; i < EntriesPerWriter; i++)
                {
                    buffer.Write(Entry(Interlocked.Increment(ref sequence)));
                }
            })).ToArray();
            Task.WaitAll(tasks);

            LogEntry[] snapshot = buffer.Snapshot();
            Assert.Multiple(() =>
            {
                Assert.That(buffer.Count, Is.EqualTo(100));
                Assert.That(snapshot, Has.Length.EqualTo(100));
                Assert.That(snapshot.Select(e => e.Sequence).Distinct().Count(), Is.EqualTo(100), "no slot was written twice in one snapshot");
                Assert.That(snapshot.All(e => e.Category == "Test"), Is.True, "no empty slot leaked");
            });
        }
    }
}
