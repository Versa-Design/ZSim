#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Devices.Android
{
    /// <summary>
    /// Keeps scan starts under Android's limit: an app that starts a sixth scan within 30 s is "scanning too frequently"
    /// and gets no results (Android 7 to 12, silently) or SCAN_FAILED_SCANNING_TOO_FREQUENTLY (13 and later); Samsung
    /// applies the same rule. Not thread-safe: the client uses it under its own lock.
    /// </summary>
    public sealed class AndroidScanThrottle
    {
        private readonly Queue<TimeSpan> starts = new Queue<TimeSpan>();

        public AndroidScanThrottle(int maxStarts, TimeSpan window)
        {
            if (maxStarts <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxStarts), "At least one start per window.");
            }

            if (window <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(window), "The window must be positive.");
            }

            MaxStarts = maxStarts;
            Window = window;
        }

        public int MaxStarts { get; }

        public TimeSpan Window { get; }

        /// <summary>Starts recorded inside the window ending at <paramref name="now"/>.</summary>
        public int CountInWindow(TimeSpan now)
        {
            Prune(now);
            return starts.Count;
        }

        /// <summary>The earliest time, <paramref name="now"/> or later, at which a start keeps at most <see cref="MaxStarts"/> in any window.</summary>
        public TimeSpan NextAllowed(TimeSpan now)
        {
            Prune(now);
            return starts.Count < MaxStarts ? now : starts.Peek() + Window;
        }

        /// <summary>Records a start made at <paramref name="now"/>.</summary>
        public void Record(TimeSpan now)
        {
            Prune(now);
            starts.Enqueue(now);
        }

        private void Prune(TimeSpan now)
        {
            while (starts.Count > 0 && now - starts.Peek() >= Window)
            {
                starts.Dequeue();
            }
        }
    }
}
