#nullable enable
using System;

namespace ZSim.Core.Demo
{
    /// <summary>A constant effort (the demo default is 180 W).</summary>
    public sealed class SteadyPowerProfile : IVirtualRiderProfile
    {
        public SteadyPowerProfile(double powerW)
        {
            if (!(powerW >= 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(powerW), powerW, "Power cannot be negative.");
            }

            PowerW = powerW;
        }

        public double PowerW { get; }

        public bool IsExact
        {
            get { return false; }
        }

        public double PowerAt(double timeS, double dtS)
        {
            return PowerW;
        }
    }
}
