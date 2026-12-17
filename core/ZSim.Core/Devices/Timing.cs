#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace ZSim.Core.Devices
{
    /// <summary>
    /// Monotonic time with an arbitrary origin. Injected everywhere in the device layer so that timeouts, staleness and
    /// reconnection backoff are deterministic in tests. <see cref="Now"/> must be safe to read from any thread: the core
    /// stamps notifications with it on the plugin thread, on arrival.
    /// </summary>
    public interface IClock
    {
        TimeSpan Now { get; }
    }

    /// <summary>The production clock: a <see cref="Stopwatch"/> started when the clock is created.</summary>
    public sealed class StopwatchClock : IClock
    {
        private readonly Stopwatch stopwatch = Stopwatch.StartNew();

        public TimeSpan Now
        {
            get { return stopwatch.Elapsed; }
        }
    }

    /// <summary>A timer of a <see cref="TimerQueue"/>; cancel it to stop it from firing.</summary>
    public sealed class ScheduledTimer
    {
        internal ScheduledTimer(TimeSpan due, long sequence, Action callback)
        {
            Due = due;
            Sequence = sequence;
            Callback = callback;
        }

        public TimeSpan Due { get; }

        public bool IsCancelled { get; private set; }

        /// <summary>True once the callback has run.</summary>
        public bool HasFired { get; internal set; }

        internal long Sequence { get; }

        internal Action Callback { get; }

        public void Cancel()
        {
            IsCancelled = true;
        }
    }

    /// <summary>
    /// Timers without threads: callbacks run inside <see cref="RunDue"/>, which the owner calls from its <c>Tick</c>,
    /// in order of due time (ties in scheduling order). Not thread-safe; used on the dispatcher thread only.
    /// </summary>
    public sealed class TimerQueue
    {
        private readonly IClock clock;
        private readonly List<ScheduledTimer> timers = new List<ScheduledTimer>();
        private long sequence;

        public TimerQueue(IClock clock)
        {
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        /// <summary>Timers that have neither fired nor been cancelled.</summary>
        public int Count
        {
            get
            {
                int count = 0;
                for (int i = 0; i < timers.Count; i++)
                {
                    if (!timers[i].IsCancelled)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>Schedules <paramref name="callback"/> to run on the first <see cref="RunDue"/> at or after now + <paramref name="delay"/>.</summary>
        public ScheduledTimer Schedule(TimeSpan delay, Action callback)
        {
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }

            var timer = new ScheduledTimer(clock.Now + delay, sequence++, callback);
            timers.Add(timer);
            return timer;
        }

        /// <summary>Runs every timer that is due, including those a callback schedules already due; returns how many ran.</summary>
        public int RunDue()
        {
            int fired = 0;
            while (true)
            {
                TimeSpan now = clock.Now;
                ScheduledTimer? next = null;
                for (int i = timers.Count - 1; i >= 0; i--)
                {
                    ScheduledTimer candidate = timers[i];
                    if (candidate.IsCancelled)
                    {
                        timers.RemoveAt(i);
                        continue;
                    }

                    if (candidate.Due <= now
                        && (next == null || candidate.Due < next.Due || (candidate.Due == next.Due && candidate.Sequence < next.Sequence)))
                    {
                        next = candidate;
                    }
                }

                if (next == null)
                {
                    return fired;
                }

                timers.Remove(next);
                next.HasFired = true;
                fired++;
                next.Callback();
            }
        }
    }
}
