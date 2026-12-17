#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace ZSim.Core.Routes.Import
{
    /// <summary>
    /// Imports a GPX 1.0/1.1 file (<c>trk/trkseg/trkpt</c>, or <c>rte/rtept</c> when the file has no track) as a
    /// <see cref="RouteTrack"/>. The pipeline:
    /// <list type="number">
    /// <item><description>Read the points (lat, lon, ele); several track segments are joined in order. Points closer than
    /// <see cref="GpxImportOptions.MinPointSpacingM"/> to the previous one are dropped; missing elevations are interpolated.</description></item>
    /// <item><description>Cumulative horizontal distance with the haversine formula.</description></item>
    /// <item><description>A circuit (end within the closure tolerance of the start) is closed with a straight link, its net elevation
    /// drift is spread along the lap, and it gets a lap segment and a clockwise/counter-clockwise direction.</description></item>
    /// <item><description>Resampling at equal steps of at most <see cref="GpxImportOptions.StepM"/> (linear in latitude, longitude and elevation).</description></item>
    /// <item><description>Local equirectangular projection around the centroid of the resampled track: x east, z north, y the elevation, in metres.</description></item>
    /// <item><description>Elevation smoothing with the 11-point Savitzky-Golay filter (<see cref="SavitzkyGolay"/>).</description></item>
    /// <item><description>Samples: <c>s</c> is the 3-D length, grade is rise over run across a 5 m window and is clamped to +-20 %,
    /// ascent is the sum of the positive elevation steps (<see cref="RouteSampleBuilder"/>). If a steep stretch makes the 3-D
    /// spacing exceed the step, the step shrinks until it does not.</description></item>
    /// </list>
    /// A GPX file does not say what the road is made of, so surface, width and lanes come from the options.
    /// Longitudes are assumed not to cross the antimeridian.
    /// </summary>
    public static class GpxImporter
    {
        private const double MinRouteLengthM = 10.0;
        private const double MaxStepM = 5.0;
        private const double MinStepM = 0.5;

        public static GpxImportResult ImportFile(string path, GpxImportOptions? options = null)
        {
            return Import(File.ReadAllText(path, Encoding.UTF8), options);
        }

        /// <summary>Imports a GPX file, asking <paramref name="elevationFiller"/> for the elevations the file lacks (see <see cref="Import(string, GpxImportOptions?, IElevationFiller?)"/>).</summary>
        public static GpxImportResult ImportFile(string path, GpxImportOptions? options, IElevationFiller? elevationFiller)
        {
            return Import(File.ReadAllText(path, Encoding.UTF8), options, elevationFiller);
        }

        /// <summary>Reads the points of a GPX document without building a route (track points, else route points).</summary>
        public static IReadOnlyList<GpxPoint> ReadPoints(string gpxXml)
        {
            return Parse(gpxXml).Points;
        }

        /// <summary>The name of the track (or route) of a GPX document, else of its metadata; null when it has none.</summary>
        public static string? ReadName(string gpxXml)
        {
            return Parse(gpxXml).Name;
        }

        public static GpxImportResult Import(string gpxXml, GpxImportOptions? options = null)
        {
            return Import(gpxXml, options, null);
        }

        /// <summary>
        /// Imports a GPX document. When some points have no elevation and <paramref name="elevationFiller"/> is given, the filler is
        /// asked for them first (only the missing values are taken, and a warning says how many were filled); whatever is still
        /// missing is interpolated as usual, and a file with no elevation at all imports flat.
        /// </summary>
        public static GpxImportResult Import(string gpxXml, GpxImportOptions? options, IElevationFiller? elevationFiller)
        {
            options ??= new GpxImportOptions();
            ValidateOptions(options);
            ParsedGpx parsed = Parse(gpxXml);
            var warnings = new List<string>(parsed.Warnings);
            IReadOnlyList<GpxPoint> points = elevationFiller == null ? parsed.Points : FillElevations(parsed.Points, elevationFiller, warnings);

            // 1. Keep the points that move the track on, 2. cumulative distance.
            double minSpacing = Math.Max(options.MinPointSpacingM, 1e-6);
            var lat = new List<double>(points.Count);
            var lon = new List<double>(points.Count);
            var ele = new List<double>(points.Count);
            var cumulative = new List<double>(points.Count);
            int dropped = 0;
            foreach (GpxPoint point in points)
            {
                if (lat.Count > 0)
                {
                    double gap = GeoMath.HaversineM(lat[lat.Count - 1], lon[lon.Count - 1], point.LatDeg, point.LonDeg);
                    if (gap < minSpacing)
                    {
                        dropped++;
                        continue;
                    }

                    cumulative.Add(cumulative[cumulative.Count - 1] + gap);
                }
                else
                {
                    cumulative.Add(0.0);
                }

                lat.Add(point.LatDeg);
                lon.Add(point.LonDeg);
                ele.Add(point.ElevationM);
            }

            if (dropped > 0)
            {
                warnings.Add(dropped + " points that did not move the track on were dropped.");
            }

            if (lat.Count < 2 || cumulative[cumulative.Count - 1] < MinRouteLengthM)
            {
                throw new RouteFormatException(
                    "The GPX track is only " + cumulative[cumulative.Count - 1].ToString("0.#", CultureInfo.InvariantCulture)
                    + " m long; a route needs at least " + MinRouteLengthM.ToString("0", CultureInfo.InvariantCulture) + " m.");
            }

            int missing = ele.Count(double.IsNaN);
            if (missing == ele.Count)
            {
                warnings.Add("The file has no elevation data; the route is flat.");
                for (int i = 0; i < ele.Count; i++)
                {
                    ele[i] = 0.0;
                }
            }
            else if (missing > 0)
            {
                warnings.Add(missing + " points had no elevation; it was interpolated from their neighbours.");
                FillMissingElevation(ele, cumulative);
            }

            // 3. Circuit: close the gap, remove the elevation drift.
            double rawLength = cumulative[cumulative.Count - 1];
            double startEndGap = GeoMath.HaversineM(lat[0], lon[0], lat[lat.Count - 1], lon[lon.Count - 1]);
            bool isLoop = options.DetectLoop
                && rawLength >= 10.0 * options.LoopClosureToleranceM
                && startEndGap <= options.LoopClosureToleranceM;
            if (isLoop)
            {
                double drift = ele[ele.Count - 1] - ele[0];
                if (Math.Abs(drift) > 1e-9)
                {
                    for (int i = 0; i < ele.Count; i++)
                    {
                        ele[i] -= drift * (cumulative[i] / rawLength);
                    }

                    if (Math.Abs(drift) >= 1.0)
                    {
                        warnings.Add(
                            "The end of the loop was " + Math.Abs(drift).ToString("0.#", CultureInfo.InvariantCulture)
                            + " m " + (drift > 0.0 ? "above" : "below") + " its start; the difference was spread along the lap.");
                    }
                }

                if (startEndGap > 0.5)
                {
                    lat.Add(lat[0]);
                    lon.Add(lon[0]);
                    ele.Add(ele[0]);
                    cumulative.Add(rawLength + startEndGap);
                    warnings.Add("The loop was closed with a straight " + startEndGap.ToString("0.#", CultureInfo.InvariantCulture) + " m link.");
                }
                else
                {
                    // Already closed to within half a metre: make it exact, so the finish line has no jump.
                    int end = lat.Count - 1;
                    lat[end] = lat[0];
                    lon[end] = lon[0];
                    ele[end] = ele[0];
                }
            }

            double length = cumulative[cumulative.Count - 1];

            // 4-7. Resample, project, smooth and build; shrink the step if steep stretches stretch the 3-D spacing past the limit.
            double step = options.StepM;
            BuiltSamples? built = null;
            double[] xs = Array.Empty<double>();
            double[] zs = Array.Empty<double>();
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Resample(lat, lon, ele, cumulative, step, out double[] rlat, out double[] rlon, out double[] rele);
                double centroidLat = rlat.Average();
                double centroidLon = rlon.Average();
                xs = new double[rlat.Length];
                zs = new double[rlat.Length];
                for (int i = 0; i < rlat.Length; i++)
                {
                    GeoMath.ToLocal(rlat[i], rlon[i], centroidLat, centroidLon, out xs[i], out zs[i]);
                }

                double[] ys = rele;
                if (options.SmoothElevation)
                {
                    for (int pass = 0; pass < options.SmoothingPasses; pass++)
                    {
                        ys = SavitzkyGolay.Smooth(ys);
                    }
                }

                built = RouteSampleBuilder.Build(xs, ys, zs, null, options.Surface, options.WidthM, options.LaneCount, options.GradeWindowM, options.MaxGradePercent);
                double widest = WidestSpacing(built.Samples);
                if (widest <= options.StepM + 0.002)
                {
                    break;
                }

                step *= (options.StepM / widest) * 0.999;
            }

            BuiltSamples result = built!;
            string name = options.Name ?? parsed.Name ?? "Imported route";
            string id = options.Id ?? Slug(name);
            RouteDirection direction = RouteDirection.Forward;
            var segments = new List<RouteSegment>();
            if (isLoop)
            {
                direction = SignedArea(xs, zs) < 0.0 ? RouteDirection.Clockwise : RouteDirection.CounterClockwise;
                segments.Add(new RouteSegment("lap", SegmentType.Lap, 0.0, result.LengthM, "Lap"));
            }

            var route = new RouteTrack(
                id,
                name,
                options.World,
                options.Version,
                direction,
                result.Samples,
                result.LengthM,
                result.AscentM,
                segments,
                null,
                new[] { 0.0 },
                null,
                RouteDefaults.Standard);
            return new GpxImportResult(route, warnings, parsed.PointCount, length, result.ClampedGradeCount, isLoop);
        }

        // ---- reading -------------------------------------------------------------------------------------------------

        private static ParsedGpx Parse(string gpxXml)
        {
            if (gpxXml == null)
            {
                throw new ArgumentNullException(nameof(gpxXml));
            }

            XDocument document;
            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    IgnoreComments = true,
                    IgnoreProcessingInstructions = true,
                };
                using (var text = new StringReader(gpxXml))
                using (XmlReader xml = XmlReader.Create(text, settings))
                {
                    document = XDocument.Load(xml, LoadOptions.SetLineInfo);
                }
            }
            catch (XmlException ex)
            {
                throw new RouteFormatException("The GPX file is not well-formed XML: " + ex.Message, ex);
            }

            XElement? root = document.Root;
            if (root == null || root.Name.LocalName != "gpx")
            {
                throw new RouteFormatException("The file is not GPX: the root element must be 'gpx'.");
            }

            var warnings = new List<string>();
            List<XElement> elements = root.Descendants().Where(e => e.Name.LocalName == "trkpt").ToList();
            XElement? container = root.Elements().FirstOrDefault(e => e.Name.LocalName == "trk");
            if (elements.Count == 0)
            {
                elements = root.Descendants().Where(e => e.Name.LocalName == "rtept").ToList();
                container = root.Elements().FirstOrDefault(e => e.Name.LocalName == "rte");
                if (elements.Count == 0)
                {
                    throw new RouteFormatException("The GPX file has no track points (trk/trkseg/trkpt) and no route points (rte/rtept).");
                }
            }
            else if (root.Descendants().Any(e => e.Name.LocalName == "rtept"))
            {
                warnings.Add("The file has both a track and a route; only the track was used.");
            }

            var points = new List<GpxPoint>(elements.Count);
            int badElevations = 0;
            foreach (XElement element in elements)
            {
                double lat = RequireCoordinate(element, "lat", -90.0, 90.0);
                double lon = RequireCoordinate(element, "lon", -180.0, 180.0);
                double elevation = double.NaN;
                XElement? ele = element.Elements().FirstOrDefault(e => e.Name.LocalName == "ele");
                if (ele != null)
                {
                    if (double.TryParse(ele.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
                        && !double.IsNaN(parsed)
                        && !double.IsInfinity(parsed))
                    {
                        elevation = parsed;
                    }
                    else
                    {
                        badElevations++;
                    }
                }

                points.Add(new GpxPoint(lat, lon, elevation));
            }

            if (badElevations > 0)
            {
                warnings.Add(badElevations + " elevation values were not numbers and were ignored.");
            }

            string? name = container?.Elements().FirstOrDefault(e => e.Name.LocalName == "name")?.Value.Trim();
            if (string.IsNullOrEmpty(name))
            {
                name = root.Elements()
                    .FirstOrDefault(e => e.Name.LocalName == "metadata")?
                    .Elements().FirstOrDefault(e => e.Name.LocalName == "name")?.Value.Trim();
            }

            return new ParsedGpx(points, string.IsNullOrEmpty(name) ? null : name, warnings);
        }

        private static double RequireCoordinate(XElement element, string attribute, double min, double max)
        {
            string? text = (string?)element.Attribute(attribute);
            if (text == null
                || !double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                || double.IsNaN(value)
                || double.IsInfinity(value)
                || value < min
                || value > max)
            {
                throw new RouteFormatException(
                    "GPX <" + element.Name.LocalName + "> " + Position(element) + " has a missing or invalid " + attribute + " ('" + text + "').");
            }

            return value;
        }

        private static string Position(XElement element)
        {
            var info = (IXmlLineInfo)element;
            return info.HasLineInfo() ? "at line " + info.LineNumber.ToString(CultureInfo.InvariantCulture) : "(position unknown)";
        }

        // ---- processing ----------------------------------------------------------------------------------------------

        private static void ValidateOptions(GpxImportOptions options)
        {
            if (!(options.StepM >= MinStepM && options.StepM <= MaxStepM))
            {
                throw new ArgumentOutOfRangeException(nameof(options), "StepM must be between " + MinStepM + " and " + MaxStepM + " m.");
            }

            if (options.SmoothingPasses < 0 || options.SmoothingPasses > 10)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "SmoothingPasses must be between 0 and 10.");
            }

            if (!(options.GradeWindowM > 0.0) || !(options.MaxGradePercent > 0.0) || !(options.WidthM > 0.0) || options.LaneCount < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "GradeWindowM, MaxGradePercent and WidthM must be positive and LaneCount at least 1.");
            }
        }

        /// <summary>Asks the filler for the missing elevations and keeps only those; the points that had one are left alone.</summary>
        private static IReadOnlyList<GpxPoint> FillElevations(IReadOnlyList<GpxPoint> points, IElevationFiller filler, List<string> warnings)
        {
            int missing = points.Count(p => !p.HasElevation);
            if (missing == 0)
            {
                return points;
            }

            IReadOnlyList<GpxPoint> filled = filler.Fill(points)
                ?? throw new InvalidOperationException("The elevation filler '" + filler.Name + "' returned no points.");
            if (filled.Count != points.Count)
            {
                throw new InvalidOperationException(
                    "The elevation filler '" + filler.Name + "' returned " + filled.Count + " points for " + points.Count + ".");
            }

            var merged = new GpxPoint[points.Count];
            int count = 0;
            for (int i = 0; i < points.Count; i++)
            {
                GpxPoint original = points[i];
                GpxPoint candidate = filled[i];
                if (!original.HasElevation && candidate.HasElevation && !double.IsInfinity(candidate.ElevationM))
                {
                    merged[i] = new GpxPoint(original.LatDeg, original.LonDeg, candidate.ElevationM);
                    count++;
                }
                else
                {
                    merged[i] = original;
                }
            }

            if (count > 0)
            {
                warnings.Add(count + " of the " + missing + " missing elevations were filled in by " + filler.Name + ".");
            }

            return merged;
        }

        /// <summary>Fills NaN elevations by linear interpolation over distance; the ends take the nearest known value.</summary>
        private static void FillMissingElevation(List<double> elevation, List<double> cumulative)
        {
            int n = elevation.Count;
            int previous = -1;
            for (int i = 0; i < n; i++)
            {
                if (double.IsNaN(elevation[i]))
                {
                    continue;
                }

                if (previous < 0)
                {
                    for (int j = 0; j < i; j++)
                    {
                        elevation[j] = elevation[i];
                    }
                }
                else if (i - previous > 1)
                {
                    double span = cumulative[i] - cumulative[previous];
                    for (int j = previous + 1; j < i; j++)
                    {
                        double t = span > 0.0 ? (cumulative[j] - cumulative[previous]) / span : 0.0;
                        elevation[j] = elevation[previous] + (t * (elevation[i] - elevation[previous]));
                    }
                }

                previous = i;
            }

            for (int j = previous + 1; j < n; j++)
            {
                elevation[j] = elevation[previous];
            }
        }

        /// <summary>Resamples at equal distance steps no larger than <paramref name="maxStep"/>, interpolating latitude, longitude and elevation.</summary>
        private static void Resample(
            List<double> lat,
            List<double> lon,
            List<double> ele,
            List<double> cumulative,
            double maxStep,
            out double[] rlat,
            out double[] rlon,
            out double[] rele)
        {
            double length = cumulative[cumulative.Count - 1];
            int intervals = Math.Max(1, (int)Math.Ceiling((length / maxStep) - 1e-9));
            double step = length / intervals;
            rlat = new double[intervals + 1];
            rlon = new double[intervals + 1];
            rele = new double[intervals + 1];
            int k = 0;
            int lastSegment = cumulative.Count - 2;
            for (int j = 0; j <= intervals; j++)
            {
                double d = j == intervals ? length : j * step;
                while (k < lastSegment && cumulative[k + 1] < d)
                {
                    k++;
                }

                double span = cumulative[k + 1] - cumulative[k];
                double t = span > 0.0 ? (d - cumulative[k]) / span : 0.0;
                t = Math.Max(0.0, Math.Min(1.0, t));
                rlat[j] = lat[k] + (t * (lat[k + 1] - lat[k]));
                rlon[j] = lon[k] + (t * (lon[k + 1] - lon[k]));
                rele[j] = ele[k] + (t * (ele[k + 1] - ele[k]));
            }
        }

        private static double WidestSpacing(RouteSample[] samples)
        {
            double widest = 0.0;
            for (int i = 1; i < samples.Length; i++)
            {
                widest = Math.Max(widest, samples[i].S - samples[i - 1].S);
            }

            return widest;
        }

        /// <summary>Shoelace area of the polygon (x east, z north): positive when the loop runs counter-clockwise seen from above.</summary>
        private static double SignedArea(double[] x, double[] z)
        {
            double twice = 0.0;
            for (int i = 0; i < x.Length; i++)
            {
                int next = (i + 1) % x.Length;
                twice += (x[i] * z[next]) - (x[next] * z[i]);
            }

            return 0.5 * twice;
        }

        /// <summary>A route id from a name: lower case letters and digits, other runs replaced by one underscore.</summary>
        internal static string Slug(string name)
        {
            var text = new StringBuilder(name.Length);
            bool pendingSeparator = false;
            foreach (char c in name)
            {
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                {
                    if (pendingSeparator && text.Length > 0)
                    {
                        text.Append('_');
                    }

                    text.Append(char.ToLowerInvariant(c));
                    pendingSeparator = false;
                }
                else
                {
                    pendingSeparator = true;
                }
            }

            return text.Length == 0 ? "route" : text.ToString();
        }

        private sealed class ParsedGpx
        {
            public ParsedGpx(List<GpxPoint> points, string? name, List<string> warnings)
            {
                Points = points;
                Name = name;
                Warnings = warnings;
            }

            public List<GpxPoint> Points { get; }

            public int PointCount
            {
                get { return Points.Count; }
            }

            public string? Name { get; }

            public List<string> Warnings { get; }
        }
    }
}
