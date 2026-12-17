#nullable enable
using System;
using System.Globalization;
using System.Text;

namespace ZSim.Core.Diagnostics
{
    /// <summary>
    /// One log record with the fields every sink receives. Kept as a struct so the ring
    /// buffer stores entries without allocating; formatting to text happens only when a sink or an export asks.
    /// </summary>
    public readonly struct LogEntry
    {
        public LogEntry(long sequence, DateTime timestampUtc, LogLevel level, string category, string message, Exception? exception, int threadId)
        {
            Sequence = sequence;
            TimestampUtc = timestampUtc;
            Level = level;
            Category = category;
            Message = message;
            Exception = exception;
            ThreadId = threadId;
        }

        /// <summary>Position in the logger's output, starting at 1; unique and increasing across threads.</summary>
        public long Sequence { get; }

        public DateTime TimestampUtc { get; }

        public LogLevel Level { get; }

        /// <summary>Subsystem that logged, for example "Devices" or "Ride".</summary>
        public string Category { get; }

        public string Message { get; }

        public Exception? Exception { get; }

        /// <summary>Managed id of the logging thread; device callbacks show up with a thread other than the main one.</summary>
        public int ThreadId { get; }

        /// <summary>
        /// One line such as <c>2026-10-15T23:20:01.123Z WARN  [Devices] (t12) message -- InvalidOperationException: detail</c>,
        /// followed by the exception's stack trace on the next lines when it has one.
        /// </summary>
        public string Format()
        {
            var text = new StringBuilder(96);
            AppendTo(text);
            return text.ToString();
        }

        public void AppendTo(StringBuilder text)
        {
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            text.Append(TimestampUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
            text.Append(' ').Append(LevelTag(Level));
            text.Append(" [").Append(Category).Append("] (t").Append(ThreadId).Append(") ");
            text.Append(Message);
            if (Exception != null)
            {
                text.Append(" -- ").Append(Exception.GetType().Name).Append(": ").Append(Exception.Message);
                string? trace = Exception.StackTrace;
                if (!string.IsNullOrEmpty(trace))
                {
                    text.Append('\n').Append(trace);
                }
            }
        }

        /// <summary>Five-character tag so the columns of a log file line up.</summary>
        public static string LevelTag(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Trace:
                    return "TRACE";
                case LogLevel.Debug:
                    return "DEBUG";
                case LogLevel.Info:
                    return "INFO ";
                case LogLevel.Warning:
                    return "WARN ";
                case LogLevel.Error:
                    return "ERROR";
                default:
                    return "?????";
            }
        }
    }
}
