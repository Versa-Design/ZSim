#nullable enable
namespace ZSim.Core.Demo
{
    /// <summary>Configuration of <see cref="VirtualRider"/>.</summary>
    public sealed class VirtualRiderOptions
    {
        /// <summary>The rider's FTP, used by the heart-rate model.</summary>
        public double FtpW { get; set; } = 220.0;

        /// <summary>Preferred cadence; null draws one in [85, 95] rpm from the rider's random source.</summary>
        public double? PreferredCadenceRpm { get; set; }

        /// <summary>The rider shifts when the road cadence leaves the preferred cadence by more than this, in rpm.</summary>
        public double ShiftBandRpm { get; set; } = 8.0;

        /// <summary>Minimum time between two one-step shifts, in seconds.</summary>
        public double ShiftCooldownS { get; set; } = 0.5;

        /// <summary>Whether the rider shifts by itself in simulation mode.</summary>
        public bool AutoShift { get; set; } = true;

        /// <summary>Amplitude of the smooth cadence noise, in rpm.</summary>
        public double CadenceNoiseRpm { get; set; } = 1.5;

        /// <summary>Amplitude of the smooth power noise, as a fraction of the profile's power (not applied to mirrored power).</summary>
        public double PowerNoiseFraction { get; set; } = 0.02;

        public double MinCadenceRpm { get; set; } = 40.0;

        public double MaxCadenceRpm { get; set; } = 130.0;

        public double RestingHeartRateBpm { get; set; } = 60.0;

        public double MaxHeartRateBpm { get; set; } = 185.0;

        /// <summary>Heart-rate lag, 30 s.</summary>
        public double HeartRateTauS { get; set; } = 30.0;
    }
}
