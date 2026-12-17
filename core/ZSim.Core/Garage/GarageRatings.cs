#nullable enable
using System;
using ZSim.Core.Physics;

namespace ZSim.Core.Garage
{
    /// <summary>
    /// The Garage's four bars: flat speed (km/h at 250 W on the flat), climbing (km/h at
    /// 250 W on 7 %), lightness (total mass) and aero (CdA), each from the ride's own physics for this rider. Each is placed
    /// between the worst and the best combination of frame, wheels, tyres and helmet the catalog allows, and shown as
    /// <see cref="FloorSegments"/> to <see cref="Segments"/> lit segments: no bike reads as bad, only different. Kit, hair,
    /// glasses and the other cosmetic items do not enter. Make one <see cref="GarageRatingScale"/> per rider and rate
    /// presets against it.
    /// </summary>
    public readonly struct GarageRatings
    {
        /// <summary>Segments in a bar.</summary>
        public const int Segments = 10;

        /// <summary>Segments the worst combination lights (the best lights all of them).</summary>
        public const int FloorSegments = 6;

        public const double PowerW = 250.0;

        public const double ClimbGradePercent = 7.0;

        internal GarageRatings(GarageRatingScale scale, RiderSetup setup, RidePhysicsConfig physics)
        {
            GarageRatingScale.Measure(setup, physics, out double flat, out double climb, out double mass, out double cda);
            FlatSpeedKmh = flat;
            ClimbSpeedKmh = climb;
            TotalMassKg = mass;
            CdaM2 = cda;
            Drafts = !setup.IsTimeTrialBike;
            FlatSpeed = Fill(flat, scale.FlatWorst, scale.FlatBest);
            Climbing = Fill(climb, scale.ClimbWorst, scale.ClimbBest);
            Lightness = Fill(mass, scale.MassWorst, scale.MassBest);
            Aero = Fill(cda, scale.CdaWorst, scale.CdaBest);
        }

        public double FlatSpeedKmh { get; }

        public double ClimbSpeedKmh { get; }

        public double TotalMassKg { get; }

        public double CdaM2 { get; }

        /// <summary>False on a time-trial bike (the "No draft" tag).</summary>
        public bool Drafts { get; }

        /// <summary>The flat-speed bar, <see cref="FloorSegments"/>/<see cref="Segments"/> to 1.</summary>
        public double FlatSpeed { get; }

        public double Climbing { get; }

        public double Lightness { get; }

        public double Aero { get; }

        /// <summary>A bar's lit segments, <see cref="FloorSegments"/> to <see cref="Segments"/>.</summary>
        public static int Lit(double fill)
        {
            return Math.Max(FloorSegments, Math.Min(Segments, (int)Math.Round(fill * Segments)));
        }

        /// <summary>Where <paramref name="value"/> sits between the worst and the best, as a share of the bar (the worst at the floor).</summary>
        private static double Fill(double value, double worst, double best)
        {
            double floor = FloorSegments / (double)Segments;
            if (Math.Abs(best - worst) < 1e-9)
            {
                return 1.0;
            }

            double t = Math.Max(0.0, Math.Min(1.0, (value - worst) / (best - worst)));
            return floor + ((1.0 - floor) * t);
        }
    }

    /// <summary>The worst and best of each bar over every combination the catalog allows, for one rider's mass and height.</summary>
    public sealed class GarageRatingScale
    {
        private readonly ItemCatalog catalog;
        private readonly RidePhysicsConfig physics;
        private readonly double riderMassKg;
        private readonly double heightM;

        private GarageRatingScale(ItemCatalog catalog, RidePhysicsConfig physics, double riderMassKg, double heightM)
        {
            this.catalog = catalog;
            this.physics = physics;
            this.riderMassKg = riderMassKg;
            this.heightM = heightM;
            FlatWorst = double.MaxValue;
            FlatBest = double.MinValue;
            ClimbWorst = double.MaxValue;
            ClimbBest = double.MinValue;
            MassWorst = double.MinValue;
            MassBest = double.MaxValue;
            CdaWorst = double.MinValue;
            CdaBest = double.MaxValue;
            bool[] helmets = AeroHelmetChoices(catalog);
            foreach (CatalogItem frame in catalog.Of(ItemCategory.Frame))
            {
                foreach (string wheels in frame.AllowedWheels)
                {
                    foreach (string tyre in frame.AllowedTyres)
                    {
                        foreach (bool aero in helmets)
                        {
                            RiderSetup setup = GarageSetup.Build(catalog, frame, wheels, tyre, aero, riderMassKg, heightM);
                            Measure(setup, physics, out double flat, out double climb, out double mass, out double cda);
                            FlatWorst = Math.Min(FlatWorst, flat);
                            FlatBest = Math.Max(FlatBest, flat);
                            ClimbWorst = Math.Min(ClimbWorst, climb);
                            ClimbBest = Math.Max(ClimbBest, climb);
                            MassWorst = Math.Max(MassWorst, mass);
                            MassBest = Math.Min(MassBest, mass);
                            CdaWorst = Math.Max(CdaWorst, cda);
                            CdaBest = Math.Min(CdaBest, cda);
                        }
                    }
                }
            }
        }

        public double FlatWorst { get; }

        public double FlatBest { get; }

        public double ClimbWorst { get; }

        public double ClimbBest { get; }

        public double MassWorst { get; }

        public double MassBest { get; }

        public double CdaWorst { get; }

        public double CdaBest { get; }

        /// <summary>The scale for a rider of this mass and height.</summary>
        public static GarageRatingScale For(ItemCatalog catalog, RidePhysicsConfig physics, double riderMassKg, double heightM)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            if (physics == null)
            {
                throw new ArgumentNullException(nameof(physics));
            }

            return new GarageRatingScale(catalog, physics, riderMassKg, heightM);
        }

        /// <summary>The ratings of a preset on this scale.</summary>
        public GarageRatings Rate(AvatarConfig config)
        {
            return new GarageRatings(this, GarageSetup.ToRiderSetup(config, riderMassKg, heightM, catalog), physics);
        }

        internal static void Measure(RiderSetup setup, RidePhysicsConfig physics, out double flatKmh, out double climbKmh, out double massKg, out double cdaM2)
        {
            cdaM2 = physics.RiderCda(setup);
            massKg = setup.TotalMassKg;
            double crr = physics.RollingResistance(SurfaceType.Asphalt, setup.Tyres, false);
            flatKmh = 3.6 * RideForceModel.SteadyStateSpeed(physics, GarageRatings.PowerW, massKg, 0.0, crr, cdaM2);
            climbKmh = 3.6 * RideForceModel.SteadyStateSpeed(physics, GarageRatings.PowerW, massKg, GarageRatings.ClimbGradePercent, crr, cdaM2);
        }

        private static bool[] AeroHelmetChoices(ItemCatalog catalog)
        {
            bool plain = false;
            bool aero = false;
            foreach (CatalogItem helmet in catalog.Of(ItemCategory.Helmet))
            {
                plain |= !helmet.AeroHelmet;
                aero |= helmet.AeroHelmet;
            }

            return plain && aero ? new[] { false, true } : new[] { aero };
        }
    }
}
