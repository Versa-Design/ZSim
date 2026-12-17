#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Session
{
    /// <summary>
    /// Simulated link quality for tests and the demo bike: a fixed latency, a uniform jitter added on top of it,
    /// and an independent loss probability per message. The default value is a perfect link.
    /// </summary>
    public readonly struct NetworkConditions
    {
        public NetworkConditions(int latencyMs, int jitterMs = 0, double lossProbability = 0.0)
        {
            if (latencyMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(latencyMs), latencyMs, "Latency cannot be negative.");
            }

            if (jitterMs < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(jitterMs), jitterMs, "Jitter cannot be negative.");
            }

            if (!(lossProbability >= 0.0 && lossProbability <= 1.0))
            {
                throw new ArgumentOutOfRangeException(nameof(lossProbability), lossProbability, "Loss is a probability in [0, 1].");
            }

            LatencyMs = latencyMs;
            JitterMs = jitterMs;
            LossProbability = lossProbability;
        }

        /// <summary>A link with no latency, no jitter and no loss.</summary>
        public static NetworkConditions Perfect
        {
            get { return default; }
        }

        /// <summary>Delay every delivered message gets, in milliseconds.</summary>
        public int LatencyMs { get; }

        /// <summary>Extra delay drawn uniformly from 0 to this value, inclusive, per message.</summary>
        public int JitterMs { get; }

        /// <summary>Probability that a message is lost.</summary>
        public double LossProbability { get; }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "latency {0} ms, jitter {1} ms, loss {2:0.###}", LatencyMs, JitterMs, LossProbability);
        }
    }
}
