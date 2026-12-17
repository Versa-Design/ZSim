#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.RideSummary;
using ZSim.Core.Tests.Fit;

namespace ZSim.Core.Tests.RideSummary
{
    /// <summary>
    /// Deterministic rides for the recorder and summary tests. <see cref="Varied"/> shares its integer-derived values with the
    /// FIT tests (<see cref="FitTestData"/>), so the numbers are identical on every platform.
    /// </summary>
    internal static class SyntheticRide
    {
        /// <summary>2026-10-15T09:00:00Z.</summary>
        public static readonly DateTime Start = new DateTime(2026, 10, 15, 9, 0, 0, DateTimeKind.Utc);

        /// <summary>A varied ride of <paramref name="count"/> seconds: power, cadence, heart rate, speed, altitude, grade and gear all change.</summary>
        public static List<RideSample> Varied(int count, bool heartRate = true, bool gear = true)
        {
            var samples = new List<RideSample>(count);
            long distanceMm = 0;
            for (int t = 0; t < count; t++)
            {
                int speedMm = 6000 + ((t * 17) % 5000);
                int d = (t / 3) % 600;
                int altitudeDm = d <= 300 ? d : 600 - d;
                samples.Add(new RideSample(
                    Start.AddSeconds(t),
                    FitTestData.Power(t),
                    FitTestData.Cadence(t),
                    heartRate ? FitTestData.HeartRate(t) : (int?)null,
                    speedMm / 1000.0,
                    distanceMm / 1000.0,
                    100.0 + (altitudeDm / 10.0),
                    (d <= 300 ? 350 : -350) / 100.0,
                    gear ? FitTestData.GearIndex(t) : (int?)null,
                    gear ? FitTestData.GearRatio(t) : (double?)null));
                distanceMm += speedMm;
            }

            return samples;
        }

        /// <summary>A flat ride at constant power and speed: distance grows by <c>speedMps</c> each second.</summary>
        public static List<RideSample> Constant(int count, int powerW, int cadenceRpm = 90, int? heartRate = 140, double speedMps = 10.0)
        {
            var samples = new List<RideSample>(count);
            for (int t = 0; t < count; t++)
            {
                samples.Add(new RideSample(Start.AddSeconds(t), powerW, cadenceRpm, heartRate, speedMps, speedMps * t, 50.0, 0.0, 6, 2.5));
            }

            return samples;
        }

        /// <summary>Adds the samples to a started recorder.</summary>
        public static void Feed(RideRecorder recorder, IEnumerable<RideSample> samples)
        {
            foreach (RideSample sample in samples)
            {
                recorder.AddSample(sample);
            }
        }
    }
}
