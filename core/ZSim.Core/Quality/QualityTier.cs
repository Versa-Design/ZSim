#nullable enable
namespace ZSim.Core.Quality
{
    /// <summary>The four rendering tiers, lowest first so that stepping down is a decrement.</summary>
    public enum QualityTier
    {
        /// <summary>Old phones, battery saver.</summary>
        Low = 0,

        /// <summary>Mid-range phones.</summary>
        Medium = 1,

        /// <summary>PC with an integrated GPU, recent phones.</summary>
        High = 2,

        /// <summary>PC with a discrete GPU.</summary>
        Ultra = 3,
    }

    public static class QualityTierExtensions
    {
        /// <summary>The next lower tier, or <see cref="QualityTier.Low"/> when there is none (thermal step-down).</summary>
        public static QualityTier StepDown(this QualityTier tier)
        {
            return tier <= QualityTier.Low ? QualityTier.Low : tier - 1;
        }

        /// <summary>The next higher tier, or <see cref="QualityTier.Ultra"/> when there is none.</summary>
        public static QualityTier StepUp(this QualityTier tier)
        {
            return tier >= QualityTier.Ultra ? QualityTier.Ultra : tier + 1;
        }
    }
}
