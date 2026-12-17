#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Routes.Generation
{
    /// <summary>One point of an elevation profile: distance along the route and the elevation there.</summary>
    public readonly struct ProfilePoint
    {
        public ProfilePoint(double distanceM, double elevationM)
        {
            DistanceM = distanceM;
            ElevationM = elevationM;
        }

        public double DistanceM { get; }

        public double ElevationM { get; }
    }

    /// <summary>
    /// A distance/elevation profile with no position: the input of the built-in climb library and of hand-drawn
    /// profiles. Distances are horizontal (map) distances measured from the first point; the elevation is
    /// linear between points. <see cref="SyntheticPathGenerator"/> turns a profile into a 3-D route.
    /// </summary>
    public sealed class ElevationProfile
    {
        /// <summary>Length of a vertical curve per percentage point of grade change, in metres.</summary>
        public const double CurveMPerGradePoint = 12.0;

        /// <summary>Shortest vertical curve, in metres.</summary>
        public const double MinCurveM = 30.0;

        /// <summary>Longest vertical curve, in metres.</summary>
        public const double MaxCurveM = 120.0;

        private readonly ProfilePoint[] _points;

        /// <summary>Half the length of the vertical curve at each point (0: a plain corner); null for a linear profile.</summary>
        private readonly double[]? _half;

        /// <summary>
        /// Creates a profile. There must be at least two finite points with strictly increasing distances;
        /// the distances are shifted so that the first point is at 0.
        /// </summary>
        public ElevationProfile(IEnumerable<ProfilePoint> points)
        {
            if (points == null)
            {
                throw new ArgumentNullException(nameof(points));
            }

            var list = new List<ProfilePoint>(points);
            if (list.Count < 2)
            {
                throw new RouteFormatException("An elevation profile needs at least two points, not " + list.Count + ".");
            }

            double origin = list[0].DistanceM;
            _points = new ProfilePoint[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                ProfilePoint p = list[i];
                if (double.IsNaN(p.DistanceM) || double.IsInfinity(p.DistanceM) || double.IsNaN(p.ElevationM) || double.IsInfinity(p.ElevationM))
                {
                    throw new RouteFormatException("Profile point " + i + " is not a finite number.");
                }

                if (i > 0 && !(p.DistanceM > list[i - 1].DistanceM))
                {
                    throw new RouteFormatException(
                        "Profile distances must increase: point " + i + " is at " + p.DistanceM + " m after point " + (i - 1) + " at " + list[i - 1].DistanceM + " m.");
                }

                _points[i] = new ProfilePoint(p.DistanceM - origin, p.ElevationM);
            }

            Points = Array.AsReadOnly(_points);
        }

        private ElevationProfile(ProfilePoint[] points, double[] half)
        {
            _points = points;
            _half = half;
            Points = Array.AsReadOnly(_points);
        }

        public IReadOnlyList<ProfilePoint> Points { get; }

        /// <summary>True when the joins between the points are rounded (<see cref="WithVerticalCurves"/>).</summary>
        public bool HasVerticalCurves
        {
            get { return _half != null; }
        }

        /// <summary>
        /// The same profile with every join rounded by a parabolic vertical curve centred on it: 12 m per percentage point of
        /// grade change, 30 to 120 m, and at most half the shorter neighbouring span. Outside the curves the heights are the
        /// same. With <paramref name="flatEnds"/> the profile also lands level at both ends (a road arriving at a place): a
        /// point at the end's height is set half a curve in from each end, and the curve there ends exactly at the end.
        /// </summary>
        public ElevationProfile WithVerticalCurves(bool flatEnds)
        {
            var points = new List<ProfilePoint>(_points.Length + 2);
            points.AddRange(_points);
            int landingFirst = -1;
            int landingLast = -1;
            if (flatEnds)
            {
                double length = LengthM;
                bool single = _points.Length == 2;
                double firstSpan = _points[1].DistanceM;
                double lastSpan = length - _points[_points.Length - 2].DistanceM;
                double first = Math.Min(CurveLength(Slope(_points, 0)) * 0.5, single ? length * 0.25 : firstSpan / 3.0);
                double last = Math.Min(CurveLength(Slope(_points, _points.Length - 2)) * 0.5, single ? length * 0.25 : lastSpan / 3.0);
                points.Insert(1, new ProfilePoint(first, _points[0].ElevationM));
                points.Insert(points.Count - 1, new ProfilePoint(length - last, EndElevationM));
                landingFirst = 1;
                landingLast = points.Count - 2;
            }

            ProfilePoint[] array = points.ToArray();
            var half = new double[array.Length];
            for (int i = 1; i < array.Length - 1; i++)
            {
                if (i == landingFirst)
                {
                    half[i] = array[i].DistanceM - array[0].DistanceM;
                    continue;
                }

                if (i == landingLast)
                {
                    half[i] = array[array.Length - 1].DistanceM - array[i].DistanceM;
                    continue;
                }

                double before = array[i].DistanceM - array[i - 1].DistanceM;
                double after = array[i + 1].DistanceM - array[i].DistanceM;
                double change = Math.Abs(Slope(array, i) - Slope(array, i - 1));
                half[i] = Math.Min(CurveLength(change) * 0.5, 0.25 * Math.Min(before, after));
            }

            return new ElevationProfile(array, half);
        }

        /// <summary>The horizontal length of the profile in metres.</summary>
        public double LengthM
        {
            get { return _points[_points.Length - 1].DistanceM; }
        }

        public double StartElevationM
        {
            get { return _points[0].ElevationM; }
        }

        public double EndElevationM
        {
            get { return _points[_points.Length - 1].ElevationM; }
        }

        /// <summary>Net rise over the horizontal length, in percent.</summary>
        public double AverageGradePercent
        {
            get { return 100.0 * (EndElevationM - StartElevationM) / LengthM; }
        }

        /// <summary>Sum of the positive elevation steps between the points, in metres.</summary>
        public double AscentM
        {
            get
            {
                double ascent = 0.0;
                for (int i = 1; i < _points.Length; i++)
                {
                    double step = _points[i].ElevationM - _points[i - 1].ElevationM;
                    if (step > 0.0)
                    {
                        ascent += step;
                    }
                }

                return ascent;
            }
        }

        /// <summary>The steepest climb between two consecutive points, in percent (0 when the profile never rises).</summary>
        public double MaxGradePercent
        {
            get
            {
                double steepest = 0.0;
                for (int i = 1; i < _points.Length; i++)
                {
                    double grade = 100.0 * (_points[i].ElevationM - _points[i - 1].ElevationM) / (_points[i].DistanceM - _points[i - 1].DistanceM);
                    steepest = Math.Max(steepest, grade);
                }

                return steepest;
            }
        }

        /// <summary>Builds a profile from parallel lists of distances and elevations (for example two columns of a table).</summary>
        public static ElevationProfile FromPairs(IReadOnlyList<double> distancesM, IReadOnlyList<double> elevationsM)
        {
            if (distancesM == null)
            {
                throw new ArgumentNullException(nameof(distancesM));
            }

            if (elevationsM == null)
            {
                throw new ArgumentNullException(nameof(elevationsM));
            }

            if (distancesM.Count != elevationsM.Count)
            {
                throw new RouteFormatException("A profile needs as many elevations (" + elevationsM.Count + ") as distances (" + distancesM.Count + ").");
            }

            var points = new List<ProfilePoint>(distancesM.Count);
            for (int i = 0; i < distancesM.Count; i++)
            {
                points.Add(new ProfilePoint(distancesM[i], elevationsM[i]));
            }

            return new ElevationProfile(points);
        }

        /// <summary>
        /// Builds a profile from a start elevation and a list of constant-grade stretches (length in metres, grade in percent),
        /// the natural way to describe a climb by hand.
        /// </summary>
        public static ElevationProfile FromGradeSteps(double startElevationM, IEnumerable<(double LengthM, double GradePercent)> steps)
        {
            if (steps == null)
            {
                throw new ArgumentNullException(nameof(steps));
            }

            var points = new List<ProfilePoint> { new ProfilePoint(0.0, startElevationM) };
            double distance = 0.0;
            double elevation = startElevationM;
            foreach ((double lengthM, double gradePercent) in steps)
            {
                if (!(lengthM > 0.0))
                {
                    throw new RouteFormatException("Every grade step needs a positive length, not " + lengthM + " m.");
                }

                distance += lengthM;
                elevation += lengthM * gradePercent / 100.0;
                points.Add(new ProfilePoint(distance, elevation));
            }

            return new ElevationProfile(points);
        }

        /// <summary>Elevation at a distance from the start in metres, linear between points and held flat beyond the ends.</summary>
        public double ElevationAt(double distanceM)
        {
            int last = _points.Length - 1;
            if (double.IsNaN(distanceM) || distanceM <= _points[0].DistanceM)
            {
                return _points[0].ElevationM;
            }

            if (distanceM >= _points[last].DistanceM)
            {
                return _points[last].ElevationM;
            }

            int lo = 0;
            int hi = last;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (_points[mid].DistanceM <= distanceM)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            if (_half != null)
            {
                if (lo > 0 && distanceM - _points[lo].DistanceM < _half[lo])
                {
                    return OnCurve(lo, distanceM);
                }

                if (hi < last && _points[hi].DistanceM - distanceM < _half[hi])
                {
                    return OnCurve(hi, distanceM);
                }
            }

            double span = _points[hi].DistanceM - _points[lo].DistanceM;
            return _points[lo].ElevationM + (((distanceM - _points[lo].DistanceM) / span) * (_points[hi].ElevationM - _points[lo].ElevationM));
        }

        /// <summary>Height on the parabola centred on point <paramref name="i"/>: y = y0 + g1·t + (g2 − g1)·t² / 2L.</summary>
        private double OnCurve(int i, double distanceM)
        {
            double h = _half![i];
            double g1 = Slope(_points, i - 1);
            double g2 = Slope(_points, i);
            double t = distanceM - (_points[i].DistanceM - h);
            return _points[i].ElevationM - (g1 * h) + (g1 * t) + ((g2 - g1) * t * t / (4.0 * h));
        }

        /// <summary>Rise over run of the span from point <paramref name="i"/> to the next.</summary>
        private static double Slope(ProfilePoint[] points, int i)
        {
            return (points[i + 1].ElevationM - points[i].ElevationM) / (points[i + 1].DistanceM - points[i].DistanceM);
        }

        /// <summary>The curve's length for a grade change given as rise over run.</summary>
        private static double CurveLength(double change)
        {
            return Math.Max(MinCurveM, Math.Min(MaxCurveM, CurveMPerGradePoint * Math.Abs(change) * 100.0));
        }
    }
}
