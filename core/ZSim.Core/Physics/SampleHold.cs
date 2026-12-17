#nullable enable
using System;

namespace ZSim.Core.Physics
{
    /// <summary>
    /// Turns one telemetry channel (power, or cadence) that arrives at 1-5 Hz into a value the 50 Hz ride step can
    /// read at any instant: sample-and-hold with linear interpolation between
    /// arrivals, and a staleness limit after which the channel reads 0 with a no-data flag.
    /// </summary>
    /// <remarks>
    /// <para>Interpolation: when a sample arrives the output ramps linearly, over one nominal period, from the value
    /// it had at that instant to the new sample, then holds it. This is linear interpolation between consecutive
    /// arrivals delayed by one period (the only causal form): the output never jumps, and on the Infinity in race
    /// mode (5 Hz) the delay is 200 ms. <see cref="Interpolate"/> = false gives a plain sample-and-hold.</para>
    /// <para>Staleness: a sample is held for <see cref="HoldPeriods"/> (2.5) nominal periods after its arrival, and at
    /// least <see cref="MinHoldS"/>; then it falls linearly to 0 over <see cref="DecayS"/>; reads set the no-data flag
    /// once it is <see cref="NoDataAfterS"/> old (never before the hold ends), until the next sample (which ramps up from
    /// where the output is). With the defaults of the two-argument constructor the value drops to 0 with the no-data flag
    /// at the end of the hold; <see cref="Create"/> takes the ride's limits (1.2 s, 1 s, 3 s).</para>
    /// <para>Times are seconds on the ride's injected clock (the same clock that stamps the BLE arrivals); nothing
    /// here reads the wall clock. Reads and pushes do not allocate.</para>
    /// </remarks>
    public sealed class SampleHold
    {
        private const double TimeEpsilonS = 1e-9;

        private double nominalPeriodS;
        private bool hasSample;
        private double fromValue;
        private double toValue;
        private double arrivalTimeS;

        /// <param name="nominalPeriodS">Expected interval between samples: 1 s on the ZBike 2.0, 0.2 s on the Infinity in race mode.</param>
        /// <param name="holdPeriods">Staleness limit in nominal periods (2.5 by default).</param>
        public SampleHold(double nominalPeriodS, double holdPeriods)
            : this(nominalPeriodS, holdPeriods, 0.0, 0.0, 0.0)
        {
        }

        /// <param name="nominalPeriodS">Expected interval between samples.</param>
        /// <param name="holdPeriods">Hold in nominal periods.</param>
        /// <param name="minHoldS">Shortest hold, s, whatever the period.</param>
        /// <param name="decayS">Fall from the held value to 0 after the hold, s (0: at once).</param>
        /// <param name="noDataAfterS">Age, s, from which reads report no data; 0 = at the end of the hold and the decay.</param>
        public SampleHold(double nominalPeriodS, double holdPeriods, double minHoldS, double decayS, double noDataAfterS)
        {
            if (!(holdPeriods > 0.0) || double.IsInfinity(holdPeriods))
            {
                throw new ArgumentOutOfRangeException(nameof(holdPeriods), holdPeriods, "The hold limit must be a positive number of periods.");
            }

            NonNegative(minHoldS, nameof(minHoldS));
            NonNegative(decayS, nameof(decayS));
            NonNegative(noDataAfterS, nameof(noDataAfterS));
            NominalPeriodS = nominalPeriodS;
            HoldPeriods = holdPeriods;
            MinHoldS = minHoldS;
            DecayS = decayS;
            NoDataAfterS = noDataAfterS;
            Interpolate = true;
        }

        /// <summary>A hold with the staleness limit of <paramref name="config"/> (<see cref="RidePhysicsConfig.PowerHoldPeriods"/>).</summary>
        public static SampleHold Create(RidePhysicsConfig config, double nominalPeriodS)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            return new SampleHold(nominalPeriodS, config.PowerHoldPeriods, config.PowerHoldMinS, config.PowerDecayS, config.NoDataAfterS);
        }

        /// <summary>Expected interval between samples, s. Change it when the telemetry rate changes (race mode on or off).</summary>
        public double NominalPeriodS
        {
            get
            {
                return nominalPeriodS;
            }

            set
            {
                if (!(value > 0.0) || double.IsInfinity(value))
                {
                    throw new ArgumentOutOfRangeException(nameof(value), value, "The nominal period must be a positive number of seconds.");
                }

                nominalPeriodS = value;
            }
        }

        /// <summary>Hold in nominal periods.</summary>
        public double HoldPeriods { get; }

        /// <summary>Shortest hold, s.</summary>
        public double MinHoldS { get; }

        /// <summary>Fall to 0 after the hold, s.</summary>
        public double DecayS { get; }

        /// <summary>Age from which reads report no data, s (0: at the end of the hold and the decay).</summary>
        public double NoDataAfterS { get; }

        /// <summary>How long the latest sample is held at the current period, s.</summary>
        public double HoldS
        {
            get { return Math.Max(HoldPeriods * nominalPeriodS, MinHoldS); }
        }

        /// <summary>True (default): ramp to each new sample over one nominal period. False: jump to it.</summary>
        public bool Interpolate { get; set; }

        /// <summary>True once a sample has been pushed since construction or <see cref="Reset"/>.</summary>
        public bool HasSample
        {
            get { return hasSample; }
        }

        /// <summary>The most recent sample value (0 before the first one).</summary>
        public double LatestValue
        {
            get { return hasSample ? toValue : 0.0; }
        }

        /// <summary>Arrival time of the most recent sample, s (negative infinity before the first one).</summary>
        public double LatestArrivalTimeS
        {
            get { return hasSample ? arrivalTimeS : double.NegativeInfinity; }
        }

        /// <summary>
        /// Records a sample stamped with its arrival time. Non-finite values or times are ignored (the channel then
        /// goes stale on its own); an arrival time earlier than the previous one is treated as simultaneous with it.
        /// </summary>
        public void Push(double value, double arrivalTimeS)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || double.IsNaN(arrivalTimeS) || double.IsInfinity(arrivalTimeS))
            {
                return;
            }

            if (hasSample && arrivalTimeS < this.arrivalTimeS)
            {
                arrivalTimeS = this.arrivalTimeS;
            }

            fromValue = Read(arrivalTimeS, out bool _, out bool _);
            toValue = value;
            this.arrivalTimeS = arrivalTimeS;
            hasSample = true;
        }

        /// <summary>The value at <paramref name="nowS"/>; 0 with <paramref name="noData"/> set when there is no recent sample.</summary>
        public double Read(double nowS, out bool noData)
        {
            return Read(nowS, out noData, out bool _);
        }

        /// <summary>
        /// The value at <paramref name="nowS"/>. <paramref name="expired"/>: the latest sample is past its hold (falling, or
        /// no data); <paramref name="noData"/>: it is older than <see cref="NoDataAfterS"/>, or there is none.
        /// </summary>
        public double Read(double nowS, out bool noData, out bool expired)
        {
            if (!hasSample || double.IsNaN(nowS))
            {
                noData = true;
                expired = true;
                return 0.0;
            }

            double age = nowS - arrivalTimeS;
            double holdS = HoldS;
            double noDataS = NoDataAfterS > 0.0 ? Math.Max(NoDataAfterS, holdS) : holdS + DecayS;
            if (age > noDataS + TimeEpsilonS)
            {
                noData = true;
                expired = true;
                return 0.0;
            }

            noData = false;
            if (age > holdS + TimeEpsilonS)
            {
                expired = true;
                double left = DecayS > 0.0 ? 1.0 - ((age - holdS) / DecayS) : 0.0;
                return left > 0.0 ? toValue * left : 0.0;
            }

            expired = false;
            if (!Interpolate || age >= nominalPeriodS)
            {
                return toValue;
            }

            if (age <= 0.0)
            {
                return fromValue;
            }

            return fromValue + ((toValue - fromValue) * (age / nominalPeriodS));
        }

        /// <summary>True when a read at <paramref name="nowS"/> would report no data.</summary>
        public bool IsStale(double nowS)
        {
            Read(nowS, out bool noData);
            return noData;
        }

        private static void NonNegative(double value, string name)
        {
            if (!(value >= 0.0) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(name, value, "Must be a finite number of seconds, 0 or more.");
            }
        }

        /// <summary>Forgets every sample (for example on reconnect or at the start of a ride).</summary>
        public void Reset()
        {
            hasSample = false;
            fromValue = 0.0;
            toValue = 0.0;
            arrivalTimeS = 0.0;
        }
    }
}
