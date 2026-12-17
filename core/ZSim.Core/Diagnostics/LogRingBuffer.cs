#nullable enable
using System;
using System.IO;

namespace ZSim.Core.Diagnostics
{
    /// <summary>
    /// Keeps the last <see cref="Capacity"/> entries in memory, overwriting the oldest (the crash handler flushes the last 200
    /// lines; "Export diagnostics" includes them). Thread-safe; writing never
    /// allocates, <see cref="Snapshot"/> and <see cref="WriteTo"/> do and are meant for exports and crash dumps.
    /// </summary>
    public sealed class LogRingBuffer : ILogSink
    {
        public const int DefaultCapacity = 200;

        private readonly object gate = new object();
        private readonly LogEntry[] entries;
        private int next;
        private int count;

        public LogRingBuffer(int capacity = DefaultCapacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "capacity must be positive");
            }

            entries = new LogEntry[capacity];
        }

        public int Capacity => entries.Length;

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

        public void Write(in LogEntry entry)
        {
            lock (gate)
            {
                entries[next] = entry;
                next = (next + 1) % entries.Length;
                if (count < entries.Length)
                {
                    count++;
                }
            }
        }

        public void Clear()
        {
            lock (gate)
            {
                Array.Clear(entries, 0, entries.Length);
                next = 0;
                count = 0;
            }
        }

        /// <summary>The retained entries, oldest first.</summary>
        public LogEntry[] Snapshot()
        {
            lock (gate)
            {
                var result = new LogEntry[count];
                int start = (next - count + entries.Length) % entries.Length;
                for (int i = 0; i < count; i++)
                {
                    result[i] = entries[(start + i) % entries.Length];
                }

                return result;
            }
        }

        /// <summary>Writes the retained entries, oldest first, one formatted line each (plus stack traces).</summary>
        public void WriteTo(TextWriter writer)
        {
            if (writer is null)
            {
                throw new ArgumentNullException(nameof(writer));
            }

            foreach (LogEntry entry in Snapshot())
            {
                writer.Write(entry.Format());
                writer.Write('\n');
            }
        }
    }
}
