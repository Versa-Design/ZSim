#nullable enable
using System;

namespace ZSim.Core.Fit
{
    /// <summary>
    /// FIT timestamps (<c>date_time</c>): unsigned seconds since 1989-12-31T00:00:00Z. Values below
    /// <see cref="MinUtcTimestamp"/> mean "seconds since power-on" in the specification and are not UTC dates.
    /// </summary>
    public static class FitTime
    {
        /// <summary>Seconds between the Unix epoch (1970-01-01) and the FIT epoch (1989-12-31).</summary>
        public const long UnixEpochOffsetSeconds = 631065600;

        /// <summary>Smallest <c>date_time</c> value that is a UTC date (0x10000000, mid 1998); smaller values are system time.</summary>
        public const uint MinUtcTimestamp = 0x10000000;

        /// <summary>The invalid value of <c>date_time</c> (uint32).</summary>
        public const uint Invalid = 0xFFFFFFFF;

        public static readonly DateTime Epoch = new DateTime(1989, 12, 31, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>
        /// Converts a UTC instant to a FIT timestamp, truncating to whole seconds. A <see cref="DateTimeKind.Local"/>
        /// value is converted to UTC; an unspecified kind is taken to be UTC, so the result never depends on the machine's
        /// time zone for values built in UTC.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The instant is before mid 1998 or after 2125 and has no UTC FIT timestamp.</exception>
        public static uint FromUtc(DateTime utc)
        {
            DateTime value = utc.Kind == DateTimeKind.Local ? utc.ToUniversalTime() : utc;
            long seconds = (value.Ticks - Epoch.Ticks) / TimeSpan.TicksPerSecond;
            if (value.Ticks < Epoch.Ticks || seconds < MinUtcTimestamp || seconds >= Invalid)
            {
                throw new ArgumentOutOfRangeException(nameof(utc), utc, "The instant has no UTC FIT timestamp (valid from 1998-07 to 2125-02).");
            }

            return (uint)seconds;
        }

        /// <summary>Converts a FIT timestamp to a UTC <see cref="DateTime"/>.</summary>
        public static DateTime ToUtc(uint timestamp)
        {
            return Epoch.AddSeconds(timestamp);
        }
    }
}
