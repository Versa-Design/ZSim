#nullable enable
using System.Globalization;
using System.Text;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// Diagnostics of one rider's bike telemetry as the ride sees it: the gaps between samples, as a
    /// histogram on the ride clock, and the episodes in which the rider's last sample was past its hold (the power falling
    /// or no data; or the source stale), with their length. The ride shows "no bike data" only 3 s
    /// into such an episode, so most of them are invisible on screen. Fed by the engine every step; nothing is allocated after construction.
    /// </summary>
    public sealed class TelemetryGapStats
    {
        /// <summary>Upper bounds of the histogram buckets, ms; the last bucket holds every longer gap.</summary>
        public static readonly int[] BucketUpperMs = { 250, 500, 750, 1000, 1500, 2000, 3000 };

        private readonly long[] buckets = new long[BucketUpperMs.Length + 1];
        private long lastArrivalMs = -1;
        private long noDataSinceMs = -1;
        private bool hadData;

        /// <summary>Samples seen.</summary>
        public long Samples { get; private set; }

        /// <summary>The longest gap between two samples, ms.</summary>
        public long MaxGapMs { get; private set; }

        /// <summary>True while the ride has no data for this rider (after it had some).</summary>
        public bool NoData { get; private set; }

        /// <summary>No-data episodes after the first sample (the wait for the first sample is not one).</summary>
        public int NoDataEpisodes { get; private set; }

        /// <summary>Time spent without data after the first sample, ms (a running episode up to the last step).</summary>
        public long NoDataTotalMs { get; private set; }

        /// <summary>The longest no-data episode, ms.</summary>
        public long LongestNoDataMs { get; private set; }

        /// <summary>The arrival time of the last sample on the ride clock, ms; -1 before the first.</summary>
        public long LastArrivalMs => lastArrivalMs;

        /// <summary>Gaps that fell into bucket <paramref name="index"/> (see <see cref="BucketUpperMs"/>).</summary>
        public long Bucket(int index) => buckets[index];

        /// <summary>A new sample arrived at <paramref name="arrivalMs"/> (ride clock).</summary>
        public void OnSample(long arrivalMs)
        {
            if (lastArrivalMs >= 0 && arrivalMs >= lastArrivalMs)
            {
                long gap = arrivalMs - lastArrivalMs;
                if (gap > MaxGapMs)
                {
                    MaxGapMs = gap;
                }

                int i = 0;
                while (i < BucketUpperMs.Length && gap > BucketUpperMs[i])
                {
                    i++;
                }

                buckets[i]++;
            }

            lastArrivalMs = arrivalMs;
            Samples++;
            hadData = true;
        }

        /// <summary>
        /// The engine's verdict for this step. Returns true when it changed (an episode started or ended), so the caller
        /// can log the moment; <paramref name="episodeMs"/> is then the length of the episode that ended (0 when one
        /// started).
        /// </summary>
        public bool OnStep(long tickMs, bool noData, out long episodeMs)
        {
            episodeMs = 0;
            if (!hadData)
            {
                return false;
            }

            if (noData && !NoData)
            {
                NoData = true;
                noDataSinceMs = tickMs;
                NoDataEpisodes++;
                return true;
            }

            if (!noData && NoData)
            {
                NoData = false;
                episodeMs = tickMs - noDataSinceMs;
                NoDataTotalMs += episodeMs;
                if (episodeMs > LongestNoDataMs)
                {
                    LongestNoDataMs = episodeMs;
                }

                return true;
            }

            return false;
        }

        /// <summary>One line for the log: samples, longest gap, the histogram and the no-data episodes.</summary>
        public string Describe()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            var b = new StringBuilder();
            b.Append(Samples.ToString(c)).Append(" samples, longest gap ").Append(MaxGapMs.ToString(c)).Append(" ms, gaps");
            for (int i = 0; i < buckets.Length; i++)
            {
                b.Append(i < BucketUpperMs.Length ? " <=" + BucketUpperMs[i].ToString(c) : " >" + BucketUpperMs[BucketUpperMs.Length - 1].ToString(c))
                    .Append(':').Append(buckets[i].ToString(c));
            }

            b.Append("; no data ").Append(NoDataEpisodes.ToString(c)).Append(" times, ").Append(NoDataTotalMs.ToString(c))
                .Append(" ms in all, longest ").Append(LongestNoDataMs.ToString(c)).Append(" ms");
            return b.ToString();
        }
    }
}
