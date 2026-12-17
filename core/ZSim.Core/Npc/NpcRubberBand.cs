#nullable enable
using System;

namespace ZSim.Core.Npc
{
    /// <summary>
    /// A pacer's rubber band (<c>rubberBand</c>): when enabled the pacer eases off or pushes to
    /// keep the player within <see cref="MaxGapM"/> metres. The default value is disabled.
    /// </summary>
    public readonly struct NpcRubberBand : IEquatable<NpcRubberBand>
    {
        public NpcRubberBand(bool enabled, double maxGapM)
        {
            if (enabled && !(maxGapM > 0.0 && maxGapM <= 1000.0))
            {
                throw new ArgumentOutOfRangeException(nameof(maxGapM), maxGapM, "An enabled rubber band needs a gap in (0, 1000] m.");
            }

            Enabled = enabled;
            MaxGapM = enabled ? maxGapM : 0.0;
        }

        public static NpcRubberBand Disabled
        {
            get { return default; }
        }

        public bool Enabled { get; }

        /// <summary>Largest distance, ahead or behind, the pacer lets the player get; 0 when disabled.</summary>
        public double MaxGapM { get; }

        public static NpcRubberBand WithMaxGap(double maxGapM)
        {
            return new NpcRubberBand(true, maxGapM);
        }

        public static bool operator ==(NpcRubberBand left, NpcRubberBand right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(NpcRubberBand left, NpcRubberBand right)
        {
            return !left.Equals(right);
        }

        public bool Equals(NpcRubberBand other)
        {
            return Enabled == other.Enabled && MaxGapM.Equals(other.MaxGapM);
        }

        public override bool Equals(object? obj)
        {
            return obj is NpcRubberBand other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Enabled, MaxGapM);
        }
    }
}
