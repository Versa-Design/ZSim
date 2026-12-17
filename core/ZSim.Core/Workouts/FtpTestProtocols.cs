#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Workouts
{
    /// <summary>The outcome of analysing a recording for an FTP test.</summary>
    public readonly struct FtpTestResult
    {
        internal FtpTestResult(FtpTestKind kind, bool isValid, double ftpW, double bestAveragePowerW, double windowStartS, double windowDurationS, double factor)
        {
            Kind = kind;
            IsValid = isValid;
            FtpW = ftpW;
            BestAveragePowerW = bestAveragePowerW;
            WindowStartS = windowStartS;
            WindowDurationS = windowDurationS;
            Factor = factor;
        }

        public FtpTestKind Kind { get; }

        /// <summary>False when the recording is shorter than the test window; the other numbers are then 0.</summary>
        public bool IsValid { get; }

        /// <summary>The FTP estimate in watts, unrounded: <see cref="Factor"/> times <see cref="BestAveragePowerW"/>.</summary>
        public double FtpW { get; }

        /// <summary>The FTP estimate rounded to a whole number of watts, the figure to show and store.</summary>
        public int RoundedFtpW
        {
            get { return (int)Math.Round(FtpW, MidpointRounding.AwayFromZero); }
        }

        /// <summary>The best average power over the test window in the recording, in watts.</summary>
        public double BestAveragePowerW { get; }

        /// <summary>Where the best window starts on the recording's clock, in seconds.</summary>
        public double WindowStartS { get; }

        /// <summary>The length of the test window in seconds (1200 for the 20-minute test, 60 for the ramp test).</summary>
        public double WindowDurationS { get; }

        /// <summary>The factor applied to the best average power (0.95 or 0.75).</summary>
        public double Factor { get; }
    }

    /// <summary>
    /// The FTP test protocols. Both reduce a power recording to its best average over a window and scale it:
    /// the 20-minute test takes 95 % of the best 20-minute average power; the ramp test (+20 W every minute from 100 W) takes 75 % of
    /// the best 1-minute average power. The best window is searched over the whole recording, so the rider's warm-up and the
    /// opening efforts of the test do not need to be cut out first.
    /// </summary>
    public static class FtpTestProtocols
    {
        public const double TwentyMinuteWindowS = 20.0 * 60.0;
        public const double TwentyMinuteFactor = 0.95;

        public const double RampWindowS = 60.0;
        public const double RampFactor = 0.75;

        /// <summary>Power of the first step of the ramp test, in watts.</summary>
        public const double RampStartW = 100.0;

        /// <summary>Power added at every step of the ramp test, in watts.</summary>
        public const double RampStepW = 20.0;

        /// <summary>Length of a step of the ramp test, in seconds.</summary>
        public const double RampStepS = 60.0;

        /// <summary>The target of step <paramref name="stepIndex"/> (0 is the first minute) of the ramp test, in watts: 100, 120, 140 ...</summary>
        public static double RampStepTargetW(int stepIndex)
        {
            if (stepIndex < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(stepIndex));
            }

            return RampStartW + (RampStepW * stepIndex);
        }

        /// <summary>The ramp test target at a time since the first step, in watts (100 W for the first minute, 120 W for the second ...).</summary>
        public static double RampTargetAtW(double secondsSinceFirstStep)
        {
            double t = double.IsNaN(secondsSinceFirstStep) || secondsSinceFirstStep < 0.0 ? 0.0 : secondsSinceFirstStep;
            return RampStepTargetW((int)Math.Floor(t / RampStepS));
        }

        /// <summary>
        /// The 20-minute test: FTP = 0.95 x the best 20-minute average power of the recording.
        /// </summary>
        /// <param name="powerW">Power samples in watts, evenly spaced.</param>
        /// <param name="sampleIntervalS">Seconds between samples (1 for the 1 Hz recorder).</param>
        public static FtpTestResult AnalyzeTwentyMinute(IReadOnlyList<double> powerW, double sampleIntervalS = 1.0)
        {
            return Analyze(FtpTestKind.TwentyMinute, powerW, sampleIntervalS, TwentyMinuteWindowS, TwentyMinuteFactor);
        }

        /// <summary>
        /// The ramp test: FTP = 0.75 x the best 1-minute average power of the recording.
        /// </summary>
        /// <param name="powerW">Power samples in watts, evenly spaced.</param>
        /// <param name="sampleIntervalS">Seconds between samples (1 for the 1 Hz recorder).</param>
        /// <summary>The window of one effort of the 8-minute test, s.</summary>
        public const double EightMinuteWindowS = 8.0 * 60.0;

        /// <summary>FTP = this x the average of the two 8-minute efforts.</summary>
        public const double EightMinuteFactor = 0.90;

        /// <summary>
        /// The 8-minute test: the two best 8-minute average powers that do not overlap, averaged, x 0.90. The result's window is
        /// the first of the two efforts and its best average power the average of both. Invalid when the recording cannot hold two
        /// 8-minute windows side by side.
        /// </summary>
        public static FtpTestResult AnalyzeEightMinute(IReadOnlyList<double> powerW, double sampleIntervalS = 1.0)
        {
            if (powerW == null)
            {
                throw new ArgumentNullException(nameof(powerW));
            }

            if (!(sampleIntervalS > 0.0) || double.IsInfinity(sampleIntervalS))
            {
                throw new ArgumentOutOfRangeException(nameof(sampleIntervalS), "The sample interval must be a positive number of seconds.");
            }

            int window = Math.Max(1, (int)Math.Round(EightMinuteWindowS / sampleIntervalS));
            int starts = powerW.Count - window + 1;
            if (starts < window + 1)
            {
                return new FtpTestResult(FtpTestKind.EightMinute, false, 0.0, 0.0, 0.0, EightMinuteWindowS, EightMinuteFactor);
            }

            // Window sums for every start, then the best pair a full window apart: the best earlier window seen so far plus this one.
            var sums = new double[starts];
            double sum = 0.0;
            for (int i = 0; i < window; i++)
            {
                sum += Sample(powerW[i]);
            }

            sums[0] = sum;
            for (int start = 1; start < starts; start++)
            {
                sum += Sample(powerW[start + window - 1]) - Sample(powerW[start - 1]);
                sums[start] = sum;
            }

            double bestPair = double.NegativeInfinity;
            int firstOfPair = 0;
            int bestEarlier = 0;
            for (int second = window; second < starts; second++)
            {
                int candidate = second - window;
                if (sums[candidate] > sums[bestEarlier])
                {
                    bestEarlier = candidate;
                }

                double pair = sums[bestEarlier] + sums[second];
                if (pair > bestPair)
                {
                    bestPair = pair;
                    firstOfPair = bestEarlier;
                }
            }

            double average = bestPair / (2.0 * window);
            return new FtpTestResult(FtpTestKind.EightMinute, true, EightMinuteFactor * average, average, firstOfPair * sampleIntervalS, EightMinuteWindowS, EightMinuteFactor);
        }

        public static FtpTestResult AnalyzeRamp(IReadOnlyList<double> powerW, double sampleIntervalS = 1.0)
        {
            return Analyze(FtpTestKind.Ramp, powerW, sampleIntervalS, RampWindowS, RampFactor);
        }

        /// <summary>Analyses a recording with the protocol of <paramref name="kind"/> (<see cref="FtpTestKind.None"/> is an error).</summary>
        public static FtpTestResult Analyze(FtpTestKind kind, IReadOnlyList<double> powerW, double sampleIntervalS = 1.0)
        {
            switch (kind)
            {
                case FtpTestKind.TwentyMinute:
                    return AnalyzeTwentyMinute(powerW, sampleIntervalS);
                case FtpTestKind.Ramp:
                    return AnalyzeRamp(powerW, sampleIntervalS);
                case FtpTestKind.EightMinute:
                    return AnalyzeEightMinute(powerW, sampleIntervalS);
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, "Choose a test protocol.");
            }
        }

        /// <summary>
        /// The highest average power over any window of <paramref name="windowS"/> seconds in an evenly spaced recording (a sliding window,
        /// computed in one pass). False when the recording is shorter than the window.
        /// </summary>
        /// <param name="averageW">The best average in watts.</param>
        /// <param name="startS">The time at which the best window starts, in seconds.</param>
        public static bool TryBestAverage(IReadOnlyList<double> powerW, double sampleIntervalS, double windowS, out double averageW, out double startS)
        {
            if (powerW == null)
            {
                throw new ArgumentNullException(nameof(powerW));
            }

            if (!(sampleIntervalS > 0.0) || double.IsInfinity(sampleIntervalS))
            {
                throw new ArgumentOutOfRangeException(nameof(sampleIntervalS), "The sample interval must be a positive number of seconds.");
            }

            if (!(windowS > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(windowS), "The window must be a positive number of seconds.");
            }

            int window = Math.Max(1, (int)Math.Round(windowS / sampleIntervalS));
            averageW = 0.0;
            startS = 0.0;
            if (powerW.Count < window)
            {
                return false;
            }

            double sum = 0.0;
            for (int i = 0; i < window; i++)
            {
                sum += Sample(powerW[i]);
            }

            double best = sum;
            int bestStart = 0;
            for (int start = 1; start + window <= powerW.Count; start++)
            {
                sum += Sample(powerW[start + window - 1]) - Sample(powerW[start - 1]);
                if (sum > best)
                {
                    best = sum;
                    bestStart = start;
                }
            }

            averageW = best / window;
            startS = bestStart * sampleIntervalS;
            return true;
        }

        private static FtpTestResult Analyze(FtpTestKind kind, IReadOnlyList<double> powerW, double sampleIntervalS, double windowS, double factor)
        {
            if (!TryBestAverage(powerW, sampleIntervalS, windowS, out double average, out double start))
            {
                return new FtpTestResult(kind, false, 0.0, 0.0, 0.0, windowS, factor);
            }

            return new FtpTestResult(kind, true, factor * average, average, start, windowS, factor);
        }

        /// <summary>A missing or negative reading counts as 0 W.</summary>
        private static double Sample(double powerW)
        {
            return double.IsNaN(powerW) || powerW < 0.0 ? 0.0 : powerW;
        }
    }
}
