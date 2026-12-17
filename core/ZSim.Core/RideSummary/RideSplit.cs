#nullable enable
namespace ZSim.Core.RideSummary
{
    /// <summary>A contiguous range of the ride's samples: a lap or a segment.</summary>
    public readonly struct RideSplit
    {
        public RideSplit(int startIndex, int count, RideSplitKind kind, string? name = null, string? id = null)
        {
            StartIndex = startIndex;
            Count = count;
            Kind = kind;
            Name = name;
            Id = id;
        }

        /// <summary>Index of the first sample of the range in the ride's samples.</summary>
        public int StartIndex { get; }

        /// <summary>Number of samples (seconds) in the range.</summary>
        public int Count { get; }

        public RideSplitKind Kind { get; }

        /// <summary>The label given to the interval or segment; null for plain laps.</summary>
        public string? Name { get; }

        /// <summary>The segment's identifier; null for laps that are not segments.</summary>
        public string? Id { get; }
    }
}
