#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace ZSim.Core.Routes
{
    /// <summary>
    /// A route as the ride engine sees it: an immutable polyline of
    /// samples at most 5 m apart plus segments, junctions, spawn points, landmark cameras and ride defaults.
    /// Every query is allocation-free and clamps out-of-range distances to the ends of the route.
    /// </summary>
    /// <remarks>
    /// Conventions. World axes: x east, z north, y up, in metres. <c>s</c> is the distance along the road surface
    /// (3-D polyline length), so a rider moving at road speed v advances s by v dt. Grade is in percent, the unit
    /// of the physics model. Heading is clockwise from north in radians. Position is
    /// interpolated linearly between samples; heading is interpolated between the vertex tangents (the chord
    /// through the neighbouring samples) so it turns smoothly instead of stepping at every sample, and on a loop that
    /// closes exactly it is continuous across the finish line.
    /// The constructor checks only what the queries need to be safe (two or more samples); content rules such
    /// as monotonic <c>s</c>, grade limits and segment bounds are checked by <see cref="RouteValidator"/>.
    /// </remarks>
    public sealed class RouteTrack
    {
        /// <summary>Largest allowed distance between consecutive samples, in metres.</summary>
        public const double MaxSampleSpacingM = 5.0;

        /// <summary>Grade limit applied at import and enforced by validation, in percent.</summary>
        public const double MaxGradePercent = 20.0;

        /// <summary>Widest sideways offset NPCs use for lanes and overtakes, in metres each side.</summary>
        public const double MaxLateralOffsetM = 2.5;

        /// <summary>A route whose first and last sample are closer than this (and that is not tiny) is a closed loop.</summary>
        public const double ClosedLoopToleranceM = 5.0;

        /// <summary>A closed loop whose last sample lies within this distance of the first one is treated as one point: the heading is smooth across the finish line.</summary>
        private const double SeamToleranceM = 0.05;

        private const double TwoPi = 2.0 * Math.PI;

        private readonly RouteSample[] _samples;
        private readonly double[] _tangentX;
        private readonly double[] _tangentZ;
        private readonly RouteSegment[] _segments;
        private readonly RouteJunction[] _junctions;
        private readonly double[] _spawns;
        private readonly RouteCamera[] _cameras;
        private readonly RouteSegment? _lapSegment;

        /// <summary>
        /// Creates a route. <paramref name="lengthM"/> and <paramref name="ascentM"/> are the values route.json declares;
        /// when omitted they are derived from the samples. Segments, junctions, spawns and cameras are stored sorted by position.
        /// </summary>
        public RouteTrack(
            string id,
            string name,
            string world,
            int version,
            RouteDirection direction,
            IReadOnlyList<RouteSample> samples,
            double? lengthM = null,
            double? ascentM = null,
            IEnumerable<RouteSegment>? segments = null,
            IEnumerable<RouteJunction>? junctions = null,
            IEnumerable<double>? spawns = null,
            IEnumerable<RouteCamera>? cameras = null,
            RouteDefaults? defaults = null)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            World = world ?? throw new ArgumentNullException(nameof(world));
            Version = version;
            Direction = direction;
            if (samples == null)
            {
                throw new ArgumentNullException(nameof(samples));
            }

            if (samples.Count < 2)
            {
                throw new ArgumentException("A route needs at least two samples.", nameof(samples));
            }

            _samples = new RouteSample[samples.Count];
            for (int i = 0; i < _samples.Length; i++)
            {
                _samples[i] = samples[i];
            }

            Samples = Array.AsReadOnly(_samples);

            _segments = (segments ?? Enumerable.Empty<RouteSegment>()).OrderBy(s => s.StartS).ThenBy(s => s.EndS).ToArray();
            _junctions = (junctions ?? Enumerable.Empty<RouteJunction>()).OrderBy(j => j.S).ToArray();
            _spawns = (spawns ?? Enumerable.Empty<double>()).OrderBy(s => s).ToArray();
            _cameras = (cameras ?? Enumerable.Empty<RouteCamera>()).OrderBy(c => c.S).ToArray();
            Segments = Array.AsReadOnly(_segments);
            Junctions = Array.AsReadOnly(_junctions);
            Spawns = Array.AsReadOnly(_spawns);
            Cameras = Array.AsReadOnly(_cameras);
            Defaults = defaults ?? RouteDefaults.Standard;

            LengthM = lengthM ?? _samples[_samples.Length - 1].S;
            AscentM = ascentM ?? ComputeAscentM(_samples);

            _lapSegment = _segments.FirstOrDefault(s => s.Type == SegmentType.Lap);

            RouteSample first = _samples[0];
            RouteSample last = _samples[_samples.Length - 1];
            double dx = last.X - first.X;
            double dy = last.Y - first.Y;
            double dz = last.Z - first.Z;
            double gap = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
            IsClosedLoop = (last.S - first.S) >= 20.0 * ClosedLoopToleranceM && gap <= ClosedLoopToleranceM;

            _tangentX = new double[_samples.Length];
            _tangentZ = new double[_samples.Length];
            ComputeTangents(IsClosedLoop && _samples.Length >= 4 && gap < SeamToleranceM);
        }

        public string Id { get; }

        public string Name { get; }

        /// <summary>Id of the world the route lives in (for example "w1").</summary>
        public string World { get; }

        /// <summary>Data version of the route; bump it when the samples change so caches can be invalidated.</summary>
        public int Version { get; }

        public RouteDirection Direction { get; }

        /// <summary>The route length in metres as declared by the file (equal to the last sample's <c>s</c> unless the file says otherwise).</summary>
        public double LengthM { get; }

        /// <summary>Total climbing in metres as declared by the file (sum of the positive elevation steps unless the file says otherwise).</summary>
        public double AscentM { get; }

        public IReadOnlyList<RouteSample> Samples { get; }

        /// <summary>Segments sorted by start distance.</summary>
        public IReadOnlyList<RouteSegment> Segments { get; }

        /// <summary>Junctions sorted by distance.</summary>
        public IReadOnlyList<RouteJunction> Junctions { get; }

        /// <summary>Spawn points as route distances in metres, sorted.</summary>
        public IReadOnlyList<double> Spawns { get; }

        /// <summary>Landmark cameras sorted by distance.</summary>
        public IReadOnlyList<RouteCamera> Cameras { get; }

        public RouteDefaults Defaults { get; }

        public int SampleCount
        {
            get { return _samples.Length; }
        }

        /// <summary>Distance of the first sample (0 for a valid route).</summary>
        public double FirstS
        {
            get { return _samples[0].S; }
        }

        /// <summary>Distance of the last sample, the end of the queryable road.</summary>
        public double LastS
        {
            get { return _samples[_samples.Length - 1].S; }
        }

        /// <summary>True when the last sample is within <see cref="ClosedLoopToleranceM"/> of the first one.</summary>
        public bool IsClosedLoop { get; }

        /// <summary>The segment of type <see cref="SegmentType.Lap"/>, or null when the route declares none.</summary>
        public RouteSegment? LapSegment
        {
            get { return _lapSegment; }
        }

        /// <summary>Sum of the positive elevation steps between consecutive samples, in metres.</summary>
        public static double ComputeAscentM(IReadOnlyList<RouteSample> samples)
        {
            if (samples == null)
            {
                throw new ArgumentNullException(nameof(samples));
            }

            double ascent = 0.0;
            for (int i = 1; i < samples.Count; i++)
            {
                double step = samples[i].Y - samples[i - 1].Y;
                if (step > 0.0)
                {
                    ascent += step;
                }
            }

            return ascent;
        }

        // ---- distance <-> sample index -------------------------------------------------------------------------------

        /// <summary>
        /// Binary search: the index of the last sample whose distance is at or before <paramref name="s"/>,
        /// clamped to [0, SampleCount - 1].
        /// </summary>
        public int IndexAtDistance(double s)
        {
            if (double.IsNaN(s) || s <= _samples[0].S)
            {
                return 0;
            }

            int last = _samples.Length - 1;
            if (s >= _samples[last].S)
            {
                return last;
            }

            int lo = 0;
            int hi = last;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (_samples[mid].S <= s)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            return lo;
        }

        /// <summary>The index of the sample closest to <paramref name="s"/>.</summary>
        public int NearestIndexAtDistance(double s)
        {
            int lo = IndexAtDistance(s);
            if (lo >= _samples.Length - 1)
            {
                return _samples.Length - 1;
            }

            return (s - _samples[lo].S) <= (_samples[lo + 1].S - s) ? lo : lo + 1;
        }

        /// <summary>The distance of sample <paramref name="index"/> in metres.</summary>
        public double DistanceAtIndex(int index)
        {
            if (index < 0 || index >= _samples.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return _samples[index].S;
        }

        public RouteSample GetSample(int index)
        {
            if (index < 0 || index >= _samples.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            return _samples[index];
        }

        // ---- position, heading and road properties -------------------------------------------------------------------

        /// <summary>
        /// The pose of the road at route distance <paramref name="s"/>. <paramref name="lateralOffsetM"/> moves the
        /// point sideways, positive to the right of the direction of travel, clamped to the road
        /// (<see cref="LateralLimitAt"/>); the height follows the banking.
        /// </summary>
        public RoutePose PoseAt(double s, double lateralOffsetM = 0.0)
        {
            Locate(s, out int i, out double u, out double clampedS);
            RouteSample a = _samples[i];
            RouteSample b = _samples[i + 1];

            double x = a.X + (u * (b.X - a.X));
            double y = a.Y + (u * (b.Y - a.Y));
            double z = a.Z + (u * (b.Z - a.Z));
            double grade = a.GradePercent + (u * (b.GradePercent - a.GradePercent));
            double bank = a.BankDeg + (u * (b.BankDeg - a.BankDeg));
            double width = a.WidthM + (u * (b.WidthM - a.WidthM));

            Forward(i, u, out double forwardX, out double forwardZ);
            double heading = Math.Atan2(forwardX, forwardZ);
            if (heading < 0.0)
            {
                heading += TwoPi;
            }

            double limit = Math.Max(0.0, Math.Min(MaxLateralOffsetM, width * 0.5));
            double lateral = double.IsNaN(lateralOffsetM) ? 0.0 : Math.Max(-limit, Math.Min(limit, lateralOffsetM));
            if (lateral != 0.0)
            {
                // Right-hand normal of the horizontal heading (x east, z north); the right edge is the lower one when bank > 0.
                x += forwardZ * lateral;
                z -= forwardX * lateral;
                y -= lateral * Math.Tan(bank * Math.PI / 180.0);
            }

            RouteSample hold = (u >= 1.0 && i + 1 == _samples.Length - 1) ? b : a;
            return new RoutePose(clampedS, x, y, z, heading, forwardX, forwardZ, grade, bank, width, lateral, hold.Surface, hold.LaneCount);
        }

        /// <summary>World position of the road centre line at <paramref name="s"/>, offset sideways like <see cref="PoseAt"/>.</summary>
        public void LaneToWorld(double s, double lateralOffsetM, out double x, out double y, out double z)
        {
            RoutePose pose = PoseAt(s, lateralOffsetM);
            x = pose.X;
            y = pose.Y;
            z = pose.Z;
        }

        /// <summary>Heading at <paramref name="s"/> in radians in [0, 2 pi), clockwise from north.</summary>
        public double HeadingAt(double s)
        {
            Locate(s, out int i, out double u, out _);
            Forward(i, u, out double forwardX, out double forwardZ);
            double heading = Math.Atan2(forwardX, forwardZ);
            return heading < 0.0 ? heading + TwoPi : heading;
        }

        /// <summary>Elevation of the road at <paramref name="s"/> in metres.</summary>
        public double ElevationAt(double s)
        {
            Locate(s, out int i, out double u, out _);
            return _samples[i].Y + (u * (_samples[i + 1].Y - _samples[i].Y));
        }

        /// <summary>Grade at <paramref name="s"/> in percent, interpolated linearly between the two neighbouring samples.</summary>
        public double GradeAt(double s)
        {
            Locate(s, out int i, out double u, out _);
            return _samples[i].GradePercent + (u * (_samples[i + 1].GradePercent - _samples[i].GradePercent));
        }

        /// <summary>
        /// Grade averaged over a window of <paramref name="windowM"/> metres centred on <paramref name="s"/>, in percent
        /// (the window shrinks to what is left near the ends of the route). Used to steady the HUD figure and the
        /// grade sent to the trainer.
        /// </summary>
        public double SmoothedGradeAt(double s, double windowM)
        {
            if (double.IsNaN(windowM) || windowM <= 0.0)
            {
                return GradeAt(s);
            }

            double half = windowM * 0.5;
            return AverageGradeBetween(s - half, s + half);
        }

        /// <summary>The average of the grade over [<paramref name="fromS"/>, <paramref name="toS"/>] in percent, weighted by distance.</summary>
        public double AverageGradeBetween(double fromS, double toS)
        {
            if (double.IsNaN(fromS))
            {
                fromS = 0.0;
            }

            if (double.IsNaN(toS))
            {
                toS = 0.0;
            }

            if (toS < fromS)
            {
                double swap = fromS;
                fromS = toS;
                toS = swap;
            }

            double first = _samples[0].S;
            double end = _samples[_samples.Length - 1].S;
            double a = Math.Max(first, Math.Min(end, fromS));
            double b = Math.Max(first, Math.Min(end, toS));
            if (b - a < 1e-9)
            {
                return GradeAt(a);
            }

            Locate(a, out int i, out double u, out _);
            double current = a;
            double gradeCurrent = _samples[i].GradePercent + (u * (_samples[i + 1].GradePercent - _samples[i].GradePercent));
            double integral = 0.0;
            while (current < b)
            {
                double segmentEnd = _samples[i + 1].S;
                double next = Math.Max(current, Math.Min(segmentEnd, b));
                double span = segmentEnd - _samples[i].S;
                double gradeNext = next >= segmentEnd || span <= 0.0
                    ? _samples[i + 1].GradePercent
                    : _samples[i].GradePercent + (((next - _samples[i].S) / span) * (_samples[i + 1].GradePercent - _samples[i].GradePercent));
                integral += 0.5 * (gradeCurrent + gradeNext) * (next - current);
                current = next;
                gradeCurrent = gradeNext;
                if (next >= segmentEnd)
                {
                    i++;
                    if (i >= _samples.Length - 1)
                    {
                        break;
                    }
                }
            }

            return integral / (b - a);
        }

        /// <summary>Surface from the sample at or before <paramref name="s"/> (it holds until the next sample).</summary>
        public RouteSurface SurfaceAt(double s)
        {
            return SampleAtOrBefore(s).Surface;
        }

        /// <summary>Lane count from the sample at or before <paramref name="s"/>.</summary>
        public int LaneCountAt(double s)
        {
            return SampleAtOrBefore(s).LaneCount;
        }

        public double WidthAt(double s)
        {
            Locate(s, out int i, out double u, out _);
            return _samples[i].WidthM + (u * (_samples[i + 1].WidthM - _samples[i].WidthM));
        }

        /// <summary>Banking at <paramref name="s"/> in degrees, positive when the right edge is lower.</summary>
        public double BankAt(double s)
        {
            Locate(s, out int i, out double u, out _);
            return _samples[i].BankDeg + (u * (_samples[i + 1].BankDeg - _samples[i].BankDeg));
        }

        // ---- lanes ---------------------------------------------------------------------------------------------------

        /// <summary>The largest sideways offset allowed at <paramref name="s"/>: 2.5 m, or half the road when it is narrower.</summary>
        public double LateralLimitAt(double s)
        {
            return Math.Max(0.0, Math.Min(MaxLateralOffsetM, WidthAt(s) * 0.5));
        }

        /// <summary>
        /// The sideways offset of the centre of lane <paramref name="lane"/> at <paramref name="s"/>, in metres, positive to the right.
        /// The lanes divide the usable band (<see cref="LateralLimitAt"/> each side of the centre line) equally and are
        /// numbered from the left, so lane 0 is the leftmost. The lane index is clamped to the lanes available there.
        /// </summary>
        public double LaneCentreOffsetM(double s, int lane)
        {
            int count = Math.Max(1, LaneCountAt(s));
            int index = Math.Max(0, Math.Min(count - 1, lane));
            double limit = LateralLimitAt(s);
            double laneWidth = (2.0 * limit) / count;
            return -limit + ((index + 0.5) * laneWidth);
        }

        // ---- segments and junctions ----------------------------------------------------------------------------------

        /// <summary>Finds the segment (of the given type, or any type when null) that contains <paramref name="s"/>.</summary>
        public bool TryGetSegmentAt(double s, SegmentType? type, [NotNullWhen(true)] out RouteSegment? segment)
        {
            for (int i = 0; i < _segments.Length; i++)
            {
                RouteSegment candidate = _segments[i];
                if (type.HasValue && candidate.Type != type.Value)
                {
                    continue;
                }

                if (candidate.Contains(s))
                {
                    segment = candidate;
                    return true;
                }
            }

            segment = null;
            return false;
        }

        /// <summary>
        /// Finds the next segment (of the given type, or any type when null) that starts after <paramref name="s"/> and the
        /// distance to its start. With <paramref name="wrapLap"/>, a rider inside the lap span who has passed the last
        /// segment of the lap is pointed at the first segment of the next lap.
        /// </summary>
        public bool TryGetNextSegment(
            double s,
            SegmentType? type,
            bool wrapLap,
            [NotNullWhen(true)] out RouteSegment? segment,
            out double distanceAheadM)
        {
            for (int i = 0; i < _segments.Length; i++)
            {
                RouteSegment candidate = _segments[i];
                if ((type.HasValue && candidate.Type != type.Value) || candidate.StartS <= s)
                {
                    continue;
                }

                segment = candidate;
                distanceAheadM = candidate.StartS - s;
                return true;
            }

            if (wrapLap && TryGetLapSpan(out double lapStart, out double lapEnd) && s >= lapStart && s <= lapEnd)
            {
                for (int i = 0; i < _segments.Length; i++)
                {
                    RouteSegment candidate = _segments[i];
                    if ((type.HasValue && candidate.Type != type.Value)
                        || candidate.StartS < lapStart
                        || candidate.StartS > s
                        || candidate.Type == SegmentType.Lap)
                    {
                        continue;
                    }

                    segment = candidate;
                    distanceAheadM = (lapEnd - s) + (candidate.StartS - lapStart);
                    return true;
                }
            }

            segment = null;
            distanceAheadM = 0.0;
            return false;
        }

        /// <summary>
        /// Finds the next junction after <paramref name="s"/> and the distance to it; <paramref name="wrapLap"/> continues
        /// into the next lap like <see cref="TryGetNextSegment"/>. A junction is ahead until the rider reaches its
        /// <see cref="RouteJunction.SwitchS"/>, where it is settled, and the distance is to that point.
        /// </summary>
        public bool TryGetNextJunction(double s, bool wrapLap, [NotNullWhen(true)] out RouteJunction? junction, out double distanceAheadM)
        {
            for (int i = 0; i < _junctions.Length; i++)
            {
                if (_junctions[i].SwitchS > s)
                {
                    junction = _junctions[i];
                    distanceAheadM = junction.SwitchS - s;
                    return true;
                }
            }

            if (wrapLap && TryGetLapSpan(out double lapStart, out double lapEnd) && s >= lapStart && s <= lapEnd)
            {
                for (int i = 0; i < _junctions.Length; i++)
                {
                    RouteJunction candidate = _junctions[i];
                    if (candidate.SwitchS >= lapStart && candidate.SwitchS <= s)
                    {
                        junction = candidate;
                        distanceAheadM = (lapEnd - s) + (candidate.SwitchS - lapStart);
                        return true;
                    }
                }
            }

            junction = null;
            distanceAheadM = 0.0;
            return false;
        }

        // ---- laps ----------------------------------------------------------------------------------------------------

        /// <summary>
        /// The span that repeats on a circuit: the lap segment, or the whole route when it is a closed loop without one.
        /// False for a point-to-point route.
        /// </summary>
        public bool TryGetLapSpan(out double startS, out double endS)
        {
            if (_lapSegment != null)
            {
                startS = _lapSegment.StartS;
                endS = _lapSegment.EndS;
                return endS > startS;
            }

            if (IsClosedLoop)
            {
                startS = _samples[0].S;
                endS = _samples[_samples.Length - 1].S;
                return true;
            }

            startS = 0.0;
            endS = 0.0;
            return false;
        }

        /// <summary>
        /// Maps the total distance ridden since the start of the ride to a position on the route: after the lead-in
        /// (everything before the lap span) the position wraps back to the lap start every lap. On a route without laps the
        /// position simply stops at the end.
        /// </summary>
        public RouteLapPosition LapAt(double distanceRiddenM)
        {
            if (double.IsNaN(distanceRiddenM) || distanceRiddenM < 0.0)
            {
                distanceRiddenM = 0.0;
            }

            double routeEnd = _samples[_samples.Length - 1].S;
            if (!TryGetLapSpan(out double lapStart, out double lapEnd))
            {
                double s = Math.Min(distanceRiddenM, routeEnd);
                return new RouteLapPosition(s, 0, s - _samples[0].S, routeEnd - _samples[0].S);
            }

            double lapLength = lapEnd - lapStart;
            if (distanceRiddenM < lapStart)
            {
                return new RouteLapPosition(distanceRiddenM, -1, 0.0, lapLength);
            }

            double into = distanceRiddenM - lapStart;
            double completed = Math.Floor(into / lapLength);
            double within = into - (completed * lapLength);
            if (within >= lapLength)
            {
                within -= lapLength;
                completed += 1.0;
            }

            if (within < 0.0)
            {
                within = 0.0;
            }

            int lap = completed >= int.MaxValue ? int.MaxValue : (int)completed;
            return new RouteLapPosition(lapStart + within, lap, within, lapLength);
        }

        // ---- internals -----------------------------------------------------------------------------------------------

        private RouteSample SampleAtOrBefore(double s)
        {
            return _samples[IndexAtDistance(s)];
        }

        /// <summary>Finds the sample pair containing s: index i (0 to n-2), fraction u in [0, 1] and the clamped distance.</summary>
        private void Locate(double s, out int index, out double fraction, out double clampedS)
        {
            int last = _samples.Length - 1;
            double first = _samples[0].S;
            double end = _samples[last].S;
            if (double.IsNaN(s) || s <= first)
            {
                index = 0;
                fraction = 0.0;
                clampedS = first;
                return;
            }

            if (s >= end)
            {
                index = last - 1;
                fraction = 1.0;
                clampedS = end;
                return;
            }

            int lo = 0;
            int hi = last;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                if (_samples[mid].S <= s)
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            index = lo;
            double span = _samples[hi].S - _samples[lo].S;
            fraction = span > 0.0 ? (s - _samples[lo].S) / span : 0.0;
            clampedS = s;
        }

        /// <summary>The unit horizontal direction at fraction u of the sample pair (i, i + 1): the vertex tangents blended and renormalised.</summary>
        private void Forward(int i, double u, out double forwardX, out double forwardZ)
        {
            double tx = ((1.0 - u) * _tangentX[i]) + (u * _tangentX[i + 1]);
            double tz = ((1.0 - u) * _tangentZ[i]) + (u * _tangentZ[i + 1]);
            double length = Math.Sqrt((tx * tx) + (tz * tz));
            if (length < 1e-9)
            {
                forwardX = _tangentX[i];
                forwardZ = _tangentZ[i];
                return;
            }

            forwardX = tx / length;
            forwardZ = tz / length;
        }

        /// <summary>
        /// Tangent at every sample: the horizontal chord through the neighbouring samples (one-sided at the ends, except on a loop that
        /// closes exactly, where the first and the last sample are one point and use the samples either side of it).
        /// Coincident neighbours inherit the nearest usable direction.
        /// </summary>
        private void ComputeTangents(bool seamless)
        {
            int n = _samples.Length;
            var valid = new bool[n];
            for (int i = 0; i < n; i++)
            {
                int a = i > 0 ? i - 1 : i;
                int b = i < n - 1 ? i + 1 : i;
                if (seamless && (i == 0 || i == n - 1))
                {
                    a = n - 2;
                    b = 1;
                }

                double dx = _samples[b].X - _samples[a].X;
                double dz = _samples[b].Z - _samples[a].Z;
                double length = Math.Sqrt((dx * dx) + (dz * dz));
                if (length > 1e-9)
                {
                    _tangentX[i] = dx / length;
                    _tangentZ[i] = dz / length;
                    valid[i] = true;
                }
            }

            int firstValid = Array.IndexOf(valid, true);
            if (firstValid < 0)
            {
                for (int i = 0; i < n; i++)
                {
                    _tangentX[i] = 0.0;
                    _tangentZ[i] = 1.0;
                }

                return;
            }

            for (int i = firstValid - 1; i >= 0; i--)
            {
                _tangentX[i] = _tangentX[i + 1];
                _tangentZ[i] = _tangentZ[i + 1];
            }

            for (int i = firstValid + 1; i < n; i++)
            {
                if (!valid[i])
                {
                    _tangentX[i] = _tangentX[i - 1];
                    _tangentZ[i] = _tangentZ[i - 1];
                }
            }
        }
    }
}
