#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Npc
{
    /// <summary>
    /// W'-balance fatigue model in the differential form of Skiba et al. (2015), the bound on every NPC effort above
    /// critical power. With CP the critical power (the FTP here) and W' the capacity:
    /// <code>
    /// P &gt; CP:  dW'bal/dt = -(P - CP)
    /// P &lt; CP:  dW'bal/dt = (W' - W'bal) (CP - P) / W'  x  RecoveryScale
    /// </code>
    /// The recovery is an exponential approach to W' with time constant tau = W' / ((CP - P) x RecoveryScale), so the
    /// further below CP, the faster the recovery; <see cref="RecoveryScale"/> (0, 1] slows it for riders with less
    /// fatigue resistance (1 is Skiba's form). Each step is integrated exactly for a power held constant over it.
    /// The balance stays in [0, W']: depletion stops at 0.
    /// </summary>
    /// <remarks>
    /// Because the recovery never exceeds (CP - P) dt, the work above CP over any ride of duration T is at most
    /// W' - W'bal(T): an NPC that keeps W'bal &gt;= 0 never averages more than CP + W'/T, which is what the fatigue
    /// tests check.
    /// </remarks>
    public sealed class WPrimeBalance
    {
        public WPrimeBalance(double criticalPowerW, double capacityJ, double recoveryScale = 1.0)
        {
            if (!(criticalPowerW > 0.0) || double.IsInfinity(criticalPowerW))
            {
                throw new ArgumentOutOfRangeException(nameof(criticalPowerW), criticalPowerW, "Critical power must be positive.");
            }

            if (!(capacityJ > 0.0) || double.IsInfinity(capacityJ))
            {
                throw new ArgumentOutOfRangeException(nameof(capacityJ), capacityJ, "W' must be positive.");
            }

            if (!(recoveryScale > 0.0 && recoveryScale <= 1.0))
            {
                throw new ArgumentOutOfRangeException(nameof(recoveryScale), recoveryScale, "The recovery scale must be in (0, 1].");
            }

            CriticalPowerW = criticalPowerW;
            CapacityJ = capacityJ;
            RecoveryScale = recoveryScale;
            BalanceJ = capacityJ;
        }

        public double CriticalPowerW { get; }

        /// <summary>W', the full balance, in joules.</summary>
        public double CapacityJ { get; }

        public double RecoveryScale { get; }

        /// <summary>Current balance in joules.</summary>
        public double BalanceJ { get; private set; }

        /// <summary>Balance as a fraction of W'.</summary>
        public double Fraction
        {
            get { return BalanceJ / CapacityJ; }
        }

        /// <summary>Lowest balance reached since construction or the last <see cref="Reset"/>, in joules.</summary>
        public double MinimumBalanceJ { get; private set; } = double.MaxValue;

        /// <summary>
        /// Recovery scale for a fatigue-resistance scalar in [0, 1]: 0.6 + 0.4 x fatigue resistance, so the least
        /// resistant rider recovers at 60 % of Skiba's rate and the most resistant at 100 %.
        /// </summary>
        public static double RecoveryScaleFor(double fatigueResistance)
        {
            return 0.6 + (0.4 * Math.Max(0.0, Math.Min(1.0, fatigueResistance)));
        }

        /// <summary>For an NPC: CP = FTP, W' from the personality, recovery scale from its fatigue resistance.</summary>
        public static WPrimeBalance For(NpcPersonality personality)
        {
            if (personality is null)
            {
                throw new ArgumentNullException(nameof(personality));
            }

            return new WPrimeBalance(personality.CriticalPowerW, personality.WPrimeJ, RecoveryScaleFor(personality.Traits.FatigueResistance));
        }

        /// <summary>The highest power that keeps the balance non-negative over a step of <paramref name="dtS"/> seconds.</summary>
        public double MaxPowerFor(double dtS)
        {
            return dtS > 0.0 ? CriticalPowerW + (BalanceJ / dtS) : double.PositiveInfinity;
        }

        /// <summary>Integrates <paramref name="dtS"/> seconds at <paramref name="powerW"/> watts.</summary>
        public void Update(double powerW, double dtS)
        {
            if (!(dtS > 0.0))
            {
                return;
            }

            if (double.IsNaN(powerW))
            {
                throw new ArgumentOutOfRangeException(nameof(powerW), powerW, "Power must be a number.");
            }

            double balance = BalanceJ;
            if (powerW > CriticalPowerW)
            {
                balance -= (powerW - CriticalPowerW) * dtS;
                if (balance < 0.0)
                {
                    balance = 0.0;
                }
            }
            else
            {
                double rate = (CriticalPowerW - Math.Max(0.0, powerW)) / CapacityJ * RecoveryScale;
                balance = CapacityJ - ((CapacityJ - balance) * Math.Exp(-rate * dtS));
                if (balance > CapacityJ)
                {
                    balance = CapacityJ;
                }
            }

            BalanceJ = balance;
            if (balance < MinimumBalanceJ)
            {
                MinimumBalanceJ = balance;
            }
        }

        /// <summary>Back to a full W'.</summary>
        public void Reset()
        {
            BalanceJ = CapacityJ;
            MinimumBalanceJ = double.MaxValue;
        }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "W'bal {0:0} / {1:0} J ({2:0.0} %), CP {3:0} W", BalanceJ, CapacityJ, Fraction * 100.0, CriticalPowerW);
        }
    }
}
