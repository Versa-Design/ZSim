#nullable enable
namespace ZSim.Core.Fit
{
    /// <summary>One <c>lap</c> message in physical units. A null optional value is written as the field's invalid value.</summary>
    public sealed class FitLap
    {
        /// <summary>Position of the lap in the file, from 0 (<c>message_index</c>).</summary>
        public ushort MessageIndex { get; set; }

        /// <summary>FIT timestamp at which the lap began (<c>start_time</c>).</summary>
        public uint StartTime { get; set; }

        /// <summary>FIT timestamp at which the lap ended (<c>timestamp</c>).</summary>
        public uint Timestamp { get; set; }

        public double TotalElapsedTimeS { get; set; }

        /// <summary>Time with the timer running; less than the elapsed time when seconds are missing.</summary>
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

        public FitLapTrigger Trigger { get; set; } = FitLapTrigger.Manual;
    }
}
