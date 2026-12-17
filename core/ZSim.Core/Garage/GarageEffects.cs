#nullable enable
using System;
using ZSim.Core.Physics;

namespace ZSim.Core.Garage
{
    /// <summary>
    /// The figures of the garage's effects panel: the preset's CdA and its change against the
    /// reference bike for the same rider, the rolling resistance on dry asphalt, the total mass, whether it drafts, and the
    /// steady speed on the flat at a power, against the reference bike. All from the ride's own physics model.
    /// </summary>
    public readonly struct GarageEffects
    {
        public const double PanelPowerW = 250.0;

        private GarageEffects(RiderSetup setup, RiderSetup reference, RidePhysicsConfig physics, double powerW)
        {
            CdaM2 = physics.RiderCda(setup);
            ReferenceCdaM2 = physics.RiderCda(reference);
            Crr = physics.RollingResistance(SurfaceType.Asphalt, setup.Tyres, false);
            TotalMassKg = setup.TotalMassKg;
            Drafts = !setup.IsTimeTrialBike;
            PowerW = powerW;
            SpeedKmh = 3.6 * RideForceModel.SteadyStateSpeed(physics, powerW, setup.TotalMassKg, 0.0, Crr, CdaM2);
            double referenceCrr = physics.RollingResistance(SurfaceType.Asphalt, reference.Tyres, false);
            ReferenceSpeedKmh = 3.6 * RideForceModel.SteadyStateSpeed(physics, powerW, reference.TotalMassKg, 0.0, referenceCrr, ReferenceCdaM2);
        }

        public double CdaM2 { get; }

        public double ReferenceCdaM2 { get; }

        /// <summary>The CdA change against the reference bike, as a fraction (-0.09 is 9 % less drag).</summary>
        public double CdaChange => CdaM2 / ReferenceCdaM2 - 1.0;

        public double Crr { get; }

        public double TotalMassKg { get; }

        /// <summary>False on a time-trial bike (no draft).</summary>
        public bool Drafts { get; }

        public double PowerW { get; }

        public double SpeedKmh { get; }

        public double ReferenceSpeedKmh { get; }

        public double SpeedGainKmh => SpeedKmh - ReferenceSpeedKmh;

        /// <summary>The effects of a preset for a rider of this mass and height.</summary>
        public static GarageEffects Of(AvatarConfig config, double riderMassKg, double heightM, ItemCatalog catalog, RidePhysicsConfig physics, double powerW = PanelPowerW)
        {
            if (physics == null)
            {
                throw new ArgumentNullException(nameof(physics));
            }

            RiderSetup setup = GarageSetup.ToRiderSetup(config, riderMassKg, heightM, catalog);
            RiderSetup reference = GarageSetup.Reference(riderMassKg, heightM, catalog);
            return new GarageEffects(setup, reference, physics, powerW);
        }
    }
}
