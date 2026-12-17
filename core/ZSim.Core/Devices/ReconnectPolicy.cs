#nullable enable
using System;

namespace ZSim.Core.Devices
{
    /// <summary>
    /// Backoff between reconnection attempts: 1, 2, 4, 8 s, then 8 s for every further attempt; unlimited while a
    /// ride is active, at most <see cref="MaxAttemptsOutsideRide"/> attempts otherwise. Optional jitter spreads the delays by
    /// ±<see cref="JitterFraction"/>.
    /// </summary>
    public sealed class ReconnectPolicy
    {
        public static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromSeconds(1);
        public static readonly TimeSpan DefaultMaxDelay = TimeSpan.FromSeconds(8);
        public const int DefaultMaxAttemptsOutsideRide = 10;

        private readonly Func<double> random;

        /// <param name="initialDelay">Delay before the first attempt (default 1 s); each further attempt doubles it.</param>
        /// <param name="maxDelay">Cap of the delay (default 8 s).</param>
        /// <param name="maxAttemptsOutsideRide">Attempts before giving up when no ride is active (default 10, about a minute).</param>
        /// <param name="jitterFraction">0 (default) for the exact schedule; up to 1 to spread each delay by that fraction either way.</param>
        /// <param name="random">Source of uniform values in [0, 1) for the jitter; inject one for determinism.</param>
        public ReconnectPolicy(
            TimeSpan? initialDelay = null,
            TimeSpan? maxDelay = null,
            int maxAttemptsOutsideRide = DefaultMaxAttemptsOutsideRide,
            double jitterFraction = 0.0,
            Func<double>? random = null)
        {
            InitialDelay = initialDelay ?? DefaultInitialDelay;
            MaxDelay = maxDelay ?? DefaultMaxDelay;
            if (InitialDelay <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(initialDelay), InitialDelay, "The initial delay must be positive.");
            }

            if (MaxDelay < InitialDelay)
            {
                throw new ArgumentOutOfRangeException(nameof(maxDelay), MaxDelay, "The cap cannot be below the initial delay.");
            }

            if (maxAttemptsOutsideRide < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxAttemptsOutsideRide), maxAttemptsOutsideRide, "The attempt limit cannot be negative.");
            }

            if (double.IsNaN(jitterFraction) || jitterFraction < 0.0 || jitterFraction > 1.0)
            {
                throw new ArgumentOutOfRangeException(nameof(jitterFraction), jitterFraction, "The jitter fraction must lie between 0 and 1.");
            }

            MaxAttemptsOutsideRide = maxAttemptsOutsideRide;
            JitterFraction = jitterFraction;
            if (random != null)
            {
                this.random = random;
            }
            else
            {
                var generator = new Random();
                this.random = generator.NextDouble;
            }
        }

        public TimeSpan InitialDelay { get; }

        public TimeSpan MaxDelay { get; }

        public int MaxAttemptsOutsideRide { get; }

        public double JitterFraction { get; }

        /// <summary>The delay before attempt <paramref name="attempt"/> (1-based) without jitter: 1, 2, 4, 8, 8, ... s.</summary>
        public TimeSpan GetBaseDelay(int attempt)
        {
            if (attempt < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(attempt), attempt, "Attempts are numbered from 1.");
            }

            TimeSpan delay = InitialDelay;
            for (int i = 1; i < attempt && delay < MaxDelay; i++)
            {
                delay = delay + delay;
            }

            return delay > MaxDelay ? MaxDelay : delay;
        }

        /// <summary>
        /// The delay before attempt <paramref name="attempt"/> (1-based), with jitter when configured; false when the
        /// policy gives up (no ride active and the attempt limit reached).
        /// </summary>
        public bool TryGetDelay(int attempt, bool rideActive, out TimeSpan delay)
        {
            if (!rideActive && attempt > MaxAttemptsOutsideRide)
            {
                delay = TimeSpan.Zero;
                return false;
            }

            delay = GetBaseDelay(attempt);
            if (JitterFraction > 0.0)
            {
                double factor = 1.0 + (JitterFraction * ((2.0 * random()) - 1.0));
                delay = TimeSpan.FromTicks((long)(delay.Ticks * factor));
            }

            return true;
        }
    }
}
