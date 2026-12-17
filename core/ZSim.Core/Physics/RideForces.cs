#nullable enable
using System.Globalization;

namespace ZSim.Core.Physics
{
    /// <summary>
    /// The forces along the road on the rider+bike system at one instant, in newtons. Propulsion is positive
    /// forwards; the four resistances are positive when they hold the rider back: gravity is negative downhill,
    /// aero is negative when the relative wind comes from behind.
    /// </summary>
    public readonly struct RideForces
    {
        public RideForces(double propulsionN, double gravityN, double rollingN, double aeroN, double brakeN)
        {
            PropulsionN = propulsionN;
            GravityN = gravityN;
            RollingN = rollingN;
            AeroN = aeroN;
            BrakeN = brakeN;
        }

        /// <summary>eta x P / max(v, v_min).</summary>
        public double PropulsionN { get; }

        /// <summary>m g sin(theta), theta = atan(G / 100).</summary>
        public double GravityN { get; }

        /// <summary>m g Crr cos(theta).</summary>
        public double RollingN { get; }

        /// <summary>0.5 rho CdA_eff (v + w)^2 sign(v + w).</summary>
        public double AeroN { get; }

        /// <summary>0.4 m g while the brake is held, otherwise 0.</summary>
        public double BrakeN { get; }

        /// <summary>Sum of the forces that hold the rider back.</summary>
        public double ResistanceN
        {
            get { return GravityN + RollingN + AeroN + BrakeN; }
        }

        /// <summary>Propulsion minus resistance (before the acceleration clamp).</summary>
        public double NetN
        {
            get { return PropulsionN - ResistanceN; }
        }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "propulsion {0:0.00} N, gravity {1:0.00} N, rolling {2:0.00} N, aero {3:0.00} N, brake {4:0.00} N",
                PropulsionN,
                GravityN,
                RollingN,
                AeroN,
                BrakeN);
        }
    }
}
