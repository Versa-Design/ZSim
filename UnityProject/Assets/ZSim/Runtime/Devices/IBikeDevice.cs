#nullable enable
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Trainer;

namespace ZSim.Unity.Devices
{
    /// <summary>One telemetry notification of a bike, real or simulated, in the shape the ride consumes.</summary>
    public readonly struct BikeSample
    {
        public BikeSample(int powerW, int cadenceRpm, int gearIndex, double gearRatio, int ringIndex, int sprocketIndex, int ageMs = 0, double periodS = 0.0)
        {
            AgeMs = ageMs;
            PeriodS = periodS;
            PowerW = powerW;
            CadenceRpm = cadenceRpm;
            GearIndex = gearIndex;
            GearRatio = gearRatio;
            RingIndex = ringIndex;
            SprocketIndex = sprocketIndex;
        }

        public int PowerW { get; }
        public int CadenceRpm { get; }
        /// <summary>0-based index into the gear table.</summary>
        public int GearIndex { get; }
        public double GearRatio { get; }
        /// <summary>The bike's own 1-based chainring number.</summary>
        public int RingIndex { get; }
        /// <summary>The bike's own 1-based sprocket number (1 is the largest cog).</summary>
        public int SprocketIndex { get; }

        /// <summary>How long ago the notification arrived, ms, when it is read (the ride stamps it on arrival).</summary>
        public int AgeMs { get; }

        /// <summary>The bike's notification period when it was read, s (race mode on or off); 0 when unknown.</summary>
        public double PeriodS { get; }
    }

    /// <summary>
    /// The bike a ride pedals on: the core <see cref="ZSim.Core.Demo.SimulatedBike"/> (demo) or a ZBike through
    /// <see cref="ZSim.Core.Devices.ZBike.ZBikeDeviceController"/>, behind one seam so the ride controller and the HUD
    /// do not care which. Telemetry is pulled once per fixed step, control (trainer commands, shifts) is pushed. The
    /// simulated bike advances on the ride's fixed clock through <see cref="Advance"/>; a real bike ignores it.
    /// </summary>
    public interface IBikeDevice
    {
        string DisplayName { get; }

        bool IsSimulated { get; }

        bool IsReady { get; }

        /// <summary>Nominal period of the telemetry notifications, for the ride's telemetry buffer and the engine's sample hold.</summary>
        double NotificationPeriodS { get; }

        /// <summary>Which bike the trainer commands are scaled for.</summary>
        BikeGeneration Generation { get; }

        int GearCount { get; }

        /// <summary>
        /// True when the bike tells the app its gear from a known gear table: the Infinity, the ZBike 2.0 (Zycle Information
        /// from V1.16, the BTP page before) and the simulated bike (BikeCapabilities.HasGears). Without it (the
        /// ZPro, the ZDrive and other Zycle trainers) the HUD shows no gear.
        /// </summary>
        bool HasGears { get; }

        /// <summary>Chainrings of the gear table (1 on the default 1×20 Infinity table and on the ZBike 2.0).</summary>
        int ChainringCount { get; }

        /// <summary>Advances a simulated bike by one ride step; nothing for a real bike.</summary>
        void Advance(int stepMs);

        bool TryReadTelemetry(out BikeSample sample);

        bool TryReadHeartRate(out int bpm);

        /// <summary>
        /// True when the bike reports its shifter buttons (the Button Event characteristic 0x0007),
        /// so its rider can use a boost from the handlebar; otherwise the keyboard does it.
        /// </summary>
        bool HasBoostButton { get; }

        /// <summary>
        /// Takes one pending press of the boost button (a real press mapped to Enable, 0x56: a long press of button 3 in the
        /// default keymap); false when there is none.
        /// </summary>
        bool TryReadBoostButton();

        /// <summary>
        /// Gives the bike's road model the rider's and the bike's mass (Zycle Set Masses).
        /// A bike without the command keeps its own 75 + 10 kg and nothing is shown.
        /// </summary>
        void SetMasses(double riderKg, double bikeKg);

        /// <summary>Shifts by a number of gears and returns the gear index the bike was asked for.</summary>
        int Shift(int steps);

        void SetSimulation(IndoorBikeSimulationParameters parameters);

        bool SetTargetPower(int watts);

        bool SetResistanceLevel(int level);

        double GearRatioAt(int gearIndex);
    }
}
