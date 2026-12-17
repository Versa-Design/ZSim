#nullable enable
using System;

namespace ZSim.Core.Demo
{
    /// <summary>
    /// The virtual rider's heart rate: HR = HRrest + (HRmax - HRrest) x f(P / FTP), reached through a
    /// first-order lag with time constant tau = 30 s. f(x) = min(1, 0.9 x^0.8): 0 at rest, about 52 % of the reserve
    /// at half FTP, 90 % at FTP, the maximum from about 114 % of FTP. Each step is integrated exactly for a power held
    /// constant over it, so after one time constant of a step change the rate has covered 63.2 % of the change.
    /// </summary>
    public sealed class HeartRateModel
    {
        public HeartRateModel(double ftpW, double restingBpm = 60.0, double maxBpm = 185.0, double tauS = 30.0)
        {
            if (!(ftpW > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(ftpW), ftpW, "FTP must be positive.");
            }

            if (!(restingBpm > 20.0 && maxBpm > restingBpm && maxBpm <= 250.0))
            {
                throw new ArgumentOutOfRangeException(nameof(maxBpm), maxBpm, "Heart rates must satisfy 20 < rest < max <= 250 bpm.");
            }

            if (!(tauS > 0.0))
            {
                throw new ArgumentOutOfRangeException(nameof(tauS), tauS, "The time constant must be positive.");
            }

            FtpW = ftpW;
            RestingBpm = restingBpm;
            MaxBpm = maxBpm;
            TauS = tauS;
            HeartRateBpm = restingBpm;
        }

        public double FtpW { get; }

        public double RestingBpm { get; }

        public double MaxBpm { get; }

        public double TauS { get; }

        public double HeartRateBpm { get; private set; }

        /// <summary>Share of the heart-rate reserve a steady intensity <paramref name="ratioOfFtp"/> settles at.</summary>
        public static double IntensityResponse(double ratioOfFtp)
        {
            return ratioOfFtp > 0.0 ? Math.Min(1.0, 0.9 * Math.Pow(ratioOfFtp, 0.8)) : 0.0;
        }

        /// <summary>Heart rate a power held long enough settles at.</summary>
        public double SteadyStateBpm(double powerW)
        {
            return RestingBpm + ((MaxBpm - RestingBpm) * IntensityResponse(powerW / FtpW));
        }

        public void Update(double powerW, double dtS)
        {
            if (!(dtS > 0.0))
            {
                return;
            }

            double target = SteadyStateBpm(powerW);
            HeartRateBpm += (target - HeartRateBpm) * (1.0 - Math.Exp(-dtS / TauS));
        }

        /// <summary>Back to the resting rate.</summary>
        public void Reset()
        {
            HeartRateBpm = RestingBpm;
        }
    }
}
