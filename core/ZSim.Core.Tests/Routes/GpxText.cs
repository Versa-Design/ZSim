#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>Builds small GPX documents for the importer tests from local coordinates (metres east and north of a fixed origin).</summary>
    internal static class GpxText
    {
        /// <summary>Metres per degree of latitude on the importer's sphere (6371008.8 m), computed independently of the code under test.</summary>
        public const double MetresPerDegree = 111195.0802335329;

        public const double OriginLat = 45.0;
        public const double OriginLon = 7.0;

        public const string Gpx11 = "http://www.topografix.com/GPX/1/1";
        public const string Gpx10 = "http://www.topografix.com/GPX/1/0";

        /// <summary>A point of the document: latitude and longitude in degrees and an optional elevation.</summary>
        public readonly struct Point
        {
            public Point(double lat, double lon, double? ele)
            {
                Lat = lat;
                Lon = lon;
                Ele = ele;
            }

            public double Lat { get; }

            public double Lon { get; }

            public double? Ele { get; }
        }

        /// <summary>The point <paramref name="eastM"/> metres east and <paramref name="northM"/> metres north of the origin.</summary>
        public static Point Local(double eastM, double northM, double? ele)
        {
            double lat = OriginLat + (northM / MetresPerDegree);
            double lon = OriginLon + (eastM / (MetresPerDegree * Math.Cos(OriginLat * Math.PI / 180.0)));
            return new Point(lat, lon, ele);
        }

        public static string Track(IEnumerable<Point> points, string? name = "Test track", string? ns = Gpx11)
        {
            return TrackSegments(name, ns, points);
        }

        public static string TrackSegments(string? name, string? ns, params IEnumerable<Point>[] segments)
        {
            var text = new StringBuilder();
            Open(text, ns);
            text.Append("<trk>");
            if (name != null)
            {
                text.Append("<name>").Append(name).Append("</name>");
            }

            foreach (IEnumerable<Point> segment in segments)
            {
                text.Append("<trkseg>");
                foreach (Point point in segment)
                {
                    Append(text, "trkpt", point);
                }

                text.Append("</trkseg>");
            }

            text.Append("</trk></gpx>");
            return text.ToString();
        }

        public static string Route(IEnumerable<Point> points, string? name = "Test route", string? ns = Gpx11)
        {
            var text = new StringBuilder();
            Open(text, ns);
            text.Append("<rte>");
            if (name != null)
            {
                text.Append("<name>").Append(name).Append("</name>");
            }

            foreach (Point point in points)
            {
                Append(text, "rtept", point);
            }

            text.Append("</rte></gpx>");
            return text.ToString();
        }

        /// <summary>A track and a route in one file, to see which one the importer takes.</summary>
        public static string TrackAndRoute(IEnumerable<Point> trackPoints, IEnumerable<Point> routePoints)
        {
            var text = new StringBuilder();
            Open(text, Gpx11);
            text.Append("<rte><name>The route</name>");
            foreach (Point point in routePoints)
            {
                Append(text, "rtept", point);
            }

            text.Append("</rte><trk><name>The track</name><trkseg>");
            foreach (Point point in trackPoints)
            {
                Append(text, "trkpt", point);
            }

            text.Append("</trkseg></trk></gpx>");
            return text.ToString();
        }

        /// <summary>Points on a circle: clockwise starts at the north and runs east, counter-clockwise runs west; the last point stops short of the start.</summary>
        public static List<Point> Circle(double radiusM, int count, bool clockwise, double stopShortM, Func<double, double?> elevationAtFraction)
        {
            double circumference = 2.0 * Math.PI * radiusM;
            double covered = circumference - stopShortM;
            var points = new List<Point>(count);
            for (int i = 0; i < count; i++)
            {
                double fraction = (double)i / (count - 1);
                double theta = covered * fraction / radiusM;
                double east = (clockwise ? 1.0 : -1.0) * radiusM * Math.Sin(theta);
                double north = radiusM * Math.Cos(theta);
                points.Add(Local(east, north, elevationAtFraction(covered * fraction / circumference)));
            }

            return points;
        }

        /// <summary>A straight line from (0, 0) going <paramref name="count"/> - 1 steps north, <paramref name="stepM"/> apart, rising <paramref name="riseM"/> per step.</summary>
        public static List<Point> NorthLine(int count, double stepM, double startEle, double riseM)
        {
            return Enumerable.Range(0, count).Select(i => Local(0.0, i * stepM, startEle + (i * riseM))).ToList();
        }

        private static void Open(StringBuilder text, string? ns)
        {
            text.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            text.Append(ns == null ? "<gpx version=\"1.1\">" : "<gpx version=\"1.1\" xmlns=\"" + ns + "\">");
        }

        private static void Append(StringBuilder text, string element, Point point)
        {
            text.Append('<').Append(element)
                .Append(" lat=\"").Append(point.Lat.ToString("R", CultureInfo.InvariantCulture)).Append('"')
                .Append(" lon=\"").Append(point.Lon.ToString("R", CultureInfo.InvariantCulture)).Append("\">");
            if (point.Ele.HasValue)
            {
                text.Append("<ele>").Append(point.Ele.Value.ToString("R", CultureInfo.InvariantCulture)).Append("</ele>");
            }

            text.Append("</").Append(element).Append('>');
        }
    }
}
