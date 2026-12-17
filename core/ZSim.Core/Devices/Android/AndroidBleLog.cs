#nullable enable
using System;
using System.Globalization;
using System.Text;
using System.Threading;
using ZSim.Core.Diagnostics;

namespace ZSim.Core.Devices.Android
{
    /// <summary>Where an <see cref="AndroidBleLogEntry"/> comes from.</summary>
    public enum AndroidBleLogSource
    {
        /// <summary>The C# transport: scans, connections, operations, permissions, timeouts.</summary>
        Transport = 0,

        /// <summary>A "log" event of the Java plugin.</summary>
        Plugin = 1,
    }

    /// <summary>One line of the <see cref="AndroidBleLog"/>.</summary>
    public readonly struct AndroidBleLogEntry
    {
        public AndroidBleLogEntry(long sequence, DateTime timestampUtc, LogLevel level, AndroidBleLogSource source, string message)
        {
            Sequence = sequence;
            TimestampUtc = timestampUtc;
            Level = level;
            Source = source;
            Message = message ?? string.Empty;
        }

        /// <summary>Position in the log, from 1; increases with every entry.</summary>
        public long Sequence { get; }

        public DateTime TimestampUtc { get; }

        public LogLevel Level { get; }

        public AndroidBleLogSource Source { get; }

        public string Message { get; }

        /// <summary>"10:21:05.123Z WARN  plugin    GATT 133 connecting to C8:10:2E:00:00:01: closed, retry in 300 ms".</summary>
        public string Format()
        {
            var text = new StringBuilder(32 + Message.Length);
            text.Append(TimestampUtc.ToString("HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
            text.Append(' ').Append(LogEntry.LevelTag(Level));
            text.Append(' ').Append(Source == AndroidBleLogSource.Plugin ? "plugin   " : "transport");
            text.Append(' ').Append(Message);
            return text.ToString();
        }

        public override string ToString()
        {
            return Format();
        }
    }

    /// <summary>
    /// The last <see cref="Capacity"/> (200) Android Bluetooth events, plugin and transport, timestamped, for the Devices
    /// screen's diagnostics. Thread-safe: plugin threads and the main thread write, the screen reads a
    /// <see cref="Snapshot"/> whenever <see cref="Version"/> has moved. Notifications are not logged here (they are
    /// telemetry, not events); the BLE trace is the place for frames.
    /// </summary>
    public sealed class AndroidBleLog
    {
        public const int DefaultCapacity = 200;

        private readonly object gate = new object();
        private readonly AndroidBleLogEntry[] entries;
        private readonly Func<DateTime> utcNow;
        private int next;
        private int count;
        private long sequence;

        /// <param name="capacity">Entries kept; the oldest is overwritten.</param>
        /// <param name="utcNow">Clock; DateTime.UtcNow when null.</param>
        public AndroidBleLog(int capacity = DefaultCapacity, Func<DateTime>? utcNow = null)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "capacity must be positive");
            }

            entries = new AndroidBleLogEntry[capacity];
            this.utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        public int Capacity
        {
            get { return entries.Length; }
        }

        public int Count
        {
            get
            {
                lock (gate)
                {
                    return count;
                }
            }
        }

        /// <summary>
        /// Moves whenever the content changes: the sequence number of the newest entry (0 before the first), one more after
        /// <see cref="Clear"/>. A screen redraws when it differs from the value it last drew.
        /// </summary>
        public long Version
        {
            get { return Interlocked.Read(ref sequence); }
        }

        public void Add(LogLevel level, AndroidBleLogSource source, string message)
        {
            DateTime now = utcNow();
            lock (gate)
            {
                long number = sequence + 1;
                entries[next] = new AndroidBleLogEntry(number, now, level, source, message);
                next = (next + 1) % entries.Length;
                if (count < entries.Length)
                {
                    count++;
                }

                Interlocked.Exchange(ref sequence, number);
            }
        }

        /// <summary>The retained entries, oldest first.</summary>
        public AndroidBleLogEntry[] Snapshot()
        {
            lock (gate)
            {
                var result = new AndroidBleLogEntry[count];
                int start = (next - count + entries.Length) % entries.Length;
                for (int i = 0; i < count; i++)
                {
                    result[i] = entries[(start + i) % entries.Length];
                }

                return result;
            }
        }

        /// <summary>Empties the log; <see cref="Version"/> moves on (sequence numbers continue after it).</summary>
        public void Clear()
        {
            lock (gate)
            {
                Array.Clear(entries, 0, entries.Length);
                next = 0;
                count = 0;
                Interlocked.Increment(ref sequence);
            }
        }
    }
}
