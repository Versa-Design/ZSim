#nullable enable
namespace ZSim.Core.RideSummary
{
    /// <summary>What started a lap of the ride.</summary>
    public enum RideSplitKind
    {
        /// <summary>The start of the ride, or the end of a segment.</summary>
        Lap = 0,

        /// <summary>A workout interval boundary (a lap marker).</summary>
        Interval = 1,

        /// <summary>The start of a segment.</summary>
        Segment = 2,
    }
}
