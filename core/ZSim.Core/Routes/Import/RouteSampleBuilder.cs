#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Routes.Import
{
    /// <summary>The samples produced by <see cref="RouteSampleBuilder.Build"/> and what was done to get them.</summary>
    public sealed class BuiltSamples
    {
        internal BuiltSamples(RouteSample[] samples, double lengthM, double ascentM, int clampedGradeCount)
        {
            Samples = samples;
            LengthM = lengthM;
            AscentM = ascentM;
            ClampedGradeCount = clampedGradeCount;
        }

        public RouteSample[] Samples { get; }

        /// <summary>The 3-D length of the polyline, which is also the last sample's <c>s</c>.</summary>
        public double LengthM { get; }

        /// <summary>Sum of the positive elevation steps, in metres.</summary>
        public double AscentM { get; }

        /// <summary>How many samples had a grade beyond the limit and were clamped to it.</summary>
        public int ClampedGradeCount { get; }
    }

    /// <summary>
    /// Turns a 3-D polyline into route samples: the shared last step of the GPX importer, the synthetic path generator
    /// and (later) the road generator's route.json export. It computes the cumulative road distance <c>s</c> as the 3-D
    /// polyline length, the grade as rise over horizontal run across a short window centred on each sample, applies the
    /// +-20 % clamp, and rounds everything to a fixed precision so files are tidy and reproducible
    /// (positions and distances to the millimetre, grade to 0.001 %, banking to 0.01 degrees).
    /// </summary>
    public static class RouteSampleBuilder
    {
        /// <summary>The window the grade is computed over, in metres of horizontal distance (grade "5 m smoothed").</summary>
        public const double DefaultGradeWindowM = 5.0;

        /// <summary>
        /// Builds the samples. <paramref name="x"/>, <paramref name="y"/> and <paramref name="z"/> are the polyline in world
        /// metres (x east, y up, z north); <paramref name="bankDeg"/> optionally gives the banking per point.
        /// </summary>
        public static BuiltSamples Build(
            IReadOnlyList<double> x,
            IReadOnlyList<double> y,
            IReadOnlyList<double> z,
            IReadOnlyList<double>? bankDeg,
            RouteSurface surface,
            double widthM,
            int laneCount,
            double gradeWindowM = DefaultGradeWindowM,
            double maxGradePercent = RouteTrack.MaxGradePercent)
        {
            if (x == null)
            {
                throw new ArgumentNullException(nameof(x));
            }

            if (y == null)
            {
                throw new ArgumentNullException(nameof(y));
            }

            if (z == null)
            {
                throw new ArgumentNullException(nameof(z));
            }

            int n = x.Count;
            if (n < 2 || y.Count != n || z.Count != n || (bankDeg != null && bankDeg.Count != n))
            {
                throw new ArgumentException("x, y, z (and bankDeg) must have the same length, at least 2.");
            }

            if (!(gradeWindowM > 0.0) || !(maxGradePercent > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(gradeWindowM), "The grade window and the grade limit must be positive.");
            }

            var xs = new double[n];
            var ys = new double[n];
            var zs = new double[n];
            for (int i = 0; i < n; i++)
            {
                if (!IsFinite(x[i]) || !IsFinite(y[i]) || !IsFinite(z[i]))
                {
                    throw new RouteFormatException("Point " + i + " of the polyline is not a finite number.");
                }

                xs[i] = Round(x[i], 3);
                ys[i] = Round(y[i], 3);
                zs[i] = Round(z[i], 3);
            }

            var horizontal = new double[n];
            var along = new double[n];
            for (int i = 1; i < n; i++)
            {
                double dx = xs[i] - xs[i - 1];
                double dy = ys[i] - ys[i - 1];
                double dz = zs[i] - zs[i - 1];
                double run = Math.Sqrt((dx * dx) + (dz * dz));
                horizontal[i] = horizontal[i - 1] + run;
                along[i] = along[i - 1] + Math.Sqrt((run * run) + (dy * dy));
            }

            double totalRun = horizontal[n - 1];
            double half = gradeWindowM * 0.5;
            var samples = new RouteSample[n];
            int clamped = 0;
            for (int i = 0; i < n; i++)
            {
                double grade = 0.0;
                double from = Math.Max(0.0, horizontal[i] - half);
                double to = Math.Min(totalRun, horizontal[i] + half);
                if (to - from > 1e-9)
                {
                    grade = 100.0 * (ElevationAt(horizontal, ys, to) - ElevationAt(horizontal, ys, from)) / (to - from);
                }

                if (Math.Abs(grade) > maxGradePercent)
                {
                    grade = grade < 0.0 ? -maxGradePercent : maxGradePercent;
                    clamped++;
                }

                double bank = bankDeg == null ? 0.0 : bankDeg[i];
                samples[i] = new RouteSample(
                    Round(along[i], 3),
                    xs[i],
                    ys[i],
                    zs[i],
                    Round(grade, 3),
                    surface,
                    widthM,
                    Round(bank, 2),
                    laneCount);
            }

            return new BuiltSamples(samples, samples[n - 1].S, Round(RouteTrack.ComputeAscentM(samples), 3), clamped);
        }

        /// <summary>Rounds to a number of decimals and turns -0 into 0 so the JSON never says "-0.0".</summary>
        internal static double Round(double value, int decimals)
        {
            return Math.Round(value, decimals) + 0.0;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>Elevation at a horizontal distance, linear between points; the distances are non-decreasing.</summary>
        private static double ElevationAt(double[] horizontal, double[] elevations, double distance)
        {
            int last = horizontal.Length - 1;
            if (distance <= horizontal[0])
            {
                return elevations[0];
            }

            if (distance >= horizontal[last])
            {
                return elevations[last];
            }

            int lo = 0;
            int hi = last;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (horizontal[mid] <= distance)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            double span = horizontal[hi] - horizontal[lo];
            return span <= 0.0
                ? elevations[lo]
                : elevations[lo] + (((distance - horizontal[lo]) / span) * (elevations[hi] - elevations[lo]));
        }
    }
}
