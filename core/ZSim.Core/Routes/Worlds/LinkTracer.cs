#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Routes.Generation;

namespace ZSim.Core.Routes.Worlds
{
    /// <summary>
    /// A link traced into points: evenly spaced along the road (at most <see cref="LinkTracer.MaxSpacingM"/> apart), starting and
    /// ending exactly on its two places, in the link's own direction. Every track that rides the link uses these points, so a
    /// stretch shared by two routes is the same road.
    /// </summary>
    public sealed class LinkGeometry
    {
        internal LinkGeometry(WorldLink link, double[] x, double[] y, double[] z, double[] along)
        {
            Link = link;
            X = Array.AsReadOnly(x);
            Y = Array.AsReadOnly(y);
            Z = Array.AsReadOnly(z);
            Along = Array.AsReadOnly(along);
            LengthM = along[along.Length - 1];
        }

        public WorldLink Link { get; }

        public IReadOnlyList<double> X { get; }

        /// <summary>Elevation of each point (route.json <c>y</c>).</summary>
        public IReadOnlyList<double> Y { get; }

        public IReadOnlyList<double> Z { get; }

        /// <summary>Horizontal distance of each point from the link's start, in metres.</summary>
        public IReadOnlyList<double> Along { get; }

        /// <summary>Horizontal length of the link, in metres.</summary>
        public double LengthM { get; }

        public int Count
        {
            get { return X.Count; }
        }
    }

    /// <summary>Traces a <see cref="WorldLink"/>: straights between its corner points, each corner rounded with a raised-cosine turn.</summary>
    internal static class LinkTracer
    {
        /// <summary>Largest horizontal distance between two traced points, in metres (route samples must be at most 5 m apart).</summary>
        public const double MaxSpacingM = 4.0;

        private const double FineStepM = 0.5;

        public static LinkGeometry Trace(WorldLink link, WorldPlace from, WorldPlace to)
        {
            var px = new List<double> { from.X };
            var pz = new List<double> { from.Z };
            var radius = new List<double> { 0.0 };
            foreach (WorldCorner corner in link.Corners)
            {
                px.Add(corner.X);
                pz.Add(corner.Z);
                radius.Add(corner.RadiusM);
            }

            px.Add(to.X);
            pz.Add(to.Z);
            radius.Add(0.0);

            int n = px.Count;
            var ux = new double[n - 1];
            var uz = new double[n - 1];
            var edge = new double[n - 1];
            for (int i = 0; i < n - 1; i++)
            {
                double dx = px[i + 1] - px[i];
                double dz = pz[i + 1] - pz[i];
                edge[i] = Math.Sqrt((dx * dx) + (dz * dz));
                if (edge[i] < 1.0)
                {
                    throw new RouteFormatException("Link " + link.Id + ": corner points " + i + " and " + (i + 1) + " coincide.");
                }

                ux[i] = dx / edge[i];
                uz[i] = dz / edge[i];
            }

            var turns = new Turn?[n];
            for (int i = 1; i < n - 1; i++)
            {
                double sweep = WrapAngle(Math.Atan2(ux[i], uz[i]) - Math.Atan2(ux[i - 1], uz[i - 1]));
                if (Math.Abs(sweep) > 1e-6)
                {
                    if (!(radius[i] > 0.0) || Math.Abs(sweep) > 170.0 * Math.PI / 180.0)
                    {
                        throw new RouteFormatException("Link " + link.Id + ": corner " + i + " cannot be rounded.");
                    }

                    turns[i] = Turn.Shape(sweep, radius[i]);
                }
            }

            var dx2 = new List<double> { px[0] };
            var dz2 = new List<double> { pz[0] };
            for (int i = 0; i < n - 1; i++)
            {
                double before = turns[i]?.Tangent ?? 0.0;
                double after = turns[i + 1]?.Tangent ?? 0.0;
                if (edge[i] - before - after < -1e-6)
                {
                    throw new RouteFormatException("Link " + link.Id + ": the turns at corners " + i + " and " + (i + 1) + " overlap; move them apart or reduce the radius.");
                }

                Turn? next = turns[i + 1];
                if (next == null)
                {
                    dx2.Add(px[i + 1]);
                    dz2.Add(pz[i + 1]);
                    continue;
                }

                double turnX = px[i + 1] - (next.Tangent * ux[i]);
                double turnZ = pz[i + 1] - (next.Tangent * uz[i]);
                dx2.Add(turnX);
                dz2.Add(turnZ);
                for (int j = 0; j < next.Forward.Length - 1; j++)
                {
                    // Forward along the incoming edge, lateral to its right (the right of heading h is (cos h, -sin h)).
                    dx2.Add(turnX + (next.Forward[j] * ux[i]) + (next.Lateral[j] * uz[i]));
                    dz2.Add(turnZ + (next.Forward[j] * uz[i]) - (next.Lateral[j] * ux[i]));
                }

                dx2.Add(px[i + 1] + (next.Tangent * ux[i + 1]));
                dz2.Add(pz[i + 1] + (next.Tangent * uz[i + 1]));
            }

            // Cumulative horizontal distance along the dense outline.
            var dense = new double[dx2.Count];
            for (int i = 1; i < dense.Length; i++)
            {
                dense[i] = dense[i - 1] + Math.Sqrt(Square(dx2[i] - dx2[i - 1]) + Square(dz2[i] - dz2[i - 1]));
            }

            double length = dense[dense.Length - 1];
            int count = (int)Math.Ceiling(length / MaxSpacingM) + 1;
            var x = new double[count];
            var z = new double[count];
            var along = new double[count];
            int k = 0;
            for (int i = 0; i < count; i++)
            {
                double d = i == count - 1 ? length : length * i / (count - 1);
                while (k < dense.Length - 2 && dense[k + 1] < d)
                {
                    k++;
                }

                double span = dense[k + 1] - dense[k];
                double u = span > 0.0 ? Math.Max(0.0, Math.Min(1.0, (d - dense[k]) / span)) : 0.0;
                x[i] = dx2[k] + (u * (dx2[k + 1] - dx2[k]));
                z[i] = dz2[k] + (u * (dz2[k + 1] - dz2[k]));
                along[i] = d;
            }

            x[0] = from.X;
            z[0] = from.Z;
            x[count - 1] = to.X;
            z[count - 1] = to.Z;

            // Joins rounded and both ends landing level, so a route passes from link to link without a step.
            ElevationProfile profile = Profile(link, from, to, length).WithVerticalCurves(flatEnds: true);
            var y = new double[count];
            for (int i = 0; i < count; i++)
            {
                y[i] = profile.ElevationAt(along[i]);
            }

            y[0] = from.ElevationM;
            y[count - 1] = to.ElevationM;
            return new LinkGeometry(link, x, y, z, along);
        }

        /// <summary>The link's heights resolved to metres from its start, between the two places' heights.</summary>
        private static ElevationProfile Profile(WorldLink link, WorldPlace from, WorldPlace to, double length)
        {
            var points = new List<ProfilePoint> { new ProfilePoint(0.0, from.ElevationM) };
            double last = 0.0;
            foreach (WorldHeight height in link.Heights)
            {
                double d = height.DistanceM < 0.0 ? length + height.DistanceM : height.DistanceM;
                if (!(d > last) || !(d < length))
                {
                    throw new RouteFormatException("Link " + link.Id + ": the height at " + height.DistanceM + " m is out of order or off the link (" + length.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " m).");
                }

                points.Add(new ProfilePoint(d, height.ElevationM));
                last = d;
            }

            points.Add(new ProfilePoint(length, to.ElevationM));
            return new ElevationProfile(points);
        }

        private static double Square(double v)
        {
            return v * v;
        }

        private static double WrapAngle(double angle)
        {
            while (angle > Math.PI)
            {
                angle -= 2.0 * Math.PI;
            }

            while (angle < -Math.PI)
            {
                angle += 2.0 * Math.PI;
            }

            return angle;
        }

        /// <summary>One rounded corner in its own frame: forward along the incoming edge, lateral to its right.</summary>
        private sealed class Turn
        {
            private Turn(double tangent, double[] lateral, double[] forward)
            {
                Tangent = tangent;
                Lateral = lateral;
                Forward = forward;
            }

            /// <summary>Distance from the corner point back to where the turn starts (and on to where it ends), in metres.</summary>
            public double Tangent { get; }

            public double[] Lateral { get; }

            public double[] Forward { get; }

            public static Turn Shape(double sweep, double radius)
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
                return new Turn(side / Math.Sin(sweep), lateral, forward);
            }
        }
    }
}
