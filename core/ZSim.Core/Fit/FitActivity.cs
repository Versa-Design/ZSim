#nullable enable
namespace ZSim.Core.Fit
{
    /// <summary>The closing <c>activity</c> message: one manual activity holding the sessions of the file.</summary>
    public sealed class FitActivity
    {
        /// <summary>FIT timestamp at which the activity ended.</summary>
        public uint Timestamp { get; set; }

        public double TotalTimerTimeS { get; set; }

        public ushort NumSessions { get; set; } = 1;

        /// <summary>The end time in the rider's local time: <see cref="Timestamp"/> plus the UTC offset in seconds.</summary>
        public uint LocalTimestamp { get; set; }
    }
}
