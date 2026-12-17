#nullable enable
using System;

namespace ZSim.Core.Devices
{
    /// <summary>
    /// The latest value of one telemetry stream with its arrival time. A value is stale once it is older than
    /// <see cref="StaleAfter"/>: 2.5 × the nominal period for the bike, 5 s for heart rate. With no
    /// value yet the cache counts as stale.
    /// </summary>
    public sealed class TelemetryCache<T>
        where T : struct
    {
        /// <summary>Factor of the nominal period after which a value is stale.</summary>
        public const double DefaultStalenessFactor = 2.5;

        private T latest;

        public TelemetryCache(TimeSpan staleAfter)
        {
            StaleAfter = staleAfter;
        }

        public TimeSpan StaleAfter { get; set; }

        public bool HasValue { get; private set; }

        /// <summary>Arrival time of the latest value (meaningless while <see cref="HasValue"/> is false).</summary>
        public TimeSpan LastArrival { get; private set; }

        /// <summary>2.5 × <paramref name="nominalPeriod"/> (or <paramref name="factor"/> × it).</summary>
        public static TimeSpan StaleAfterFor(TimeSpan nominalPeriod, double factor = DefaultStalenessFactor)
        {
            return TimeSpan.FromTicks((long)(nominalPeriod.Ticks * factor));
        }

        public void Update(T value, TimeSpan arrival)
        {
            latest = value;
            LastArrival = arrival;
            HasValue = true;
        }

        public void Clear()
        {
            latest = default;
            HasValue = false;
        }

        public bool TryGetLatest(out T value)
        {
            value = latest;
            return HasValue;
        }

        /// <summary>True when there is no value or the latest is older than <see cref="StaleAfter"/> at <paramref name="now"/>.</summary>
        public bool IsStale(TimeSpan now)
        {
            return !HasValue || now - LastArrival > StaleAfter;
        }

        /// <summary>Age of the latest value at <paramref name="now"/>; null without a value.</summary>
        public TimeSpan? Age(TimeSpan now)
        {
            return HasValue ? now - LastArrival : (TimeSpan?)null;
        }
    }
}
