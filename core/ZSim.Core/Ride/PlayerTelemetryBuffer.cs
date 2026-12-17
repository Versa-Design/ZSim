#nullable enable
using System;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// The simplest telemetry source: the owner pushes every bike notification and heart-rate sample as it arrives (time
    /// stamped on the ride clock) and the engine reads the latest. A bike sample is stale while the link is down
    /// (<see cref="LinkDown"/>) or once it is older than 2.5 nominal periods and than <see cref="NoDataAfterS"/>; a heart rate
    /// after 5 s. No allocation.
    /// </summary>
    public sealed class PlayerTelemetryBuffer : IPlayerTelemetrySource, IHeartRateSource
    {
        /// <summary>A bike sample goes stale after this many nominal periods.</summary>
        public const double StalePeriods = 2.5;

        /// <summary>A bike sample is not stale before it is this old, s (the ride's "no bike data" delay).</summary>
        public const double NoDataAfterS = 3.0;

        private long bikeStaleAfterMs;
        private double periodS;
        private readonly long heartRateStaleAfterMs;
        private long sequence;
        private long arrivalMs;
        private double powerW;
        private double cadenceRpm;
        private int gearIndex = -1;
        private double gearRatio;
        private bool hasHeartRate;
        private long heartRateArrivalMs;
        private int heartRateBpm;

        /// <param name="nominalPeriodS">The bike's notification period: 0.2 s on the Infinity in race mode, 1 s on the ZBike 2.0.</param>
        /// <param name="heartRateStaleAfterS">A heart rate older than this is not reported.</param>
        public PlayerTelemetryBuffer(double nominalPeriodS = 0.2, double heartRateStaleAfterS = 5.0)
        {
            if (!(nominalPeriodS > 0.0) || double.IsInfinity(nominalPeriodS))
            {
                throw new ArgumentOutOfRangeException(nameof(nominalPeriodS), nominalPeriodS, "The period must be a positive number of seconds.");
            }

            if (!(heartRateStaleAfterS > 0.0) || double.IsInfinity(heartRateStaleAfterS))
            {
                throw new ArgumentOutOfRangeException(nameof(heartRateStaleAfterS), heartRateStaleAfterS, "The heart-rate limit must be a positive number of seconds.");
            }

            NominalPeriodS = nominalPeriodS;
            periodS = nominalPeriodS;
            bikeStaleAfterMs = StaleAfterMs(nominalPeriodS);
            heartRateStaleAfterMs = (long)Math.Round(heartRateStaleAfterS * 1000.0, MidpointRounding.AwayFromZero);
        }

        /// <summary>The period given at construction, s.</summary>
        public double NominalPeriodS { get; }

        /// <summary>The bike's period with the latest sample, s (it changes when race mode goes on or off).</summary>
        public double PeriodS
        {
            get { return periodS; }
        }

        /// <summary>Set by the owner while the bike's link is down: samples read stale at once.</summary>
        public bool LinkDown { get; set; }

        /// <summary>Bike samples pushed so far.</summary>
        public long SampleCount
        {
            get { return sequence; }
        }

        /// <summary>
        /// Records one bike notification, stamped with the time it reached the app on the ride clock. Values are stored as
        /// given; the engine sanitises them. <paramref name="period"/>: the bike's notification period now, s (0 keeps the
        /// last one).
        /// </summary>
        public void PushBike(long arrivalTimeMs, double power, double cadence, int gear = -1, double ratio = 0.0, double period = 0.0)
        {
            if (period > 0.0 && !double.IsInfinity(period) && period != periodS)
            {
                periodS = period;
                bikeStaleAfterMs = StaleAfterMs(period);
            }

            sequence++;
            arrivalMs = arrivalTimeMs;
            powerW = power;
            cadenceRpm = cadence;
            gearIndex = gear;
            gearRatio = ratio;
        }

        /// <summary>Records one heart-rate sample (0 or less means the strap lost contact).</summary>
        public void PushHeartRate(long arrivalTimeMs, int bpm)
        {
            hasHeartRate = bpm > 0;
            heartRateArrivalMs = arrivalTimeMs;
            heartRateBpm = bpm;
        }

        /// <summary>Forgets everything (a new connection).</summary>
        public void Clear()
        {
            sequence = 0;
            arrivalMs = 0;
            powerW = 0.0;
            cadenceRpm = 0.0;
            gearIndex = -1;
            gearRatio = 0.0;
            hasHeartRate = false;
        }

        public bool TryGetLatest(long nowMs, out PlayerTelemetry telemetry)
        {
            if (sequence == 0)
            {
                telemetry = default;
                return false;
            }

            bool stale = LinkDown || nowMs - arrivalMs > bikeStaleAfterMs;
            telemetry = new PlayerTelemetry(sequence, arrivalMs, powerW, cadenceRpm, gearIndex, gearRatio, stale, periodS);
            return true;
        }

        private static long StaleAfterMs(double period)
        {
            return (long)Math.Round(Math.Max(StalePeriods * period, NoDataAfterS) * 1000.0, MidpointRounding.AwayFromZero);
        }

        public bool TryGetHeartRate(long nowMs, out int bpm)
        {
            if (!hasHeartRate || nowMs - heartRateArrivalMs > heartRateStaleAfterMs)
            {
                bpm = 0;
                return false;
            }

            bpm = heartRateBpm;
            return true;
        }
    }
}
