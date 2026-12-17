#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor.Localization;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;
using ZSim.Core.Workouts;
using ZSim.Unity.App;
using ZSim.Unity.Editor;

namespace ZSim.Unity.Tests.Editor
{
    /// <summary>
    /// Localisation completeness: every text has English and Spanish with the same placeholders and
    /// tags, every key the code asks for exists and every key is used, every built-in workout and route text has a
    /// Spanish version, and the string tables match the CSV files they are built from.
    /// </summary>
    public class LocalizationCompletenessEditModeTests
    {
        private const string SourceRoot = "Assets/ZSim";
        private static readonly Regex Placeholder = new Regex(@"\{(\d+)(?::[^}]*)?\}");
        private static readonly Regex Tag = new Regex(@"</?[a-z]+(?:=[^>]*)?>");
        private static readonly Regex KeyUse = new Regex(@"(?:Loc\.T|LocalizationSetup\.K|\bK)\(\s*""([a-z0-9_.]+)""");
        private static readonly Regex KeyPrefix = new Regex(@"""([a-z0-9_]+(?:\.[a-z0-9_]+)*\.)""\s*\+");
        private static readonly Regex KeyLiteral = new Regex(@"""([a-z0-9_]+(?:\.[a-z0-9_]+)+)""");

        [Test]
        public void EveryTextHasEnglishAndSpanishWithTheSamePlaceholders()
        {
            var problems = new List<string>();
            var seen = new HashSet<string>();
            foreach (LocalizationSetup.Row row in LocalizationSetup.ReadStrings())
            {
                string at = "strings.csv:" + row.Line + " " + row.Key;
                if (!Regex.IsMatch(row.Key, @"^[a-z0-9_]+(\.[a-z0-9_]+)+$"))
                {
                    problems.Add(at + ": key must be lower-case words joined by dots");
                }

                if (!seen.Add(row.Key))
                {
                    problems.Add(at + ": duplicate key");
                }

                Compare(at, row.En, row.Es, problems);
            }

            foreach (LocalizationSetup.Row row in LocalizationSetup.ReadContent())
            {
                string at = "content.csv:" + row.Line + " '" + Short(row.En) + "'";
                if (!seen.Add("content:" + row.En))
                {
                    problems.Add(at + ": duplicate source text");
                }

                Compare(at, row.En, row.Es, problems);
            }

            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [Test]
        public void EveryKeyTheCodeUsesExistsAndEveryKeyIsUsed()
        {
            var keys = new HashSet<string>(LocalizationSetup.ReadStrings().Select(r => r.Key));
            var used = new HashSet<string>();
            var prefixes = new HashSet<string>();
            var missing = new List<string>();
            foreach (string file in Directory.GetFiles(SourceRoot, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Replace('\\', '/').Contains("/Tests/"))
                {
                    continue;
                }

                string text = File.ReadAllText(file);
                foreach (Match match in KeyUse.Matches(text))
                {
                    string key = match.Groups[1].Value;
                    if (key.EndsWith("."))
                    {
                        continue; // a built key ("zones.name." + n), covered by the prefix rule below
                    }

                    used.Add(key);
                    if (!keys.Contains(key))
                    {
                        missing.Add(Path.GetFileName(file) + ": " + key);
                    }
                }

                // Keys picked from arrays or "a" : "b" choices count as used when they appear as an exact literal.
                foreach (Match match in KeyLiteral.Matches(text))
                {
                    used.Add(match.Groups[1].Value);
                }

                foreach (Match match in KeyPrefix.Matches(text))
                {
                    prefixes.Add(match.Groups[1].Value);
                }
            }

            List<string> unused = keys.Where(k => !used.Contains(k) && !prefixes.Any(p => k.StartsWith(p))).OrderBy(k => k).ToList();
            Assert.That(missing.Distinct(), Is.Empty, "Keys the code uses that strings.csv lacks:\n" + string.Join("\n", missing.Distinct()));
            Assert.That(unused, Is.Empty, "Keys in strings.csv no code uses (built keys need a literal \"prefix.\" + ... in the code):\n" + string.Join("\n", unused));
        }

        [Test]
        public void EveryBuiltInWorkoutAndRouteTextHasASpanishVersion()
        {
            var content = new HashSet<string>(LocalizationSetup.ReadContent().Select(r => r.En));
            var sources = new List<string>();
            foreach (Workout workout in WorkoutLibrary.All)
            {
                sources.Add(workout.Name);
                sources.Add(workout.Description);
                sources.AddRange(workout.Tags);
                foreach (WorkoutBlock block in workout.Blocks)
                {
                    sources.AddRange(block.TextEvents.Select(e => e.Message));
                }
            }

            foreach (RouteDescriptor route in RouteLibrary.CreateBuiltIn().Descriptors)
            {
                sources.Add(route.Name);
                sources.Add(route.Description);
            }

            foreach (ProfileRoute route in AuthoredRoutes.All.Concat(GrandTourRoutes.All))
            {
                sources.AddRange(route.ProfileSegments.Select(s => s.Name));
            }

            List<string> missing = sources.Where(s => !string.IsNullOrEmpty(s) && !content.Contains(s)).Distinct().ToList();
            Assert.That(missing, Is.Empty, "Built-in content without a row in content.csv:\n" + string.Join("\n", missing));
        }

        [Test]
        public void TheStringTablesMatchTheCsvFiles()
        {
            Assert.That(LocalizationEditorSettings.ActiveLocalizationSettings, Is.Not.Null, "Localization settings (run ZSim > Localization > Build tables from CSV)");
            Check(Loc.UiTable, LocalizationSetup.ReadStrings());
            Check(Loc.ContentTable, LocalizationSetup.ReadContent());
        }

        private static void Check(string name, List<LocalizationSetup.Row> rows)
        {
            StringTableCollection? collection = LocalizationEditorSettings.GetStringTableCollection(name);
            Assert.That(collection, Is.Not.Null, "string table collection " + name);
            var en = (StringTable)collection!.GetTable(new LocaleIdentifier("en"));
            var es = (StringTable)collection.GetTable(new LocaleIdentifier("es"));
            var problems = new List<string>();
            foreach (LocalizationSetup.Row row in rows)
            {
                if (en.GetEntry(row.Key)?.Value != row.En || es.GetEntry(row.Key)?.Value != row.Es)
                {
                    problems.Add(name + ": '" + Short(row.Key) + "' differs from the CSV");
                }
            }

            Assert.That(collection.SharedData.Entries.Count, Is.EqualTo(rows.Count), name + " key count (stale or missing keys; rebuild the tables)");
            Assert.That(problems, Is.Empty, string.Join("\n", problems.Take(30)));
        }

        private static void Compare(string at, string en, string es, List<string> problems)
        {
            if (string.IsNullOrWhiteSpace(en))
            {
                problems.Add(at + ": English is empty");
            }

            if (string.IsNullOrWhiteSpace(es))
            {
                problems.Add(at + ": Spanish is empty");
                return;
            }

            string Signature(Regex regex, string text) => string.Join(",", regex.Matches(text).Cast<Match>().Select(m => regex == Placeholder ? m.Groups[1].Value : m.Value).OrderBy(v => v));
            if (Signature(Placeholder, en) != Signature(Placeholder, es))
            {
                problems.Add(at + ": placeholders differ ({0}... in English and Spanish)");
            }

            if (Signature(Tag, en) != Signature(Tag, es))
            {
                problems.Add(at + ": rich-text tags differ");
            }
        }

        private static string Short(string text)
        {
            return text.Length <= 50 ? text : text.Substring(0, 50) + "…";
        }
    }
}
