#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using ZSim.Core.Routes.Import;

namespace ZSim.Core.Routes.Generation
{
    /// <summary>
    /// The loop layouts of <see cref="SyntheticPathGenerator"/> (<see cref="SyntheticPathLayout.CityBlocks"/> and
    /// <see cref="SyntheticPathLayout.Shoreline"/>).
    /// </summary>
    /// <remarks>
    /// <list type="number">
    /// <item><description><b>Outline.</b> A simple polygon: the one in <see cref="SyntheticPathOptions.Outline"/>, or one drawn
    /// from the seed. City blocks: a row of blocks of random length whose north and south streets sit at random distances from
    /// the long axis (at least <c>BlockDepthMinM</c>, so the two sides never meet), stepping sideways at block boundaries with
    /// right-angle corners; blocks are added until the outline is as long as the lap. Shoreline: a star-shaped polygon of about one
    /// corner per <c>ShoreEdgeM</c>, its radius a sum of low harmonics (an elongated, gently irregular loop). An outline that
    /// fails the checks below is redrawn (16 attempts, then a plain rectangle or ellipse).</description></item>
    /// <item><description><b>Corners.</b> Each corner of sweep S gets a radius drawn from the theme's corner range and becomes a
    /// raised-cosine turn of length 2 S R (the turn shape of the open road), symmetric about the corner's bisector. Its tangent
    /// length T (corner to turn start) comes from tracing the turn; the outline is scaled by
    /// k = (lap + sum(2 T - turn length)) / perimeter so the rounded loop is exactly the lap length. Where an edge is too short
    /// for its two turns the radii of both shrink by a quarter until it fits.</description></item>
    /// <item><description><b>Checks.</b> The corners turn 360 degrees in all (no figure of eight), none turns more than 160 degrees,
    /// and edges that are not neighbours stay <c>MinClearanceM</c> apart once scaled.</description></item>
    /// <item><description><b>Trace.</b> The lap starts in the middle of the longest straight, heading
    /// <see cref="SyntheticPathOptions.StartHeadingDeg"/>, at the origin; turns are traced every 0.5 m and the loop is
    /// resampled at the route step, so sample i sits at the profile distance of elevation i. The last sample is the first one,
    /// and the profile's start-to-end difference, if any, is spread along the lap so the loop closes in height as well.
    /// Banking follows the curvature as on the open road. The route gets a lap segment and a clockwise or counter-clockwise
    /// direction.</description></item>
    /// </list>
    /// </remarks>
    internal static class LoopPathBuilder
    {
        private const double Degrees = Math.PI / 180.0;
        private const double TwoPi = 2.0 * Math.PI;

        /// <summary>Turns are traced at this step before the loop is resampled at the route step, in metres.</summary>
        private const double FineStepM = 0.5;

        private const double MaxCornerDeg = 160.0;

        /// <summary>Corners that turn less than this are dropped: the outline goes straight on there.</summary>
        private const double MinCornerDeg = 0.5;

        /// <summary>Every edge keeps at least this much straight road between its two turns, in metres.</summary>
        private const double MinStraightM = 2.0;

        private const double MinCornerRadiusM = 2.0;
        private const int OutlineAttempts = 16;
        private const int MaxBlocks = 64;

        public static RouteTrack Generate(SyntheticPathOptions options, SyntheticPathTheme theme, double step, double[] elevation)
        {
            int count = elevation.Length;
            double length = step * (count - 1);
            CloseProfile(elevation);

            var random = new PathRandom(options.Seed);
            LoopPlan plan;
            if (options.Outline != null)
            {
                plan = LoopPlan.TryCreate(options.Outline, theme, length, random, out string problem)
                    ?? throw new RouteFormatException("The loop outline cannot be used: " + problem + ".");
            }
            else
            {
                plan = DrawPlan(theme, length, random);
            }

            plan.Trace(options.StartHeadingDeg * Degrees, out List<double> denseX, out List<double> denseZ);
            Resample(denseX, denseZ, count, out double[] x, out double[] z);
            double[] bank = Bank(x, z, length / (count - 1), options);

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

            var segments = new List<RouteSegment> { new RouteSegment("lap", SegmentType.Lap, 0.0, built.LengthM, "Lap") };
            if (options.KomSegmentName != null)
            {
                segments.Add(new RouteSegment("kom", SegmentType.Kom, 0.0, built.LengthM, options.KomSegmentName));
            }

            RouteDirection direction = SignedArea(x, z) < 0.0 ? RouteDirection.Clockwise : RouteDirection.CounterClockwise;
            return new RouteTrack(
                options.Id,
                options.Name,
                options.World,
                options.Version,
                direction,
                built.Samples,
                built.LengthM,
                built.AscentM,
                segments,
                null,
                new[] { 0.0 },
                null,
                RouteDefaults.Standard);
        }

        /// <summary>Spreads the end-to-start height difference along the lap, so the loop closes in height.</summary>
        private static void CloseProfile(double[] elevation)
        {
            int last = elevation.Length - 1;
            double drift = elevation[last] - elevation[0];
            for (int i = 1; i < last; i++)
            {
                elevation[i] -= drift * i / last;
            }

            elevation[last] = elevation[0];
        }

        private static LoopPlan DrawPlan(SyntheticPathTheme theme, double length, PathRandom random)
        {
            for (int attempt = 0; attempt < OutlineAttempts; attempt++)
            {
                List<(double X, double Z)> outline = theme.Layout == SyntheticPathLayout.CityBlocks
                    ? CityOutline(theme, length, random)
                    : ShoreOutline(theme, length, random);
                LoopPlan? plan = LoopPlan.TryCreate(outline, theme, length, random, out _);
                if (plan != null)
                {
                    return plan;
                }
            }

            List<(double X, double Z)> fallback = theme.Layout == SyntheticPathLayout.CityBlocks
                ? Rectangle(length)
                : Ellipse(theme, length);
            return LoopPlan.TryCreate(fallback, theme, length, random, out string problem)
                ?? throw new RouteFormatException(
                    "No loop fits a lap of " + length.ToString("0.#", CultureInfo.InvariantCulture) + " m with this theme: " + problem + ".");
        }

        // ---- outlines --------------------------------------------------------------------------------------------------

        /// <summary>
        /// A row of city blocks, west to east, traced clockwise: the north streets eastwards, the east end southwards, the south
        /// streets westwards and the west end northwards. Every corner is a right angle.
        /// </summary>
        private static List<(double X, double Z)> CityOutline(SyntheticPathTheme theme, double length, PathRandom random)
        {
            var widths = new List<double>();
            var tops = new List<double>();
            var bottoms = new List<double>();
            double width = random.Range(theme.BlockLengthMinM, theme.BlockLengthMaxM);
            double top = random.Range(theme.BlockDepthMinM, theme.BlockDepthMaxM);
            double bottom = -random.Range(theme.BlockDepthMinM, theme.BlockDepthMaxM);
            widths.Add(width);
            tops.Add(top);
            bottoms.Add(bottom);
            double perimeter = (2.0 * width) + (2.0 * (top - bottom));
            while (perimeter < length && widths.Count < MaxBlocks)
            {
                width = random.Range(theme.BlockLengthMinM, theme.BlockLengthMaxM);
                double nextTop = random.NextDouble() < theme.JogProbability ? Jog(top, theme, random) : top;
                double nextBottom = random.NextDouble() < theme.JogProbability ? -Jog(-bottom, theme, random) : bottom;
                perimeter += (2.0 * width) + Math.Abs(nextTop - top) + Math.Abs(nextBottom - bottom) + ((nextTop - nextBottom) - (top - bottom));
                widths.Add(width);
                tops.Add(nextTop);
                bottoms.Add(nextBottom);
                top = nextTop;
                bottom = nextBottom;
            }

            int n = widths.Count;
            var edgeX = new double[n + 1];
            for (int k = 0; k < n; k++)
            {
                edgeX[k + 1] = edgeX[k] + widths[k];
            }

            var outline = new List<(double X, double Z)> { (edgeX[0], tops[0]) };
            for (int k = 0; k < n; k++)
            {
                outline.Add((edgeX[k + 1], tops[k]));
                if (k < n - 1 && tops[k + 1] != tops[k])
                {
                    outline.Add((edgeX[k + 1], tops[k + 1]));
                }
            }

            outline.Add((edgeX[n], bottoms[n - 1]));
            for (int k = n - 1; k >= 0; k--)
            {
                outline.Add((edgeX[k], bottoms[k]));
                if (k > 0 && bottoms[k - 1] != bottoms[k])
                {
                    outline.Add((edgeX[k], bottoms[k - 1]));
                }
            }

            // The last point is the south-west corner; the closing edge runs north to the first point.
            return outline;
        }

        /// <summary>A new street depth at least <c>JogMinM</c> from the previous one, or the previous one when the draws cannot give one.</summary>
        private static double Jog(double previous, SyntheticPathTheme theme, PathRandom random)
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                double depth = random.Range(theme.BlockDepthMinM, theme.BlockDepthMaxM);
                if (Math.Abs(depth - previous) >= theme.JogMinM)
                {
                    return depth;
                }
            }

            return previous;
        }

        /// <summary>
        /// A star-shaped polygon traced clockwise: corner m at the compass angle 2 pi (m + jitter) / M, at a radius of
        /// 1 + a2 cos 2(t - p2) + a3 cos 3(t - p3) + a4 cos 4(t - p4) + a5 cos 5(t - p5) (the outline is scaled afterwards).
        /// The angles keep increasing, so the polygon never crosses itself.
        /// </summary>
        private static List<(double X, double Z)> ShoreOutline(SyntheticPathTheme theme, double length, PathRandom random)
        {
            int corners = ShoreCornerCount(theme, length);
            double a2 = random.Range(theme.ElongationMin, theme.ElongationMax);
            double p2 = random.Range(0.0, TwoPi);
            double a3 = random.Range(0.0, 0.08);
            double p3 = random.Range(0.0, TwoPi);
            double a4 = random.Range(0.0, 0.05);
            double p4 = random.Range(0.0, TwoPi);
            double a5 = random.Range(0.0, 0.04);
            double p5 = random.Range(0.0, TwoPi);
            var outline = new List<(double X, double Z)>(corners);
            for (int m = 0; m < corners; m++)
            {
                double angle = (m + random.Range(-0.3, 0.3)) * TwoPi / corners;
                double radius = 1.0
                    + (a2 * Math.Cos(2.0 * (angle - p2)))
                    + (a3 * Math.Cos(3.0 * (angle - p3)))
                    + (a4 * Math.Cos(4.0 * (angle - p4)))
                    + (a5 * Math.Cos(5.0 * (angle - p5)));
                outline.Add((radius * Math.Sin(angle), radius * Math.Cos(angle)));
            }

            return outline;
        }

        private static int ShoreCornerCount(SyntheticPathTheme theme, double length)
        {
            return Math.Max(8, Math.Min(48, (int)Math.Round(length / theme.ShoreEdgeM)));
        }

        /// <summary>A clockwise rectangle with sides in the ratio 5 to 3 and the lap's perimeter: the fallback city outline.</summary>
        private static List<(double X, double Z)> Rectangle(double length)
        {
            double width = length * 5.0 / 16.0;
            double depth = length * 3.0 / 16.0;
            return new List<(double X, double Z)> { (0.0, depth), (width, depth), (width, 0.0), (0.0, 0.0) };
        }

        /// <summary>A clockwise ellipse-like polygon (elongation 0.3, no jitter): the fallback shoreline outline.</summary>
        private static List<(double X, double Z)> Ellipse(SyntheticPathTheme theme, double length)
        {
            int corners = ShoreCornerCount(theme, length);
            var outline = new List<(double X, double Z)>(corners);
            for (int m = 0; m < corners; m++)
            {
                double angle = m * TwoPi / corners;
                double radius = 1.0 + (0.3 * Math.Cos(2.0 * angle));
                outline.Add((radius * Math.Sin(angle), radius * Math.Cos(angle)));
            }

            return outline;
        }

        // ---- sampling --------------------------------------------------------------------------------------------------

        /// <summary>Resamples the closed dense polyline at <paramref name="count"/> equally spaced points; the last one is the first.</summary>
        private static void Resample(List<double> denseX, List<double> denseZ, int count, out double[] x, out double[] z)
        {
            int n = denseX.Count;
            var cumulative = new double[n];
            for (int i = 1; i < n; i++)
            {
                double dx = denseX[i] - denseX[i - 1];
                double dz = denseZ[i] - denseZ[i - 1];
                cumulative[i] = cumulative[i - 1] + Math.Sqrt((dx * dx) + (dz * dz));
            }

            double total = cumulative[n - 1];
            x = new double[count];
            z = new double[count];
            int k = 0;
            for (int j = 0; j < count - 1; j++)
            {
                double target = total * j / (count - 1);
                while (k < n - 2 && cumulative[k + 1] < target)
                {
                    k++;
                }

                double span = cumulative[k + 1] - cumulative[k];
                double t = span > 0.0 ? Math.Max(0.0, Math.Min(1.0, (target - cumulative[k]) / span)) : 0.0;
                x[j] = denseX[k] + (t * (denseX[k + 1] - denseX[k]));
                z[j] = denseZ[k] + (t * (denseZ[k + 1] - denseZ[k]));
            }

            x[count - 1] = x[0];
            z[count - 1] = z[0];
        }

        /// <summary>
        /// Banking from the heading change at every sample (the seam uses the last and the first step), limited like the open
        /// road and softened with a 1-2-1 average around the loop.
        /// </summary>
        private static double[] Bank(double[] x, double[] z, double step, SyntheticPathOptions options)
        {
            int n = x.Length;
            int distinct = n - 1;
            var heading = new double[distinct];
            for (int j = 0; j < distinct; j++)
            {
                heading[j] = Math.Atan2(x[j + 1] - x[j], z[j + 1] - z[j]);
            }

            var raw = new double[distinct];
            for (int i = 0; i < distinct; i++)
            {
                double turn = WrapAngle(heading[i] - heading[i == 0 ? distinct - 1 : i - 1]);
                double curvature = turn / step;
                raw[i] = Math.Max(-options.MaxBankDeg, Math.Min(options.MaxBankDeg, options.BankDegPerCurvature * curvature));
            }

            var bank = new double[n];
            for (int i = 0; i < distinct; i++)
            {
                double before = raw[i == 0 ? distinct - 1 : i - 1];
                double after = raw[i == distinct - 1 ? 0 : i + 1];
                bank[i] = (before + (2.0 * raw[i]) + after) / 4.0;
            }

            bank[n - 1] = bank[0];
            return bank;
        }

        /// <summary>Shoelace area (x east, z north): positive when the loop runs counter-clockwise seen from above.</summary>
        private static double SignedArea(double[] x, double[] z)
        {
            double twice = 0.0;
            for (int i = 0; i < x.Length - 1; i++)
            {
                twice += (x[i] * z[i + 1]) - (x[i + 1] * z[i]);
            }

            return 0.5 * twice;
        }

        private static double WrapAngle(double angle)
        {
            while (angle > Math.PI)
            {
                angle -= TwoPi;
            }

            while (angle <= -Math.PI)
            {
                angle += TwoPi;
            }

            return angle;
        }

        // ---- the rounded, scaled outline --------------------------------------------------------------------------------

        /// <summary>One rounded corner, traced in its own frame: forward along the incoming edge, lateral to its right.</summary>
        private sealed class Corner
        {
            private Corner(double sweep, double length, double tangent, double[] lateral, double[] forward)
            {
                Sweep = sweep;
                Length = length;
                Tangent = tangent;
                Lateral = lateral;
                Forward = forward;
            }

            /// <summary>Heading change in radians, positive for a right turn.</summary>
            public double Sweep { get; }

            /// <summary>Length of the turn in metres.</summary>
            public double Length { get; }

            /// <summary>Distance from the outline's corner back to where the turn starts (and on to where it ends), in metres.</summary>
            public double Tangent { get; }

            /// <summary>The traced points after the turn's start, the last one being its end.</summary>
            public double[] Lateral { get; }

            public double[] Forward { get; }

            public static Corner Shape(double sweep, double radius)
            {
                double length = 2.0 * Math.Abs(sweep) * radius;
                int steps = Math.Max(8, (int)Math.Ceiling(length / FineStepM));
                double step = length / steps;
                double shapeSum = 0.0;
                for (int j = 0; j < steps; j++)
                {
                    shapeSum += SyntheticPathGenerator.TurnShape(j, steps);
                }

                double scale = sweep / (shapeSum * step);
                var lateral = new double[steps];
                var forward = new double[steps];
                double heading = 0.0;
                double side = 0.0;
                double ahead = 0.0;
                for (int j = 0; j < steps; j++)
                {
                    double curvature = scale * SyntheticPathGenerator.TurnShape(j, steps);
                    double middle = heading + (0.5 * curvature * step);
                    side += step * Math.Sin(middle);
                    ahead += step * Math.Cos(middle);
                    heading += curvature * step;
                    lateral[j] = side;
                    forward[j] = ahead;
                }

                // The turn is symmetric about the bisector of its corner, so its end lies at T (sin S, 1 + cos S).
                return new Corner(sweep, length, side / Math.Sin(sweep), lateral, forward);
            }
        }

        private sealed class LoopPlan
        {
            private readonly double[] _x;
            private readonly double[] _z;
            private readonly Corner[] _corners;

            private LoopPlan(double[] x, double[] z, Corner[] corners)
            {
                _x = x;
                _z = z;
                _corners = corners;
            }

            /// <summary>Checks, rounds and scales an outline; null with the reason when it cannot be used.</summary>
            public static LoopPlan? TryCreate(
                IReadOnlyList<(double X, double Z)> outline,
                SyntheticPathTheme theme,
                double length,
                PathRandom random,
                out string problem)
            {
                var px = new List<double>(outline.Count);
                var pz = new List<double>(outline.Count);
                foreach ((double X, double Z) point in outline)
                {
                    if (double.IsNaN(point.X) || double.IsInfinity(point.X) || double.IsNaN(point.Z) || double.IsInfinity(point.Z))
                    {
                        problem = "a corner is not a finite number";
                        return null;
                    }

                    if (px.Count > 0 && Distance(px[px.Count - 1], pz[pz.Count - 1], point.X, point.Z) < 1e-6)
                    {
                        continue;
                    }

                    px.Add(point.X);
                    pz.Add(point.Z);
                }

                if (px.Count > 1 && Distance(px[0], pz[0], px[px.Count - 1], pz[pz.Count - 1]) < 1e-6)
                {
                    px.RemoveAt(px.Count - 1);
                    pz.RemoveAt(pz.Count - 1);
                }

                RemoveStraightCorners(px, pz);
                int m = px.Count;
                if (m < 3)
                {
                    problem = "it needs at least three corners that are not in a straight line";
                    return null;
                }

                var sweep = new double[m];
                double total = 0.0;
                for (int i = 0; i < m; i++)
                {
                    sweep[i] = TurnAt(px, pz, i);
                    if (Math.Abs(sweep[i]) > MaxCornerDeg * Degrees)
                    {
                        problem = "corner " + i + " turns " + F(Math.Abs(sweep[i]) / Degrees) + " degrees, more than " + F(MaxCornerDeg);
                        return null;
                    }

                    total += sweep[i];
                }

                if (Math.Abs(Math.Abs(total) - TwoPi) > 1e-6)
                {
                    problem = "it crosses itself (its corners turn " + F(total / Degrees) + " degrees in all, not 360)";
                    return null;
                }

                double perimeter = 0.0;
                for (int i = 0; i < m; i++)
                {
                    perimeter += EdgeLength(px, pz, i);
                }

                var radius = new double[m];
                for (int i = 0; i < m; i++)
                {
                    radius[i] = random.Range(theme.CornerRadiusMinM, theme.CornerRadiusMaxM);
                }

                Corner[] corners;
                double scale;
                for (int iteration = 0; ; iteration++)
                {
                    corners = new Corner[m];
                    double saving = 0.0;
                    for (int i = 0; i < m; i++)
                    {
                        corners[i] = Corner.Shape(sweep[i], radius[i]);
                        saving += (2.0 * corners[i].Tangent) - corners[i].Length;
                    }

                    scale = (length + saving) / perimeter;
                    bool fits = scale > 0.0;
                    for (int i = 0; i < m && scale > 0.0; i++)
                    {
                        int next = (i + 1) % m;
                        double straight = (scale * EdgeLength(px, pz, i)) - corners[i].Tangent - corners[next].Tangent;
                        if (straight < MinStraightM)
                        {
                            fits = false;
                            radius[i] *= 0.75;
                            radius[next] *= 0.75;
                        }
                    }

                    if (fits)
                    {
                        break;
                    }

                    if (iteration >= 40 || !(scale > 0.0) || Array.Exists(radius, r => r < MinCornerRadiusM))
                    {
                        problem = "an edge is too short for the corners at its ends, even with the radii reduced to " + F(MinCornerRadiusM) + " m";
                        return null;
                    }
                }

                double clearance = scale * MinimumNonAdjacentDistance(px, pz);
                if (clearance < theme.MinClearanceM)
                {
                    problem = "two parts of it come within " + F(clearance) + " m of each other once scaled; the theme asks for " + F(theme.MinClearanceM) + " m";
                    return null;
                }

                var x = new double[m];
                var z = new double[m];
                for (int i = 0; i < m; i++)
                {
                    x[i] = px[i] * scale;
                    z[i] = pz[i] * scale;
                }

                problem = string.Empty;
                return new LoopPlan(x, z, corners);
            }

            /// <summary>
            /// The rounded loop as a dense closed polyline that starts and ends in the middle of the longest straight, rotated so the
            /// start heads along <paramref name="startHeading"/> (radians clockwise from north) and moved so it starts at the origin.
            /// </summary>
            public void Trace(double startHeading, out List<double> x, out List<double> z)
            {
                int m = _x.Length;
                var ux = new double[m];
                var uz = new double[m];
                var straight = new double[m];
                int start = 0;
                for (int i = 0; i < m; i++)
                {
                    int next = (i + 1) % m;
                    double edge = EdgeLength(_x, _z, i);
                    ux[i] = (_x[next] - _x[i]) / edge;
                    uz[i] = (_z[next] - _z[i]) / edge;
                    straight[i] = edge - _corners[i].Tangent - _corners[next].Tangent;
                    if (straight[i] > straight[start])
                    {
                        start = i;
                    }
                }

                double startX = _x[start] + ((_corners[start].Tangent + (0.5 * straight[start])) * ux[start]);
                double startZ = _z[start] + ((_corners[start].Tangent + (0.5 * straight[start])) * uz[start]);
                double rotation = startHeading - Math.Atan2(ux[start], uz[start]);
                double cos = Math.Cos(rotation);
                double sin = Math.Sin(rotation);

                var tracedX = new List<double>();
                var tracedZ = new List<double>();
                void Add(double worldX, double worldZ)
                {
                    double dx = worldX - startX;
                    double dz = worldZ - startZ;
                    tracedX.Add((dx * cos) + (dz * sin));
                    tracedZ.Add((-dx * sin) + (dz * cos));
                }

                Add(startX, startZ);
                for (int step = 0; step < m; step++)
                {
                    int i = (start + step) % m;
                    int next = (i + 1) % m;
                    Corner corner = _corners[next];

                    // End of the straight of edge i, where the turn round corner `next` begins.
                    double turnX = _x[next] - (corner.Tangent * ux[i]);
                    double turnZ = _z[next] - (corner.Tangent * uz[i]);
                    Add(turnX, turnZ);
                    for (int j = 0; j < corner.Forward.Length - 1; j++)
                    {
                        // Forward along the incoming edge, lateral to its right (the right of heading h is (cos h, -sin h)).
                        Add(
                            turnX + (corner.Forward[j] * ux[i]) + (corner.Lateral[j] * uz[i]),
                            turnZ + (corner.Forward[j] * uz[i]) - (corner.Lateral[j] * ux[i]));
                    }

                    Add(_x[next] + (corner.Tangent * ux[next]), _z[next] + (corner.Tangent * uz[next]));
                }

                Add(startX, startZ);
                x = tracedX;
                z = tracedZ;
            }

            private static void RemoveStraightCorners(List<double> x, List<double> z)
            {
                bool removed = true;
                while (removed && x.Count >= 3)
                {
                    removed = false;
                    for (int i = 0; i < x.Count; i++)
                    {
                        if (Math.Abs(TurnAt(x, z, i)) < MinCornerDeg * Degrees)
                        {
                            x.RemoveAt(i);
                            z.RemoveAt(i);
                            removed = true;
                            break;
                        }
                    }
                }
            }

            /// <summary>Heading change at corner i (from the edge arriving at it to the edge leaving it), positive to the right.</summary>
            private static double TurnAt(IReadOnlyList<double> x, IReadOnlyList<double> z, int i)
            {
                int m = x.Count;
                int previous = (i + m - 1) % m;
                int next = (i + 1) % m;
                double arriving = Math.Atan2(x[i] - x[previous], z[i] - z[previous]);
                double leaving = Math.Atan2(x[next] - x[i], z[next] - z[i]);
                return WrapAngle(leaving - arriving);
            }

            private static double EdgeLength(IReadOnlyList<double> x, IReadOnlyList<double> z, int i)
            {
                int next = (i + 1) % x.Count;
                return Distance(x[i], z[i], x[next], z[next]);
            }

            /// <summary>The smallest distance between two edges that share no corner (infinite for a triangle).</summary>
            private static double MinimumNonAdjacentDistance(List<double> x, List<double> z)
            {
                int m = x.Count;
                double best = double.PositiveInfinity;
                for (int i = 0; i < m; i++)
                {
                    for (int j = i + 2; j < m; j++)
                    {
                        if (i == 0 && j == m - 1)
                        {
                            continue;
                        }

                        int ni = (i + 1) % m;
                        int nj = (j + 1) % m;
                        best = Math.Min(best, SegmentDistance(x[i], z[i], x[ni], z[ni], x[j], z[j], x[nj], z[nj]));
                    }
                }

                return best;
            }

            private static double SegmentDistance(double ax, double az, double bx, double bz, double cx, double cz, double dx, double dz)
            {
                double d1 = Cross(ax, az, bx, bz, cx, cz);
                double d2 = Cross(ax, az, bx, bz, dx, dz);
                double d3 = Cross(cx, cz, dx, dz, ax, az);
                double d4 = Cross(cx, cz, dx, dz, bx, bz);
                if (((d1 > 0.0 && d2 < 0.0) || (d1 < 0.0 && d2 > 0.0)) && ((d3 > 0.0 && d4 < 0.0) || (d3 < 0.0 && d4 > 0.0)))
                {
                    return 0.0;
                }

                return Math.Min(
                    Math.Min(PointToSegment(ax, az, cx, cz, dx, dz), PointToSegment(bx, bz, cx, cz, dx, dz)),
                    Math.Min(PointToSegment(cx, cz, ax, az, bx, bz), PointToSegment(dx, dz, ax, az, bx, bz)));
            }

            private static double Cross(double ax, double az, double bx, double bz, double px, double pz)
            {
                return ((bx - ax) * (pz - az)) - ((bz - az) * (px - ax));
            }

            private static double PointToSegment(double px, double pz, double ax, double az, double bx, double bz)
            {
                double vx = bx - ax;
                double vz = bz - az;
                double lengthSquared = (vx * vx) + (vz * vz);
                double t = lengthSquared > 0.0 ? (((px - ax) * vx) + ((pz - az) * vz)) / lengthSquared : 0.0;
                t = Math.Max(0.0, Math.Min(1.0, t));
                return Distance(px, pz, ax + (t * vx), az + (t * vz));
            }

            private static double Distance(double ax, double az, double bx, double bz)
            {
                double dx = bx - ax;
                double dz = bz - az;
                return Math.Sqrt((dx * dx) + (dz * dz));
            }

            private static string F(double value)
            {
                return value.ToString("0.#", CultureInfo.InvariantCulture);
            }
        }
    }
}
