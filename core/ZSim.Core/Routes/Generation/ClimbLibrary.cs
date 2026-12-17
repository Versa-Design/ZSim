#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace ZSim.Core.Routes.Generation
{
    /// <summary>One climb of the <see cref="ClimbLibrary"/>: a name, where its profile comes from, and the profile.</summary>
    public sealed class ClimbProfile
    {
        public ClimbProfile(string id, string name, string description, string source, bool isPlaceholder, int defaultSeed, ElevationProfile profile)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Description = description ?? throw new ArgumentNullException(nameof(description));
            Source = source ?? throw new ArgumentNullException(nameof(source));
            IsPlaceholder = isPlaceholder;
            DefaultSeed = defaultSeed;
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
        }

        public string Id { get; }

        public string Name { get; }

        public string Description { get; }

        /// <summary>Where the profile comes from, for the credits and for telling real data from stand-ins.</summary>
        public string Source { get; }

        /// <summary>True for synthetic stand-ins that must be replaced by profiles authored from public DEM data.</summary>
        public bool IsPlaceholder { get; }

        /// <summary>The seed that gives the climb its canonical road; any other seed gives another road over the same profile.</summary>
        public int DefaultSeed { get; }

        public ElevationProfile Profile { get; }
    }

    /// <summary>
    /// The built-in climb library. The aim is profiles authored from public DEM data
    /// (Alpe d'Huez, Tourmalet, Stelvio, Sa Calobra, Xorret de Cati, Mont Ventoux ...). That authoring has not been done:
    /// the three entries here are <b>placeholders</b>, invented grade sequences with the character of an alpine pass, a
    /// rolling col and a climb with a steep finish. They are named and flagged as synthetic so nobody mistakes them for the
    /// real climbs, and they exist so the generator, the route pipeline and the climb picker can be exercised.
    /// Profile approximations of famous climbs, written from published kilometre-by-kilometre figures, are in
    /// <see cref="Library.GrandTourRoutes"/>, part of the route library.
    /// </summary>
    public static class ClimbLibrary
    {
        private const string PlaceholderSource = "Synthetic approximation. Invented grade sequence, not DEM data and not a real climb.";

        private static readonly IReadOnlyList<ClimbProfile> Climbs = new[]
        {
            new ClimbProfile(
                "placeholder-steady-pass",
                "Placeholder: steady pass (synthetic)",
                "12 km at about 7.7 %, mostly 8 % to 9 % through the middle with an easier start and finish. Synthetic stand-in for a long alpine pass.",
                PlaceholderSource,
                true,
                101,
                ElevationProfile.FromGradeSteps(
                    700.0,
                    new[]
                    {
                        (1000.0, 6.0), (1000.0, 7.5), (1000.0, 8.5), (1000.0, 8.0), (1000.0, 8.4), (1000.0, 9.0),
                        (1000.0, 8.6), (1000.0, 8.2), (1000.0, 8.0), (1000.0, 7.8), (1000.0, 7.4), (1000.0, 5.5),
                    })),
            new ClimbProfile(
                "placeholder-rolling-col",
                "Placeholder: rolling col (synthetic)",
                "9 km at about 5 % with a flat shelf and a short descent in the middle. Synthetic stand-in for a varied mountain col.",
                PlaceholderSource,
                true,
                202,
                ElevationProfile.FromGradeSteps(
                    350.0,
                    new[]
                    {
                        (1000.0, 4.5), (1000.0, 7.0), (500.0, 3.0), (500.0, -2.5), (1000.0, 6.5),
                        (1000.0, 8.0), (1000.0, 7.5), (1000.0, 5.0), (1000.0, 6.0), (1000.0, 3.5),
                    })),
            new ClimbProfile(
                "placeholder-steep-finish",
                "Placeholder: steep finish (synthetic)",
                "6.5 km at about 7 %, gentle for the first 3 km and over 10 % in the last 1.5 km. Synthetic stand-in for a climb that bites at the top.",
                PlaceholderSource,
                true,
                303,
                ElevationProfile.FromGradeSteps(
                    120.0,
                    new[]
                    {
                        (1500.0, 3.0), (1500.0, 5.0), (1000.0, 7.0), (1000.0, 9.5), (1000.0, 11.0), (500.0, 12.5),
                    })),
        };

        /// <summary>All the climbs, in a fixed order.</summary>
        public static IReadOnlyList<ClimbProfile> All
        {
            get { return Climbs; }
        }

        public static bool TryGet(string id, [NotNullWhen(true)] out ClimbProfile? climb)
        {
            foreach (ClimbProfile candidate in Climbs)
            {
                if (string.Equals(candidate.Id, id, StringComparison.Ordinal))
                {
                    climb = candidate;
                    return true;
                }
            }

            climb = null;
            return false;
        }

        public static ClimbProfile Get(string id)
        {
            if (!TryGet(id, out ClimbProfile? climb))
            {
                throw new KeyNotFoundException("No climb with id '" + id + "' in the library.");
            }

            return climb;
        }

        /// <summary>Generates the route of a climb: its profile over a synthetic road, with one KOM segment covering the climb.</summary>
        /// <param name="climb">The climb to build.</param>
        /// <param name="seed">The road seed; the climb's own <see cref="ClimbProfile.DefaultSeed"/> when null.</param>
        public static RouteTrack BuildRoute(ClimbProfile climb, int? seed = null)
        {
            if (climb == null)
            {
                throw new ArgumentNullException(nameof(climb));
            }

            var options = new SyntheticPathOptions
            {
                Id = climb.Id,
                Name = climb.Name,
                World = "any-route",
                Seed = seed ?? climb.DefaultSeed,
                KomSegmentName = climb.Name,
            };
            return SyntheticPathGenerator.Generate(climb.Profile, options);
        }
    }
}
