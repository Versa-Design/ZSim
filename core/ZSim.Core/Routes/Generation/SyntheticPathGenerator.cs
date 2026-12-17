#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Routes.Import;

namespace ZSim.Core.Routes.Generation
{
    /// <summary>
    /// Turns an <see cref="ElevationProfile"/> into a 3-D route ("synthesise a 3D path ... hairpins on steep sections, long bends
    /// on flats"). Deterministic: the profile, the options and the seed fix every sample.
    /// </summary>
    /// <remarks>
    /// <para><b>Algorithm.</b></para>
    /// <list type="number">
    /// <item><description><b>Resample and smooth</b> the profile at equal horizontal steps of at most <c>StepM</c> (default 5 m) and
    /// smooth the elevation with the 11-point Savitzky-Golay filter. If a steep stretch would make the 3-D spacing exceed
    /// <c>StepM</c>, the step shrinks until it does not.</description></item>
    /// <item><description><b>Steepness</b> at a point is the mean absolute grade over the next 100 m. A point is in the
    /// <i>hairpin zone</i> when that exceeds <c>HairpinGradePercent</c> (7 %), uphill or downhill. A steepness factor
    /// f = clamp((steepness - 7) / 5, 0, 1) runs from 0 at 7 % to 1 at 12 %.</description></item>
    /// <item><description><b>Curvature as a function of grade.</b> The road is a sequence of straight runs and turns, each turn aimed
    /// at a target heading. Outside the zone, the run is 120 to 450 m and the target is a long bend: 8 to 40 degrees from the
    /// current heading, back toward the main direction when the road has drifted more than 30 degrees from it and to a random
    /// side otherwise, never beyond 50 degrees of the main direction. Inside the zone, the run is 600 m at f = 0 down to
    /// 220 m at f = 1 (times a random 0.6 to 1.4) and the target alternates between two leg headings 78 to 90 degrees to
    /// either side of the main direction, so each turn is a switchback. A turn is then classed by its sweep, which sets its
    /// apex radius: 120 degrees or more is a hairpin (14 m at f = 0 down to 9 m at f = 1, times 0.9 to 1.25; a switchback
    /// sweeps 156 to 180 degrees), 45 to 120 degrees is a medium turn (30 to 60 m, the turn into or out of a switchback
    /// section), under 45 degrees is a long bend (150 to 500 m).</description></item>
    /// <item><description><b>Turn shape.</b> A turn of sweep S and apex radius R lasts 2 S R metres with curvature rising and falling as a
    /// raised cosine (no abrupt change of curvature, so banking and cameras stay smooth); the curvature is scaled so the
    /// heading changes by exactly S.</description></item>
    /// <item><description><b>No self-crossing.</b> Every heading stays within 90 degrees of the main direction (bends within 50 degrees;
    /// switchback legs at 78 to 90 degrees to either side), so the road keeps making progress along the main direction
    /// and never crosses or doubles back on itself, whatever the profile.</description></item>
    /// <item><description><b>Integrate</b> heading and position at the step, starting at the origin; elevation comes from the profile.
    /// <b>Banking</b> is proportional to the local curvature (<c>BankDegPerCurvature</c>), limited to <c>MaxBankDeg</c>,
    /// positive in right-hand bends. Samples, grade (5 m window, +-20 % clamp) and ascent come from
    /// <see cref="RouteSampleBuilder"/>.</description></item>
    /// </list>
    /// <para>The random source is <c>SplitMix64</c>, identical on every runtime, so a seed always yields the same road; the
    /// trigonometry is the platform's, so across runtimes coordinates can differ in the last bits.</para>
    /// <para><b>Themes.</b> <see cref="SyntheticPathOptions.Theme"/> (null: the version-1 road above) changes the numbers of the open
    /// road (<see cref="SyntheticPathTheme.Mountain"/>: shorter straights and tighter valley bends) or switches to a closed loop
    /// (<see cref="SyntheticPathTheme.City"/>: city blocks with right-angle corners; <see cref="SyntheticPathTheme.Coast"/>: long
    /// straights and gentle curves), built by <c>LoopPathBuilder</c> from a drawn or given outline
    /// (<see cref="SyntheticPathOptions.Outline"/>). A theme with the default values is the version-1 road.</para>
    /// </remarks>
    public static class SyntheticPathGenerator
    {
        private const double Degrees = Math.PI / 180.0;

        /// <summary>The steepness window ahead of a point, in metres.</summary>
        private const double SteepnessLookaheadM = 100.0;

        /// <summary>Steepness above the hairpin grade over which the steepness factor goes from 0 to 1, in percent.</summary>
        private const double SteepnessRampPercent = 5.0;

        public static RouteTrack Generate(ElevationProfile profile, SyntheticPathOptions? options = null)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            options ??= new SyntheticPathOptions();
            ValidateOptions(options);
            SyntheticPathTheme theme = options.Theme ?? SyntheticPathTheme.VersionOne;
            ValidateTheme(theme);

            ResampleProfile(profile, options, out double step, out double[] elevation);
            if (theme.IsLoop)
            {
                return LoopPathBuilder.Generate(options, theme, step, elevation);
            }

            int count = elevation.Length;
            double[] curvature = PlanCurvature(elevation, step, options, theme);

            var x = new double[count];
            var z = new double[count];
            double heading = options.StartHeadingDeg * Degrees;
            for (int i = 0; i < curvature.Length; i++)
            {
                double middle = heading + (0.5 * curvature[i] * step);
                x[i + 1] = x[i] + (step * Math.Sin(middle));
                z[i + 1] = z[i] + (step * Math.Cos(middle));
                heading += curvature[i] * step;
            }

            var bank = new double[count];
            for (int i = 0; i < count; i++)
            {
                double local = i == 0
                    ? curvature[0]
                    : (i == count - 1 ? curvature[count - 2] : 0.5 * (curvature[i - 1] + curvature[i]));
                bank[i] = Math.Max(-options.MaxBankDeg, Math.Min(options.MaxBankDeg, options.BankDegPerCurvature * local));
            }

            BuiltSamples built = RouteSampleBuilder.Build(
                x,
                elevation,
                z,
                bank,
                options.Surface,
                options.WidthM,
                options.LaneCount,
                options.GradeWindowM,
                options.MaxGradePercent);

            var segments = new List<RouteSegment>();
            if (options.KomSegmentName != null)
            {
                segments.Add(new RouteSegment("kom", SegmentType.Kom, 0.0, built.LengthM, options.KomSegmentName));
            }

            return new RouteTrack(
                options.Id,
                options.Name,
                options.World,
                options.Version,
                RouteDirection.Forward,
                built.Samples,
                built.LengthM,
                built.AscentM,
                segments,
                null,
                new[] { 0.0 },
                null,
                RouteDefaults.Standard);
        }

        private static void ValidateOptions(SyntheticPathOptions options)
        {
            if (!(options.StepM >= 0.5 && options.StepM <= RouteTrack.MaxSampleSpacingM))
            {
                throw new ArgumentOutOfRangeException(nameof(options), "StepM must be between 0.5 and 5 m.");
            }

            if (!(options.GradeWindowM > 0.0) || !(options.MaxGradePercent > 0.0) || !(options.WidthM > 0.0) || options.LaneCount < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "GradeWindowM, MaxGradePercent and WidthM must be positive and LaneCount at least 1.");
            }

            if (!(options.HairpinGradePercent > 0.0) || options.MaxBankDeg < 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "HairpinGradePercent must be positive and MaxBankDeg not negative.");
            }
        }

        private static void ValidateTheme(SyntheticPathTheme theme)
        {
            bool openRoad = IsRange(theme.StraightMinM, theme.StraightMaxM)
                && theme.BendMinDeg >= 0.0 && theme.BendMaxDeg >= theme.BendMinDeg && theme.BendMaxDeg <= 50.0
                && IsRange(theme.BendRadiusMinM, theme.BendRadiusMaxM)
                && theme.SwitchbackStraightM > 0.0 && theme.SwitchbackStraightSteepM > 0.0
                && theme.HairpinRadiusM > 0.0 && theme.HairpinRadiusSteepM > 0.0;
            if (!openRoad)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(theme),
                    "Theme: straights, bend radii, switchback straights and hairpin radii must be positive with min <= max, bends 0 to 50 degrees.");
            }

            if (!theme.IsLoop)
            {
                return;
            }

            bool loop = IsRange(theme.CornerRadiusMinM, theme.CornerRadiusMaxM)
                && theme.MinClearanceM >= 0.0
                && IsRange(theme.BlockLengthMinM, theme.BlockLengthMaxM)
                && IsRange(theme.BlockDepthMinM, theme.BlockDepthMaxM)
                && theme.JogProbability >= 0.0 && theme.JogProbability <= 1.0 && theme.JogMinM >= 0.0
                && theme.ShoreEdgeM > 0.0
                && theme.ElongationMin >= 0.0 && theme.ElongationMax >= theme.ElongationMin && theme.ElongationMax <= 0.6;
            if (!loop)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(theme),
                    "Theme: corner radii, blocks and the shore edge must be positive with min <= max, the jog probability 0 to 1, the elongation 0 to 0.6.");
            }
        }

        private static bool IsRange(double min, double max)
        {
            return min > 0.0 && max >= min && !double.IsInfinity(max);
        }

        /// <summary>Resamples the profile at equal horizontal steps whose 3-D length stays within the step limit.</summary>
        private static void ResampleProfile(ElevationProfile profile, SyntheticPathOptions options, out double step, out double[] elevation)
        {
            double length = profile.LengthM;
            double limit = options.StepM;
            for (int attempt = 0; ; attempt++)
            {
                int intervals = Math.Max(1, (int)Math.Ceiling((length / limit) - 1e-9));
                step = length / intervals;
                var raw = new double[intervals + 1];
                for (int j = 0; j <= intervals; j++)
                {
                    raw[j] = profile.ElevationAt(j == intervals ? length : j * step);
                }

                elevation = options.SmoothElevation ? SavitzkyGolay.Smooth(raw) : raw;
                double widest = 0.0;
                for (int j = 0; j < intervals; j++)
                {
                    double rise = elevation[j + 1] - elevation[j];
                    widest = Math.Max(widest, Math.Sqrt((step * step) + (rise * rise)));
                }

                if (widest <= options.StepM + 1e-9 || attempt >= 8)
                {
                    return;
                }

                limit *= (options.StepM / widest) * 0.999;
            }
        }

        /// <summary>The curvature of every step in rad/m, positive for a right (clockwise) turn.</summary>
        private static double[] PlanCurvature(double[] elevation, double step, SyntheticPathOptions options, SyntheticPathTheme theme)
        {
            int count = elevation.Length;
            int steps = count - 1;
            var curvature = new double[steps];
            var random = new PathRandom(options.Seed);

            // Prefix sums of the absolute grade give the steepness ahead of any point in constant time.
            var prefix = new double[count + 1];
            for (int i = 0; i < count; i++)
            {
                int lo = i > 0 ? i - 1 : i;
                int hi = i < count - 1 ? i + 1 : i;
                double grade = 100.0 * (elevation[hi] - elevation[lo]) / (step * (hi - lo));
                prefix[i + 1] = prefix[i] + Math.Abs(grade);
            }

            int lookahead = Math.Max(1, (int)Math.Round(SteepnessLookaheadM / step));

            double SteepnessAt(int index)
            {
                int end = Math.Min(count, index + lookahead);
                return (prefix[end] - prefix[index]) / (end - index);
            }

            double deviation = 0.0; // heading minus the main direction, in radians, positive clockwise
            bool inZone = false;
            int legSide = 1;
            int j = 0;
            while (j < steps)
            {
                // A straight run first.
                double steepness = SteepnessAt(j);
                double factor = Saturate((steepness - options.HairpinGradePercent) / SteepnessRampPercent);
                double run = steepness > options.HairpinGradePercent
                    ? Lerp(theme.SwitchbackStraightM, theme.SwitchbackStraightSteepM, factor) * random.Range(0.6, 1.4)
                    : random.Range(theme.StraightMinM, theme.StraightMaxM);
                j += Math.Max(1, (int)Math.Round(run / step));
                if (j >= steps)
                {
                    break;
                }

                // Then a turn toward a target heading chosen from the steepness where the turn starts.
                steepness = SteepnessAt(j);
                factor = Saturate((steepness - options.HairpinGradePercent) / SteepnessRampPercent);
                double target;
                if (steepness > options.HairpinGradePercent)
                {
                    legSide = inZone ? -legSide : (random.NextBool() ? 1 : -1);
                    inZone = true;
                    target = legSide * ((90.0 * Degrees) - random.Range(0.0, 12.0 * Degrees));
                }
                else
                {
                    inZone = false;
                    double direction = Math.Abs(deviation) > 30.0 * Degrees
                        ? (deviation > 0.0 ? -1.0 : 1.0)
                        : (random.NextBool() ? 1.0 : -1.0);
                    double amount = random.Range(theme.BendMinDeg * Degrees, theme.BendMaxDeg * Degrees);
                    target = Math.Max(-50.0 * Degrees, Math.Min(50.0 * Degrees, deviation + (direction * amount)));
                }

                double delta = target - deviation;
                double sweep = Math.Abs(delta);
                if (sweep < 3.0 * Degrees)
                {
                    continue;
                }

                double apexRadius;
                if (sweep >= 120.0 * Degrees)
                {
                    apexRadius = Lerp(theme.HairpinRadiusM, theme.HairpinRadiusSteepM, factor) * random.Range(0.9, 1.25);
                }
                else if (sweep >= 45.0 * Degrees)
                {
                    apexRadius = random.Range(30.0, 60.0);
                }
                else
                {
                    apexRadius = random.Range(theme.BendRadiusMinM, theme.BendRadiusMaxM);
                }

                int turnSteps = Math.Max(3, (int)Math.Round(2.0 * sweep * apexRadius / step));
                double shapeSum = 0.0;
                for (int k = 0; k < turnSteps; k++)
                {
                    shapeSum += TurnShape(k, turnSteps);
                }

                double scale = (delta > 0.0 ? 1.0 : -1.0) * sweep / (shapeSum * step);
                for (int k = 0; k < turnSteps && j + k < steps; k++)
                {
                    curvature[j + k] = scale * TurnShape(k, turnSteps);
                }

                j += turnSteps;
                deviation = target;
            }

            return curvature;
        }

        /// <summary>Raised-cosine curvature profile of a turn: 0 at both ends, 1 in the middle.</summary>
        internal static double TurnShape(int index, int length)
        {
            return 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * (index + 0.5) / length));
        }

        private static double Saturate(double value)
        {
            return Math.Max(0.0, Math.Min(1.0, value));
        }

        private static double Lerp(double from, double to, double t)
        {
            return from + ((to - from) * t);
        }
    }
}
