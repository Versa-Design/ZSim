#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ZSim.Core.Routes
{
    public enum RouteIssueSeverity
    {
        /// <summary>The route is usable but something looks wrong.</summary>
        Warning = 0,

        /// <summary>The route breaks a rule the ride engine relies on.</summary>
        Error = 1,
    }

    /// <summary>The stable codes of <see cref="RouteIssue.Code"/>; tests and tools match on these, not on the message text.</summary>
    public static class RouteIssueCodes
    {
        public const string IdEmpty = "id.empty";
        public const string NameEmpty = "name.empty";
        public const string WorldEmpty = "world.empty";
        public const string VersionInvalid = "version.invalid";
        public const string SampleNotFinite = "sample.not_finite";
        public const string FirstDistanceNotZero = "s.first_not_zero";
        public const string DistanceNotMonotonic = "s.not_monotonic";
        public const string SpacingTooLarge = "s.spacing_too_large";
        public const string DistanceInconsistentWithGeometry = "s.inconsistent_with_geometry";
        public const string GradeOutOfRange = "grade.out_of_range";
        public const string WidthInvalid = "width.invalid";
        public const string LaneCountInvalid = "lanes.invalid";
        public const string BankOutOfRange = "bank.out_of_range";
        public const string LengthMismatch = "length.mismatch";
        public const string AscentMismatch = "ascent.mismatch";
        public const string SegmentIdEmpty = "segment.id_empty";
        public const string SegmentIdDuplicate = "segment.id_duplicate";
        public const string SegmentNameEmpty = "segment.name_empty";
        public const string SegmentInverted = "segment.inverted";
        public const string SegmentBounds = "segment.bounds";
        public const string SegmentOverlap = "segment.overlap";
        public const string SegmentMultipleLaps = "segment.lap_multiple";
        public const string JunctionBounds = "junction.bounds";
        public const string JunctionNoBranches = "junction.no_branches";
        public const string JunctionBranchInvalid = "junction.branch_invalid";
        public const string JunctionDefaultUnknown = "junction.default_unknown";
        public const string JunctionTooClose = "junction.too_close";
        public const string SpawnBounds = "spawn.bounds";
        public const string SpawnDuplicate = "spawn.duplicate";
        public const string CameraBounds = "camera.bounds";
        public const string CameraTypeEmpty = "camera.type_empty";
        public const string DefaultsTimeInvalid = "defaults.time_invalid";
        public const string DefaultsWeatherEmpty = "defaults.weather_empty";
    }

    public sealed class RouteIssue
    {
        public RouteIssue(RouteIssueSeverity severity, string code, string message)
        {
            Severity = severity;
            Code = code ?? throw new ArgumentNullException(nameof(code));
            Message = message ?? throw new ArgumentNullException(nameof(message));
        }

        public RouteIssueSeverity Severity { get; }

        /// <summary>One of <see cref="RouteIssueCodes"/>.</summary>
        public string Code { get; }

        public string Message { get; }

        public override string ToString()
        {
            return Severity + " " + Code + ": " + Message;
        }
    }

    /// <summary>All the findings of <see cref="RouteValidator.Validate"/>.</summary>
    public sealed class RouteValidationResult
    {
        internal RouteValidationResult(IReadOnlyList<RouteIssue> issues)
        {
            Issues = issues;
        }

        public IReadOnlyList<RouteIssue> Issues { get; }

        /// <summary>True when there is no error (warnings do not count).</summary>
        public bool IsValid
        {
            get { return !Issues.Any(i => i.Severity == RouteIssueSeverity.Error); }
        }

        public IEnumerable<RouteIssue> Errors
        {
            get { return Issues.Where(i => i.Severity == RouteIssueSeverity.Error); }
        }

        public IEnumerable<RouteIssue> Warnings
        {
            get { return Issues.Where(i => i.Severity == RouteIssueSeverity.Warning); }
        }

        /// <summary>True when any issue (error or warning) carries <paramref name="code"/>.</summary>
        public bool Has(string code)
        {
            return Issues.Any(i => i.Code == code);
        }

        /// <summary>The errors as one line each, at most <paramref name="maxIssues"/> of them, for exception messages and logs.</summary>
        public string DescribeErrors(int maxIssues = 8)
        {
            var text = new StringBuilder();
            int shown = 0;
            int total = 0;
            foreach (RouteIssue issue in Errors)
            {
                total++;
                if (shown >= maxIssues)
                {
                    continue;
                }

                if (shown > 0)
                {
                    text.Append("; ");
                }

                text.Append(issue.Message);
                shown++;
            }

            if (total > shown)
            {
                text.Append("; and ").Append(total - shown).Append(" more");
            }

            return text.ToString();
        }
    }

    /// <summary>
    /// Checks a <see cref="RouteTrack"/> against the rules: samples at most 5 m apart with a
    /// strictly increasing <c>s</c> starting at 0, grade within +-20 %, segments and junctions inside the route,
    /// and so on. It reports every problem it finds instead of stopping at the first one.
    /// </summary>
    public static class RouteValidator
    {
        /// <summary>How many occurrences of one issue code are listed individually before the rest are only counted.</summary>
        private const int MaxIssuesPerCode = 8;

        private const double Epsilon = 1e-9;

        public static RouteValidationResult Validate(RouteTrack route)
        {
            if (route == null)
            {
                throw new ArgumentNullException(nameof(route));
            }

            var issues = new IssueList();
            ValidateHeader(route, issues);
            ValidateSamples(route, issues);
            ValidateSegments(route, issues);
            ValidateJunctions(route, issues);
            ValidateSpawnsAndCameras(route, issues);
            ValidateDefaults(route, issues);
            return new RouteValidationResult(issues.ToList());
        }

        private static void ValidateHeader(RouteTrack route, IssueList issues)
        {
            if (string.IsNullOrWhiteSpace(route.Id))
            {
                issues.Error(RouteIssueCodes.IdEmpty, "The route has no id.");
            }

            if (string.IsNullOrWhiteSpace(route.Name))
            {
                issues.Warning(RouteIssueCodes.NameEmpty, "The route has no name.");
            }

            if (string.IsNullOrWhiteSpace(route.World))
            {
                issues.Warning(RouteIssueCodes.WorldEmpty, "The route names no world.");
            }

            if (route.Version < 1)
            {
                issues.Error(RouteIssueCodes.VersionInvalid, "The route version must be 1 or more, not " + route.Version + ".");
            }
        }

        private static void ValidateSamples(RouteTrack route, IssueList issues)
        {
            IReadOnlyList<RouteSample> samples = route.Samples;
            RouteSample first = samples[0];
            if (Math.Abs(first.S) > 1e-3)
            {
                issues.Error(RouteIssueCodes.FirstDistanceNotZero, "The first sample must be at s = 0, not " + F(first.S) + ".");
            }

            for (int i = 0; i < samples.Count; i++)
            {
                RouteSample sample = samples[i];
                if (!IsFinite(sample.S) || !IsFinite(sample.X) || !IsFinite(sample.Y) || !IsFinite(sample.Z)
                    || !IsFinite(sample.GradePercent) || !IsFinite(sample.WidthM) || !IsFinite(sample.BankDeg))
                {
                    issues.Error(RouteIssueCodes.SampleNotFinite, "Sample " + i + " has a value that is not a finite number.");
                    continue;
                }

                if (Math.Abs(sample.GradePercent) > RouteTrack.MaxGradePercent + Epsilon)
                {
                    issues.Error(
                        RouteIssueCodes.GradeOutOfRange,
                        "Sample " + i + " (s = " + F(sample.S) + ") has grade " + F(sample.GradePercent) + " %, beyond +-"
                        + F(RouteTrack.MaxGradePercent) + " %.");
                }

                if (sample.WidthM <= 0.0)
                {
                    issues.Error(RouteIssueCodes.WidthInvalid, "Sample " + i + " has road width " + F(sample.WidthM) + " m; it must be positive.");
                }
                else if (sample.WidthM > 30.0)
                {
                    issues.Warning(RouteIssueCodes.WidthInvalid, "Sample " + i + " has road width " + F(sample.WidthM) + " m, which looks wrong.");
                }

                if (sample.LaneCount < 1)
                {
                    issues.Error(RouteIssueCodes.LaneCountInvalid, "Sample " + i + " has " + sample.LaneCount + " lanes; at least 1 is required.");
                }
                else if (sample.LaneCount > 8)
                {
                    issues.Warning(RouteIssueCodes.LaneCountInvalid, "Sample " + i + " has " + sample.LaneCount + " lanes, which looks wrong.");
                }

                if (Math.Abs(sample.BankDeg) > 60.0)
                {
                    issues.Error(RouteIssueCodes.BankOutOfRange, "Sample " + i + " is banked " + F(sample.BankDeg) + " degrees, beyond +-60.");
                }

                if (i == 0)
                {
                    continue;
                }

                RouteSample previous = samples[i - 1];
                double step = sample.S - previous.S;
                if (!(step > 0.0))
                {
                    issues.Error(
                        RouteIssueCodes.DistanceNotMonotonic,
                        "Distance must increase from sample " + (i - 1) + " (s = " + F(previous.S) + ") to sample " + i + " (s = " + F(sample.S) + ").");
                    continue;
                }

                if (step > RouteTrack.MaxSampleSpacingM + 0.01)
                {
                    issues.Error(
                        RouteIssueCodes.SpacingTooLarge,
                        "Samples " + (i - 1) + " and " + i + " are " + F(step) + " m apart; the limit is " + F(RouteTrack.MaxSampleSpacingM) + " m.");
                }

                double dx = sample.X - previous.X;
                double dy = sample.Y - previous.Y;
                double dz = sample.Z - previous.Z;
                double chord = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
                if (Math.Abs(step - chord) > Math.Max(0.05, 0.03 * step))
                {
                    issues.Warning(
                        RouteIssueCodes.DistanceInconsistentWithGeometry,
                        "Samples " + (i - 1) + " and " + i + ": s advances " + F(step) + " m but the positions are " + F(chord) + " m apart.");
                }
            }

            double lastS = samples[samples.Count - 1].S;
            if (Math.Abs(route.LengthM - lastS) > Math.Max(1.0, 0.001 * lastS))
            {
                issues.Error(
                    RouteIssueCodes.LengthMismatch,
                    "The declared length " + F(route.LengthM) + " m differs from the last sample's s = " + F(lastS) + " m.");
            }

            double ascent = RouteTrack.ComputeAscentM(samples);
            if (Math.Abs(route.AscentM - ascent) > Math.Max(3.0, 0.05 * ascent))
            {
                issues.Warning(
                    RouteIssueCodes.AscentMismatch,
                    "The declared ascent " + F(route.AscentM) + " m differs from the " + F(ascent) + " m the samples add up to.");
            }
        }

        private static void ValidateSegments(RouteTrack route, IssueList issues)
        {
            double first = route.FirstS;
            double last = route.LastS;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            int laps = 0;
            for (int i = 0; i < route.Segments.Count; i++)
            {
                RouteSegment segment = route.Segments[i];
                string label = "Segment '" + segment.Id + "'";
                if (string.IsNullOrWhiteSpace(segment.Id))
                {
                    issues.Error(RouteIssueCodes.SegmentIdEmpty, "Segment " + i + " has no id.");
                }
                else if (!ids.Add(segment.Id))
                {
                    issues.Error(RouteIssueCodes.SegmentIdDuplicate, label + " appears more than once.");
                }

                if (string.IsNullOrWhiteSpace(segment.Name))
                {
                    issues.Warning(RouteIssueCodes.SegmentNameEmpty, label + " has no name.");
                }

                if (!IsFinite(segment.StartS) || !IsFinite(segment.EndS) || segment.EndS <= segment.StartS)
                {
                    issues.Error(
                        RouteIssueCodes.SegmentInverted,
                        label + " must end after it starts (startS = " + F(segment.StartS) + ", endS = " + F(segment.EndS) + ").");
                }
                else if (segment.StartS < first - 1e-6 || segment.EndS > last + 1e-6)
                {
                    issues.Error(
                        RouteIssueCodes.SegmentBounds,
                        label + " (" + F(segment.StartS) + " to " + F(segment.EndS) + " m) lies outside the route (" + F(first) + " to " + F(last) + " m).");
                }

                if (segment.Type == SegmentType.Lap)
                {
                    laps++;
                    if (laps == 2)
                    {
                        issues.Error(RouteIssueCodes.SegmentMultipleLaps, "A route can have only one lap segment.");
                    }
                }

                for (int j = 0; j < i; j++)
                {
                    RouteSegment other = route.Segments[j];
                    if (other.Type == segment.Type && other.Type != SegmentType.Lap && segment.StartS < other.EndS && other.StartS < segment.EndS)
                    {
                        issues.Warning(RouteIssueCodes.SegmentOverlap, label + " overlaps '" + other.Id + "', both are of type " + SegmentTypeIds.ToId(segment.Type) + ".");
                    }
                }
            }
        }

        private static void ValidateJunctions(RouteTrack route, IssueList issues)
        {
            double first = route.FirstS;
            double last = route.LastS;
            for (int i = 0; i < route.Junctions.Count; i++)
            {
                RouteJunction junction = route.Junctions[i];
                string label = "Junction at s = " + F(junction.S);
                if (!IsFinite(junction.S) || junction.S < first || junction.S > last)
                {
                    issues.Error(RouteIssueCodes.JunctionBounds, label + " lies outside the route (" + F(first) + " to " + F(last) + " m).");
                }

                if (junction.Branches.Count == 0)
                {
                    issues.Error(RouteIssueCodes.JunctionNoBranches, label + " has no branches.");
                }

                bool defaultIsKnown = string.Equals(junction.Default, RouteJunction.ContinueId, StringComparison.OrdinalIgnoreCase);
                for (int b = 0; b < junction.Branches.Count; b++)
                {
                    RouteBranch branch = junction.Branches[b];
                    if (string.IsNullOrWhiteSpace(branch.Route)
                        || string.Equals(branch.Route.Trim(), RouteJunction.ContinueId, StringComparison.OrdinalIgnoreCase))
                    {
                        issues.Error(RouteIssueCodes.JunctionBranchInvalid, label + ", branch " + b + ": the target route id '" + branch.Route + "' is not usable.");
                    }
                    else if (string.Equals(branch.Route, junction.Default, StringComparison.Ordinal))
                    {
                        defaultIsKnown = true;
                    }

                    if (branch.Lane < 0)
                    {
                        issues.Error(RouteIssueCodes.JunctionBranchInvalid, label + ", branch " + b + ": lane " + branch.Lane + " is negative.");
                    }

                    if (!IsFinite(branch.ToS) || branch.ToS < 0.0)
                    {
                        issues.Error(RouteIssueCodes.JunctionBranchInvalid, label + ", branch " + b + ": toS " + F(branch.ToS) + " is not a distance.");
                    }
                }

                if (!defaultIsKnown)
                {
                    issues.Error(
                        RouteIssueCodes.JunctionDefaultUnknown,
                        label + ": the default '" + junction.Default + "' is neither '" + RouteJunction.ContinueId + "' nor the route of a branch.");
                }

                if (i > 0 && junction.S - route.Junctions[i - 1].S < RouteJunction.PromptDistanceM)
                {
                    issues.Warning(
                        RouteIssueCodes.JunctionTooClose,
                        label + " is less than " + F(RouteJunction.PromptDistanceM) + " m after the previous junction, so their prompts overlap.");
                }
            }
        }

        private static void ValidateSpawnsAndCameras(RouteTrack route, IssueList issues)
        {
            double first = route.FirstS;
            double last = route.LastS;
            for (int i = 0; i < route.Spawns.Count; i++)
            {
                double spawn = route.Spawns[i];
                if (!IsFinite(spawn) || spawn < first || spawn > last)
                {
                    issues.Error(RouteIssueCodes.SpawnBounds, "Spawn point " + F(spawn) + " m lies outside the route (" + F(first) + " to " + F(last) + " m).");
                }

                if (i > 0 && spawn == route.Spawns[i - 1])
                {
                    issues.Warning(RouteIssueCodes.SpawnDuplicate, "Spawn point " + F(spawn) + " m is listed twice.");
                }
            }

            for (int i = 0; i < route.Cameras.Count; i++)
            {
                RouteCamera camera = route.Cameras[i];
                if (!IsFinite(camera.S) || camera.S < first || camera.S > last)
                {
                    issues.Error(RouteIssueCodes.CameraBounds, "Camera at s = " + F(camera.S) + " lies outside the route (" + F(first) + " to " + F(last) + " m).");
                }

                if (string.IsNullOrWhiteSpace(camera.Type))
                {
                    issues.Error(RouteIssueCodes.CameraTypeEmpty, "Camera at s = " + F(camera.S) + " has no type.");
                }
            }
        }

        private static void ValidateDefaults(RouteTrack route, IssueList issues)
        {
            if (route.Defaults.TimeOfDayMinutes < 0 || route.Defaults.TimeOfDayMinutes > (24 * 60) - 1)
            {
                issues.Error(RouteIssueCodes.DefaultsTimeInvalid, "The default time of day (" + route.Defaults.TimeOfDayMinutes + " minutes) is not between 00:00 and 23:59.");
            }

            if (string.IsNullOrWhiteSpace(route.Defaults.Weather))
            {
                issues.Error(RouteIssueCodes.DefaultsWeatherEmpty, "The default weather is empty.");
            }
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static string F(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        /// <summary>Collects issues and keeps the list short when one problem repeats over thousands of samples.</summary>
        private sealed class IssueList
        {
            private readonly List<RouteIssue> _issues = new List<RouteIssue>();
            private readonly Dictionary<string, Tally> _tallies = new Dictionary<string, Tally>(StringComparer.Ordinal);
            private readonly List<Tally> _order = new List<Tally>();

            public void Error(string code, string message)
            {
                Add(RouteIssueSeverity.Error, code, message);
            }

            public void Warning(string code, string message)
            {
                Add(RouteIssueSeverity.Warning, code, message);
            }

            public IReadOnlyList<RouteIssue> ToList()
            {
                var result = new List<RouteIssue>(_issues);
                foreach (Tally tally in _order)
                {
                    if (tally.Count > MaxIssuesPerCode)
                    {
                        result.Add(new RouteIssue(
                            tally.Severity,
                            tally.Code,
                            (tally.Count - MaxIssuesPerCode) + " more occurrences of " + tally.Code + " are not listed."));
                    }
                }

                return result;
            }

            private void Add(RouteIssueSeverity severity, string code, string message)
            {
                string key = severity + ":" + code;
                if (!_tallies.TryGetValue(key, out Tally? tally))
                {
                    tally = new Tally(severity, code);
                    _tallies.Add(key, tally);
                    _order.Add(tally);
                }

                tally.Count++;
                if (tally.Count <= MaxIssuesPerCode)
                {
                    _issues.Add(new RouteIssue(severity, code, message));
                }
            }

            private sealed class Tally
            {
                public Tally(RouteIssueSeverity severity, string code)
                {
                    Severity = severity;
                    Code = code;
                }

                public RouteIssueSeverity Severity { get; }

                public string Code { get; }

                public int Count { get; set; }
            }
        }
    }
}
