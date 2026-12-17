#nullable enable
using System.Globalization;

namespace ZSim.Core.Demo
{
    /// <summary>One heart-rate measurement of the demo rider (what a BLE Heart Rate Service would notify, once per second).</summary>
    public readonly struct HeartRateSample
    {
        public HeartRateSample(long timeMs, int bpm)
        {
            TimeMs = timeMs;
            Bpm = bpm;
        }

        public long TimeMs { get; }

        public int Bpm { get; }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "t {0} ms: {1} bpm", TimeMs, Bpm);
        }
    }
}
