#nullable enable
using System;

namespace ZSim.Core.Demo
{
    /// <summary>Reproduces an external power source exactly (mirror an NPC, replay a recording): no lag, no noise.</summary>
    public sealed class MirrorProfile : IVirtualRiderProfile
    {
        private readonly Func<double> _source;

        public MirrorProfile(Func<double> source)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
        }

        public bool IsExact
        {
            get { return true; }
        }

        public double PowerAt(double timeS, double dtS)
        {
            double power = _source();
            return power > 0.0 ? power : 0.0;
        }
    }
}
