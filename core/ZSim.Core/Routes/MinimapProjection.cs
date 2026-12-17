#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Routes
{
    /// <summary>How the minimap frames the ride: the whole route, or a window that follows the rider.</summary>
    public enum MinimapFraming
    {
        /// <summary>The whole route fits the panel and stays put.</summary>
        Full = 0,

        /// <summary>A window <see cref="MinimapProjection.WindowM"/> across, centred on the rider.</summary>
        Window = 1,

        /// <summary>
        /// Heading-up: the map turns so the rider rides up the panel, the rider fixed low in it, with
        /// <see cref="MinimapProjection.AheadM"/> ahead and <see cref="MinimapProjection.BehindM"/> behind over its height.
        /// </summary>
        Ahead = 2,
    }

    /// <summary>The scale bar of the minimap: a round distance and its length on the panel.</summary>
    public readonly struct MinimapScale
    {
        public MinimapScale(double metres, double pixels, double value, bool imperial)
        {
            Metres = metres;
            Pixels = pixels;
            Value = value;
            Imperial = imperial;
        }

        /// <summary>The distance the bar stands for, m.</summary>
        public double Metres { get; }

        /// <summary>The bar's length on the panel, px.</summary>
        public double Pixels { get; }

        /// <summary>The distance in the label's unit (km, or miles when <see cref="Imperial"/>).</summary>
        public double Value { get; }

        public bool Imperial { get; }
    }

    /// <summary>
    /// The minimap's projection (heading-up): world metres to panel
    /// pixels, north up (+Z up, +X right) or turned with the rider (<see cref="MinimapFraming.Ahead"/>), with the panel's
    /// origin at its bottom-left corner. A route of up to <see cref="FullMaxM"/> that is not part
    /// of a road network fits the panel in full, inside a margin; anything longer, and every ride on a network, shows a
    /// window <see cref="WindowM"/> across the panel's width, centred on the rider. Map coordinates are world metres times
    /// <see cref="PixelsPerMetre"/>; a panel point is a map point plus <see cref="OffsetX"/>, <see cref="OffsetY"/>, so the
    /// lines can be built once in map coordinates and moved by the offset. Projecting allocates nothing.
    /// </summary>
    public sealed class MinimapProjection
    {
        /// <summary>The longest route shown in full, m.</summary>
        public const double FullMaxM = 12000.0;

        /// <summary>The width of the window that follows the rider, m.</summary>
        public const double WindowM = 3000.0;

        public const double MetresPerMile = 1609.344;

        /// <summary>The road shown ahead of the rider in the heading-up framing, m.</summary>
        public const double AheadM = 500.0;

        /// <summary>The road shown behind the rider in the heading-up framing, m.</summary>
        public const double BehindM = 100.0;

        /// <summary>The view heading looks this far back along the road, m (<see cref="ViewHeading"/>).</summary>
        public const double HeadingBackM = 15.0;

        /// <summary>The view heading looks this far ahead along the road, m (<see cref="ViewHeading"/>).</summary>
        public const double HeadingAheadM = 45.0;

        private static readonly double[] MetricSteps = { 100.0, 200.0, 500.0, 1000.0, 2000.0, 5000.0 };
        private static readonly double[] MileSteps = { 0.1, 0.25, 0.5, 1.0, 2.0, 5.0 };

        private MinimapProjection(MinimapFraming framing, double widthPx, double heightPx, double pixelsPerMetre, double centreX, double centreZ)
        {
            Framing = framing;
            WidthPx = widthPx;
            HeightPx = heightPx;
            PixelsPerMetre = pixelsPerMetre;
            AnchorX = widthPx * 0.5;
            AnchorY = heightPx * 0.5;
            CentreOn(centreX, centreZ, true);
        }

        public MinimapFraming Framing { get; }

        public double WidthPx { get; }

        public double HeightPx { get; }

        public double PixelsPerMetre { get; }

        /// <summary>The world point at the panel's centre.</summary>
        public double CentreX { get; private set; }

        /// <summary>The world point at the panel's centre.</summary>
        public double CentreZ { get; private set; }

        /// <summary>Added to a map point to place it on the panel, px.</summary>
        public double OffsetX { get; private set; }

        /// <summary>Added to a map point to place it on the panel, px.</summary>
        public double OffsetY { get; private set; }

        /// <summary>
        /// The map's turn on the panel, radians counter-clockwise (0 north up): a panel point is the map point turned by this
        /// about the map's origin, plus the offset. Only the heading-up framing turns.
        /// </summary>
        public double Rotation { get; private set; }

        /// <summary>Where the rider sits on the panel in the heading-up framing (its centre otherwise), px.</summary>
        public double AnchorX { get; private set; }

        /// <summary>Where the rider sits on the panel in the heading-up framing (its centre otherwise), px.</summary>
        public double AnchorY { get; private set; }

        /// <summary>True when the route is shown in full: not on a road network, and no longer than <see cref="FullMaxM"/>.</summary>
        public static bool ShowsInFull(RouteTrack track, bool onNetwork)
        {
            if (track == null)
            {
                throw new ArgumentNullException(nameof(track));
            }

            return !onNetwork && track.LengthM <= FullMaxM;
        }

        /// <summary>The projection for a ride on <paramref name="track"/>: in full, or a window to be centred on the rider.</summary>
        public static MinimapProjection For(RouteTrack track, bool onNetwork, double widthPx, double heightPx, double marginPx)
        {
            if (track == null)
            {
                throw new ArgumentNullException(nameof(track));
            }

            if (widthPx <= 0.0 || heightPx <= 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(widthPx), "the panel needs a size");
            }

            if (!ShowsInFull(track, onNetwork))
            {
                RouteSample first = track.GetSample(0);
                return new MinimapProjection(MinimapFraming.Window, widthPx, heightPx, widthPx / WindowM, first.X, first.Z);
            }

            return Whole(track, widthPx, heightPx, marginPx);
        }

        /// <summary>
        /// The whole of <paramref name="track"/> on the panel, inside the margin, whatever its length and on a network
        /// too (Home's route preview).
        /// </summary>
        public static MinimapProjection Whole(RouteTrack track, double widthPx, double heightPx, double marginPx)
        {
            if (track == null)
            {
                throw new ArgumentNullException(nameof(track));
            }

            if (widthPx <= 0.0 || heightPx <= 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(widthPx), "the panel needs a size");
            }

            double minX = double.MaxValue;
            double maxX = double.MinValue;
            double minZ = double.MaxValue;
            double maxZ = double.MinValue;
            IReadOnlyList<RouteSample> samples = track.Samples;
            for (int i = 0; i < samples.Count; i++)
            {
                RouteSample s = samples[i];
                minX = Math.Min(minX, s.X);
                maxX = Math.Max(maxX, s.X);
                minZ = Math.Min(minZ, s.Z);
                maxZ = Math.Max(maxZ, s.Z);
            }

            double spanX = Math.Max(1.0, maxX - minX);
            double spanZ = Math.Max(1.0, maxZ - minZ);
            double usableW = Math.Max(1.0, widthPx - (2.0 * marginPx));
            double usableH = Math.Max(1.0, heightPx - (2.0 * marginPx));
            double scale = Math.Min(usableW / spanX, usableH / spanZ);
            return new MinimapProjection(MinimapFraming.Full, widthPx, heightPx, scale, (minX + maxX) * 0.5, (minZ + maxZ) * 0.5);
        }

        /// <summary>
        /// The heading-up framing for a panel of <paramref name="widthPx"/> x <paramref name="heightPx"/>: the rider at the
        /// middle across and <see cref="BehindM"/> up from the bottom, <see cref="AheadM"/> from there to the top.
        /// </summary>
        public static MinimapProjection Ahead(double widthPx, double heightPx)
        {
            if (widthPx <= 0.0 || heightPx <= 0.0)
            {
                throw new ArgumentOutOfRangeException(nameof(widthPx), "the panel needs a size");
            }

            var projection = new MinimapProjection(MinimapFraming.Ahead, widthPx, heightPx, heightPx / (AheadM + BehindM), 0.0, 0.0);
            projection.AnchorY = heightPx * BehindM / (AheadM + BehindM);
            projection.Follow(0.0, 0.0, 0.0);
            return projection;
        }

        /// <summary>
        /// The heading the heading-up map turns to at <paramref name="s"/>: the direction of the chord from
        /// <see cref="HeadingBackM"/> behind to <see cref="HeadingAheadM"/> ahead along the road (clipped to its ends), so
        /// the map follows bends rather than every kink. Radians clockwise from north, like <see cref="RouteTrack.HeadingAt"/>.
        /// </summary>
        public static double ViewHeading(RouteTrack track, double s)
        {
            if (track == null)
            {
                throw new ArgumentNullException(nameof(track));
            }

            double back = Math.Max(track.FirstS, s - HeadingBackM);
            double ahead = Math.Min(track.LastS, s + HeadingAheadM);
            track.LaneToWorld(back, 0.0, out double x0, out _, out double z0);
            track.LaneToWorld(ahead, 0.0, out double x1, out _, out double z1);
            double dx = x1 - x0;
            double dz = z1 - z0;
            if ((dx * dx) + (dz * dz) < 1.0)
            {
                return track.HeadingAt(s);
            }

            double heading = Math.Atan2(dx, dz);
            return heading < 0.0 ? heading + (2.0 * Math.PI) : heading;
        }

        /// <summary>Centres a window on the rider; a full map stays put.</summary>
        public void Follow(double x, double z)
        {
            CentreOn(x, z, false);
        }

        /// <summary>
        /// Puts the rider at the anchor and turns the map so <paramref name="headingRad"/> (clockwise from north) points up,
        /// in the heading-up framing; the other framings ignore the heading.
        /// </summary>
        public void Follow(double x, double z, double headingRad)
        {
            if (Framing != MinimapFraming.Ahead)
            {
                CentreOn(x, z, false);
                return;
            }

            Rotation = headingRad;
            double cos = Math.Cos(headingRad);
            double sin = Math.Sin(headingRad);
            double mx = x * PixelsPerMetre;
            double my = z * PixelsPerMetre;
            CentreX = x;
            CentreZ = z;
            OffsetX = AnchorX - ((cos * mx) - (sin * my));
            OffsetY = AnchorY - ((sin * mx) + (cos * my));
        }

        /// <summary>A world point in map coordinates (independent of the centre), px.</summary>
        public void ToMap(double x, double z, out double mapX, out double mapY)
        {
            mapX = x * PixelsPerMetre;
            mapY = z * PixelsPerMetre;
        }

        /// <summary>A world point on the panel, px from its bottom-left corner.</summary>
        public void ToPanel(double x, double z, out double panelX, out double panelY)
        {
            double mx = x * PixelsPerMetre;
            double my = z * PixelsPerMetre;
            if (Rotation == 0.0)
            {
                panelX = mx + OffsetX;
                panelY = my + OffsetY;
                return;
            }

            double cos = Math.Cos(Rotation);
            double sin = Math.Sin(Rotation);
            panelX = (cos * mx) - (sin * my) + OffsetX;
            panelY = (sin * mx) + (cos * my) + OffsetY;
        }

        /// <summary>True when a panel point lies inside the panel, grown by <paramref name="slackPx"/> on each side.</summary>
        public bool OnPanel(double panelX, double panelY, double slackPx)
        {
            return panelX >= -slackPx && panelX <= WidthPx + slackPx && panelY >= -slackPx && panelY <= HeightPx + slackPx;
        }

        /// <summary>
        /// The scale bar: 1 km (1 mi in imperial) when it fits in <paramref name="maxPx"/>, otherwise the largest round
        /// distance that does (500 m, 200 m ... or 0.5 mi, 0.25 mi ...); when 1 km is shorter than a quarter of
        /// <paramref name="maxPx"/>, the longest round distance that fits.
        /// </summary>
        public MinimapScale ScaleBar(double maxPx, bool imperial)
        {
            double[] steps = imperial ? MileSteps : MetricSteps;
            double unit = imperial ? MetresPerMile : 1000.0;
            double oneUnitPx = unit * PixelsPerMetre;
            double chosen = steps[0];
            if (oneUnitPx <= maxPx && oneUnitPx >= maxPx * 0.25)
            {
                chosen = 1.0 * (imperial ? 1.0 : 1000.0);
            }
            else
            {
                foreach (double step in steps)
                {
                    double metres = imperial ? step * MetresPerMile : step;
                    if (metres * PixelsPerMetre <= maxPx)
                    {
                        chosen = step;
                    }
                }
            }

            double chosenMetres = imperial ? chosen * MetresPerMile : chosen;
            return new MinimapScale(chosenMetres, chosenMetres * PixelsPerMetre, imperial ? chosen : chosen / 1000.0, imperial);
        }

        /// <summary>
        /// Thins a polyline to the points a line drawn at this scale needs (Douglas-Peucker): every point dropped lies within
        /// <paramref name="tolerancePx"/> of the kept line. Appends the kept indices to <paramref name="keep"/> in order,
        /// the first and last always among them.
        /// </summary>
        public void Thin(IReadOnlyList<double> x, IReadOnlyList<double> z, double tolerancePx, List<int> keep)
        {
            Simplify(x, z, tolerancePx / PixelsPerMetre, keep);
        }

        /// <summary>
        /// Douglas-Peucker on a polyline in world metres: appends the kept indices to <paramref name="keep"/> in order, the first
        /// and last always among them, every dropped point within <paramref name="toleranceM"/> of the kept line.
        /// </summary>
        public static void Simplify(IReadOnlyList<double> x, IReadOnlyList<double> z, double toleranceM, List<int> keep)
        {
            if (x == null || z == null || keep == null)
            {
                throw new ArgumentNullException(x == null ? nameof(x) : z == null ? nameof(z) : nameof(keep));
            }

            if (x.Count != z.Count)
            {
                throw new ArgumentException("x and z differ in length", nameof(z));
            }

            int count = x.Count;
            if (count == 0)
            {
                return;
            }

            if (count < 3)
            {
                for (int i = 0; i < count; i++)
                {
                    keep.Add(i);
                }

                return;
            }

            var kept = new bool[count];
            kept[0] = true;
            kept[count - 1] = true;
            var stack = new Stack<(int First, int Last)>();
            stack.Push((0, count - 1));
            double tolerance2 = toleranceM * toleranceM;
            while (stack.Count > 0)
            {
                (int first, int last) = stack.Pop();
                if (last - first < 2)
                {
                    continue;
                }

                double worst = -1.0;
                int worstIndex = -1;
                for (int i = first + 1; i < last; i++)
                {
                    double d = Distance2ToSegment(x[i], z[i], x[first], z[first], x[last], z[last]);
                    if (d > worst)
                    {
                        worst = d;
                        worstIndex = i;
                    }
                }

                if (worst > tolerance2)
                {
                    kept[worstIndex] = true;
                    stack.Push((first, worstIndex));
                    stack.Push((worstIndex, last));
                }
            }

            for (int i = 0; i < count; i++)
            {
                if (kept[i])
                {
                    keep.Add(i);
                }
            }
        }

        /// <summary>The squared distance from a point to a segment, m².</summary>
        public static double Distance2ToSegment(double px, double pz, double ax, double az, double bx, double bz)
        {
            double dx = bx - ax;
            double dz = bz - az;
            double length2 = (dx * dx) + (dz * dz);
            double t = length2 > 0.0 ? (((px - ax) * dx) + ((pz - az) * dz)) / length2 : 0.0;
            t = Math.Max(0.0, Math.Min(1.0, t));
            double cx = ax + (t * dx) - px;
            double cz = az + (t * dz) - pz;
            return (cx * cx) + (cz * cz);
        }

        private void CentreOn(double x, double z, bool always)
        {
            if (!always && Framing == MinimapFraming.Full)
            {
                return;
            }

            CentreX = x;
            CentreZ = z;
            OffsetX = (WidthPx * 0.5) - (x * PixelsPerMetre);
            OffsetY = (HeightPx * 0.5) - (z * PixelsPerMetre);
        }
    }
}
