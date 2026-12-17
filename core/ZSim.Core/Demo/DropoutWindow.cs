#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Demo
{
    /// <summary>An interval of clock time during which the demo bike's link is down and its notifications are lost.</summary>
    public readonly struct DropoutWindow
    {
        public DropoutWindow(long startMs, long durationMs)
        {
            if (durationMs <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(durationMs), durationMs, "A dropout must last.");
            }

            StartMs = startMs;
            DurationMs = durationMs;
        }

        public long StartMs { get; }

        public long DurationMs { get; }

        public long EndMs
        {
            get { return StartMs + DurationMs; }
        }

        /// <summary>True for a time in [start, start + duration).</summary>
        public bool Contains(long timeMs)
        {
            return timeMs >= StartMs && timeMs < EndMs;
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "[{0}, {1}) ms", StartMs, EndMs);
        }
    }
}
