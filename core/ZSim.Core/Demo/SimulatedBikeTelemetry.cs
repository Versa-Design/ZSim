#nullable enable
using System.Globalization;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Demo
{
    /// <summary>
    /// One periodic notification of the demo bike: the fields an Infinity sends in FTMS Indoor Bike Data (speed,
    /// cadence, distance, resistance level, power, elapsed time) and Zycle Information (mode, chainring, sprocket),
    /// at 5 Hz in race mode or 1 Hz.
    /// </summary>
    public readonly struct SimulatedBikeTelemetry
    {
        public SimulatedBikeTelemetry(
            long timeMs,
            int powerW,
            int cadenceRpm,
            double speedMps,
            int resistanceLevel,
            int elapsedTimeS,
            int distanceM,
            ZycleBikeMode mode,
            int gearIndex,
            int ringIndex,
            int sprocketIndex,
            double gearRatio,
            int targetPowerW)
        {
            TimeMs = timeMs;
            PowerW = powerW;
            CadenceRpm = cadenceRpm;
            SpeedMps = speedMps;
            ResistanceLevel = resistanceLevel;
            ElapsedTimeS = elapsedTimeS;
            DistanceM = distanceM;
            Mode = mode;
            GearIndex = gearIndex;
            RingIndex = ringIndex;
            SprocketIndex = sprocketIndex;
            GearRatio = gearRatio;
            TargetPowerW = targetPowerW;
        }

        /// <summary>Bike time at which the notification was generated, in milliseconds.</summary>
        public long TimeMs { get; }

        public int PowerW { get; }

        public int CadenceRpm { get; }

        /// <summary>The bike-side virtual speed (diagnostic only: the avatar never uses it, CLAUDE.md).</summary>
        public double SpeedMps { get; }

        /// <summary>FTMS resistance level 0-20: the level written in basic mode, the magnet position otherwise.</summary>
        public int ResistanceLevel { get; }

        /// <summary>Seconds spent pedalling or coasting.</summary>
        public int ElapsedTimeS { get; }

        /// <summary>Distance since power-on, in metres.</summary>
        public int DistanceM { get; }

        public ZycleBikeMode Mode { get; }

        /// <summary>Index in the sorted gear table (0 is the lowest ratio).</summary>
        public int GearIndex { get; }

        public int RingIndex { get; }

        public int SprocketIndex { get; }

        public double GearRatio { get; }

        /// <summary>Simulation mode: the road-model target power; power mode: the ERG target; basic mode: 0.</summary>
        public int TargetPowerW { get; }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "t {0} ms: {1} W, {2} rpm, {3:0.00} km/h, level {4}, {5} s, {6} m, {7}, gear {8} ({9}/{10}, {11:0.00}), target {12} W",
                TimeMs,
                PowerW,
                CadenceRpm,
                SpeedMps * 3.6,
                ResistanceLevel,
                ElapsedTimeS,
                DistanceM,
                Mode,
                GearIndex,
                RingIndex,
                SprocketIndex,
                GearRatio,
                TargetPowerW);
        }
    }
}
