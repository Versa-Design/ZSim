#nullable enable
using System.Globalization;

namespace ZSim.Core.Physics
{
    /// <summary>
    /// The rider and the bike as the physics model sees them: rider mass and height (they scale the CdA through the
    /// body factor), bike mass, riding position, wheels, helmet and tyres. The garage and the NPC personalities map
    /// their own data onto this.
    /// </summary>
    public readonly struct RiderSetup
    {
        public RiderSetup(
            double riderMassKg,
            double heightM,
            double bikeMassKg,
            RidingPosition position = RidingPosition.RoadHoods,
            WheelSet wheels = WheelSet.Standard,
            bool aeroHelmet = false,
            TyreClass tyres = TyreClass.Road)
        {
            RiderMassKg = riderMassKg;
            HeightM = heightM;
            BikeMassKg = bikeMassKg;
            Position = position;
            Wheels = wheels;
            AeroHelmet = aeroHelmet;
            Tyres = tyres;
        }

        /// <summary>
        /// The reference rider: 75 kg, 1.80 m, 8 kg bike (83 kg in total), road bike on the
        /// hoods, standard wheels and helmet, road tyres. Its CdA is exactly the road-hoods base, 0.320 m2.
        /// </summary>
        public static RiderSetup Reference
        {
            get { return new RiderSetup(75.0, 1.80, 8.0); }
        }

        /// <summary>Body mass of the rider in kg (with clothing); it also drives the body factor of the CdA.</summary>
        public double RiderMassKg { get; }

        /// <summary>Height of the rider in metres; it drives the body factor of the CdA.</summary>
        public double HeightM { get; }

        /// <summary>Mass of the bike and everything on it, in kg.</summary>
        public double BikeMassKg { get; }

        public RidingPosition Position { get; }

        public WheelSet Wheels { get; }

        public bool AeroHelmet { get; }

        public TyreClass Tyres { get; }

        /// <summary>Rider plus bike: the m of the force model (the dynamics add the wheel-inertia equivalent).</summary>
        public double TotalMassKg
        {
            get { return RiderMassKg + BikeMassKg; }
        }

        /// <summary>True on a time-trial bike, which gets no draft (the usual convention of cycling simulators).</summary>
        public bool IsTimeTrialBike
        {
            get { return Position == RidingPosition.TimeTrial; }
        }

        /// <summary>The same rider and bike in another position (for example the drops at speed).</summary>
        public RiderSetup WithPosition(RidingPosition position)
        {
            return new RiderSetup(RiderMassKg, HeightM, BikeMassKg, position, Wheels, AeroHelmet, Tyres);
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "rider {0:0.0} kg / {1:0.00} m, bike {2:0.0} kg, {3}, wheels {4}, aero helmet {5}, tyres {6}",
                RiderMassKg,
                HeightM,
                BikeMassKg,
                Position,
                Wheels,
                AeroHelmet,
                Tyres);
        }
    }
}
