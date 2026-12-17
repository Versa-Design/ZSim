#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Physics
{
    /// <summary>
    /// Every constant of the ride physics. A plain
    /// serialisable object with public fields so that one schema serves everywhere: Unity embeds it in a
    /// ScriptableObject, the core tests and tools/physics-reference read and write it as JSON
    /// (testdata/physics/ride-physics-config.json), and the diagnostics screen can tune it live.
    /// </summary>
    /// <remarks>
    /// The class is mutable: <see cref="Default"/> returns a new instance on every call, and whoever edits an
    /// instance calls <see cref="Validate"/> afterwards. Lengths are in metres, speeds of the integration in m/s,
    /// thresholds that people read in km/h are stored in km/h (with an Mps helper method), forces in newtons.
    /// Derived values are methods, not properties, so serialisers see only the fields.
    /// </remarks>
    [Serializable]
    public sealed class RidePhysicsConfig
    {
        /// <summary>Gravitational acceleration g, m/s2.</summary>
        public double GravityMps2 = 9.81;

        /// <summary>Air density at sea level, kg/m3.</summary>
        public double SeaLevelAirDensityKgM3 = 1.225;

        /// <summary>Scale height H of the density model rho(h) = rho0 x exp(-h / H), m.</summary>
        public double AirDensityScaleHeightM = 8500.0;

        /// <summary>Drivetrain efficiency eta: road power = eta x pedal power.</summary>
        public double DrivetrainEfficiency = 0.975;

        /// <summary>Mass equivalent of the wheels' rotational inertia, added to m in the acceleration term, kg.</summary>
        public double WheelInertiaMassKg = 0.9;

        /// <summary>Base CdA, road bike on the hoods (reference 75 kg / 1.80 m rider), m2.</summary>
        public double CdaRoadHoodsM2 = 0.320;

        /// <summary>Base CdA, road bike in the drops, m2.</summary>
        public double CdaRoadDropsM2 = 0.290;

        /// <summary>Base CdA, aero road bike, m2.</summary>
        public double CdaAeroRoadM2 = 0.300;

        /// <summary>Base CdA, time-trial bike, m2.</summary>
        public double CdaTimeTrialM2 = 0.250;

        /// <summary>Base CdA, gravel bike, m2.</summary>
        public double CdaGravelM2 = 0.340;

        /// <summary>Base CdA, mountain bike, m2.</summary>
        public double CdaMountainM2 = 0.400;

        /// <summary>Body factor reference height, m: k_body = (height / 1.80)^0.725 x (weight / 75)^0.425 (Du Bois body-surface scaling).</summary>
        public double BodyReferenceHeightM = 1.80;

        /// <summary>Body factor height exponent.</summary>
        public double BodyHeightExponent = 0.725;

        /// <summary>Body factor reference rider mass, kg.</summary>
        public double BodyReferenceMassKg = 75.0;

        /// <summary>Body factor mass exponent.</summary>
        public double BodyMassExponent = 0.425;

        /// <summary>CdA reduction of 50 mm deep-section wheels (0.01 = 1 %).</summary>
        public double AeroWheels50mmCdaReduction = 0.01;

        /// <summary>CdA reduction of 80 mm deep-section wheels.</summary>
        public double AeroWheels80mmCdaReduction = 0.02;

        /// <summary>CdA reduction of a disc wheel set.</summary>
        public double DiscWheelCdaReduction = 0.03;

        /// <summary>CdA reduction of an aero helmet.</summary>
        public double AeroHelmetCdaReduction = 0.02;

        /// <summary>Rolling resistance on asphalt (slick tyres; one value for every tyre class).</summary>
        public double CrrAsphalt = 0.0040;

        /// <summary>Rolling resistance on cobbles (one value for every tyre class).</summary>
        public double CrrCobbles = 0.0080;

        /// <summary>Rolling resistance on a wooden track (one value for every tyre class).</summary>
        public double CrrWoodenTrack = 0.0025;

        /// <summary>Rolling resistance on gravel with gravel tyres.</summary>
        public double CrrGravelGravelTyres = 0.0080;

        /// <summary>Rolling resistance on gravel with road tyres.</summary>
        public double CrrGravelRoadTyres = 0.0140;

        /// <summary>Rolling resistance on dirt with gravel tyres.</summary>
        public double CrrDirtGravelTyres = 0.0100;

        /// <summary>Rolling resistance on dirt with road tyres.</summary>
        public double CrrDirtRoadTyres = 0.0200;

        /// <summary>Multiplier of the rolling resistance on a wet road.</summary>
        public double WetCrrMultiplier = 1.10;

        /// <summary>Largest per-wheel saving s_i, at the smallest gap (33 %).</summary>
        public double DraftSingleWheelMax = 0.33;

        /// <summary>Weight k of every wheel in the stacking product s = 1 - prod(1 - k x s_i).</summary>
        public double DraftStackingFactor = 0.75;

        /// <summary>Cap of the combined saving in a bunch (50 %).</summary>
        public double DraftBunchCap = 0.50;

        /// <summary>Smallest longitudinal gap of the draft cone, m (full per-wheel saving).</summary>
        public double DraftMinGapM = 0.6;

        /// <summary>Largest longitudinal gap of the draft cone, m (the saving reaches zero).</summary>
        public double DraftMaxGapM = 8.0;

        /// <summary>Largest lateral offset of the draft cone, m.</summary>
        public double DraftMaxLateralOffsetM = 0.8;

        /// <summary>CdA multiplier in the supertuck.</summary>
        public double SupertuckCdaFactor = 0.65;

        /// <summary>Supertuck entry: grade at or below this value, %.</summary>
        public double SupertuckMaxGradePercent = -3.0;

        /// <summary>Supertuck entry: speed at or above this value, km/h.</summary>
        public double SupertuckMinSpeedKmh = 58.0;

        /// <summary>Supertuck entry: pedal power below this value; exit: pedal power at or above it, W.</summary>
        public double SupertuckMaxPowerW = 10.0;

        /// <summary>Supertuck entry: how long the three entry conditions must hold together, s.</summary>
        public double SupertuckEntryDelayS = 2.0;

        /// <summary>Brake force as a fraction of the weight: F_brake = 0.4 x m x g.</summary>
        public double BrakeForceFactor = 0.4;

        /// <summary>Fixed integration step, s (50 Hz). Longer steps passed to the dynamics are split into sub-steps of at most this length.</summary>
        public double FixedStepS = 0.02;

        /// <summary>Lower speed clamp, km/h (0: the bike never rolls backwards).</summary>
        public double MinSpeedKmh = 0.0;

        /// <summary>Upper speed clamp, km/h (hard cap).</summary>
        public double MaxSpeedKmh = 100.0;

        /// <summary>Clamp of the acceleration magnitude, m/s2 (standing starts, braking).</summary>
        public double MaxAccelerationMps2 = 3.0;

        /// <summary>Speed floor of the propulsive term P / max(v, 0.5), m/s.</summary>
        public double MinSpeedForPowerMps = 0.5;

        /// <summary>A telemetry sample is held for this many nominal periods, and at least <see cref="PowerHoldMinS"/>.</summary>
        public double PowerHoldPeriods = 2.5;

        /// <summary>
        /// A sample is held at least this long, s, whatever the period: at 5 Hz 2.5 periods (500 ms) is less than the
        /// radio's jitter with several bikes on one adapter.
        /// </summary>
        public double PowerHoldMinS = 1.2;

        /// <summary>After the hold, power and cadence fall linearly to 0 over this time, s, instead of at once.</summary>
        public double PowerDecayS = 1.0;

        /// <summary>The ride reports "no bike data" once the last sample is this old, s, or at once when the link is down.</summary>
        public double NoDataAfterS = 3.0;

        /// <summary>A new instance with the values of record; a fresh object on every call.</summary>
        public static RidePhysicsConfig Default
        {
            get { return new RidePhysicsConfig(); }
        }

        /// <summary>A field-by-field copy (every field is a value).</summary>
        public RidePhysicsConfig Clone()
        {
            return (RidePhysicsConfig)MemberwiseClone();
        }

        public double MinSpeedMps()
        {
            return MinSpeedKmh / 3.6;
        }

        public double MaxSpeedMps()
        {
            return MaxSpeedKmh / 3.6;
        }

        public double SupertuckMinSpeedMps()
        {
            return SupertuckMinSpeedKmh / 3.6;
        }

        /// <summary>Air density at <paramref name="altitudeM"/>: rho0 x exp(-h / H).</summary>
        public double AirDensity(double altitudeM)
        {
            return SeaLevelAirDensityKgM3 * Math.Exp(-altitudeM / AirDensityScaleHeightM);
        }

        /// <summary>Base CdA of a riding position, m2.</summary>
        public double CdaBase(RidingPosition position)
        {
            switch (position)
            {
                case RidingPosition.RoadHoods:
                    return CdaRoadHoodsM2;
                case RidingPosition.RoadDrops:
                    return CdaRoadDropsM2;
                case RidingPosition.AeroRoad:
                    return CdaAeroRoadM2;
                case RidingPosition.TimeTrial:
                    return CdaTimeTrialM2;
                case RidingPosition.Gravel:
                    return CdaGravelM2;
                case RidingPosition.Mountain:
                    return CdaMountainM2;
                default:
                    throw new ArgumentOutOfRangeException(nameof(position), position, "Unknown riding position.");
            }
        }

        /// <summary>Body factor k_body = (height / 1.80)^0.725 x (rider mass / 75)^0.425; 1 for the reference rider.</summary>
        public double BodyFactor(double heightM, double riderMassKg)
        {
            return Math.Pow(heightM / BodyReferenceHeightM, BodyHeightExponent)
                * Math.Pow(riderMassKg / BodyReferenceMassKg, BodyMassExponent);
        }

        /// <summary>CdA multiplier of a wheel set (1 for standard wheels).</summary>
        public double WheelCdaFactor(WheelSet wheels)
        {
            switch (wheels)
            {
                case WheelSet.Standard:
                    return 1.0;
                case WheelSet.Aero50mm:
                    return 1.0 - AeroWheels50mmCdaReduction;
                case WheelSet.Aero80mm:
                    return 1.0 - AeroWheels80mmCdaReduction;
                case WheelSet.Disc:
                    return 1.0 - DiscWheelCdaReduction;
                default:
                    throw new ArgumentOutOfRangeException(nameof(wheels), wheels, "Unknown wheel set.");
            }
        }

        /// <summary>CdA multiplier of the helmet (1 for a standard helmet).</summary>
        public double HelmetCdaFactor(bool aeroHelmet)
        {
            return aeroHelmet ? 1.0 - AeroHelmetCdaReduction : 1.0;
        }

        /// <summary>
        /// CdA of a rider without draft or supertuck: CdA_base(position) x k_body(height, mass) x wheels x helmet, m2.
        /// </summary>
        public double RiderCda(in RiderSetup setup)
        {
            return CdaBase(setup.Position)
                * BodyFactor(setup.HeightM, setup.RiderMassKg)
                * WheelCdaFactor(setup.Wheels)
                * HelmetCdaFactor(setup.AeroHelmet);
        }

        /// <summary>Rolling resistance coefficient of a surface for a tyre class, times 1.10 on a wet road.</summary>
        public double RollingResistance(SurfaceType surface, TyreClass tyres, bool wet)
        {
            double crr;
            switch (surface)
            {
                case SurfaceType.Asphalt:
                    crr = CrrAsphalt;
                    break;
                case SurfaceType.Cobbles:
                    crr = CrrCobbles;
                    break;
                case SurfaceType.WoodenTrack:
                    crr = CrrWoodenTrack;
                    break;
                case SurfaceType.Gravel:
                    crr = tyres == TyreClass.Gravel ? CrrGravelGravelTyres : CrrGravelRoadTyres;
                    break;
                case SurfaceType.Dirt:
                    crr = tyres == TyreClass.Gravel ? CrrDirtGravelTyres : CrrDirtRoadTyres;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(surface), surface, "Unknown surface.");
            }

            return wet ? crr * WetCrrMultiplier : crr;
        }

        /// <summary>
        /// Throws <see cref="InvalidOperationException"/> naming the first field whose value the model cannot use
        /// (not finite, out of range, or inconsistent with another field).
        /// </summary>
        public void Validate()
        {
            Positive(GravityMps2, nameof(GravityMps2));
            Positive(SeaLevelAirDensityKgM3, nameof(SeaLevelAirDensityKgM3));
            Positive(AirDensityScaleHeightM, nameof(AirDensityScaleHeightM));
            Range(DrivetrainEfficiency, 0.0, 1.0, false, nameof(DrivetrainEfficiency));
            NonNegative(WheelInertiaMassKg, nameof(WheelInertiaMassKg));

            Positive(CdaRoadHoodsM2, nameof(CdaRoadHoodsM2));
            Positive(CdaRoadDropsM2, nameof(CdaRoadDropsM2));
            Positive(CdaAeroRoadM2, nameof(CdaAeroRoadM2));
            Positive(CdaTimeTrialM2, nameof(CdaTimeTrialM2));
            Positive(CdaGravelM2, nameof(CdaGravelM2));
            Positive(CdaMountainM2, nameof(CdaMountainM2));

            Positive(BodyReferenceHeightM, nameof(BodyReferenceHeightM));
            Finite(BodyHeightExponent, nameof(BodyHeightExponent));
            Positive(BodyReferenceMassKg, nameof(BodyReferenceMassKg));
            Finite(BodyMassExponent, nameof(BodyMassExponent));

            Fraction(AeroWheels50mmCdaReduction, nameof(AeroWheels50mmCdaReduction));
            Fraction(AeroWheels80mmCdaReduction, nameof(AeroWheels80mmCdaReduction));
            Fraction(DiscWheelCdaReduction, nameof(DiscWheelCdaReduction));
            Fraction(AeroHelmetCdaReduction, nameof(AeroHelmetCdaReduction));

            Fraction(CrrAsphalt, nameof(CrrAsphalt));
            Fraction(CrrCobbles, nameof(CrrCobbles));
            Fraction(CrrWoodenTrack, nameof(CrrWoodenTrack));
            Fraction(CrrGravelGravelTyres, nameof(CrrGravelGravelTyres));
            Fraction(CrrGravelRoadTyres, nameof(CrrGravelRoadTyres));
            Fraction(CrrDirtGravelTyres, nameof(CrrDirtGravelTyres));
            Fraction(CrrDirtRoadTyres, nameof(CrrDirtRoadTyres));
            Positive(WetCrrMultiplier, nameof(WetCrrMultiplier));

            Fraction(DraftSingleWheelMax, nameof(DraftSingleWheelMax));
            Range(DraftStackingFactor, 0.0, 1.0, true, nameof(DraftStackingFactor));
            Fraction(DraftBunchCap, nameof(DraftBunchCap));
            NonNegative(DraftMinGapM, nameof(DraftMinGapM));
            Positive(DraftMaxGapM - DraftMinGapM, nameof(DraftMaxGapM) + " - " + nameof(DraftMinGapM));
            NonNegative(DraftMaxLateralOffsetM, nameof(DraftMaxLateralOffsetM));

            Range(SupertuckCdaFactor, 0.0, 1.0, false, nameof(SupertuckCdaFactor));
            Finite(SupertuckMaxGradePercent, nameof(SupertuckMaxGradePercent));
            NonNegative(SupertuckMinSpeedKmh, nameof(SupertuckMinSpeedKmh));
            NonNegative(SupertuckMaxPowerW, nameof(SupertuckMaxPowerW));
            NonNegative(SupertuckEntryDelayS, nameof(SupertuckEntryDelayS));

            NonNegative(BrakeForceFactor, nameof(BrakeForceFactor));

            Positive(FixedStepS, nameof(FixedStepS));
            NonNegative(MinSpeedKmh, nameof(MinSpeedKmh));
            Positive(MaxSpeedKmh - MinSpeedKmh, nameof(MaxSpeedKmh) + " - " + nameof(MinSpeedKmh));
            Positive(MaxAccelerationMps2, nameof(MaxAccelerationMps2));
            Positive(MinSpeedForPowerMps, nameof(MinSpeedForPowerMps));
            Positive(PowerHoldPeriods, nameof(PowerHoldPeriods));
            NonNegative(PowerHoldMinS, nameof(PowerHoldMinS));
            NonNegative(PowerDecayS, nameof(PowerDecayS));
            NonNegative(NoDataAfterS, nameof(NoDataAfterS));
        }

        private static void Finite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw Invalid(name, value, "must be a finite number");
            }
        }

        private static void Positive(double value, string name)
        {
            Finite(value, name);
            if (value <= 0.0)
            {
                throw Invalid(name, value, "must be greater than zero");
            }
        }

        private static void NonNegative(double value, string name)
        {
            Finite(value, name);
            if (value < 0.0)
            {
                throw Invalid(name, value, "must not be negative");
            }
        }

        /// <summary>A share in [0, 1).</summary>
        private static void Fraction(double value, string name)
        {
            Finite(value, name);
            if (value < 0.0 || value >= 1.0)
            {
                throw Invalid(name, value, "must lie in [0, 1)");
            }
        }

        /// <summary>A value in (min, max], or [min, max] when <paramref name="includeMin"/>.</summary>
        private static void Range(double value, double min, double max, bool includeMin, string name)
        {
            Finite(value, name);
            bool aboveMin = includeMin ? value >= min : value > min;
            if (!aboveMin || value > max)
            {
                throw Invalid(name, value, "must lie in " + (includeMin ? "[" : "(") + min.ToString(CultureInfo.InvariantCulture) + ", " + max.ToString(CultureInfo.InvariantCulture) + "]");
            }
        }

        private static InvalidOperationException Invalid(string name, double value, string rule)
        {
            return new InvalidOperationException(
                "RidePhysicsConfig." + name + " = " + value.ToString("R", CultureInfo.InvariantCulture) + ": " + rule + ".");
        }
    }
}
