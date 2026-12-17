#nullable enable
using System;
using ZSim.Core.Fit;

namespace ZSim.Core.Tests.Fit
{
    /// <summary>
    /// A deterministic synthetic ride for the FIT tests. Every value is derived from integers and divided by a power of ten,
    /// so it is bit-identical on every platform (no sine, no random numbers) and the FIT quantisation error is predictable.
    /// </summary>
    internal static class FitTestData
    {
        /// <summary>2026-10-15T09:00:00Z.</summary>
        public const uint Start = 1160989200u;

        public static int Power(int t)
        {
            return 150 + ((t * 7) % 100) + (((t / 600) % 3) * 40);
        }

        public static int Cadence(int t)
        {
            return 70 + ((t * 3) % 31);
        }

        public static int HeartRate(int t)
        {
            return 90 + Math.Min(t / 60, 80) + (t % 5);
        }

        public static int GearIndex(int t)
        {
            return (t / 60) % 12;
        }

        public static double GearRatio(int t)
        {
            return 2.0 + (GearIndex(t) * 0.25);
        }

        public static FitRecord[] Records(int count, bool gear = true)
        {
            var records = new FitRecord[count];
            long distanceMm = 0;
            for (int t = 0; t < count; t++)
            {
                int speedMm = 6000 + ((t * 17) % 5000);
                int d = (t / 3) % 600;
                int altitudeDm = d <= 300 ? d : 600 - d;
                double grade = (d <= 300 ? 350 : -350) / 100.0;
                records[t] = new FitRecord(
                    Start + (uint)t,
                    Power(t),
                    Cadence(t),
                    HeartRate(t),
                    speedMm / 1000.0,
                    distanceMm / 1000.0,
                    100.0 + (altitudeDm / 10.0),
                    grade,
                    gear ? GearIndex(t) : (int?)null,
                    gear ? GearRatio(t) : (double?)null);
                distanceMm += speedMm;
            }

            return records;
        }
    }
}
