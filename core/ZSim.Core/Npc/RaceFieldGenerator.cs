#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using ZSim.Core.Session;

namespace ZSim.Core.Npc
{
    /// <summary>
    /// Generates instant-race fields of 20-60 racers scaled to a reference FTP: each rider's FTP in W/kg
    /// is the reference times a factor drawn in its category's band, from a triangular distribution centred on the
    /// band (most riders near the middle, all inside it). Weight, height, W' and the personality scalars are drawn
    /// with plausible correlations (climbers lighter, sprinters with more W'); names, countries and kits are
    /// fictional. Deterministic: the same options give the same field.
    /// </summary>
    public static class RaceFieldGenerator
    {
        public const int MinRiders = 20;

        public const int MaxRiders = 60;

        public const double MinReferenceFtpWkg = 1.0;

        public const double MaxReferenceFtpWkg = 6.0;

        private const int NameAttempts = 32;

        /// <summary>
        /// The fixed W/kg band of a category: A 4.0 and
        /// above (drawn up to 5.0), B 3.2-4.0, C 2.5-3.2, D 2.0-2.5, E under 2.0 (drawn from 1.5).
        /// </summary>
        public static RaceCategoryBand WkgBandFor(RaceCategory category)
        {
            switch (category)
            {
                case RaceCategory.A:
                    return new RaceCategoryBand(4.0, 5.0);
                case RaceCategory.B:
                    return new RaceCategoryBand(3.2, 4.0);
                case RaceCategory.C:
                    return new RaceCategoryBand(2.5, 3.2);
                case RaceCategory.D:
                    return new RaceCategoryBand(2.0, 2.5);
                case RaceCategory.E:
                    return new RaceCategoryBand(1.5, 2.0);
                default:
                    throw new ArgumentOutOfRangeException(nameof(category), category, "Unknown race category.");
            }
        }

        /// <summary>The category whose fixed band holds a rider's FTP in W/kg (the one the Routes card suggests).</summary>
        public static RaceCategory CategoryFor(double ftpWkg)
        {
            if (ftpWkg >= 4.0)
            {
                return RaceCategory.A;
            }

            if (ftpWkg >= 3.2)
            {
                return RaceCategory.B;
            }

            if (ftpWkg >= 2.5)
            {
                return RaceCategory.C;
            }

            return ftpWkg >= 2.0 ? RaceCategory.D : RaceCategory.E;
        }

        /// <summary>FTP band of a category, as multiples of the reference FTP.</summary>
        public static RaceCategoryBand BandFor(RaceCategory category)
        {
            switch (category)
            {
                case RaceCategory.A:
                    return new RaceCategoryBand(1.10, 1.30);
                case RaceCategory.B:
                    return new RaceCategoryBand(1.00, 1.15);
                case RaceCategory.C:
                    return new RaceCategoryBand(0.90, 1.05);
                case RaceCategory.D:
                    return new RaceCategoryBand(0.80, 0.95);
                case RaceCategory.E:
                    return new RaceCategoryBand(0.65, 0.85);
                default:
                    throw new ArgumentOutOfRangeException(nameof(category), category, "Unknown race category.");
            }
        }

        public static IReadOnlyList<NpcPersonality> Generate(RaceFieldOptions options)
        {
            if (options is null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (options.RiderCount < MinRiders || options.RiderCount > MaxRiders)
            {
                throw new ArgumentOutOfRangeException(nameof(options), options.RiderCount, "A race field has " + MinRiders + " to " + MaxRiders + " riders.");
            }

            if (!(options.ReferenceFtpWkg >= MinReferenceFtpWkg && options.ReferenceFtpWkg <= MaxReferenceFtpWkg))
            {
                throw new ArgumentOutOfRangeException(nameof(options), options.ReferenceFtpWkg, "The reference FTP must be in [1, 6] W/kg.");
            }

            if (string.IsNullOrWhiteSpace(options.IdPrefix) || options.IdPrefix.IndexOf(',') >= 0)
            {
                throw new ArgumentException("The id prefix must be non-empty and contain no comma.", nameof(options));
            }

            RaceCategoryBand band = options.FixedBands ? WkgBandFor(options.Category) : BandFor(options.Category);
            double scale = options.FixedBands ? 1.0 : options.ReferenceFtpWkg;
            IRandomSource random = XorShiftRandom.ForStream(options.Seed, "race-field");
            var field = new List<NpcPersonality>(options.RiderCount);
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < options.RiderCount; i++)
            {
                double u = 0.5 * (random.NextDouble() + random.NextDouble());
                double factor = band.MinFactor + ((band.MaxFactor - band.MinFactor) * u);
                double ftpWkg = scale * factor;

                double climber = random.NextRange(0.1, 0.95);
                double sprinter = Clamp(1.0 - climber + random.NextGaussian(0.0, 0.2), 0.05, 0.95);
                double weight = Clamp(random.NextGaussian(70.0, 7.0) - (8.0 * (climber - 0.5)), 50.0, 95.0);
                double height = Clamp(175.0 + ((weight - 70.0) * 0.6) + random.NextGaussian(0.0, 4.0), 155.0, 200.0);
                double wPrime = Clamp(13.0 + (10.0 * sprinter) + random.NextGaussian(0.0, 2.0), 9.0, 30.0);
                var traits = new NpcTraits(
                    steadiness: random.NextRange(0.4, 0.9),
                    aggression: random.NextRange(0.1, 0.95),
                    draftSeeking: random.NextRange(0.55, 1.0),
                    climber: climber,
                    sprinter: sprinter,
                    sociability: random.NextRange(0.2, 0.8),
                    fatigueResistance: random.NextRange(0.3, 0.9));
                NpcBikeType bike = random.NextDouble() < 0.4 ? NpcBikeType.Aero : NpcBikeType.Road;

                string country = string.Empty;
                string name = string.Empty;
                for (int attempt = 0; attempt < NameAttempts; attempt++)
                {
                    NpcNames.Draw(random, out country, out name);
                    if (!names.Contains(name))
                    {
                        break;
                    }
                }

                if (!names.Add(name))
                {
                    name = name + " " + (i + 1).ToString(CultureInfo.InvariantCulture);
                    names.Add(name);
                }

                string kit = NpcNames.DrawKit(random);
                string id = options.IdPrefix + "_" + (i + 1).ToString("00", CultureInfo.InvariantCulture);
                field.Add(new NpcPersonality(id, name, country, kit, bike, ftpWkg, weight, height, wPrime, traits, NpcRole.Racer));
            }

            return field;
        }

        private static double Clamp(double value, double min, double max)
        {
            return value < min ? min : (value > max ? max : value);
        }
    }
}
