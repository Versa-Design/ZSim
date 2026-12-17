#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.RideSummary
{
    /// <summary>
    /// Computes the statistics of a ride from its 1 Hz samples: totals, averages, normalised power, intensity factor, TSS,
    /// time in the seven Coggan zones, best efforts, laps and segments. Samples are taken to be consecutive seconds: a
    /// sample is one second of riding, and a gap in the timestamps is not filled. Timestamps are UTC.
    /// </summary>
    public static class RideSummaryCalculator
    {
        /// <summary>
        /// Statistics of <paramref name="count"/> samples from <paramref name="start"/>. When <paramref name="ftpW"/> is zero or
        /// negative (unknown) the intensity factor, TSS and time in zones are left out. Distance and ascent use the first sample
        /// after the range, when there is one, as the end of the range, so that consecutive ranges tile the ride exactly.
        /// </summary>
        public static RideStatistics Compute(IReadOnlyList<RideSample> samples, int start, int count, int ftpW)
        {
            if (samples == null)
            {
                throw new ArgumentNullException(nameof(samples));
            }

            if (start < 0 || count < 0 || start > samples.Count - count)
            {
                throw new ArgumentOutOfRangeException(nameof(start), "The range " + start + "+" + count + " is outside the " + samples.Count + " samples.");
            }

            var stats = new RideStatistics { SampleCount = count };
            if (count == 0)
            {
                return stats;
            }

            var power = new int[count];
            int maxPower = int.MinValue;
            long cadenceSum = 0;
            int cadenceSeconds = 0;
            int maxCadence = 0;
            long heartRateSum = 0;
            int heartRateSeconds = 0;
            int maxHeartRate = 0;
            double speedSum = 0;
            double maxSpeed = 0;
            for (int i = 0; i < count; i++)
            {
                RideSample sample = samples[start + i];
                power[i] = sample.PowerW;
                if (sample.PowerW > maxPower)
                {
                    maxPower = sample.PowerW;
                }

                if (sample.CadenceRpm > 0)
                {
                    cadenceSum += sample.CadenceRpm;
                    cadenceSeconds++;
                    if (sample.CadenceRpm > maxCadence)
                    {
                        maxCadence = sample.CadenceRpm;
                    }
                }

                if (sample.HeartRateBpm.HasValue && sample.HeartRateBpm.Value > 0)
                {
                    heartRateSum += sample.HeartRateBpm.Value;
                    heartRateSeconds++;
                    if (sample.HeartRateBpm.Value > maxHeartRate)
                    {
                        maxHeartRate = sample.HeartRateBpm.Value;
                    }
                }

                speedSum += sample.SpeedMps;
                if (sample.SpeedMps > maxSpeed)
                {
                    maxSpeed = sample.SpeedMps;
                }
            }

            // The range ends where the next one starts (or at the last sample of the ride).
            int end = Math.Min(start + count, samples.Count - 1);
            double ascent = 0;
            for (int i = start; i < end; i++)
            {
                double step = samples[i + 1].AltitudeM - samples[i].AltitudeM;
                if (step > 0)
                {
                    ascent += step;
                }
            }

            stats.DistanceM = samples[end].DistanceM - samples[start].DistanceM;
            stats.AscentM = ascent;
            stats.AveragePowerW = PowerMetrics.AveragePower(power);
            stats.MaxPowerW = maxPower;
            stats.NormalizedPowerW = PowerMetrics.NormalizedPower(power);
            stats.WorkKilojoules = PowerMetrics.WorkKilojoules(power);
            stats.AverageCadenceRpm = cadenceSeconds > 0 ? (double)cadenceSum / cadenceSeconds : 0;
            stats.MaxCadenceRpm = maxCadence;
            stats.AverageHeartRateBpm = heartRateSeconds > 0 ? (double)heartRateSum / heartRateSeconds : (double?)null;
            stats.MaxHeartRateBpm = heartRateSeconds > 0 ? maxHeartRate : (int?)null;
            stats.AverageSpeedMps = speedSum / count;
            stats.MaxSpeedMps = maxSpeed;

            if (ftpW > 0)
            {
                stats.IntensityFactor = PowerMetrics.IntensityFactor(stats.NormalizedPowerW, ftpW);
                stats.TrainingStressScore = PowerMetrics.TrainingStressScore(count, stats.NormalizedPowerW, ftpW);
                stats.TimeInZonesS = PowerZones.TimeInZones(power, ftpW);
            }

            var efforts = new List<BestEffort>();
            foreach (int window in PowerMetrics.StandardBestEffortWindows)
            {
                BestEffort? effort = PowerMetrics.FindBestEffort(power, window);
                if (effort.HasValue)
                {
                    efforts.Add(effort.Value);
                }
            }

            stats.BestEfforts = efforts;
            return stats;
        }

        /// <summary>Statistics of all the samples.</summary>
        public static RideStatistics Compute(IReadOnlyList<RideSample> samples, int ftpW)
        {
            if (samples == null)
            {
                throw new ArgumentNullException(nameof(samples));
            }

            return Compute(samples, 0, samples.Count, ftpW);
        }

        /// <summary>
        /// Builds the <c>summary.json</c> content of a ride: the statistics of the whole ride plus one entry per lap and per
        /// segment. The laps are expected to tile the samples; the segments may sit anywhere inside them.
        /// </summary>
        public static RideSummaryDto Summarize(
            IReadOnlyList<RideSample> samples,
            int ftpW,
            IReadOnlyList<RideSplit> laps,
            IReadOnlyList<RideSplit> segments,
            ZSim.Core.Profiles.ZoneScheme? zones = null)
        {
            if (samples == null)
            {
                throw new ArgumentNullException(nameof(samples));
            }

            if (laps == null)
            {
                throw new ArgumentNullException(nameof(laps));
            }

            if (segments == null)
            {
                throw new ArgumentNullException(nameof(segments));
            }

            if (samples.Count == 0)
            {
                throw new ArgumentException("A ride without samples has no summary.", nameof(samples));
            }

            RideStatistics ride = Compute(samples, 0, samples.Count, ftpW);
            long startSecond = SecondOf(samples[0]);
            long endSecond = SecondOf(samples[samples.Count - 1]) + 1;

            var dto = new RideSummaryDto
            {
                StartTimeUtc = new DateTime(startSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc),
                EndTimeUtc = new DateTime(endSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc),
                ElapsedTimeS = (int)(endSecond - startSecond),
                TimerTimeS = ride.SampleCount,
                DistanceM = ride.DistanceM,
                AscentM = ride.AscentM,
                FtpW = ftpW > 0 ? ftpW : 0,
                AveragePowerW = ride.AveragePowerW,
                MaxPowerW = ride.MaxPowerW,
                NormalizedPowerW = ride.NormalizedPowerW,
                IntensityFactor = ride.IntensityFactor,
                TrainingStressScore = ride.TrainingStressScore,
                WorkKilojoules = ride.WorkKilojoules,
                AverageCadenceRpm = ride.AverageCadenceRpm,
                MaxCadenceRpm = ride.MaxCadenceRpm,
                AverageHeartRateBpm = ride.AverageHeartRateBpm,
                MaxHeartRateBpm = ride.MaxHeartRateBpm,
                AverageSpeedMps = ride.AverageSpeedMps,
                MaxSpeedMps = ride.MaxSpeedMps,
                TimeInZonesS = ride.TimeInZonesS,
            };
            dto.BestEfforts.AddRange(ride.BestEfforts);

            var power = new int[samples.Count];
            for (int i = 0; i < power.Length; i++)
            {
                power[i] = samples[i].PowerW;
            }

            // The rider's own zones (custom bounds) replace Coggan's for the ride's time in zones.
            if (zones != null && ftpW > 0)
            {
                dto.TimeInZonesS = zones.TimeInZones(power, ftpW);
                dto.ZoneUpperPercent = zones.IsAutomatic ? null : ToArray(zones.UpperPercent);
            }

            dto.PowerCurve = new List<BestEffort>();
            foreach (int window in PowerMetrics.PowerCurveWindows)
            {
                BestEffort? effort = PowerMetrics.FindBestEffort(power, window);
                if (effort.HasValue)
                {
                    dto.PowerCurve.Add(effort.Value);
                }
            }

            for (int i = 0; i < laps.Count; i++)
            {
                dto.Laps.Add(Split(i, laps[i], samples, ftpW, startSecond));
            }

            for (int i = 0; i < segments.Count; i++)
            {
                dto.Segments.Add(Split(i, segments[i], samples, ftpW, startSecond));
            }

            return dto;
        }

        private static int[] ToArray(IReadOnlyList<int> values)
        {
            var array = new int[values.Count];
            for (int i = 0; i < array.Length; i++)
            {
                array[i] = values[i];
            }

            return array;
        }

        private static SplitSummaryDto Split(int index, RideSplit split, IReadOnlyList<RideSample> samples, int ftpW, long startSecond)
        {
            if (split.Count <= 0)
            {
                throw new ArgumentException("A lap or segment needs at least one sample.", nameof(split));
            }

            RideStatistics stats = Compute(samples, split.StartIndex, split.Count, ftpW);
            return new SplitSummaryDto
            {
                Index = index,
                Kind = split.Kind,
                Name = split.Name,
                Id = split.Id,
                StartOffsetS = (int)(SecondOf(samples[split.StartIndex]) - startSecond),
                TimerTimeS = stats.SampleCount,
                DistanceM = stats.DistanceM,
                AscentM = stats.AscentM,
                AveragePowerW = stats.AveragePowerW,
                MaxPowerW = stats.MaxPowerW,
                AverageCadenceRpm = stats.AverageCadenceRpm,
                AverageHeartRateBpm = stats.AverageHeartRateBpm,
                MaxHeartRateBpm = stats.MaxHeartRateBpm,
                AverageSpeedMps = stats.AverageSpeedMps,
            };
        }

        private static long SecondOf(RideSample sample)
        {
            return sample.TimestampUtc.Ticks / TimeSpan.TicksPerSecond;
        }
    }
}
