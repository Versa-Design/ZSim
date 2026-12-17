#nullable enable
namespace ZSim.Core.RideSummary
{
    /// <summary>The highest average power over a window of consecutive seconds (a "best effort" or mean-maximal power point).</summary>
    public readonly struct BestEffort
    {
        public BestEffort(int windowSeconds, double averagePowerW, int startOffsetS)
        {
            WindowSeconds = windowSeconds;
            AveragePowerW = averagePowerW;
            StartOffsetS = startOffsetS;
        }

        /// <summary>Length of the window in seconds (5, 60, 300 or 1200 for the standard efforts).</summary>
        public int WindowSeconds { get; }

        public double AveragePowerW { get; }

        /// <summary>
        /// Seconds from the start of the analysed range to the first second of the window: the index of its first
        /// sample, which at 1 Hz without gaps is the same thing. The earliest window wins a tie.
        /// </summary>
        public int StartOffsetS { get; }
    }
}
