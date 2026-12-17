#nullable enable
using System;

namespace ZSim.Core.Session
{
    /// <summary>A clock that only moves when told to: the clock of tests, replays and headless simulations.</summary>
    public sealed class ManualClock : IClock
    {
        public ManualClock(long startMs = 0)
        {
            if (startMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(startMs), startMs, "The start time cannot be negative.");
            }

            NowMs = startMs;
        }

        public long NowMs { get; private set; }

        /// <summary>Moves the clock forward by <paramref name="deltaMs"/> milliseconds (zero is allowed).</summary>
        public void Advance(long deltaMs)
        {
            if (deltaMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(deltaMs), deltaMs, "A clock never goes back.");
            }

            NowMs += deltaMs;
        }

        /// <summary>Sets the clock to <paramref name="nowMs"/>, which must not be earlier than the current time.</summary>
        public void Set(long nowMs)
        {
            if (nowMs < NowMs)
            {
                throw new ArgumentOutOfRangeException(nameof(nowMs), nowMs, "A clock never goes back.");
            }

            NowMs = nowMs;
        }
    }
}
