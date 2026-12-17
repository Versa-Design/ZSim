#nullable enable
using System;

namespace ZSim.Core.Demo
{
    /// <summary>
    /// On/off intervals: <see cref="OnPowerW"/> for <see cref="OnDurationS"/>, then <see cref="OffPowerW"/> for
    /// <see cref="OffDurationS"/>, starting with an on phase at time 0; after <see cref="Repeats"/> cycles (0 = forever)
    /// the rider stays at the off power.
    /// </summary>
    public sealed class IntervalsProfile : IVirtualRiderProfile
    {
        public IntervalsProfile(double onPowerW, double onDurationS, double offPowerW, double offDurationS, int repeats = 0)
        {
            if (!(onPowerW >= 0.0) || !(offPowerW >= 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(onPowerW), "Powers cannot be negative.");
            }

            if (!(onDurationS > 0.0) || !(offDurationS >= 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(onDurationS), "The on phase must last; the off phase cannot be negative.");
            }

            if (repeats < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(repeats), repeats, "Repeats cannot be negative.");
            }

            OnPowerW = onPowerW;
            OnDurationS = onDurationS;
            OffPowerW = offPowerW;
            OffDurationS = offDurationS;
            Repeats = repeats;
        }

        public double OnPowerW { get; }

        public double OnDurationS { get; }

        public double OffPowerW { get; }

        public double OffDurationS { get; }

        public int Repeats { get; }

        public bool IsExact
        {
            get { return false; }
        }

        public double PowerAt(double timeS, double dtS)
        {
            if (timeS < 0.0)
            {
                return OffPowerW;
            }

            double cycle = OnDurationS + OffDurationS;
            double index = Math.Floor(timeS / cycle);
            if (Repeats > 0 && index >= Repeats)
            {
                return OffPowerW;
            }

            double phase = timeS - (index * cycle);
            return phase < OnDurationS ? OnPowerW : OffPowerW;
        }
    }
}
