#nullable enable
using System;

namespace ZSim.Core.Physics
{
    /// <summary>
    /// The force model (the Martin et al. power model written as forces), shared by the
    /// rider dynamics, the steady-state solver behind testdata/physics/reference.csv and anyone who needs the
    /// power for a speed (NPC brains). Pure functions, no state, no allocations.
    /// </summary>
    /// <remarks>
    /// theta = atan(G / 100); F_grav = m g sin(theta); F_roll = m g Crr cos(theta);
    /// F_aero = 0.5 rho(h) CdA_eff (v + w)^2 sign(v + w) with w positive for a head wind;
    /// F_prop = eta P / max(v, 0.5); m_eff = m + 0.9 in the acceleration (the dynamics' job).
    /// </remarks>
    public static class RideForceModel
    {
        /// <summary>Bisection steps of the steady-state solver; far more than the 53 bits of a double need.</summary>
        private const int SolverIterations = 200;

        /// <summary>Weight component along the road, N; negative downhill.</summary>
        public static double GravityForce(RidePhysicsConfig config, double massKg, double gradePercent)
        {
            return massKg * config.GravityMps2 * Math.Sin(Math.Atan(gradePercent / 100.0));
        }

        /// <summary>Rolling resistance, N.</summary>
        public static double RollingForce(RidePhysicsConfig config, double massKg, double gradePercent, double crr)
        {
            return massKg * config.GravityMps2 * crr * Math.Cos(Math.Atan(gradePercent / 100.0));
        }

        /// <summary>Aerodynamic drag, N: 0.5 rho CdA (v + w) |v + w|; <paramref name="headwindMps"/> is positive for a head wind.</summary>
        public static double AeroForce(double airDensityKgM3, double cdaM2, double speedMps, double headwindMps)
        {
            double relative = speedMps + headwindMps;
            return 0.5 * airDensityKgM3 * cdaM2 * relative * Math.Abs(relative);
        }

        /// <summary>Propulsive force at the road, N: eta P / max(v, 0.5) (the floor keeps a standing start finite).</summary>
        public static double PropulsiveForce(RidePhysicsConfig config, double pedalPowerW, double speedMps)
        {
            return config.DrivetrainEfficiency * pedalPowerW / Math.Max(speedMps, config.MinSpeedForPowerMps);
        }

        /// <summary>Brake force, N: 0.4 m g.</summary>
        public static double BrakeForce(RidePhysicsConfig config, double massKg)
        {
            return config.BrakeForceFactor * massKg * config.GravityMps2;
        }

        /// <summary>All the forces at one instant (<paramref name="massKg"/> is m, without the wheel-inertia equivalent).</summary>
        public static RideForces Evaluate(
            RidePhysicsConfig config,
            double massKg,
            double speedMps,
            double pedalPowerW,
            double gradePercent,
            double crr,
            double cdaM2,
            double headwindMps,
            double airDensityKgM3,
            bool braking)
        {
            return new RideForces(
                PropulsiveForce(config, pedalPowerW, speedMps),
                GravityForce(config, massKg, gradePercent),
                RollingForce(config, massKg, gradePercent, crr),
                AeroForce(airDensityKgM3, cdaM2, speedMps, headwindMps),
                braking ? BrakeForce(config, massKg) : 0.0);
        }

        /// <summary>
        /// The speed at which the dynamics settle for a constant pedal power, m/s: the root of
        /// F_prop(v) = F_grav + F_roll + F_aero(v), found by bisection on [min speed, max speed]. Returns the lower
        /// clamp when the power cannot move the rider (or there is none on a climb or the flat) and the upper clamp
        /// when the equilibrium lies above it. Deterministic and allocation-free.
        /// </summary>
        public static double SteadyStateSpeed(
            RidePhysicsConfig config,
            double pedalPowerW,
            double massKg,
            double gradePercent,
            double crr,
            double cdaM2,
            double headwindMps = 0.0,
            double altitudeM = 0.0)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            RequireFinite(pedalPowerW, nameof(pedalPowerW));
            RequireFinite(gradePercent, nameof(gradePercent));
            RequireFinite(headwindMps, nameof(headwindMps));
            RequireFinite(altitudeM, nameof(altitudeM));
            RequirePositive(massKg, nameof(massKg));
            RequireNonNegative(crr, nameof(crr));
            RequireNonNegative(cdaM2, nameof(cdaM2));

            double power = Math.Max(0.0, pedalPowerW);
            double rho = config.AirDensity(altitudeM);
            double low = config.MinSpeedMps();
            double high = config.MaxSpeedMps();

            if (NetForce(config, power, massKg, gradePercent, crr, cdaM2, headwindMps, rho, low) <= 0.0)
            {
                return low;
            }

            if (NetForce(config, power, massKg, gradePercent, crr, cdaM2, headwindMps, rho, high) >= 0.0)
            {
                return high;
            }

            for (int i = 0; i < SolverIterations; i++)
            {
                double middle = 0.5 * (low + high);
                if (middle <= low || middle >= high)
                {
                    break;
                }

                if (NetForce(config, power, massKg, gradePercent, crr, cdaM2, headwindMps, rho, middle) > 0.0)
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }

            return 0.5 * (low + high);
        }

        /// <summary>
        /// The pedal power that holds <paramref name="speedMps"/> steady, W: max(v, 0.5) (F_grav + F_roll + F_aero) / eta,
        /// floored at 0 (a descent that is faster than the speed needs no power).
        /// </summary>
        public static double SteadyStatePower(
            RidePhysicsConfig config,
            double speedMps,
            double massKg,
            double gradePercent,
            double crr,
            double cdaM2,
            double headwindMps = 0.0,
            double altitudeM = 0.0)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            RequireFinite(gradePercent, nameof(gradePercent));
            RequireFinite(headwindMps, nameof(headwindMps));
            RequireFinite(altitudeM, nameof(altitudeM));
            RequireNonNegative(speedMps, nameof(speedMps));
            RequirePositive(massKg, nameof(massKg));
            RequireNonNegative(crr, nameof(crr));
            RequireNonNegative(cdaM2, nameof(cdaM2));

            double rho = config.AirDensity(altitudeM);
            double resistance = GravityForce(config, massKg, gradePercent)
                + RollingForce(config, massKg, gradePercent, crr)
                + AeroForce(rho, cdaM2, speedMps, headwindMps);
            double power = Math.Max(speedMps, config.MinSpeedForPowerMps) * resistance / config.DrivetrainEfficiency;
            return Math.Max(0.0, power);
        }

        private static double NetForce(
            RidePhysicsConfig config,
            double pedalPowerW,
            double massKg,
            double gradePercent,
            double crr,
            double cdaM2,
            double headwindMps,
            double airDensityKgM3,
            double speedMps)
        {
            return PropulsiveForce(config, pedalPowerW, speedMps)
                - GravityForce(config, massKg, gradePercent)
                - RollingForce(config, massKg, gradePercent, crr)
                - AeroForce(airDensityKgM3, cdaM2, speedMps, headwindMps);
        }

        private static void RequireFinite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(name, value, "Must be a finite number.");
            }
        }

        private static void RequirePositive(double value, string name)
        {
            RequireFinite(value, name);
            if (value <= 0.0)
            {
                throw new ArgumentOutOfRangeException(name, value, "Must be greater than zero.");
            }
        }

        private static void RequireNonNegative(double value, string name)
        {
            RequireFinite(value, name);
            if (value < 0.0)
            {
                throw new ArgumentOutOfRangeException(name, value, "Must not be negative.");
            }
        }
    }
}
