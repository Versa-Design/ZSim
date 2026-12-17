#nullable enable
using System;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// Every number of the boosts: where the gates stand, who gets a boost, which one,
    /// and what each does for how long. Set <see cref="RideSetup.Boosts"/> to an instance to switch them on.
    /// </summary>
    public sealed class BoostConfig
    {
        /// <summary>Kinds a rider can hold, in <see cref="BoostKind"/> order after None.</summary>
        public const int KindCount = 5;

        /// <summary>The first gate stands this far after the start, m (a seeded value between the two).</summary>
        public double FirstGateMinM { get; set; } = 600.0;

        public double FirstGateMaxM { get; set; } = 900.0;

        /// <summary>Distance from one gate to the next, m (a seeded value between the two).</summary>
        public double GateSpacingMinM { get; set; } = 750.0;

        public double GateSpacingMaxM { get; set; } = 1250.0;

        /// <summary>A gate this close before a known finish line gives nothing, m.</summary>
        public double NoPickupBeforeFinishM { get; set; } = 300.0;

        /// <summary>
        /// The chance of a boost by order of arrival at the gate: first, second, third, fourth. Every rider with an empty
        /// slot gets one.
        /// </summary>
        public double[] PickupChance { get; set; } = { 1.0, 1.0, 1.0, 1.0 };

        /// <summary>The gap to the leading human at which the draw weights are fully the "behind" ones, m.</summary>
        public double CatchUpGapM { get; set; } = 300.0;

        /// <summary>Draw weights at the front: Lightweight, Slipstream, DRS, Ballast, Turbo.</summary>
        public double[] WeightsAtFront { get; set; } = { 30.0, 25.0, 20.0, 10.0, 15.0 };

        /// <summary>Draw weights <see cref="CatchUpGapM"/> or more behind: Lightweight, Slipstream, DRS, Ballast, Turbo.</summary>
        public double[] WeightsBehind { get; set; } = { 20.0, 0.0, 30.0, 10.0, 40.0 };

        /// <summary>The Ballast works on a grade of this or steeper (more negative), %.</summary>
        public double BallastGradePercent { get; set; } = -1.5;

        /// <summary>The Ballast is only drawn when such a descent lies within this distance ahead, m.</summary>
        public double BallastLookaheadM { get; set; } = 3000.0;

        /// <summary>Lightweight: the rider's own mass is multiplied by this.</summary>
        public double LightweightRiderMassFactor { get; set; } = 0.70;

        public double LightweightDurationS { get; set; } = 60.0;

        /// <summary>
        /// Lightweight is drawn only on a climb: when the next <see cref="ClimbWindowM"/> average this grade or more from some
        /// point within <see cref="LightweightLookaheadM"/> ahead (the climb under way or starting soon), %.
        /// </summary>
        public double LightweightClimbGradePercent { get; set; } = 3.0;

        /// <summary>How far ahead a climb may start for Lightweight to be drawn, m.</summary>
        public double LightweightLookaheadM { get; set; } = 1000.0;

        /// <summary>The stretch over which a climb's grade is averaged for Lightweight, m.</summary>
        public double ClimbWindowM { get; set; } = 200.0;

        /// <summary>Slipstream: the draft saving is multiplied by this ...</summary>
        public double SlipstreamDraftFactor { get; set; } = 1.5;

        /// <summary>... and the bunch cap is raised by this.</summary>
        public double SlipstreamDraftCapBonus { get; set; } = 0.15;

        public double SlipstreamDurationS { get; set; } = 40.0;

        /// <summary>DRS: the CdA is multiplied by this.</summary>
        public double DrsCdaFactor { get; set; } = 0.60;

        public double DrsDurationS { get; set; } = 30.0;

        /// <summary>DRS is drawn only when the next <see cref="DrsLookaheadM"/> average less than this grade, %.</summary>
        public double DrsMaxGradePercent { get; set; } = 3.0;

        public double DrsLookaheadM { get; set; } = 1000.0;

        /// <summary>Ballast: rider plus bike weigh this many times their mass while on a descent.</summary>
        public double BallastMassFactor { get; set; } = 1.5;

        public double BallastDurationS { get; set; } = 15.0;

        /// <summary>
        /// Turbo: added to the rider's speed, km/h, outside the physics: the same on a climb
        /// as on the flat, and nothing left once it ends.
        /// </summary>
        public double TurboSpeedKmh { get; set; } = 12.0;

        public double TurboDurationS { get; set; } = 12.0;

        /// <summary>The Turbo' speed comes in over this, s ...</summary>
        public double TurboRampInS { get; set; } = 0.5;

        /// <summary>... and goes out over this, s (both inside <see cref="TurboDurationS"/>).</summary>
        public double TurboRampOutS { get; set; } = 1.5;

        /// <summary>
        /// The Turbo' bonus speed with <paramref name="leftS"/> seconds of the boost left, m/s: the full bonus on the
        /// hold, linear ramps at both ends, 0 at the end.
        /// </summary>
        public double TurboBonusMps(double leftS)
        {
            if (!(leftS > 0.0))
            {
                return 0.0;
            }

            double full = TurboSpeedKmh / 3.6;
            double elapsed = TurboDurationS - leftS;
            double scale = 1.0;
            if (TurboRampInS > 0.0 && elapsed < TurboRampInS)
            {
                scale = Math.Max(0.0, elapsed / TurboRampInS);
            }

            if (TurboRampOutS > 0.0 && leftS < TurboRampOutS)
            {
                scale = Math.Min(scale, leftS / TurboRampOutS);
            }

            return full * scale;
        }

        /// <summary>How long <paramref name="kind"/> runs, s.</summary>
        public double DurationS(BoostKind kind)
        {
            switch (kind)
            {
                case BoostKind.Lightweight:
                    return LightweightDurationS;
                case BoostKind.Slipstream:
                    return SlipstreamDurationS;
                case BoostKind.Drs:
                    return DrsDurationS;
                case BoostKind.Ballast:
                    return BallastDurationS;
                case BoostKind.Turbo:
                    return TurboDurationS;
                default:
                    return 0.0;
            }
        }

        public BoostConfig Clone()
        {
            var copy = (BoostConfig)MemberwiseClone();
            copy.PickupChance = (double[])PickupChance.Clone();
            copy.WeightsAtFront = (double[])WeightsAtFront.Clone();
            copy.WeightsBehind = (double[])WeightsBehind.Clone();
            return copy;
        }

        /// <summary>Throws <see cref="InvalidOperationException"/> naming the first value the engine cannot use.</summary>
        public void Validate()
        {
            RequirePositive(FirstGateMinM, nameof(FirstGateMinM));
            RequireAtLeast(FirstGateMaxM, FirstGateMinM, nameof(FirstGateMaxM));
            if (!(GateSpacingMinM >= 100.0) || double.IsInfinity(GateSpacingMinM))
            {
                throw Invalid(nameof(GateSpacingMinM), "must be at least 100 m");
            }

            RequireAtLeast(GateSpacingMaxM, GateSpacingMinM, nameof(GateSpacingMaxM));
            RequireNonNegative(NoPickupBeforeFinishM, nameof(NoPickupBeforeFinishM));
            if (PickupChance == null || PickupChance.Length == 0)
            {
                throw Invalid(nameof(PickupChance), "needs at least one value");
            }

            for (int i = 0; i < PickupChance.Length; i++)
            {
                if (!(PickupChance[i] >= 0.0 && PickupChance[i] <= 1.0))
                {
                    throw Invalid(nameof(PickupChance), "values must lie between 0 and 1");
                }
            }

            RequirePositive(CatchUpGapM, nameof(CatchUpGapM));
            RequireWeights(WeightsAtFront, nameof(WeightsAtFront));
            RequireWeights(WeightsBehind, nameof(WeightsBehind));
            if (!(BallastGradePercent < 0.0) || double.IsInfinity(BallastGradePercent))
            {
                throw Invalid(nameof(BallastGradePercent), "must be a descent (below 0 %)");
            }

            RequireNonNegative(BallastLookaheadM, nameof(BallastLookaheadM));
            if (!(LightweightRiderMassFactor > 0.0 && LightweightRiderMassFactor <= 1.0))
            {
                throw Invalid(nameof(LightweightRiderMassFactor), "must be above 0 and at most 1");
            }

            if (!(SlipstreamDraftFactor >= 1.0) || double.IsInfinity(SlipstreamDraftFactor))
            {
                throw Invalid(nameof(SlipstreamDraftFactor), "must be 1 or more");
            }

            if (!(SlipstreamDraftCapBonus >= 0.0 && SlipstreamDraftCapBonus <= 0.4))
            {
                throw Invalid(nameof(SlipstreamDraftCapBonus), "must lie between 0 and 0.4");
            }

            if (!(DrsCdaFactor > 0.0 && DrsCdaFactor <= 1.0))
            {
                throw Invalid(nameof(DrsCdaFactor), "must be above 0 and at most 1");
            }

            if (!(BallastMassFactor >= 1.0) || double.IsInfinity(BallastMassFactor))
            {
                throw Invalid(nameof(BallastMassFactor), "must be 1 or more");
            }

            RequireNonNegative(TurboSpeedKmh, nameof(TurboSpeedKmh));
            RequireNonNegative(TurboRampInS, nameof(TurboRampInS));
            RequireNonNegative(TurboRampOutS, nameof(TurboRampOutS));
            if (TurboRampInS + TurboRampOutS > TurboDurationS)
            {
                throw Invalid(nameof(TurboRampOutS), "and TurboRampInS must fit inside TurboDurationS");
            }

            RequireFiniteValue(LightweightClimbGradePercent, nameof(LightweightClimbGradePercent));
            RequireNonNegative(LightweightLookaheadM, nameof(LightweightLookaheadM));
            RequirePositive(ClimbWindowM, nameof(ClimbWindowM));
            RequireFiniteValue(DrsMaxGradePercent, nameof(DrsMaxGradePercent));
            RequirePositive(DrsLookaheadM, nameof(DrsLookaheadM));
            RequirePositive(LightweightDurationS, nameof(LightweightDurationS));
            RequirePositive(SlipstreamDurationS, nameof(SlipstreamDurationS));
            RequirePositive(DrsDurationS, nameof(DrsDurationS));
            RequirePositive(BallastDurationS, nameof(BallastDurationS));
            RequirePositive(TurboDurationS, nameof(TurboDurationS));
        }

        private static void RequireWeights(double[]? weights, string name)
        {
            if (weights == null || weights.Length != KindCount)
            {
                throw Invalid(name, "needs " + KindCount + " values (Lightweight, Slipstream, DRS, Ballast, Turbo)");
            }

            double sum = 0.0;
            for (int i = 0; i < weights.Length; i++)
            {
                if (!(weights[i] >= 0.0) || double.IsInfinity(weights[i]))
                {
                    throw Invalid(name, "values must be finite and not negative");
                }

                sum += weights[i];
            }

            if (!(sum > 0.0))
            {
                throw Invalid(name, "needs at least one weight above 0");
            }
        }

        private static void RequirePositive(double value, string name)
        {
            if (!(value > 0.0) || double.IsInfinity(value))
            {
                throw Invalid(name, "must be a finite number above 0");
            }
        }

        private static void RequireFiniteValue(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw Invalid(name, "must be a finite number");
            }
        }

        private static void RequireNonNegative(double value, string name)
        {
            if (!(value >= 0.0) || double.IsInfinity(value))
            {
                throw Invalid(name, "must be a finite number of 0 or more");
            }
        }

        private static void RequireAtLeast(double value, double min, string name)
        {
            if (!(value >= min) || double.IsInfinity(value))
            {
                throw Invalid(name, "must be a finite number not below its minimum");
            }
        }

        private static InvalidOperationException Invalid(string name, string problem)
        {
            return new InvalidOperationException("BoostConfig." + name + " " + problem + ".");
        }
    }
}
