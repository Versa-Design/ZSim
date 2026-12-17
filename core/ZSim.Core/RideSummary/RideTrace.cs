#nullable enable
using System;
using ZSim.Core.Fit;

namespace ZSim.Core.RideSummary
{
    /// <summary>
    /// A whole ride's power, cadence, heart rate and altitude, reduced to a fixed number of points for the summary's chart.
    /// Read from the ride's FIT file, so rides already in History get
    /// the chart too. The x axis is riding time: a gap between two records (a pause) counts as at most
    /// <see cref="MaxGapS"/>, so a coffee stop does not stretch the chart. Each point is a bucket holding the average and
    /// peak power, the average cadence and heart rate, the average altitude, and the time and distance at its end.
    /// </summary>
    public sealed class RideTrace
    {
        /// <summary>The longest gap between two records the time axis keeps (records are 1 Hz).</summary>
        public const double MaxGapS = 5.0;

        /// <summary>The chart's default number of points (about one per two screen pixels across the chart).</summary>
        public const int DefaultPoints = 600;

        private RideTrace(int count)
        {
            Count = count;
            EndTimeS = new float[count];
            EndDistanceM = new float[count];
            PowerW = new float[count];
            PeakPowerW = new float[count];
            CadenceRpm = new float[count];
            HeartRateBpm = new float[count];
            AltitudeM = new float[count];
        }

        /// <summary>The number of points.</summary>
        public int Count { get; }

        /// <summary>The riding time at the end of each point, s.</summary>
        public float[] EndTimeS { get; }

        /// <summary>The distance at the end of each point, m.</summary>
        public float[] EndDistanceM { get; }

        /// <summary>The average power of each point, W.</summary>
        public float[] PowerW { get; }

        /// <summary>The highest 1 s power within each point, W.</summary>
        public float[] PeakPowerW { get; }

        /// <summary>The average cadence of each point, rpm.</summary>
        public float[] CadenceRpm { get; }

        /// <summary>The average heart rate of each point, bpm; 0 where none was recorded.</summary>
        public float[] HeartRateBpm { get; }

        /// <summary>The average altitude of each point, m.</summary>
        public float[] AltitudeM { get; }

        /// <summary>The riding time of the whole ride, s.</summary>
        public double DurationS { get; private set; }

        /// <summary>The distance of the whole ride, m.</summary>
        public double DistanceM { get; private set; }

        public bool HasHeartRate { get; private set; }

        public float MaxPowerW { get; private set; }

        public float MaxCadenceRpm { get; private set; }

        public float MinHeartRateBpm { get; private set; }

        public float MaxHeartRateBpm { get; private set; }

        public float MinAltitudeM { get; private set; }

        public float MaxAltitudeM { get; private set; }

        /// <summary>
        /// The trace of a FIT activity file in at most <paramref name="points"/> points; null when the file cannot be read or
        /// holds no records.
        /// </summary>
        public static RideTrace? FromFit(byte[] data, int points = DefaultPoints)
        {
            if (data == null || points < 1)
            {
                return null;
            }

            FitFile file;
            try
            {
                file = FitDecoder.Decode(data);
            }
            catch (FitFormatException)
            {
                return null;
            }

            int records = file.CountOf(FitProfile.MesgNum.Record);
            if (records == 0)
            {
                return null;
            }

            int count = Math.Min(points, records);
            var trace = new RideTrace(count);
            var samples = new int[count];
            var heartSamples = new int[count];
            var altitudeSamples = new int[count];
            double time = 0.0;
            double distance = 0.0;
            long? previous = null;
            int index = 0;
            float maxPower = 0f, maxCadence = 0f, minHeart = float.MaxValue, maxHeart = 0f;
            foreach (FitMessage record in file.Of(FitProfile.MesgNum.Record))
            {
                long? timestamp = record.GetInteger(FitProfile.Timestamp);
                if (timestamp.HasValue && previous.HasValue)
                {
                    time += Math.Min(MaxGapS, Math.Max(0.0, timestamp.Value - previous.Value));
                }
                else if (index > 0)
                {
                    time += 1.0;
                }

                previous = timestamp ?? previous;
                int bucket = (int)((long)index * count / records);
                float power = (float)(record.GetNumber(FitProfile.RecordField.Power) ?? 0.0);
                float cadence = (float)(record.GetNumber(FitProfile.RecordField.Cadence) ?? 0.0);
                double? heart = record.GetNumber(FitProfile.RecordField.HeartRate);
                double? altitude = record.GetNumber(FitProfile.RecordField.Altitude);
                double? recordDistance = record.GetNumber(FitProfile.RecordField.Distance);
                if (recordDistance.HasValue)
                {
                    distance = recordDistance.Value / FitScaling.DistanceScale;
                }

                trace.PowerW[bucket] += power;
                trace.CadenceRpm[bucket] += cadence;
                trace.PeakPowerW[bucket] = Math.Max(trace.PeakPowerW[bucket], power);
                samples[bucket]++;
                if (heart.HasValue && heart.Value > 0)
                {
                    trace.HeartRateBpm[bucket] += (float)heart.Value;
                    heartSamples[bucket]++;
                }

                if (altitude.HasValue)
                {
                    trace.AltitudeM[bucket] += (float)(altitude.Value / FitScaling.AltitudeScale - FitScaling.AltitudeOffset);
                    altitudeSamples[bucket]++;
                }

                trace.EndTimeS[bucket] = (float)time;
                trace.EndDistanceM[bucket] = (float)distance;
                maxPower = Math.Max(maxPower, power);
                maxCadence = Math.Max(maxCadence, cadence);
                index++;
            }

            float minAltitude = float.MaxValue, maxAltitude = float.MinValue;
            float lastAltitude = 0f;
            bool anyAltitude = false;
            for (int i = 0; i < count; i++)
            {
                int n = Math.Max(1, samples[i]);
                trace.PowerW[i] /= n;
                trace.CadenceRpm[i] /= n;
                if (heartSamples[i] > 0)
                {
                    trace.HeartRateBpm[i] /= heartSamples[i];
                    trace.HasHeartRate = true;
                    minHeart = Math.Min(minHeart, trace.HeartRateBpm[i]);
                    maxHeart = Math.Max(maxHeart, trace.HeartRateBpm[i]);
                }

                if (altitudeSamples[i] > 0)
                {
                    trace.AltitudeM[i] /= altitudeSamples[i];
                    lastAltitude = trace.AltitudeM[i];
                    anyAltitude = true;
                }
                else
                {
                    trace.AltitudeM[i] = lastAltitude;
                }

                minAltitude = Math.Min(minAltitude, trace.AltitudeM[i]);
                maxAltitude = Math.Max(maxAltitude, trace.AltitudeM[i]);
            }

            trace.DurationS = time + 1.0;
            trace.DistanceM = distance;
            trace.MaxPowerW = maxPower;
            trace.MaxCadenceRpm = maxCadence;
            trace.MinHeartRateBpm = trace.HasHeartRate ? minHeart : 0f;
            trace.MaxHeartRateBpm = maxHeart;
            trace.MinAltitudeM = anyAltitude ? minAltitude : 0f;
            trace.MaxAltitudeM = anyAltitude ? maxAltitude : 0f;
            return trace;
        }
    }
}
