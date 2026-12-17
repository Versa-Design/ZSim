#nullable enable
using System;

namespace ZSim.Core.Workouts
{
    /// <summary>
    /// What a workout asks of a rider, estimated from its targets (the builder's totals): duration, normalised power,
    /// intensity factor and training stress score at an FTP.
    /// </summary>
    /// <remarks>
    /// The targets are evaluated every second (a ramp at the middle of each second). Blocks without a target count as
    /// <see cref="FreeRideFraction"/> (free ride) and <see cref="MaxEffortFraction"/> (max effort) of FTP, since nobody can know what
    /// the rider will do. Normalised power is the fourth-power mean of the 30 s rolling mean (the plain mean for a workout under
    /// 30 s); IF = NP / FTP; TSS = hours x IF² x 100. Targets in watts are divided by the FTP.
    /// </remarks>
    public readonly struct WorkoutEstimate
    {
        public const double FreeRideFraction = 0.55;
        public const double MaxEffortFraction = 1.20;

        private WorkoutEstimate(double durationS, double normalizedFraction, double averageFraction, double ftpW)
        {
            DurationS = durationS;
            IntensityFactor = normalizedFraction;
            AverageFraction = averageFraction;
            NormalizedPowerW = normalizedFraction * ftpW;
            Tss = durationS / 3600.0 * normalizedFraction * normalizedFraction * 100.0;
        }

        public double DurationS { get; }

        /// <summary>Normalised power of the targets divided by FTP.</summary>
        public double IntensityFactor { get; }

        /// <summary>Mean target as a fraction of FTP.</summary>
        public double AverageFraction { get; }

        public double NormalizedPowerW { get; }

        public double Tss { get; }

        public static WorkoutEstimate Of(Workout workout, double ftpW)
        {
            if (workout == null)
            {
                throw new ArgumentNullException(nameof(workout));
            }

            if (!(ftpW > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(ftpW), "The FTP must be positive.");
            }

            int seconds = (int)Math.Round(workout.TotalDurationS);
            if (seconds <= 0)
            {
                return new WorkoutEstimate(0.0, 0.0, 0.0, ftpW);
            }

            var trace = new double[seconds];
            int t = 0;
            double blockStart = 0.0;
            foreach (WorkoutBlock block in workout.Blocks)
            {
                double end = blockStart + block.DurationS;
                for (; t < seconds && t + 0.5 < end; t++)
                {
                    trace[t] = TargetAt(block, t + 0.5 - blockStart, ftpW);
                }

                blockStart = end;
            }

            for (; t < seconds; t++)
            {
                trace[t] = t > 0 ? trace[t - 1] : 0.0;
            }

            double sum = 0.0;
            for (int i = 0; i < seconds; i++)
            {
                sum += trace[i];
            }

            double average = sum / seconds;
            double normalized;
            if (seconds < 30)
            {
                normalized = average;
            }
            else
            {
                double window = 0.0;
                for (int i = 0; i < 30; i++)
                {
                    window += trace[i];
                }

                double fourth = Math.Pow(window / 30.0, 4);
                int count = 1;
                for (int i = 30; i < seconds; i++)
                {
                    window += trace[i] - trace[i - 30];
                    fourth += Math.Pow(window / 30.0, 4);
                    count++;
                }

                normalized = Math.Pow(fourth / count, 0.25);
            }

            return new WorkoutEstimate(seconds, normalized, average, ftpW);
        }

        private static double TargetAt(WorkoutBlock block, double offsetS, double ftpW)
        {
            switch (block.Type)
            {
                case WorkoutBlockType.FreeRide:
                    return FreeRideFraction;
                case WorkoutBlockType.MaxEffort:
                    return MaxEffortFraction;
                case WorkoutBlockType.IntervalsT:
                    double period = block.OnDurationS + block.OffDurationS;
                    double inRepeat = period > 0.0 ? offsetS % period : 0.0;
                    return (inRepeat < block.OnDurationS ? block.OnPower!.Value : block.OffPower!.Value).ToFraction(ftpW);
                default:
                    double start = block.PowerStart!.Value.ToFraction(ftpW);
                    double end = block.PowerEnd!.Value.ToFraction(ftpW);
                    return block.DurationS > 0.0 ? start + (end - start) * (offsetS / block.DurationS) : start;
            }
        }
    }
}
