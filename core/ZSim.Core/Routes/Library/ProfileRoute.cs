#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Routes.Generation;

namespace ZSim.Core.Routes.Library
{
    /// <summary>
    /// The headline figures of a climb as commonly published (length, height gain, average and steepest gradient), or the
    /// reference figures of a finishing circuit. The profiles of <see cref="GrandTourRoutes"/> are checked against them.
    /// </summary>
    public sealed class PublishedClimbFigures
    {
        public PublishedClimbFigures(double lengthKm, double ascentM, double averageGradePercent, double maxGradePercent)
        {
            LengthKm = lengthKm;
            AscentM = ascentM;
            AverageGradePercent = averageGradePercent;
            MaxGradePercent = maxGradePercent;
        }

        /// <summary>Length of the climb, or of one lap of a circuit, in kilometres.</summary>
        public double LengthKm { get; }

        /// <summary>Height gain: summit minus start for a climb, the climbing of one lap for a circuit, in metres.</summary>
        public double AscentM { get; }

        /// <summary>Net rise over length in percent (0 for a circuit).</summary>
        public double AverageGradePercent { get; }

        /// <summary>The steepest gradient quoted, in percent (usually a short ramp, not a kilometre average).</summary>
        public double MaxGradePercent { get; }
    }

    /// <summary>
    /// A library route generated from an elevation profile: its descriptor, the profile, the generator settings (theme, seed,
    /// road), the segments placed on the profile and, for the Grand Tours set, the published figures the profile approximates.
    /// <see cref="Build"/> is deterministic: the same definition always gives the same <see cref="RouteTrack"/>.
    /// </summary>
    public sealed class ProfileRoute
    {
        private readonly SyntheticPathOptions _options;
        private readonly RouteSegment[] _segments;

        /// <summary>
        /// Creates the definition. The options are copied, and their id and name are replaced by the descriptor's.
        /// <paramref name="segments"/> are placed on the profile's distance axis (horizontal metres from the start, like the profile
        /// points); <see cref="Build"/> moves them onto the road distance. Loops get their lap segment from the generator.
        /// </summary>
        public ProfileRoute(
            RouteDescriptor descriptor,
            ElevationProfile profile,
            SyntheticPathOptions options,
            IEnumerable<RouteSegment>? segments = null,
            PublishedClimbFigures? published = null)
        {
            Descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            _options = options.Clone();
            _options.Id = descriptor.Id;
            _options.Name = descriptor.Name;
            _segments = segments == null ? Array.Empty<RouteSegment>() : new List<RouteSegment>(segments).ToArray();
            foreach (RouteSegment segment in _segments)
            {
                if (!(segment.StartS >= 0.0) || !(segment.EndS > segment.StartS) || segment.EndS > profile.LengthM + 1e-6)
                {
                    throw new ArgumentException(
                        "Segment '" + segment.Id + "' must lie on the profile (0 to " + profile.LengthM + " m) and end after it starts.",
                        nameof(segments));
                }
            }

            Published = published;
        }

        public RouteDescriptor Descriptor { get; }

        public ElevationProfile Profile { get; }

        /// <summary>The figures the profile approximates (Grand Tours set); null for authored routes.</summary>
        public PublishedClimbFigures? Published { get; }

        /// <summary>The seed of the synthetic road.</summary>
        public int Seed
        {
            get { return _options.Seed; }
        }

        /// <summary>The segments on the profile's distance axis, as given.</summary>
        public IReadOnlyList<RouteSegment> ProfileSegments
        {
            get { return _segments; }
        }

        /// <summary>Generates the route: the profile over its synthetic road, with the segments moved onto the road distance.</summary>
        public RouteTrack Build()
        {
            RouteTrack generated = SyntheticPathGenerator.Generate(Profile, _options.Clone());
            if (_segments.Length == 0)
            {
                return generated;
            }

            var segments = new List<RouteSegment>(generated.Segments);
            foreach (RouteSegment segment in _segments)
            {
                segments.Add(new RouteSegment(segment.Id, segment.Type, RoadDistance(generated, segment.StartS), RoadDistance(generated, segment.EndS), segment.Name));
            }

            return new RouteTrack(
                generated.Id,
                generated.Name,
                generated.World,
                generated.Version,
                generated.Direction,
                generated.Samples,
                generated.LengthM,
                generated.AscentM,
                segments,
                generated.Junctions,
                generated.Spawns,
                generated.Cameras,
                generated.Defaults);
        }

        /// <summary>
        /// The road distance of a profile distance. The generator puts the samples at equal steps of profile distance (sample i at
        /// i times the profile length over the number of steps), so the mapping is exact at the samples and linear between them.
        /// </summary>
        private double RoadDistance(RouteTrack route, double profileDistanceM)
        {
            int last = route.SampleCount - 1;
            double position = Math.Max(0.0, Math.Min(last, profileDistanceM * last / Profile.LengthM));
            int index = Math.Min(last - 1, (int)Math.Floor(position));
            double fraction = position - index;
            double s = route.GetSample(index).S + (fraction * (route.GetSample(index + 1).S - route.GetSample(index).S));
            return Math.Min(Math.Round(s, 2), route.LastS);
        }
    }
}
