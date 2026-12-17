#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Trainer
{
    /// <summary>
    /// The constants of the trainer send policy and the defaults of its user settings, as a
    /// plain serialisable object with public fields (same pattern as Physics.RidePhysicsConfig). Mutable:
    /// <see cref="Default"/> returns a new instance on every call; call <see cref="Validate"/> after editing one.
    /// </summary>
    [Serializable]
    public sealed class TrainerPolicyConfig
    {
        /// <summary>SIM: send when the grade sent changes by at least this much, %.</summary>
        public double GradeChangeThresholdPercent = 0.1;

        /// <summary>SIM: send when the wind sent changes by at least this much, m/s.</summary>
        public double WindChangeThresholdMps = 0.3;

        /// <summary>No more than this many commands per second, of any kind (5 Hz: at least 200 ms apart).</summary>
        public double MaxCommandRateHz = 5.0;

        /// <summary>SIM: re-send at least this often even when nothing changed (keep-alive), s.</summary>
        public double KeepAlivePeriodS = 1.0;

        /// <summary>SIM: the wind sent (environment plus draft feel) is clamped to +- this value, m/s.</summary>
        public double WindClampMps = 10.0;

        /// <summary>Default trainer difficulty, % of the grade sent (100 % on virtual-gear bikes).</summary>
        public double DefaultDifficultyPercent = 100.0;

        /// <summary>Default grade lookahead t_la, s (feature flag GradeLookaheadSeconds).</summary>
        public double DefaultLookaheadS = 0.3;

        /// <summary>Largest settable lookahead, s.</summary>
        public double MaxLookaheadS = 1.0;

        /// <summary>Default of the DraftFeel feature flag: the draft is felt on the bike as a tail wind.</summary>
        public bool DefaultDraftFeel = true;

        /// <summary>Default of the ERG spiral-of-death guard (the app switches it off for advanced riders).</summary>
        public bool DefaultErgGuardEnabled = true;

        /// <summary>ERG guard: cadence below this value counts as struggling, rpm.</summary>
        public double ErgGuardCadenceRpm = 45.0;

        /// <summary>ERG guard: struggling this long engages the guard, s.</summary>
        public double ErgGuardLowCadenceS = 5.0;

        /// <summary>ERG guard: target multiplier while engaged (a 30 % reduction).</summary>
        public double ErgGuardTargetFactor = 0.7;

        /// <summary>ERG guard: cadence at or above the threshold this long releases the guard, s.</summary>
        public double ErgGuardRecoveryS = 5.0;

        /// <summary>Air density used when an input carries none (sea level, standard atmosphere), kg/m3.</summary>
        public double FallbackAirDensityKgM3 = 1.225;

        /// <summary>A new instance with the values; a fresh object on every call.</summary>
        public static TrainerPolicyConfig Default
        {
            get { return new TrainerPolicyConfig(); }
        }

        /// <summary>A field-by-field copy.</summary>
        public TrainerPolicyConfig Clone()
        {
            return (TrainerPolicyConfig)MemberwiseClone();
        }

        /// <summary>Shortest interval between two commands, s (1 / <see cref="MaxCommandRateHz"/>).</summary>
        public double MinCommandIntervalS()
        {
            return 1.0 / MaxCommandRateHz;
        }

        /// <summary>Throws <see cref="InvalidOperationException"/> naming the first field the policy cannot use.</summary>
        public void Validate()
        {
            NonNegative(GradeChangeThresholdPercent, nameof(GradeChangeThresholdPercent));
            NonNegative(WindChangeThresholdMps, nameof(WindChangeThresholdMps));
            Positive(MaxCommandRateHz, nameof(MaxCommandRateHz));
            Positive(KeepAlivePeriodS, nameof(KeepAlivePeriodS));
            if (KeepAlivePeriodS < MinCommandIntervalS())
            {
                throw Invalid(nameof(KeepAlivePeriodS), KeepAlivePeriodS, "must not be shorter than 1 / MaxCommandRateHz");
            }

            Positive(WindClampMps, nameof(WindClampMps));
            NonNegative(DefaultDifficultyPercent, nameof(DefaultDifficultyPercent));
            if (DefaultDifficultyPercent > 100.0)
            {
                throw Invalid(nameof(DefaultDifficultyPercent), DefaultDifficultyPercent, "must not exceed 100");
            }

            NonNegative(MaxLookaheadS, nameof(MaxLookaheadS));
            NonNegative(DefaultLookaheadS, nameof(DefaultLookaheadS));
            if (DefaultLookaheadS > MaxLookaheadS)
            {
                throw Invalid(nameof(DefaultLookaheadS), DefaultLookaheadS, "must not exceed MaxLookaheadS");
            }

            NonNegative(ErgGuardCadenceRpm, nameof(ErgGuardCadenceRpm));
            NonNegative(ErgGuardLowCadenceS, nameof(ErgGuardLowCadenceS));
            Positive(ErgGuardTargetFactor, nameof(ErgGuardTargetFactor));
            if (ErgGuardTargetFactor > 1.0)
            {
                throw Invalid(nameof(ErgGuardTargetFactor), ErgGuardTargetFactor, "must not exceed 1");
            }

            NonNegative(ErgGuardRecoveryS, nameof(ErgGuardRecoveryS));
            Positive(FallbackAirDensityKgM3, nameof(FallbackAirDensityKgM3));
        }

        private static void NonNegative(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0.0)
            {
                throw Invalid(name, value, "must be a finite, non-negative number");
            }
        }

        private static void Positive(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0.0)
            {
                throw Invalid(name, value, "must be a finite number greater than zero");
            }
        }

        private static InvalidOperationException Invalid(string name, double value, string rule)
        {
            return new InvalidOperationException(
                "TrainerPolicyConfig." + name + " = " + value.ToString("R", CultureInfo.InvariantCulture) + ": " + rule + ".");
        }
    }
}
