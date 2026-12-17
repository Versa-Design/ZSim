#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using ZSim.Core.Routes;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>Builders for the small routes the tests query, and the lookup of the repository's testdata folder.</summary>
    internal static class TestRoutes
    {
        /// <summary>
        /// A route through the given points with <c>s</c> as the 3-D distance and the grade as rise over run; one lane
        /// pair on 6 m of asphalt, no banking. Pass <paramref name="configure"/> to adjust a sample.
        /// </summary>
        public static RouteTrack FromPolyline(
            IReadOnlyList<(double X, double Y, double Z)> points,
            Func<int, RouteSample, RouteSample>? configure = null,
            IEnumerable<RouteSegment>? segments = null,
            IEnumerable<RouteJunction>? junctions = null,
            IEnumerable<double>? spawns = null,
            IEnumerable<RouteCamera>? cameras = null,
            RouteDirection direction = RouteDirection.Forward)
        {
            var samples = new RouteSample[points.Count];
            double s = 0.0;
            for (int i = 0; i < points.Count; i++)
            {
                if (i > 0)
                {
                    double dx = points[i].X - points[i - 1].X;
                    double dy = points[i].Y - points[i - 1].Y;
                    double dz = points[i].Z - points[i - 1].Z;
                    s += Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
                }

                int before = Math.Max(0, i - 1);
                int after = Math.Min(points.Count - 1, i + 1);
                double run = Math.Sqrt(Math.Pow(points[after].X - points[before].X, 2) + Math.Pow(points[after].Z - points[before].Z, 2));
                double grade = run > 0.0 ? 100.0 * (points[after].Y - points[before].Y) / run : 0.0;
                var sample = new RouteSample(s, points[i].X, points[i].Y, points[i].Z, grade, RouteSurface.Asphalt, 6.0, 0.0, 2);
                samples[i] = configure == null ? sample : configure(i, sample);
            }

            return new RouteTrack("test_route", "Test route", "test", 1, direction, samples, null, null, segments, junctions, spawns, cameras);
        }

        /// <summary>A flat road going north from the origin, a sample every 5 m, <paramref name="lengthM"/> long (a multiple of 5).</summary>
        public static RouteTrack FlatNorth(
            double lengthM,
            IEnumerable<RouteSegment>? segments = null,
            IEnumerable<RouteJunction>? junctions = null,
            IEnumerable<double>? spawns = null,
            IEnumerable<RouteCamera>? cameras = null,
            Func<int, RouteSample, RouteSample>? configure = null)
        {
            int count = (int)Math.Round(lengthM / 5.0) + 1;
            var points = new List<(double X, double Y, double Z)>(count);
            for (int i = 0; i < count; i++)
            {
                points.Add((0.0, 0.0, 5.0 * i));
            }

            return FromPolyline(points, configure, segments, junctions, spawns, cameras);
        }

        /// <summary>A straight road in the given compass heading (degrees clockwise from north), 5 m samples, 30 m long.</summary>
        public static RouteTrack StraightHeading(double headingDeg, Func<int, RouteSample, RouteSample>? configure = null)
        {
            double h = headingDeg * Math.PI / 180.0;
            var points = new List<(double X, double Y, double Z)>();
            for (int i = 0; i <= 6; i++)
            {
                points.Add((5.0 * i * Math.Sin(h), 0.0, 5.0 * i * Math.Cos(h)));
            }

            return FromPolyline(points, configure);
        }

        /// <summary>
        /// A quarter circle of radius 100 m that starts at the origin heading north and ends heading east, with vertices every
        /// 0.05 rad of arc (5 m). At vertex k the road points exactly 0.05 k radians clockwise from north.
        /// </summary>
        public static RouteTrack QuarterCircle()
        {
            var points = new List<(double X, double Y, double Z)>();
            for (int k = 0; k <= 31; k++)
            {
                double theta = 0.05 * k;
                points.Add((100.0 - (100.0 * Math.Cos(theta)), 0.0, 100.0 * Math.Sin(theta)));
            }

            return FromPolyline(points);
        }

        /// <summary>The root of the repository: the folder that holds both <c>core</c> and <c>testdata</c>.</summary>
        public static string RepositoryRoot()
        {
            string? directory = AppContext.BaseDirectory;
            while (!string.IsNullOrEmpty(directory))
            {
                if (Directory.Exists(Path.Combine(directory, "core")) && Directory.Exists(Path.Combine(directory, "testdata")))
                {
                    return directory;
                }

                directory = Directory.GetParent(directory)?.FullName;
            }

            throw new DirectoryNotFoundException("The repository root (a folder with core/ and testdata/) was not found above " + AppContext.BaseDirectory);
        }

        public static string TestDataPath(params string[] parts)
        {
            string path = Path.Combine(RepositoryRoot(), "testdata");
            foreach (string part in parts)
            {
                path = Path.Combine(path, part);
            }

            return path;
        }
    }
}
