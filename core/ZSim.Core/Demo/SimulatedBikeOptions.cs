#nullable enable
namespace ZSim.Core.Demo
{
    /// <summary>Configuration of <see cref="SimulatedBikeModel"/>.</summary>
    public sealed class SimulatedBikeOptions
    {
        public DemoGearTable GearTable { get; set; } = DemoGearTable.Default;

        /// <summary>Gear engaged at start: index 0 is the easiest (ring 1, sprocket 1).</summary>
        public int InitialGearIndex { get; set; }

        /// <summary>Rider mass the bike assumes until told otherwise.</summary>
        public double RiderMassKg { get; set; } = 75.0;

        /// <summary>Bike mass the bike assumes until told otherwise.</summary>
        public double BikeMassKg { get; set; } = 10.0;

        /// <summary>Race mode: notifications at 5 Hz instead of 1 Hz. The app reads this setting of a bike and never changes it.</summary>
        public bool RaceMode { get; set; } = true;

        /// <summary>Basic-mode level at start.</summary>
        public int InitialResistanceLevel { get; set; } = 2;

        /// <summary>
        /// Crank torque with the magnets fully out, in N m (drivetrain friction: about 28 W at 90 rpm).
        /// A demo approximation.
        /// </summary>
        public double BasicTorqueMinNm { get; set; } = 3.0;

        /// <summary>Extra crank torque per resistance level, in N m (level 20: 83 N m, about 780 W at 90 rpm). A demo approximation.</summary>
        public double BasicTorquePerLevelNm { get; set; } = 4.0;

        /// <summary>Time constant of the brake torque following its command, in seconds. A demo approximation.</summary>
        public double BrakeResponseS { get; set; } = 0.5;
    }
}
