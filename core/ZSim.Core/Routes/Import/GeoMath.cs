#nullable enable
using System;

namespace ZSim.Core.Routes.Import
{
    /// <summary>Great-circle distance and the local flat projection the GPX importer uses.</summary>
    public static class GeoMath
    {
        /// <summary>Mean Earth radius in metres (IUGG), the sphere used by both the haversine distance and the projection.</summary>
        public const double EarthRadiusM = 6371008.8;

        private const double DegreesToRadians = Math.PI / 180.0;

        /// <summary>Great-circle distance between two latitude/longitude pairs in degrees, in metres (haversine formula).</summary>
        public static double HaversineM(double lat1Deg, double lon1Deg, double lat2Deg, double lon2Deg)
        {
            double phi1 = lat1Deg * DegreesToRadians;
            double phi2 = lat2Deg * DegreesToRadians;
            double halfDeltaPhi = (lat2Deg - lat1Deg) * DegreesToRadians * 0.5;
            double halfDeltaLambda = (lon2Deg - lon1Deg) * DegreesToRadians * 0.5;
            double sinPhi = Math.Sin(halfDeltaPhi);
            double sinLambda = Math.Sin(halfDeltaLambda);
            double a = (sinPhi * sinPhi) + (Math.Cos(phi1) * Math.Cos(phi2) * sinLambda * sinLambda);
            double c = 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(Math.Max(0.0, 1.0 - a)));
            return EarthRadiusM * c;
        }

        /// <summary>
        /// Local equirectangular projection around an origin: east = R (lon - lon0) cos(lat0), north = R (lat - lat0),
        /// in metres. Accurate to well under 0.1 % within 30 km of the origin, which covers any single route.
        /// </summary>
        public static void ToLocal(
            double latDeg,
            double lonDeg,
            double originLatDeg,
            double originLonDeg,
            out double eastM,
            out double northM)
        {
            eastM = EarthRadiusM * (lonDeg - originLonDeg) * DegreesToRadians * Math.Cos(originLatDeg * DegreesToRadians);
            northM = EarthRadiusM * (latDeg - originLatDeg) * DegreesToRadians;
        }

        /// <summary>The inverse of <see cref="ToLocal"/>.</summary>
        public static void ToGeographic(
            double eastM,
            double northM,
            double originLatDeg,
            double originLonDeg,
            out double latDeg,
            out double lonDeg)
        {
            latDeg = originLatDeg + (northM / EarthRadiusM / DegreesToRadians);
            lonDeg = originLonDeg + (eastM / (EarthRadiusM * Math.Cos(originLatDeg * DegreesToRadians)) / DegreesToRadians);
        }
    }
}
