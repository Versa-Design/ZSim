#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Fit;
using ZSim.Core.RideSummary;

namespace ZSim.Core.Ride
{
    /// <summary>Where a ghost is at one moment of its replay.</summary>
    public readonly struct GhostSample
    {
        public GhostSample(double distanceM, double speedMps, int powerW, int cadenceRpm, int heartRateBpm, bool finished)
        {
            DistanceM = distanceM;
            SpeedMps = speedMps;
            PowerW = powerW;
            CadenceRpm = cadenceRpm;
            HeartRateBpm = heartRateBpm;
            Finished = finished;
        }

        /// <summary>Distance from the start of the recorded ride, m.</summary>
        public double DistanceM { get; }

        public double SpeedMps { get; }

        public int PowerW { get; }

        public int CadenceRpm { get; }

        /// <summary>0 when the recording has no heart rate.</summary>
        public int HeartRateBpm { get; }

        /// <summary>True once the replay has passed the end of the recording (the ghost waits at its last position).</summary>
        public bool Finished { get; }
    }

    /// <summary>
    /// A recorded ride to replay as a translucent rider ("Ghost / PB"): distance (and speed, power, cadence,
    /// heart rate) against riding time. Built from a <see cref="RideRecording"/> (its FIT records: one per second of riding,
    /// so record i is at timer time i s and a pause between records is skipped) or from plain arrays. Immutable; sampling is
    /// linear between records and allocation-free.
    /// </summary>
    public sealed class GhostTrace
    {
        /// <summary>Ghost snapshots carry rider ids that start with this prefix, so presentation draws them translucent.</summary>
        public const string RiderIdPrefix = "ghost:";

        private readonly double[] timeS;
        private readonly double[] distanceM;
        private readonly double[] speedMps;
        private readonly int[] powerW;
        private readonly int[] cadenceRpm;
        private readonly int[] heartRateBpm;

        /// <summary>
        /// A trace from parallel arrays: riding time (s, strictly increasing), distance (m, never decreasing) and, optionally,
        /// speed, power, cadence and heart rate (null: zeros).
        /// </summary>
        public GhostTrace(
            string id,
            string name,
            IReadOnlyList<double> timesS,
            IReadOnlyList<double> distancesM,
            IReadOnlyList<double>? speedsMps = null,
            IReadOnlyList<int>? powersW = null,
            IReadOnlyList<int>? cadencesRpm = null,
            IReadOnlyList<int>? heartRatesBpm = null)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("A ghost needs an id.", nameof(id));
            }

            Id = id;
            Name = name ?? throw new ArgumentNullException(nameof(name));
            RiderId = RiderIdPrefix + id;
            if (timesS == null)
            {
                throw new ArgumentNullException(nameof(timesS));
            }

            if (distancesM == null)
            {
                throw new ArgumentNullException(nameof(distancesM));
            }

            int n = timesS.Count;
            if (n < 1 || distancesM.Count != n)
            {
                throw new ArgumentException("A ghost needs at least one point and as many distances as times.", nameof(distancesM));
            }

            CheckLength(speedsMps, n, nameof(speedsMps));
            CheckLength(powersW, n, nameof(powersW));
            CheckLength(cadencesRpm, n, nameof(cadencesRpm));
            CheckLength(heartRatesBpm, n, nameof(heartRatesBpm));

            timeS = new double[n];
            distanceM = new double[n];
            speedMps = new double[n];
            powerW = new int[n];
            cadenceRpm = new int[n];
            heartRateBpm = new int[n];
            for (int i = 0; i < n; i++)
            {
                double t = timesS[i];
                double d = distancesM[i];
                if (double.IsNaN(t) || double.IsInfinity(t) || double.IsNaN(d) || double.IsInfinity(d))
                {
                    throw new ArgumentException("Ghost times and distances must be finite (point " + i + ").", nameof(timesS));
                }

                if (i > 0 && (t <= timeS[i - 1] || d < distanceM[i - 1]))
                {
                    throw new ArgumentException("Ghost times must increase and distances must not decrease (point " + i + ").", nameof(timesS));
                }

                timeS[i] = t;
                distanceM[i] = d;
                double v = speedsMps == null ? 0.0 : speedsMps[i];
                speedMps[i] = double.IsNaN(v) || double.IsInfinity(v) || v < 0.0 ? 0.0 : v;
                powerW[i] = powersW == null ? 0 : Math.Max(0, powersW[i]);
                cadenceRpm[i] = cadencesRpm == null ? 0 : Math.Max(0, cadencesRpm[i]);
                heartRateBpm[i] = heartRatesBpm == null ? 0 : Math.Max(0, heartRatesBpm[i]);
            }
        }

        public string Id { get; }

        public string Name { get; }

        /// <summary><see cref="RiderIdPrefix"/> + <see cref="Id"/>: the ghost's rider id in snapshots.</summary>
        public string RiderId { get; }

        public int Count
        {
            get { return timeS.Length; }
        }

        /// <summary>Riding time of the last point, s.</summary>
        public double DurationS
        {
            get { return timeS[timeS.Length - 1]; }
        }

        /// <summary>Distance of the last point minus the first, m.</summary>
        public double TotalDistanceM
        {
            get { return distanceM[distanceM.Length - 1] - distanceM[0]; }
        }

        /// <summary>True when <paramref name="riderId"/> belongs to a ghost.</summary>
        public static bool IsGhostRiderId(string? riderId)
        {
            return riderId != null && riderId.StartsWith(RiderIdPrefix, StringComparison.Ordinal);
        }

        /// <summary>The ghost of a recorded ride (its FIT file).</summary>
        public static GhostTrace FromRecording(RideRecording recording, string id = "pb", string name = "PB")
        {
            if (recording == null)
            {
                throw new ArgumentNullException(nameof(recording));
            }

            return FromFit(recording.FitBytes, id, name);
        }

        /// <summary>
        /// The ghost of a FIT activity: one point per record, at timer time = record index (a record is one second of riding),
        /// distance relative to the first record. Records without a distance repeat the previous one.
        /// </summary>
        public static GhostTrace FromFit(byte[] fitBytes, string id = "pb", string name = "PB")
        {
            if (fitBytes == null)
            {
                throw new ArgumentNullException(nameof(fitBytes));
            }

            FitFile fit = FitDecoder.Decode(fitBytes);
            var times = new List<double>();
            var distances = new List<double>();
            var speeds = new List<double>();
            var powers = new List<int>();
            var cadences = new List<int>();
            var heartRates = new List<int>();
            double first = double.NaN;
            double last = 0.0;
            foreach (FitMessage record in fit.Of(FitProfile.MesgNum.Record))
            {
                long? rawDistance = record.GetInteger(FitProfile.RecordField.Distance);
                double distance = rawDistance.HasValue ? FitScaling.DecodeDistance((uint)rawDistance.Value) : last;
                if (double.IsNaN(first))
                {
                    first = distance;
                }

                distance = Math.Max(last, distance - first);
                last = distance;
                long? rawSpeed = record.GetInteger(FitProfile.RecordField.Speed);
                times.Add(times.Count);
                distances.Add(distance);
                speeds.Add(rawSpeed.HasValue ? FitScaling.DecodeSpeed((ushort)rawSpeed.Value) : 0.0);
                powers.Add((int)(record.GetInteger(FitProfile.RecordField.Power) ?? 0));
                cadences.Add((int)(record.GetInteger(FitProfile.RecordField.Cadence) ?? 0));
                heartRates.Add((int)(record.GetInteger(FitProfile.RecordField.HeartRate) ?? 0));
            }

            if (times.Count == 0)
            {
                throw new ArgumentException("The FIT file has no records to replay.", nameof(fitBytes));
            }

            return new GhostTrace(id, name, times, distances, speeds, powers, cadences, heartRates);
        }

        /// <summary>
        /// The riding time at which the ghost reached <paramref name="distanceFromStartM"/> (m from its first point), s,
        /// interpolated between points; NaN beyond its last distance. Allocation-free.
        /// </summary>
        public double TimeAtDistance(double distanceFromStartM)
        {
            int last = distanceM.Length - 1;
            double target = distanceM[0] + distanceFromStartM;
            if (double.IsNaN(target) || target > distanceM[last])
            {
                return double.NaN;
            }

            if (target <= distanceM[0])
            {
                return timeS[0];
            }

            int lo = 0;
            int hi = last;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (distanceM[mid] < target)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            double span = distanceM[hi] - distanceM[lo];
            double u = span > 0.0 ? (target - distanceM[lo]) / span : 0.0;
            return timeS[lo] + (u * (timeS[hi] - timeS[lo]));
        }

        /// <summary>Point <paramref name="index"/> as stored: time, distance (from the first point), speed, power and cadence (GhostFile).</summary>
        public void Point(int index, out double time, out double distance, out double speed, out int power, out int cadence)
        {
            time = timeS[index];
            distance = distanceM[index] - distanceM[0];
            speed = speedMps[index];
            power = powerW[index];
            cadence = cadenceRpm[index];
        }

        /// <summary>The ghost at riding time <paramref name="timerTimeS"/> (s from its start); before the start it waits at the first point.</summary>
        public GhostSample Sample(double timerTimeS)
        {
            int last = timeS.Length - 1;
            if (double.IsNaN(timerTimeS) || timerTimeS <= timeS[0])
            {
                return Point(0, false);
            }

            if (timerTimeS >= timeS[last])
            {
                return Point(last, timerTimeS > timeS[last]);
            }

            int lo = 0;
            int hi = last;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (timeS[mid] <= timerTimeS)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            double u = (timerTimeS - timeS[lo]) / (timeS[hi] - timeS[lo]);
            double distance = distanceM[lo] + (u * (distanceM[hi] - distanceM[lo]));
            double speed = speedMps[lo] + (u * (speedMps[hi] - speedMps[lo]));
            return new GhostSample(distance - distanceM[0], speed, powerW[lo], cadenceRpm[lo], heartRateBpm[lo], false);
        }

        private static void CheckLength<T>(IReadOnlyList<T>? values, int count, string name)
        {
            if (values != null && values.Count != count)
            {
                throw new ArgumentException("Every ghost channel needs one value per point.", name);
            }
        }

        private GhostSample Point(int index, bool finished)
        {
            return new GhostSample(distanceM[index] - distanceM[0], finished ? 0.0 : speedMps[index], finished ? 0 : powerW[index], finished ? 0 : cadenceRpm[index], heartRateBpm[index], finished);
        }
    }
}
