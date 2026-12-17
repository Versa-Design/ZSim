#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;

namespace ZSim.Core.Diagnostics
{
    /// <summary>
    /// The structured logger: every entry carries a sequence number, a UTC timestamp, a
    /// level, a category, a message, an optional exception and the logging thread, and goes to every sink in
    /// order. Thread-safe; entries below <see cref="MinimumLevel"/> are dropped before anything is allocated.
    /// The clock is injected so tests and replays get deterministic timestamps.
    /// </summary>
    public sealed class StructuredLogger
    {
        private readonly object gate = new object();
        private readonly List<ILogSink> sinks = new List<ILogSink>();
        private readonly Func<DateTime> utcNow;
        private long sequence;
        private int minimumLevel;
        private int sinkFailures;

        /// <param name="utcNow">Clock; <c>DateTime.UtcNow</c> when null.</param>
        /// <param name="minimumLevel">Entries below it are dropped; changeable at runtime through <see cref="MinimumLevel"/>.</param>
        public StructuredLogger(Func<DateTime>? utcNow = null, LogLevel minimumLevel = LogLevel.Debug)
        {
            this.utcNow = utcNow ?? (() => DateTime.UtcNow);
            this.minimumLevel = (int)minimumLevel;
        }

        public LogLevel MinimumLevel
        {
            get => (LogLevel)Volatile.Read(ref minimumLevel);
            set => Volatile.Write(ref minimumLevel, (int)value);
        }

        /// <summary>Number of sink writes that threw; the exception is swallowed so logging never takes the caller down.</summary>
        public int SinkFailures => Volatile.Read(ref sinkFailures);

        public bool IsEnabled(LogLevel level)
        {
            return level >= MinimumLevel;
        }

        public void AddSink(ILogSink sink)
        {
            if (sink is null)
            {
                throw new ArgumentNullException(nameof(sink));
            }

            lock (gate)
            {
                sinks.Add(sink);
            }
        }

        public bool RemoveSink(ILogSink sink)
        {
            lock (gate)
            {
                return sinks.Remove(sink);
            }
        }

        public void Log(LogLevel level, string category, string message, Exception? exception = null)
        {
            if (!IsEnabled(level))
            {
                return;
            }

            if (category is null)
            {
                throw new ArgumentNullException(nameof(category));
            }

            if (message is null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            lock (gate)
            {
                sequence++;
                var entry = new LogEntry(sequence, utcNow(), level, category, message, exception, Environment.CurrentManagedThreadId);
                for (int i = 0; i < sinks.Count; i++)
                {
                    try
                    {
                        sinks[i].Write(in entry);
                    }
                    catch (Exception)
                    {
                        sinkFailures++;
                    }
                }
            }
        }

        public void Trace(string category, string message)
        {
            Log(LogLevel.Trace, category, message);
        }

        public void Debug(string category, string message)
        {
            Log(LogLevel.Debug, category, message);
        }

        public void Info(string category, string message)
        {
            Log(LogLevel.Info, category, message);
        }

        public void Warning(string category, string message, Exception? exception = null)
        {
            Log(LogLevel.Warning, category, message, exception);
        }

        public void Error(string category, string message, Exception? exception = null)
        {
            Log(LogLevel.Error, category, message, exception);
        }
    }
}
