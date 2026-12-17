#nullable enable
using System;

namespace ZSim.Core.Session
{
    /// <summary>
    /// Smooth one-dimensional value noise in [-1, 1]: a seeded pseudo-random value at every integer coordinate,
    /// joined by smoothstep interpolation, so the curve is continuous with a continuous first derivative.
    /// It is a pure function of (seed, x) with no state: replaying or jumping in time gives the same values,
    /// which keeps NPC power variability and the virtual rider's noise deterministic.
    /// </summary>
    public readonly struct ValueNoise1D
    {
        private const double UnitScale = 1.0 / 9007199254740992.0; // 2^-53

        public ValueNoise1D(ulong seed)
        {
            Seed = seed;
        }

        public ulong Seed { get; }

        /// <summary>The noise at <paramref name="x"/> (one lattice cell per unit of x); 0 for a non-finite x.</summary>
        public double Sample(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x))
            {
                return 0.0;
            }

            double cell = Math.Floor(x);
            long index = (long)cell;
            double t = x - cell;
            double a = Lattice(index);
            double b = Lattice(index + 1);
            double s = t * t * (3.0 - (2.0 * t));
            return a + ((b - a) * s);
        }

        private double Lattice(long index)
        {
            ulong state = Seed ^ ((ulong)index * 0xD1B54A32D192ED03UL);
            ulong bits = XorShiftRandom.SplitMix64(ref state);
            return ((bits >> 11) * UnitScale * 2.0) - 1.0;
        }
    }
}
