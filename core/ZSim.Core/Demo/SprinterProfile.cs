#nullable enable
using System;
using ZSim.Core.Session;

namespace ZSim.Core.Demo
{
    /// <summary>
    /// A base effort broken by random surges: a surge starts with a constant rate (mean gap <see cref="MeanGapS"/>
    /// between surges) and lasts <see cref="SurgeDurationS"/>. Seeded, so the surges replay.
    /// </summary>
    public sealed class SprinterProfile : IVirtualRiderProfile
    {
        private readonly IRandomSource _random;
        private double _surgeEndS = double.NegativeInfinity;

        public SprinterProfile(double basePowerW, double surgePowerW, double meanGapS, double surgeDurationS, IRandomSource random)
        {
            if (!(basePowerW >= 0.0) || !(surgePowerW >= 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(basePowerW), "Powers cannot be negative.");
            }

            if (!(meanGapS > 0.0) || !(surgeDurationS > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(meanGapS), "The mean gap and the surge duration must be positive.");
            }

            _random = random ?? throw new ArgumentNullException(nameof(random));
            BasePowerW = basePowerW;
            SurgePowerW = surgePowerW;
            MeanGapS = meanGapS;
            SurgeDurationS = surgeDurationS;
        }

        public double BasePowerW { get; }

        public double SurgePowerW { get; }

        public double MeanGapS { get; }

        public double SurgeDurationS { get; }

        /// <summary>Surges started so far.</summary>
        public int SurgeCount { get; private set; }

        public bool IsExact
        {
            get { return false; }
        }

        public double PowerAt(double timeS, double dtS)
        {
            if (timeS < _surgeEndS)
            {
                return SurgePowerW;
            }

            if (dtS > 0.0 && _random.NextDouble() < 1.0 - Math.Exp(-dtS / MeanGapS))
            {
                _surgeEndS = timeS + SurgeDurationS;
                SurgeCount++;
                return SurgePowerW;
            }

            return BasePowerW;
        }
    }
}
