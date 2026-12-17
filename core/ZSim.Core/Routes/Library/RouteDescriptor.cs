#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Routes.Library
{
    /// <summary>
    /// What the route picker shows about a route without loading it: name, shelf, scenery, length, climbing, difficulty,
    /// description, provenance and credits. <see cref="RouteLibrary"/> loads the <see cref="RouteTrack"/> on demand.
    /// </summary>
    public sealed class RouteDescriptor
    {
        public const int MinDifficulty = 1;
        public const int MaxDifficulty = 5;

        /// <summary>Longest route id (route.json: <c>^[a-z][a-z0-9_]{1,63}$</c>).</summary>
        public const int MaxIdLength = 64;

        public RouteDescriptor(
            string id,
            string name,
            RouteCategory category,
            RouteWorldTheme worldTheme,
            double lengthM,
            double ascentM,
            int difficulty,
            string description,
            RouteSourceKind source,
            string attribution,
            bool isLoop = false)
        {
            if (id == null)
            {
                throw new ArgumentNullException(nameof(id));
            }

            if (!IsValidId(id))
            {
                throw new ArgumentException(
                    "'" + id + "' is not a route id: lower-case letters, digits and underscores, starting with a letter, 2 to 64 characters.",
                    nameof(id));
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("A route needs a name.", nameof(name));
            }

            if (!(lengthM > 0.0) || double.IsInfinity(lengthM))
            {
                throw new ArgumentOutOfRangeException(nameof(lengthM), lengthM, "The length must be a positive number of metres.");
            }

            if (!(ascentM >= 0.0) || double.IsInfinity(ascentM))
            {
                throw new ArgumentOutOfRangeException(nameof(ascentM), ascentM, "The ascent must be zero or a positive number of metres.");
            }

            if (difficulty < MinDifficulty || difficulty > MaxDifficulty)
            {
                throw new ArgumentOutOfRangeException(nameof(difficulty), difficulty, "The difficulty runs from 1 to 5.");
            }

            Id = id;
            Name = name;
            Category = category;
            WorldTheme = worldTheme;
            LengthM = lengthM;
            AscentM = ascentM;
            Difficulty = difficulty;
            Description = description ?? throw new ArgumentNullException(nameof(description));
            Source = source;
            Attribution = attribution ?? throw new ArgumentNullException(nameof(attribution));
            IsLoop = isLoop;
        }

        /// <summary>The route id, which is also the id of the <see cref="RouteTrack"/> and the key for personal bests.</summary>
        public string Id { get; }

        public string Name { get; }

        public RouteCategory Category { get; }

        /// <summary>The scenery: city, mountain or coast.</summary>
        public RouteWorldTheme WorldTheme { get; }

        /// <summary>The length of one lap (of the whole route when it is not a loop), in metres.</summary>
        public double LengthM { get; }

        /// <summary>The climbing of one lap, in metres.</summary>
        public double AscentM { get; }

        /// <summary>1 (easy) to 5 (hardest).</summary>
        public int Difficulty { get; }

        public string Description { get; }

        public RouteSourceKind Source { get; }

        /// <summary>The credit line: where the route or its profile comes from, and for approximations that it is not the official route.</summary>
        public string Attribution { get; }

        /// <summary>True for a circuit that can be ridden lap after lap.</summary>
        public bool IsLoop { get; }

        /// <summary>True for an id route.json accepts: <c>^[a-z][a-z0-9_]{1,63}$</c>.</summary>
        public static bool IsValidId(string? id)
        {
            if (id == null || id.Length < 2 || id.Length > MaxIdLength || id[0] < 'a' || id[0] > 'z')
            {
                return false;
            }

            foreach (char c in id)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_'))
                {
                    return false;
                }
            }

            return true;
        }

        public override string ToString()
        {
            return Id + " (" + Category + ", " + (LengthM / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " km, "
                + AscentM.ToString("0", CultureInfo.InvariantCulture) + " m)";
        }
    }
}
