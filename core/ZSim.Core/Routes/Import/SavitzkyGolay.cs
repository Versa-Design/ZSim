#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Routes.Import
{
    /// <summary>
    /// Savitzky-Golay smoothing with the classic 11-point window (quadratic or cubic least-squares fit, which share the
    /// same smoothing weights: -36, 9, 44, 69, 84, 89, 84, 69, 44, 9, -36, divided by 429). It smooths
    /// elevation profiles. Chosen over a centred moving average because it follows a steady climb
    /// and its breaks in gradient (the foot of a ramp, a summit) with far less rounding-off while still removing the
    /// metre-scale noise of GPS elevation: on a 5 m grid the window is 55 m.
    /// </summary>
    /// <remarks>
    /// The input must be evenly spaced. The ends use an odd reflection about the first and last value
    /// (y[-k] = 2 y[0] - y[k]), which keeps a linear trend exact up to the very last point and leaves the end values
    /// unchanged, so the total climb of a monotonic profile is preserved. Inputs shorter than 11 points are returned unchanged.
    /// </remarks>
    public static class SavitzkyGolay
    {
        /// <summary>Number of points in the smoothing window.</summary>
        public const int WindowSize = 11;

        private const int HalfWindow = 5;
        private const double Normaliser = 429.0;

        private static readonly double[] Weights = { -36.0, 9.0, 44.0, 69.0, 84.0, 89.0, 84.0, 69.0, 44.0, 9.0, -36.0 };

        public static double[] Smooth(IReadOnlyList<double> values)
        {
            if (values == null)
            {
                throw new ArgumentNullException(nameof(values));
            }

            int n = values.Count;
            var result = new double[n];
            if (n < WindowSize)
            {
                for (int i = 0; i < n; i++)
                {
                    result[i] = values[i];
                }

                return result;
            }

            for (int i = 0; i < n; i++)
            {
                double sum = 0.0;
                for (int k = -HalfWindow; k <= HalfWindow; k++)
                {
                    int index = i + k;
                    double value;
                    if (index < 0)
                    {
                        value = (2.0 * values[0]) - values[-index];
                    }
                    else if (index >= n)
                    {
                        value = (2.0 * values[n - 1]) - values[(2 * (n - 1)) - index];
                    }
                    else
                    {
                        value = values[index];
                    }

                    sum += Weights[k + HalfWindow] * value;
                }

                result[i] = sum / Normaliser;
            }

            return result;
        }
    }
}
