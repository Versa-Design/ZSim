#nullable enable
using System.Globalization;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// The player's latest bike sample as the ride engine reads it every 20 ms tick: measured power and cadence (the inputs of the
    /// physics), the gear the bike reports, and whether the sample is stale. The bike's own speed
    /// is deliberately absent: the avatar speed comes from power through the physics (CLAUDE.md).
    /// </summary>
    public readonly struct PlayerTelemetry
    {
        public PlayerTelemetry(long sequence, long arrivalTimeMs, double powerW, double cadenceRpm, int gearIndex, double gearRatio, bool isStale, double periodS = 0.0)
        {
            PeriodS = periodS;
            Sequence = sequence;
            ArrivalTimeMs = arrivalTimeMs;
            PowerW = powerW;
            CadenceRpm = cadenceRpm;
            GearIndex = gearIndex;
            GearRatio = gearRatio;
            IsStale = isStale;
        }

        /// <summary>Counts the samples received; a new value tells the engine a new sample arrived (it is pushed into the sample-and-hold).</summary>
        public long Sequence { get; }

        /// <summary>Time the sample reached the app on the ride clock (the <see cref="Session.IClock"/> the engine runs on), ms.</summary>
        public long ArrivalTimeMs { get; }

        /// <summary>Measured power, W.</summary>
        public double PowerW { get; }

        /// <summary>Cadence, rpm.</summary>
        public double CadenceRpm { get; }

        /// <summary>Index in the bike's sorted gear table; -1 when the bike reports no gear.</summary>
        public int GearIndex { get; }

        /// <summary>Gear ratio (wheel turns per crank turn); 0 when unknown.</summary>
        public double GearRatio { get; }

        /// <summary>
        /// The device layer's verdict: the link is down, or the sample is too old to ride on (older than 2.5 nominal periods and than 3 s).
        /// </summary>
        public bool IsStale { get; }

        /// <summary>The bike's notification period when the sample arrived, s (race mode on or off); 0 when unknown.</summary>
        public double PeriodS { get; }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "#{0} at {1} ms: {2:0} W, {3:0} rpm, gear {4} ({5:0.00}){6}",
                Sequence,
                ArrivalTimeMs,
                PowerW,
                CadenceRpm,
                GearIndex,
                GearRatio,
                IsStale ? ", stale" : string.Empty);
        }
    }

    /// <summary>
    /// Where the ride engine reads the player's bike telemetry: implemented by the device layer's adapter over the
    /// <c>DeviceManager</c> caches, by the demo bike (<see cref="HeadlessRide"/>) and by tests. Read once per tick on the
    /// main thread; implementations must not allocate.
    /// </summary>
    public interface IPlayerTelemetrySource
    {
        /// <summary>The latest sample at <paramref name="nowMs"/> (ride clock); false when no sample has arrived yet.</summary>
        bool TryGetLatest(long nowMs, out PlayerTelemetry telemetry);
    }

    /// <summary>An optional heart-rate strap ("Ride file": HR in the FIT records).</summary>
    public interface IHeartRateSource
    {
        /// <summary>The latest fresh heart rate at <paramref name="nowMs"/>; false when there is none (no strap, or stale).</summary>
        bool TryGetHeartRate(long nowMs, out int heartRateBpm);
    }
}
