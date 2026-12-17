#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ZSim.Core.Physics
{
    /// <summary>One reference value: a steady-state speed the model must reproduce within +-2 %.</summary>
    public readonly struct PhysicsReferenceAnchor
    {
        public PhysicsReferenceAnchor(double powerW, double gradePercent, double totalMassKg, double expectedSpeedKmh)
        {
            PowerW = powerW;
            GradePercent = gradePercent;
            TotalMassKg = totalMassKg;
            ExpectedSpeedKmh = expectedSpeedKmh;
        }

        public double PowerW { get; }

        public double GradePercent { get; }

        public double TotalMassKg { get; }

        public double ExpectedSpeedKmh { get; }

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0:0} W on {1:0.#} %, {2:0} kg -> {3:0.0} km/h",
                PowerW,
                GradePercent,
                TotalMassKg,
                ExpectedSpeedKmh);
        }
    }

    /// <summary>
    /// The content of testdata/physics/reference.csv: steady-state speeds of the ride model over a grid of pedal
    /// power (100-400 W, step 50), grade (-10 to +15 %, step 1) and total mass (60-100 kg, step 10), all on the
    /// Reference conditions: road-hoods CdA (0.320 m2, not body-scaled), dry asphalt, no wind, sea level.
    /// tools/physics-reference writes the file from <see cref="BuildCsv"/>; the core tests check that the committed
    /// file still matches the model (the CSV is never edited by hand).
    /// </summary>
    public static class PhysicsReferenceTable
    {
        /// <summary>The steady-state table, in testdata/physics.</summary>
        public const string FileName = "reference.csv";

        /// <summary>The configuration of record as JSON (<see cref="RidePhysicsConfig.Default"/>), in testdata/physics.</summary>
        public const string ConfigFileName = "ride-physics-config.json";

        public const string Header = "power_w,grade_percent,total_mass_kg,cda_m2,crr,altitude_m,headwind_mps,speed_mps,speed_kmh";

        public const int MinPowerW = 100;
        public const int MaxPowerW = 400;
        public const int PowerStepW = 50;
        public const int MinGradePercent = -10;
        public const int MaxGradePercent = 15;
        public const int GradeStepPercent = 1;
        public const int MinMassKg = 60;
        public const int MaxMassKg = 100;
        public const int MassStepKg = 10;

        /// <summary>Number of data rows (without the header).</summary>
        public const int RowCount =
            (((MaxMassKg - MinMassKg) / MassStepKg) + 1)
            * (((MaxGradePercent - MinGradePercent) / GradeStepPercent) + 1)
            * (((MaxPowerW - MinPowerW) / PowerStepW) + 1);

        private static readonly IReadOnlyList<PhysicsReferenceAnchor> AnchorValues = Array.AsReadOnly(new[]
        {
            new PhysicsReferenceAnchor(100.0, 0.0, 83.0, 26.1),
            new PhysicsReferenceAnchor(200.0, 0.0, 83.0, 33.9),
            new PhysicsReferenceAnchor(300.0, 0.0, 83.0, 39.4),
            new PhysicsReferenceAnchor(250.0, 5.0, 83.0, 18.0),
        });

        /// <summary>
        /// The four reference speeds (83 kg total, road hoods CdA 0.320, asphalt, no wind, sea
        /// level): 100 W 26.1 km/h, 200 W 33.9 km/h, 300 W 39.4 km/h, 250 W on 5 % 18.0 km/h.
        /// </summary>
        public static IReadOnlyList<PhysicsReferenceAnchor> Anchors
        {
            get { return AnchorValues; }
        }

        /// <summary>The reference CdA: the road-hoods base kg / 1.80 m rider, m2.</summary>
        public static double ReferenceCdaM2(RidePhysicsConfig config)
        {
            return config.CdaRoadHoodsM2;
        }

        /// <summary>The reference rolling coefficient: dry asphalt.</summary>
        public static double ReferenceCrr(RidePhysicsConfig config)
        {
            return config.RollingResistance(SurfaceType.Asphalt, TyreClass.Road, false);
        }

        /// <summary>Steady-state speed on the reference conditions, m/s.</summary>
        public static double SteadyStateSpeedMps(RidePhysicsConfig config, double powerW, double gradePercent, double totalMassKg)
        {
            return RideForceModel.SteadyStateSpeed(
                config,
                powerW,
                totalMassKg,
                gradePercent,
                ReferenceCrr(config),
                ReferenceCdaM2(config));
        }

        /// <summary>
        /// The whole file: the header and one row per (mass, grade, power), in that loop order, invariant culture,
        /// LF line endings, a final newline.
        /// </summary>
        public static string BuildCsv(RidePhysicsConfig config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            config.Validate();
            double cda = ReferenceCdaM2(config);
            double crr = ReferenceCrr(config);
            var builder = new StringBuilder(64 * (RowCount + 1));
            builder.Append(Header).Append('\n');
            for (int mass = MinMassKg; mass <= MaxMassKg; mass += MassStepKg)
            {
                for (int grade = MinGradePercent; grade <= MaxGradePercent; grade += GradeStepPercent)
                {
                    for (int power = MinPowerW; power <= MaxPowerW; power += PowerStepW)
                    {
                        double speed = SteadyStateSpeedMps(config, power, grade, mass);
                        builder.Append(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0},{1},{2},{3:0.000},{4:0.0000},0,0,{5:0.0000},{6:0.000}",
                            power,
                            grade,
                            mass,
                            cda,
                            crr,
                            speed,
                            speed * 3.6));
                        builder.Append('\n');
                    }
                }
            }

            return builder.ToString();
        }
    }
}
