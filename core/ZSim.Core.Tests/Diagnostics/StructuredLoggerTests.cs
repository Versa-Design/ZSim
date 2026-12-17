#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Diagnostics;

namespace ZSim.Core.Tests.Diagnostics
{
    [TestFixture]
    public class StructuredLoggerTests
    {
        private static readonly DateTime T0 = new DateTime(2026, 10, 15, 23, 20, 1, 123, DateTimeKind.Utc);

        private sealed class ThrowingSink : ILogSink
        {
            public void Write(in LogEntry entry)
            {
                throw new InvalidOperationException("sink is broken");
            }
        }

        [Test]
        public void EntriesCarryTheSequenceClockCategoryLevelAndThread()
        {
            int ticks = 0;
            var logger = new StructuredLogger(() => T0.AddSeconds(ticks++));
            var buffer = new LogRingBuffer();
            logger.AddSink(buffer);

            logger.Info("Devices", "scan started");
            logger.Warning("Devices", "connection lost", new TimeoutException("2 s"));

            LogEntry[] entries = buffer.Snapshot();
            Assert.That(entries, Has.Length.EqualTo(2));
            Assert.Multiple(() =>
            {
                Assert.That(entries[0].Sequence, Is.EqualTo(1));
                Assert.That(entries[0].TimestampUtc, Is.EqualTo(T0));
                Assert.That(entries[0].Level, Is.EqualTo(LogLevel.Info));
                Assert.That(entries[0].Category, Is.EqualTo("Devices"));
                Assert.That(entries[0].Message, Is.EqualTo("scan started"));
                Assert.That(entries[0].Exception, Is.Null);
                Assert.That(entries[0].ThreadId, Is.EqualTo(Environment.CurrentManagedThreadId));
                Assert.That(entries[1].Sequence, Is.EqualTo(2));
                Assert.That(entries[1].TimestampUtc, Is.EqualTo(T0.AddSeconds(1)));
                Assert.That(entries[1].Level, Is.EqualTo(LogLevel.Warning));
                Assert.That(entries[1].Exception, Is.TypeOf<TimeoutException>());
            });
        }

        [Test]
        public void EntriesBelowTheMinimumLevelAreDroppedAndTheLevelCanChangeAtRuntime()
        {
            var logger = new StructuredLogger(() => T0, LogLevel.Info);
            var buffer = new LogRingBuffer();
            logger.AddSink(buffer);

            logger.Trace("Ride", "step");
            logger.Debug("Ride", "step");
            logger.Info("Ride", "started");
            Assert.Multiple(() =>
            {
                Assert.That(logger.IsEnabled(LogLevel.Debug), Is.False);
                Assert.That(logger.IsEnabled(LogLevel.Info), Is.True);
                Assert.That(buffer.Snapshot().Select(e => e.Message), Is.EqualTo(new[] { "started" }));
            });

            logger.MinimumLevel = LogLevel.Trace;
            logger.Trace("Ride", "step");
            Assert.Multiple(() =>
            {
                Assert.That(logger.MinimumLevel, Is.EqualTo(LogLevel.Trace));
                Assert.That(buffer.Count, Is.EqualTo(2));
                Assert.That(buffer.Snapshot()[1].Sequence, Is.EqualTo(2), "dropped entries do not consume sequence numbers");
            });
        }

        [Test]
        public void EverySinkReceivesEveryEntryUntilRemoved()
        {
            var logger = new StructuredLogger(() => T0);
            var first = new LogRingBuffer();
            var second = new LogRingBuffer();
            logger.AddSink(first);
            logger.AddSink(second);

            logger.Error("App", "one");
            Assert.That(logger.RemoveSink(second), Is.True);
            logger.Error("App", "two");

            Assert.Multiple(() =>
            {
                Assert.That(first.Snapshot().Select(e => e.Message), Is.EqualTo(new[] { "one", "two" }));
                Assert.That(second.Snapshot().Select(e => e.Message), Is.EqualTo(new[] { "one" }));
                Assert.That(logger.RemoveSink(second), Is.False, "already removed");
            });
        }

        [Test]
        public void AFailingSinkIsCountedAndDoesNotStopTheOthers()
        {
            var logger = new StructuredLogger(() => T0);
            var buffer = new LogRingBuffer();
            logger.AddSink(new ThrowingSink());
            logger.AddSink(buffer);

            logger.Info("App", "still delivered");

            Assert.Multiple(() =>
            {
                Assert.That(buffer.Count, Is.EqualTo(1));
                Assert.That(logger.SinkFailures, Is.EqualTo(1));
            });
        }

        [Test]
        public void FormatProducesTheDocumentedLine()
        {
            var plain = new LogEntry(7, T0, LogLevel.Warning, "Devices", "lost", null, 12);
            var withException = new LogEntry(8, T0, LogLevel.Error, "Devices", "lost", new InvalidOperationException("detail"), 12);
            Exception thrown;
            try
            {
                throw new InvalidOperationException("thrown");
            }
            catch (InvalidOperationException e)
            {
                thrown = e;
            }

            var withTrace = new LogEntry(9, T0, LogLevel.Error, "Devices", "lost", thrown, 12);

            Assert.Multiple(() =>
            {
                Assert.That(plain.Format(), Is.EqualTo("2026-10-15T23:20:01.123Z WARN  [Devices] (t12) lost"));
                Assert.That(withException.Format(), Is.EqualTo("2026-10-15T23:20:01.123Z ERROR [Devices] (t12) lost -- InvalidOperationException: detail"));
                Assert.That(withTrace.Format(), Does.StartWith("2026-10-15T23:20:01.123Z ERROR [Devices] (t12) lost -- InvalidOperationException: thrown\n   at "));
                Assert.That(LogEntry.LevelTag(LogLevel.Trace), Is.EqualTo("TRACE"));
                Assert.That(LogEntry.LevelTag(LogLevel.Debug), Is.EqualTo("DEBUG"));
                Assert.That(LogEntry.LevelTag(LogLevel.Info), Is.EqualTo("INFO "));
                Assert.That(LogEntry.LevelTag((LogLevel)99), Is.EqualTo("?????"));
            });
        }

        [Test]
        public void ConcurrentWritersGetUniqueIncreasingSequences()
        {
            const int Writers = 4;
            const int EntriesPerWriter = 500;
            var logger = new StructuredLogger();
            var buffer = new LogRingBuffer(Writers * EntriesPerWriter);
            logger.AddSink(buffer);

            Task.WaitAll(Enumerable.Range(0, Writers).Select(w => Task.Run(() =>
            {
                for (int i = 0; i < EntriesPerWriter; i++)
                {
                    logger.Debug("Writer" + w, "entry " + i);
                }
            })).ToArray());

            List<long> sequences = buffer.Snapshot().Select(e => e.Sequence).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(sequences, Has.Count.EqualTo(Writers * EntriesPerWriter));
                Assert.That(sequences, Is.Ordered.Ascending, "sinks see entries in sequence order");
                Assert.That(sequences.Distinct().Count(), Is.EqualTo(sequences.Count));
                Assert.That(sequences.Last(), Is.EqualTo(Writers * EntriesPerWriter));
            });
        }

        [Test]
        public void ArgumentsAreValidated()
        {
            var logger = new StructuredLogger();

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentNullException>(() => logger.AddSink(null!));
                Assert.Throws<ArgumentNullException>(() => logger.Info(null!, "m"));
                Assert.Throws<ArgumentNullException>(() => logger.Info("c", null!));
                Assert.DoesNotThrow(() => new StructuredLogger(null, LogLevel.Error).Info(null!, null!), "a dropped entry is not validated");
            });
        }
    }
}
