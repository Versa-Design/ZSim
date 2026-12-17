#nullable enable
namespace ZSim.Core.Fit
{
    /// <summary>
    /// The <c>session</c> message in physical units: totals, averages and the power-based training metrics of a ride
    /// (sport cycling, sub-sport virtual activity). A null optional value is written as the field's invalid value.
    /// </summary>
    public sealed class FitSession
    {
        public ushort MessageIndex { get; set; }

        /// <summary>FIT timestamp at which the session began (<c>start_time</c>).</summary>
        public uint StartTime { get; set; }

        /// <summary>FIT timestamp at which the session ended (<c>timestamp</c>).</summary>
        public uint Timestamp { get; set; }

        public double TotalElapsedTimeS { get; set; }

        public double TotalTimerTimeS { get; set; }

        public double TotalDistanceM { get; set; }

        public double? AvgSpeedMps { get; set; }

        public double? MaxSpeedMps { get; set; }

        public double? AvgHeartRateBpm { get; set; }

        public double? MaxHeartRateBpm { get; set; }

        public double? AvgCadenceRpm { get; set; }

        public double? MaxCadenceRpm { get; set; }

        public double? AvgPowerW { get; set; }

        public double? MaxPowerW { get; set; }

        public double? TotalAscentM { get; set; }

        /// <summary>Mechanical work in joules (<c>total_work</c>).</summary>
        public double? TotalWorkJ { get; set; }

        /// <summary>Index of the first lap of the session in the file's laps (<c>first_lap_index</c>).</summary>
        public ushort FirstLapIndex { get; set; }

        public ushort NumLaps { get; set; }

        public double? NormalizedPowerW { get; set; }

        /// <summary>Training stress score, written with a scale of 10.</summary>
        public double? TrainingStressScore { get; set; }

        /// <summary>Intensity factor (NP / FTP), written with a scale of 1000.</summary>
        public double? IntensityFactor { get; set; }

        /// <summary>The functional threshold power used for the metrics (<c>threshold_power</c>).</summary>
        public double? ThresholdPowerW { get; set; }
    }
}
