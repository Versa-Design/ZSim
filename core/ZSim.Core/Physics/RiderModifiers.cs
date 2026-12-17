#nullable enable
using System;

namespace ZSim.Core.Physics
{
    /// <summary>
    /// Temporary changes to one rider's physics (the boosts of the local split screen):
    /// applied by <see cref="RiderDynamics.SetModifiers"/> and kept until replaced. <c>default</c> and
    /// <see cref="None"/> change nothing, bit for bit.
    /// </summary>
    /// <remarks>
    /// Stored as offsets from the neutral value so that a zeroed struct is neutral: the rider-mass factor scales
    /// the rider only (not the bike, and not the body factor of the CdA), the extra mass is added to the system,
    /// the CdA factor multiplies the CdA before the draft, the draft factor multiplies the saving and the cap bonus
    /// raises the bunch cap, and the bonus speed is added to the rider's speed outside the physics (the Turbo: no
    /// force, no drag, nothing stored once it ends).
    /// </remarks>
    public readonly struct RiderModifiers : IEquatable<RiderModifiers>
    {
        private readonly double riderMassFactorOffset;
        private readonly double cdaFactorOffset;
        private readonly double draftFactorOffset;

        public RiderModifiers(
            double riderMassFactor = 1.0,
            double extraMassKg = 0.0,
            double cdaFactor = 1.0,
            double draftFactor = 1.0,
            double draftCapBonus = 0.0,
            double bonusSpeedMps = 0.0)
        {
            RequireFinite(riderMassFactor, nameof(riderMassFactor));
            RequireFinite(extraMassKg, nameof(extraMassKg));
            RequireFinite(cdaFactor, nameof(cdaFactor));
            RequireFinite(draftFactor, nameof(draftFactor));
            RequireFinite(draftCapBonus, nameof(draftCapBonus));
            RequireFinite(bonusSpeedMps, nameof(bonusSpeedMps));
            if (riderMassFactor <= 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(riderMassFactor), riderMassFactor, "Must be greater than zero.");
            }

            if (cdaFactor <= 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(cdaFactor), cdaFactor, "Must be greater than zero.");
            }

            if (draftFactor < 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(draftFactor), draftFactor, "Must not be negative.");
            }

            if (extraMassKg < 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(extraMassKg), extraMassKg, "Must not be negative.");
            }

            if (draftCapBonus < 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(draftCapBonus), draftCapBonus, "Must not be negative.");
            }

            if (bonusSpeedMps < 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(bonusSpeedMps), bonusSpeedMps, "Must not be negative.");
            }

            riderMassFactorOffset = riderMassFactor - 1.0;
            ExtraMassKg = extraMassKg;
            cdaFactorOffset = cdaFactor - 1.0;
            draftFactorOffset = draftFactor - 1.0;
            DraftCapBonus = draftCapBonus;
            BonusSpeedMps = bonusSpeedMps;
        }

        /// <summary>No change at all.</summary>
        public static RiderModifiers None
        {
            get { return default; }
        }

        /// <summary>Multiplies the rider's own mass (1 = unchanged).</summary>
        public double RiderMassFactor
        {
            get { return 1.0 + riderMassFactorOffset; }
        }

        /// <summary>Mass added to rider and bike, kg.</summary>
        public double ExtraMassKg { get; }

        /// <summary>Multiplies the CdA before the draft (1 = unchanged).</summary>
        public double CdaFactor
        {
            get { return 1.0 + cdaFactorOffset; }
        }

        /// <summary>Multiplies the draft saving (1 = unchanged).</summary>
        public double DraftFactor
        {
            get { return 1.0 + draftFactorOffset; }
        }

        /// <summary>Added to <see cref="RidePhysicsConfig.DraftBunchCap"/> for this rider.</summary>
        public double DraftCapBonus { get; }

        /// <summary>
        /// Added to the rider's speed, m/s: <see cref="RiderDynamics.SpeedMps"/> reports and moves at the physical speed
        /// plus this, while the forces see only the physical speed (<see cref="RiderDynamics.PhysicalSpeedMps"/>).
        /// </summary>
        public double BonusSpeedMps { get; }

        /// <summary>True when nothing is changed.</summary>
        public bool IsNone
        {
            get
            {
                return riderMassFactorOffset == 0.0 && ExtraMassKg == 0.0 && cdaFactorOffset == 0.0
                    && draftFactorOffset == 0.0 && DraftCapBonus == 0.0 && BonusSpeedMps == 0.0;
            }
        }

        public bool Equals(RiderModifiers other)
        {
            return riderMassFactorOffset == other.riderMassFactorOffset
                && ExtraMassKg == other.ExtraMassKg
                && cdaFactorOffset == other.cdaFactorOffset
                && draftFactorOffset == other.draftFactorOffset
                && DraftCapBonus == other.DraftCapBonus
                && BonusSpeedMps == other.BonusSpeedMps;
        }

        public override bool Equals(object? obj)
        {
            return obj is RiderModifiers other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = riderMassFactorOffset.GetHashCode();
                hash = (hash * 397) ^ ExtraMassKg.GetHashCode();
                hash = (hash * 397) ^ cdaFactorOffset.GetHashCode();
                hash = (hash * 397) ^ draftFactorOffset.GetHashCode();
                hash = (hash * 397) ^ DraftCapBonus.GetHashCode();
                hash = (hash * 397) ^ BonusSpeedMps.GetHashCode();
                return hash;
            }
        }

        private static void RequireFinite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(name, value, "Must be a finite number.");
            }
        }
    }
}
