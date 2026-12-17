#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.RideSummary
{
    /// <summary>
    /// Power-based training metrics over a 1 Hz power series (one sample is one second). Normalised power, intensity factor
    /// and training stress score follow Coggan's definitions as used by TrainingPeaks and WKO.
    /// </summary>
    public static class PowerMetrics
    {
        /// <summary>Length of the rolling average that normalised power is built on, in seconds.</summary>
        public const int NormalizedPowerWindowSeconds = 30;

        /// <summary>The best efforts the ride summary reports: 5 s, 1 min, 5 min and 20 min.</summary>
        public static IReadOnlyList<int> StandardBestEffortWindows { get; } = new[] { 5, 60, 300, 1200 };

        /// <summary>The windows of the summary's power curve: 1 s to 60 min, those no longer than the ride.</summary>
        public static IReadOnlyList<int> PowerCurveWindows { get; } = new[] { 1, 5, 15, 30, 60, 120, 300, 600, 1200, 1800, 3600 };

        /// <summary>Arithmetic mean of the power, including the zeros of coasting; 0 for an empty series.</summary>
        public static double AveragePower(ReadOnlySpan<int> powerW)
        {
            if (powerW.Length == 0)
            {
                return 0;
            }

            return (double)Sum(powerW) / powerW.Length;
        }

        /// <summary>Work in kilojoules: the sum of watts times one second per sample.</summary>
        public static double WorkKilojoules(ReadOnlySpan<int> powerW)
        {
            return Sum(powerW) / 1000.0;
        }

        /// <summary>
        /// Normalised power: the 30 s rolling average of power, each value raised to the fourth power, averaged over the
        /// ride, and the fourth root of that mean. The first rolling value is the mean of the first 30 samples (windows
        /// that are not full are not used). A series shorter than 30 s has no rolling average and returns its plain
        /// average. The fourth root is taken as two square roots, which are correctly rounded on every platform.
        /// </summary>
        public static double NormalizedPower(ReadOnlySpan<int> powerW)
        {
            int n = powerW.Length;
            if (n == 0)
            {
                return 0;
            }

            if (n < NormalizedPowerWindowSeconds)
            {
                return AveragePower(powerW);
            }

            long windowSum = 0;
            for (int i = 0; i < NormalizedPowerWindowSeconds; i++)
            {
                windowSum += powerW[i];
            }

            double sumOfFourthPowers = 0;
            int windows = 0;
            for (int i = NormalizedPowerWindowSeconds - 1; i < n; i++)
            {
                if (i >= NormalizedPowerWindowSeconds)
                {
                    windowSum += powerW[i] - powerW[i - NormalizedPowerWindowSeconds];
                }

                double mean = (double)windowSum / NormalizedPowerWindowSeconds;
                double square = mean * mean;
                sumOfFourthPowers += square * square;
                windows++;
            }

            return Math.Sqrt(Math.Sqrt(sumOfFourthPowers / windows));
        }

        /// <summary>Intensity factor: normalised power divided by FTP.</summary>
        public static double IntensityFactor(double normalizedPowerW, double ftpW)
        {
            RequireFtp(ftpW);
            return normalizedPowerW / ftpW;
        }

        /// <summary>
        /// Training stress score: (seconds x NP x IF) / (FTP x 3600) x 100. One hour at FTP scores 100.
        /// </summary>
        public static double TrainingStressScore(double seconds, double normalizedPowerW, double ftpW)
        {
            RequireFtp(ftpW);
            double intensityFactor = normalizedPowerW / ftpW;
            return (seconds * normalizedPowerW * intensityFactor) / (ftpW * 3600.0) * 100.0;
        }

        /// <summary>
        /// The best average power over <paramref name="windowSeconds"/> consecutive samples, found with a sliding sum.
        /// Null when the series is shorter than the window.
        /// </summary>
        public static BestEffort? FindBestEffort(ReadOnlySpan<int> powerW, int windowSeconds)
        {
            if (windowSeconds <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(windowSeconds), windowSeconds, "The window must be at least one second.");
            }

            int n = powerW.Length;
            if (n < windowSeconds)
            {
                return null;
            }

            long windowSum = 0;
            for (int i = 0; i < windowSeconds; i++)
            {
                windowSum += powerW[i];
            }

            long best = windowSum;
            int bestStart = 0;
            for (int start = 1; start + windowSeconds <= n; start++)
            {
                windowSum += powerW[start + windowSeconds - 1] - powerW[start - 1];
                if (windowSum > best)
                {
                    best = windowSum;
                    bestStart = start;
                }
            }

            return new BestEffort(windowSeconds, (double)best / windowSeconds, bestStart);
        }

        private static long Sum(ReadOnlySpan<int> powerW)
        {
            long sum = 0;
            for (int i = 0; i < powerW.Length; i++)
            {
                sum += powerW[i];
            }

            return sum;
        }

        private static void RequireFtp(double ftpW)
        {
            if (!(ftpW > 0))
            {
                throw new ArgumentOutOfRangeException(nameof(ftpW), ftpW, "FTP must be positive.");
            }
        }
    }
}
