#nullable enable
using System;

namespace ZSim.Core.Physics
{
    /// <summary>
    /// Longitudinal dynamics of one rider (player or NPC: every rider runs the same model): speed and distance along the road from
    /// pedal power, grade, surface, wind, altitude, draft and brake,
    /// with coasting and the supertuck state machine of section 5.2.4.
    /// </summary>
    /// <remarks>
    /// <para>Integration: semi-implicit (symplectic) Euler. The forces are evaluated at the speed at the start of the
    /// step, the new speed is v + a dt with a clamped to +-3 m/s2 and v clamped to 0-100 km/h, and the distance
    /// advances with the new speed. dt is injectable; a dt longer than <see cref="RidePhysicsConfig.FixedStepS"/>
    /// (20 ms) is split into equal sub-steps no longer than it, with the inputs held, so any dt is stable.</para>
    /// <para>Supertuck: grade &lt;= -3 %, speed &gt;= 58 km/h and pedal power &lt; 10 W, all together for 2 s, puts the
    /// rider in the tuck (CdA x 0.65); pedal power &gt;= 10 W ends it.</para>
    /// <para>Deterministic: no clock, no randomness, no allocations in <see cref="Step"/>. Non-finite inputs are
    /// treated as 0 (power also raises the no-data flag) so a bad sample can never poison the state with NaN.</para>
    /// </remarks>
    public sealed class RiderDynamics
    {
        /// <summary>Largest dt a single <see cref="Step"/> accepts, s.</summary>
        public const double MaxStepDurationS = 60.0;

        private const double SubStepTolerance = 1e-9;
        private const double TimerEpsilonS = 1e-9;

        private readonly RidePhysicsConfig config;

        private RiderSetup setup;
        private double totalMassKg;
        private double effectiveMassKg;
        private double riderCdaM2;

        private RiderModifiers modifiers;
        private double massOffsetKg;
        private double cdaFactor = 1.0;
        private double draftFactor = 1.0;

        private double speedMps;
        private double distanceM;
        private double accelerationMps2;
        private bool supertuck;
        private double supertuckTimerS;

        private bool noPowerData;
        private double pedalPowerW;
        private double crr;
        private double airDensityKgM3;
        private double draftSaving;
        private double cdaEffectiveM2;
        private RideForces forces;

        public RiderDynamics(RidePhysicsConfig config, in RiderSetup setup)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            config.Validate();
            this.config = config;
            Configure(setup);
            Reset();
        }

        public RidePhysicsConfig Config
        {
            get { return config; }
        }

        public RiderSetup Setup
        {
            get { return setup; }
        }

        /// <summary>Rider plus bike, kg (the m of the force model).</summary>
        public double TotalMassKg
        {
            get { return totalMassKg; }
        }

        /// <summary>m + the wheel-inertia equivalent, kg (the m_eff of the acceleration).</summary>
        public double EffectiveMassKg
        {
            get { return effectiveMassKg; }
        }

        /// <summary>CdA of the rider in the current setup, without draft or supertuck, m2.</summary>
        public double RiderCdaM2
        {
            get { return riderCdaM2; }
        }

        /// <summary>
        /// CdA with the supertuck but without draft, m2: what the trainer's Cw is computed from (the draft reaches the bike
        /// through the wind field instead).
        /// </summary>
        public double CdaWithoutDraftM2
        {
            get { return (supertuck ? riderCdaM2 * config.SupertuckCdaFactor : riderCdaM2) * cdaFactor; }
        }

        /// <summary>The temporary changes in force (<see cref="RiderModifiers.None"/> unless set).</summary>
        public RiderModifiers Modifiers
        {
            get { return modifiers; }
        }

        /// <summary>Rider plus bike with the modifiers in force, kg: what the last and the next step use.</summary>
        public double ModifiedMassKg
        {
            get { return totalMassKg + massOffsetKg; }
        }

        /// <summary>
        /// The rider's speed, m/s: the physical speed plus the bonus of the modifiers (<see cref="RiderModifiers.BonusSpeedMps"/>,
        /// the Turbo). This is the speed the rider moves at and that everything outside the physics sees.
        /// </summary>
        public double SpeedMps
        {
            get { return speedMps + modifiers.BonusSpeedMps; }
        }

        public double SpeedKmh
        {
            get { return SpeedMps * 3.6; }
        }

        /// <summary>The speed the forces act on, m/s, without the bonus speed.</summary>
        public double PhysicalSpeedMps
        {
            get { return speedMps; }
        }

        /// <summary>Distance travelled along the road since <see cref="Reset"/>, m.</summary>
        public double DistanceM
        {
            get { return distanceM; }
        }

        /// <summary>Acceleration over the last step after both clamps, m/s2 (0 while held at a speed limit).</summary>
        public double AccelerationMps2
        {
            get { return accelerationMps2; }
        }

        public bool InSupertuck
        {
            get { return supertuck; }
        }

        /// <summary>True when the last step had no fresh power data and used 0 W.</summary>
        public bool NoPowerData
        {
            get { return noPowerData; }
        }

        /// <summary>Pedal power used by the last step, W (after the no-data rule and the floor at 0).</summary>
        public double PedalPowerW
        {
            get { return pedalPowerW; }
        }

        /// <summary>Rolling resistance coefficient used by the last step (surface, tyres, wet).</summary>
        public double Crr
        {
            get { return crr; }
        }

        /// <summary>Air density used by the last step, kg/m3.</summary>
        public double AirDensityKgM3
        {
            get { return airDensityKgM3; }
        }

        /// <summary>Draft saving used by the last step (clamped to [0, bunch cap]).</summary>
        public double DraftSaving
        {
            get { return draftSaving; }
        }

        /// <summary>CdA_eff of the last step: CdA x supertuck x (1 - draft), m2.</summary>
        public double CdaEffectiveM2
        {
            get { return cdaEffectiveM2; }
        }

        /// <summary>The forces of the last step, evaluated at the speed at its start (the physics inspector).</summary>
        public RideForces Forces
        {
            get { return forces; }
        }

        /// <summary>Changes the rider or the bike (garage, position change); the motion state is kept.</summary>
        public void Configure(in RiderSetup setup)
        {
            RequirePositive(setup.RiderMassKg, "setup.RiderMassKg");
            RequirePositive(setup.HeightM, "setup.HeightM");
            if (double.IsNaN(setup.BikeMassKg) || double.IsInfinity(setup.BikeMassKg) || setup.BikeMassKg < 0.0)
            {
                throw new ArgumentOutOfRangeException("setup.BikeMassKg", setup.BikeMassKg, "The bike mass must be a finite, non-negative number of kg.");
            }

            double cda = config.RiderCda(setup);
            this.setup = setup;
            totalMassKg = setup.TotalMassKg;
            effectiveMassKg = totalMassKg + config.WheelInertiaMassKg;
            riderCdaM2 = cda;
            ApplyModifiers();
        }

        /// <summary>
        /// Sets the temporary changes to this rider (a boost starting or ending); the motion state is kept and
        /// <see cref="RiderModifiers.None"/> restores the plain model exactly. No allocations.
        /// </summary>
        public void SetModifiers(in RiderModifiers modifiers)
        {
            this.modifiers = modifiers;
            ApplyModifiers();
        }

        /// <summary>Puts the rider at <paramref name="speedMps"/> (clamped to the speed limits) and <paramref name="distanceM"/>, out of the tuck.</summary>
        public void Reset(double speedMps = 0.0, double distanceM = 0.0)
        {
            if (double.IsNaN(speedMps) || double.IsInfinity(speedMps))
            {
                throw new ArgumentOutOfRangeException(nameof(speedMps), speedMps, "The speed must be a finite number.");
            }

            if (double.IsNaN(distanceM) || double.IsInfinity(distanceM))
            {
                throw new ArgumentOutOfRangeException(nameof(distanceM), distanceM, "The distance must be a finite number.");
            }

            this.speedMps = Clamp(speedMps, config.MinSpeedMps(), config.MaxSpeedMps());
            this.distanceM = distanceM;
            accelerationMps2 = 0.0;
            supertuck = false;
            supertuckTimerS = 0.0;
            noPowerData = false;
            pedalPowerW = 0.0;
            crr = config.RollingResistance(SurfaceType.Asphalt, setup.Tyres, false);
            airDensityKgM3 = config.SeaLevelAirDensityKgM3;
            draftSaving = 0.0;
            cdaEffectiveM2 = riderCdaM2;
            forces = default;
        }

        /// <summary>
        /// Advances the rider by <paramref name="dt"/> seconds with <paramref name="inputs"/> held constant
        /// (normally dt = 0.02 s). Throws <see cref="ArgumentOutOfRangeException"/> unless 0 &lt; dt &lt;= 60 s.
        /// </summary>
        public void Step(double dt, in RiderInputs inputs)
        {
            if (!(dt > 0.0) || dt > MaxStepDurationS)
            {
                throw new ArgumentOutOfRangeException(nameof(dt), dt, "The step must last more than 0 and at most 60 s.");
            }

            int subSteps = 1;
            if (dt > config.FixedStepS)
            {
                subSteps = (int)Math.Ceiling((dt / config.FixedStepS) - SubStepTolerance);
            }

            double h = dt / subSteps;
            for (int i = 0; i < subSteps; i++)
            {
                Integrate(h, inputs);
            }
        }

        private void Integrate(double h, in RiderInputs inputs)
        {
            double power = inputs.PedalPowerW;
            bool noData = inputs.NoPowerData || double.IsNaN(power) || double.IsInfinity(power);
            if (noData || power < 0.0)
            {
                power = 0.0;
            }

            double grade = FiniteOrZero(inputs.GradePercent);
            double headwind = FiniteOrZero(inputs.HeadwindMps);
            double altitude = FiniteOrZero(inputs.AltitudeM);
            double draft = Clamp(FiniteOrZero(inputs.DraftSaving) * draftFactor, 0.0, config.DraftBunchCap + modifiers.DraftCapBonus);

            UpdateSupertuck(h, grade, power);

            double rollingCoefficient = config.RollingResistance(inputs.Surface, setup.Tyres, inputs.Wet);
            double rho = config.AirDensity(altitude);
            double cda = CdaWithoutDraftM2 * (1.0 - draft);
            RideForces f = RideForceModel.Evaluate(
                config,
                totalMassKg + massOffsetKg,
                speedMps,
                power,
                grade,
                rollingCoefficient,
                cda,
                headwind,
                rho,
                inputs.Braking);

            double maxAcceleration = config.MaxAccelerationMps2;
            double acceleration = Clamp(f.NetN / (effectiveMassKg + massOffsetKg), -maxAcceleration, maxAcceleration);
            double newSpeed = Clamp(speedMps + (acceleration * h), config.MinSpeedMps(), config.MaxSpeedMps());

            accelerationMps2 = (newSpeed - speedMps) / h;
            speedMps = newSpeed;
            distanceM += (newSpeed + modifiers.BonusSpeedMps) * h;

            noPowerData = noData;
            pedalPowerW = power;
            crr = rollingCoefficient;
            airDensityKgM3 = rho;
            draftSaving = draft;
            cdaEffectiveM2 = cda;
            forces = f;
        }

        private void ApplyModifiers()
        {
            massOffsetKg = (setup.RiderMassKg * (modifiers.RiderMassFactor - 1.0)) + modifiers.ExtraMassKg;
            cdaFactor = modifiers.CdaFactor;
            draftFactor = modifiers.DraftFactor;
        }

        private void UpdateSupertuck(double h, double gradePercent, double power)
        {
            if (supertuck)
            {
                if (power >= config.SupertuckMaxPowerW)
                {
                    supertuck = false;
                    supertuckTimerS = 0.0;
                }

                return;
            }

            bool conditions = gradePercent <= config.SupertuckMaxGradePercent
                && speedMps >= config.SupertuckMinSpeedMps()
                && power < config.SupertuckMaxPowerW;
            if (!conditions)
            {
                supertuckTimerS = 0.0;
                return;
            }

            supertuckTimerS += h;
            if (supertuckTimerS >= config.SupertuckEntryDelayS - TimerEpsilonS)
            {
                supertuck = true;
                supertuckTimerS = 0.0;
            }
        }

        private static double FiniteOrZero(double value)
        {
            return double.IsNaN(value) || double.IsInfinity(value) ? 0.0 : value;
        }

        private static double Clamp(double value, double min, double max)
        {
            return value < min ? min : (value > max ? max : value);
        }

        private static void RequirePositive(double value, string name)
        {
            if (!(value > 0.0) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(name, value, "Must be a finite number greater than zero.");
            }
        }
    }
}
