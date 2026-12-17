#nullable enable
namespace ZSim.Core.Trainer
{
    /// <summary>
    /// The ERG "spiral of death" guard: when the cadence stays below 45 rpm for 5 s while a
    /// target is active, the target drops by 30 %; it comes back once the cadence has stayed at or above 45 rpm for
    /// 5 s. One reduction, not a cascade. Time comes from the caller's clock; a missing cadence counts as low.
    /// </summary>
    internal sealed class ErgCadenceGuard
    {
        private const double TimeEpsilonS = 1e-6;

        private readonly TrainerPolicyConfig config;
        private bool engaged;
        private double lowSinceS = double.NaN;
        private double recoveredSinceS = double.NaN;

        public ErgCadenceGuard(TrainerPolicyConfig config, bool enabled)
        {
            this.config = config;
            Enabled = enabled;
        }

        public bool Enabled { get; set; }

        public bool Engaged
        {
            get { return engaged; }
        }

        /// <summary>The multiplier to apply to the target now: 0.7 while engaged, otherwise 1.</summary>
        public double TargetFactor
        {
            get { return engaged ? config.ErgGuardTargetFactor : 1.0; }
        }

        public void Update(double nowS, double cadenceRpm, bool targetActive)
        {
            if (!Enabled || !targetActive)
            {
                Reset();
                return;
            }

            bool low = !(cadenceRpm >= config.ErgGuardCadenceRpm);
            if (!engaged)
            {
                recoveredSinceS = double.NaN;
                if (!low)
                {
                    lowSinceS = double.NaN;
                    return;
                }

                if (double.IsNaN(lowSinceS))
                {
                    lowSinceS = nowS;
                }

                if (nowS - lowSinceS >= config.ErgGuardLowCadenceS - TimeEpsilonS)
                {
                    engaged = true;
                    lowSinceS = double.NaN;
                }

                return;
            }

            lowSinceS = double.NaN;
            if (low)
            {
                recoveredSinceS = double.NaN;
                return;
            }

            if (double.IsNaN(recoveredSinceS))
            {
                recoveredSinceS = nowS;
            }

            if (nowS - recoveredSinceS >= config.ErgGuardRecoveryS - TimeEpsilonS)
            {
                engaged = false;
                recoveredSinceS = double.NaN;
            }
        }

        public void Reset()
        {
            engaged = false;
            lowSinceS = double.NaN;
            recoveredSinceS = double.NaN;
        }
    }
}
