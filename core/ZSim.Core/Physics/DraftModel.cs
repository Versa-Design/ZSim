#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Physics
{
    /// <summary>
    /// A rider ahead as the draft model sees it: the longitudinal gap along the road from this rider's front wheel
    /// to that rider's rear wheel, and the lateral offset between the two riders' lines. The session computes it
    /// from whatever positions it keeps (route distance and lane offset).
    /// </summary>
    public readonly struct DraftNeighbour
    {
        public DraftNeighbour(double gapM, double lateralOffsetM)
        {
            GapM = gapM;
            LateralOffsetM = lateralOffsetM;
        }

        /// <summary>Longitudinal gap to the rider ahead, m (positive ahead).</summary>
        public double GapM { get; }

        /// <summary>Lateral offset between the two lines, m (either sign).</summary>
        public double LateralOffsetM { get; }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "gap {0:0.00} m, lateral {1:0.00} m", GapM, LateralOffsetM);
        }
    }

    /// <summary>
    /// Running combination of the draft of several wheels, for callers that walk their own rider lists without
    /// building a span. Get one from <see cref="DraftModel.Begin"/>, keep it in a local variable (it is a mutable
    /// struct), <see cref="Add"/> every rider ahead, read <see cref="Saving"/>. The default value adds nothing.
    /// </summary>
    public struct DraftAccumulator
    {
        private readonly double minGapM;
        private readonly double maxGapM;
        private readonly double maxLateralOffsetM;
        private readonly double singleWheelMax;
        private readonly double stackingFactor;
        private readonly double bunchCap;
        private readonly bool timeTrialBike;
        private double stackedProduct; // prod(1 - k s_i) over every wheel added
        private double bestWheel;      // the largest single-wheel saving added
        private int wheelCount;

        internal DraftAccumulator(RidePhysicsConfig config, bool timeTrialBike)
        {
            minGapM = config.DraftMinGapM;
            maxGapM = config.DraftMaxGapM;
            maxLateralOffsetM = config.DraftMaxLateralOffsetM;
            singleWheelMax = config.DraftSingleWheelMax;
            stackingFactor = config.DraftStackingFactor;
            bunchCap = config.DraftBunchCap;
            this.timeTrialBike = timeTrialBike;
            stackedProduct = 1.0;
            bestWheel = 0.0;
            wheelCount = 0;
        }

        /// <summary>Riders inside the draft cone added so far.</summary>
        public int WheelCount
        {
            get { return wheelCount; }
        }

        /// <summary>1 - (1 - s_best) prod_others(1 - k s_i) before the bunch cap (0 on a time-trial bike).</summary>
        public double UncappedSaving
        {
            get { return timeTrialBike ? 0.0 : Combined(); }
        }

        /// <summary>The combined saving s, capped at the bunch cap; 0 on a time-trial bike.</summary>
        public double Saving
        {
            get { return timeTrialBike ? 0.0 : Math.Min(Combined(), bunchCap); }
        }

        /// <summary>Adds one rider ahead; riders outside the cone change nothing. Order of addition does not matter.</summary>
        public void Add(double gapM, double lateralOffsetM)
        {
            double wheel = DraftModel.WheelSaving(gapM, lateralOffsetM, minGapM, maxGapM, maxLateralOffsetM, singleWheelMax);
            if (wheel <= 0.0)
            {
                return;
            }

            stackedProduct *= 1.0 - (stackingFactor * wheel);
            if (wheel > bestWheel)
            {
                bestWheel = wheel;
            }

            wheelCount++;
        }

        // The best wheel counts in full; every other wheel is stacked at the stacking factor. The product over all
        // wheels is kept, and the best wheel's stacked term is divided out and replaced by its full term, so the
        // result is independent of the order the riders were added in.
        private double Combined()
        {
            if (wheelCount == 0)
            {
                return 0.0;
            }

            double bestStacked = 1.0 - (stackingFactor * bestWheel);
            double others = bestStacked > 0.0 ? stackedProduct / bestStacked : 0.0;
            return 1.0 - ((1.0 - bestWheel) * others);
        }

        public void Add(in DraftNeighbour rider)
        {
            Add(rider.GapM, rider.LateralOffsetM);
        }
    }

    /// <summary>
    /// The draft model. For every rider ahead inside the cone (longitudinal gap 0.6-8 m,
    /// lateral offset &lt;= 0.8 m) the per-wheel saving is s_i = 0.33 clamp(1 - (d - 0.6) / 7.4, 0, 1); the nearest
    /// (best) wheel counts in full and every further wheel at the stacking factor 0.75 of its own saving:
    /// s = 1 - (1 - s_best) prod_others(1 - 0.75 s_i), capped at 0.50 in a bunch; a rider on a time-trial bike
    /// gets none. The rider's CdA_eff is CdA x (1 - s) (<see cref="RiderInputs.DraftSaving"/>); the trainer gets
    /// the same saving as a tail wind.
    /// </summary>
    /// <remarks>
    /// One wheel at 0.6 m gives the full 0.33; two such wheels give 1 - 0.67 x 0.7525 = 0.4958; three reach the
    /// 0.50 cap. The constants live in <see cref="RidePhysicsConfig"/>. No allocations.
    /// </remarks>
    public sealed class DraftModel
    {
        private readonly RidePhysicsConfig config;

        public DraftModel(RidePhysicsConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            config.Validate();
            this.config = config;
        }

        public RidePhysicsConfig Config
        {
            get { return config; }
        }

        /// <summary>Per-wheel saving s_i of one rider ahead; 0 outside the cone (non-finite inputs are outside).</summary>
        public double WheelSaving(double gapM, double lateralOffsetM)
        {
            return WheelSaving(
                gapM,
                lateralOffsetM,
                config.DraftMinGapM,
                config.DraftMaxGapM,
                config.DraftMaxLateralOffsetM,
                config.DraftSingleWheelMax);
        }

        /// <summary>Starts a combination for a rider on a time-trial bike (<paramref name="timeTrialBike"/>: no draft) or any other bike.</summary>
        public DraftAccumulator Begin(bool timeTrialBike)
        {
            return new DraftAccumulator(config, timeTrialBike);
        }

        /// <summary>The combined saving s of all <paramref name="ridersAhead"/>, capped; 0 on a time-trial bike.</summary>
        public double CombinedSaving(ReadOnlySpan<DraftNeighbour> ridersAhead, bool timeTrialBike)
        {
            DraftAccumulator accumulator = Begin(timeTrialBike);
            for (int i = 0; i < ridersAhead.Length; i++)
            {
                accumulator.Add(ridersAhead[i]);
            }

            return accumulator.Saving;
        }

        internal static double WheelSaving(
            double gapM,
            double lateralOffsetM,
            double minGapM,
            double maxGapM,
            double maxLateralOffsetM,
            double singleWheelMax)
        {
            if (!(gapM >= minGapM && gapM <= maxGapM) || !(Math.Abs(lateralOffsetM) <= maxLateralOffsetM))
            {
                return 0.0;
            }

            double share = 1.0 - ((gapM - minGapM) / (maxGapM - minGapM));
            return singleWheelMax * Math.Max(0.0, Math.Min(1.0, share));
        }
    }
}
