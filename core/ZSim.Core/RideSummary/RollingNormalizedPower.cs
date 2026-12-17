#nullable enable
using System;

namespace ZSim.Core.RideSummary
{
    /// <summary>
    /// Normalised power kept up to date one second at a time, for a live HUD value.
    /// Same definition as <see cref="PowerMetrics.NormalizedPower"/>: the 30 s rolling mean of a 1 Hz power series,
    /// each value raised to the fourth power, averaged over the ride, and the fourth root of that mean; the plain
    /// average while the series is shorter than one window. A ring buffer and running sums make a reading free.
    /// </summary>
    public sealed class RollingNormalizedPower
    {
        private readonly int[] window = new int[PowerMetrics.NormalizedPowerWindowSeconds];
        private int count;
        private int head;
        private long windowSum;
        private long totalSum;
        private double sumOfFourthPowers;
        private int windows;

        /// <summary>Seconds of power added so far.</summary>
        public int SampleCount => count;

        /// <summary>Normalised power so far: 0 for no samples, the plain average before the first full 30 s window.</summary>
        public double NormalizedPowerW
        {
            get
            {
                if (count == 0)
                {
                    return 0;
                }

                if (windows == 0)
                {
                    return (double)totalSum / count;
                }

                return Math.Sqrt(Math.Sqrt(sumOfFourthPowers / windows));
            }
        }

        /// <summary>Adds one second of power (the mean over that second, in whole watts).</summary>
        public void Add(int powerW)
        {
            int size = window.Length;
            if (count >= size)
            {
                windowSum -= window[head];
            }

            window[head] = powerW;
            head = (head + 1) % size;
            windowSum += powerW;
            totalSum += powerW;
            count++;
            if (count >= size)
            {
                double mean = (double)windowSum / size;
                double square = mean * mean;
                sumOfFourthPowers += square * square;
                windows++;
            }
        }

        /// <summary>Intensity factor so far: normalised power over FTP; 0 without a positive FTP (the HUD shows a dash then).</summary>
        public double IntensityFactor(double ftpW)
        {
            return ftpW > 0 ? NormalizedPowerW / ftpW : 0;
        }

        public void Reset()
        {
            Array.Clear(window, 0, window.Length);
            count = 0;
            head = 0;
            windowSum = 0;
            totalSum = 0;
            sumOfFourthPowers = 0;
            windows = 0;
        }
    }
}
