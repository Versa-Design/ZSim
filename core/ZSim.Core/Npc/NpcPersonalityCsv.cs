#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace ZSim.Core.Npc
{
    /// <summary>
    /// Line-based CSV form of <see cref="NpcPersonality"/> lists, for testdata and the NPC lab (the core has no JSON
    /// package; Unity reads the JSON form with Newtonsoft and builds the same objects).
    /// </summary>
    /// <remarks>
    /// One rider per line, comma separated, invariant culture numbers, no quoting: fields cannot contain commas.
    /// Blank lines and lines starting with '#' are ignored. The first other line is the header; columns are matched
    /// by name (case-insensitive) in any order:
    /// <c>id, name, country, kit, bikeType, role, ftpWkg, weightKg, heightCm, wPrimeKj, steadiness, aggression,
    /// draftSeeking, climber, sprinter, sociability, fatigueResistance</c>, and optionally <c>targetWkg</c> (0 when
    /// absent or empty) and <c>rubberBandMaxGapM</c> (empty or 0 = no rubber band). Enum columns take the names of
    /// <see cref="NpcRole"/> and <see cref="NpcBikeType"/>, case-insensitive, plus "tt" for a time-trial bike.
    /// Errors throw <see cref="FormatException"/> with the line number.
    /// </remarks>
    public static class NpcPersonalityCsv
    {
        private static readonly string[] Required =
        {
            "id", "name", "country", "kit", "bikeType", "role", "ftpWkg", "weightKg", "heightCm", "wPrimeKj",
            "steadiness", "aggression", "draftSeeking", "climber", "sprinter", "sociability", "fatigueResistance",
        };

        private static readonly string[] Columns =
        {
            "id", "name", "country", "kit", "bikeType", "role", "ftpWkg", "weightKg", "heightCm", "wPrimeKj",
            "steadiness", "aggression", "draftSeeking", "climber", "sprinter", "sociability", "fatigueResistance",
            "targetWkg", "rubberBandMaxGapM",
        };

        /// <summary>Reads a file.</summary>
        public static IReadOnlyList<NpcPersonality> Load(string path)
        {
            using (var reader = new StreamReader(path, Encoding.UTF8))
            {
                return Parse(reader);
            }
        }

        /// <summary>Parses CSV text.</summary>
        public static IReadOnlyList<NpcPersonality> Parse(string text)
        {
            using (var reader = new StringReader(text))
            {
                return Parse(reader);
            }
        }

        /// <summary>Parses CSV lines from a reader.</summary>
        public static IReadOnlyList<NpcPersonality> Parse(TextReader reader)
        {
            if (reader is null)
            {
                throw new ArgumentNullException(nameof(reader));
            }

            var result = new List<NpcPersonality>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, int>? header = null;
            int lineNumber = 0;
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                lineNumber++;
                string trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed[0] == '#')
                {
                    continue;
                }

                string[] fields = trimmed.Split(',');
                for (int i = 0; i < fields.Length; i++)
                {
                    fields[i] = fields[i].Trim();
                }

                if (header == null)
                {
                    header = ReadHeader(fields, lineNumber);
                    continue;
                }

                NpcPersonality personality = ReadRow(header, fields, lineNumber);
                if (!ids.Add(personality.Id))
                {
                    throw new FormatException(string.Format(CultureInfo.InvariantCulture, "line {0}: duplicate id '{1}'.", lineNumber, personality.Id));
                }

                result.Add(personality);
            }

            if (header == null)
            {
                throw new FormatException("No header line.");
            }

            return result;
        }

        /// <summary>Writes personalities in the column order of the header this class reads.</summary>
        public static string Format(IEnumerable<NpcPersonality> personalities)
        {
            if (personalities is null)
            {
                throw new ArgumentNullException(nameof(personalities));
            }

            var builder = new StringBuilder();
            builder.Append(string.Join(",", Columns)).Append('\n');
            foreach (NpcPersonality p in personalities)
            {
                string[] fields =
                {
                    p.Id,
                    p.Name,
                    p.Country,
                    p.Kit,
                    BikeTypeName(p.BikeType),
                    p.Role.ToString().ToLowerInvariant(),
                    Number(p.FtpWkg),
                    Number(p.WeightKg),
                    Number(p.HeightCm),
                    Number(p.WPrimeKj),
                    Number(p.Traits.Steadiness),
                    Number(p.Traits.Aggression),
                    Number(p.Traits.DraftSeeking),
                    Number(p.Traits.Climber),
                    Number(p.Traits.Sprinter),
                    Number(p.Traits.Sociability),
                    Number(p.Traits.FatigueResistance),
                    Number(p.TargetWkg),
                    p.RubberBand.Enabled ? Number(p.RubberBand.MaxGapM) : string.Empty,
                };

                foreach (string field in fields)
                {
                    if (field.IndexOf(',') >= 0 || field.IndexOf('\n') >= 0 || field.IndexOf('\r') >= 0)
                    {
                        throw new ArgumentException("NPC '" + p.Id + "' has a field with a comma or a line break, which this CSV cannot hold.", nameof(personalities));
                    }
                }

                builder.Append(string.Join(",", fields)).Append('\n');
            }

            return builder.ToString();
        }

        /// <summary>The CSV name of a bike type ("road", "aero", "tt", ...).</summary>
        public static string BikeTypeName(NpcBikeType bikeType)
        {
            return bikeType == NpcBikeType.TimeTrial ? "tt" : bikeType.ToString().ToLowerInvariant();
        }

        private static Dictionary<string, int> ReadHeader(string[] fields, int lineNumber)
        {
            var header = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i].Length == 0)
                {
                    continue;
                }

                if (header.ContainsKey(fields[i]))
                {
                    throw new FormatException(string.Format(CultureInfo.InvariantCulture, "line {0}: column '{1}' appears twice.", lineNumber, fields[i]));
                }

                header.Add(fields[i], i);
            }

            foreach (string column in Required)
            {
                if (!header.ContainsKey(column))
                {
                    throw new FormatException(string.Format(CultureInfo.InvariantCulture, "line {0}: the header lacks column '{1}'.", lineNumber, column));
                }
            }

            return header;
        }

        private static NpcPersonality ReadRow(Dictionary<string, int> header, string[] fields, int lineNumber)
        {
            try
            {
                var traits = new NpcTraits(
                    Double(header, fields, "steadiness", lineNumber),
                    Double(header, fields, "aggression", lineNumber),
                    Double(header, fields, "draftSeeking", lineNumber),
                    Double(header, fields, "climber", lineNumber),
                    Double(header, fields, "sprinter", lineNumber),
                    Double(header, fields, "sociability", lineNumber),
                    Double(header, fields, "fatigueResistance", lineNumber));

                double maxGap = OptionalDouble(header, fields, "rubberBandMaxGapM", lineNumber);
                return new NpcPersonality(
                    Text(header, fields, "id", lineNumber),
                    Text(header, fields, "name", lineNumber),
                    Text(header, fields, "country", lineNumber),
                    Text(header, fields, "kit", lineNumber),
                    ParseBikeType(Text(header, fields, "bikeType", lineNumber), lineNumber),
                    Double(header, fields, "ftpWkg", lineNumber),
                    Double(header, fields, "weightKg", lineNumber),
                    Double(header, fields, "heightCm", lineNumber),
                    Double(header, fields, "wPrimeKj", lineNumber),
                    traits,
                    ParseRole(Text(header, fields, "role", lineNumber), lineNumber),
                    OptionalDouble(header, fields, "targetWkg", lineNumber),
                    maxGap > 0.0 ? NpcRubberBand.WithMaxGap(maxGap) : NpcRubberBand.Disabled);
            }
            catch (ArgumentException exception)
            {
                throw new FormatException(string.Format(CultureInfo.InvariantCulture, "line {0}: {1}", lineNumber, exception.Message), exception);
            }
        }

        private static string Text(Dictionary<string, int> header, string[] fields, string column, int lineNumber)
        {
            int index = header[column];
            if (index >= fields.Length)
            {
                throw new FormatException(string.Format(CultureInfo.InvariantCulture, "line {0}: missing field '{1}'.", lineNumber, column));
            }

            return fields[index];
        }

        private static double Double(Dictionary<string, int> header, string[] fields, string column, int lineNumber)
        {
            string text = Text(header, fields, column, lineNumber);
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            {
                throw new FormatException(string.Format(CultureInfo.InvariantCulture, "line {0}: '{1}' is not a number for '{2}'.", lineNumber, text, column));
            }

            return value;
        }

        private static double OptionalDouble(Dictionary<string, int> header, string[] fields, string column, int lineNumber)
        {
            if (!header.TryGetValue(column, out int index) || index >= fields.Length || fields[index].Length == 0)
            {
                return 0.0;
            }

            return Double(header, fields, column, lineNumber);
        }

        private static NpcRole ParseRole(string text, int lineNumber)
        {
            if (Enum.TryParse(text, true, out NpcRole role) && Enum.IsDefined(typeof(NpcRole), role) && !IsNumeric(text))
            {
                return role;
            }

            throw new FormatException(string.Format(CultureInfo.InvariantCulture, "line {0}: unknown role '{1}'.", lineNumber, text));
        }

        private static NpcBikeType ParseBikeType(string text, int lineNumber)
        {
            if (string.Equals(text, "tt", StringComparison.OrdinalIgnoreCase))
            {
                return NpcBikeType.TimeTrial;
            }

            if (Enum.TryParse(text, true, out NpcBikeType bikeType) && Enum.IsDefined(typeof(NpcBikeType), bikeType) && !IsNumeric(text))
            {
                return bikeType;
            }

            throw new FormatException(string.Format(CultureInfo.InvariantCulture, "line {0}: unknown bike type '{1}'.", lineNumber, text));
        }

        private static bool IsNumeric(string text)
        {
            return text.Length > 0 && (char.IsDigit(text[0]) || text[0] == '-' || text[0] == '+');
        }

        private static string Number(double value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }
    }
}
