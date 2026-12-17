#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using ZSim.Unity.App;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// Spanish and English. The source of every text is two CSV files next to the generated assets:
    /// strings.csv (key, en, es, note) for the interface and content.csv (en, es, note) for workout and route text,
    /// keyed by its English source. <see cref="CreateAll"/> builds the Localization settings, the two locales and the
    /// string tables "UI" and "Content" from them (preloaded, so <see cref="Loc"/> reads them synchronously), and the
    /// Addressables settings the package needs; <see cref="Builds"/> builds that content before each player.
    /// Scene builders pass <see cref="K"/>("key") as a label: the scene keeps the English text plus a
    /// <see cref="LocalizedLabel"/> that switches it at load.
    /// </summary>
    public static class LocalizationSetup
    {
        public const string Folder = "Assets/ZSim/Localization";
        public const string StringsCsv = Folder + "/strings.csv";
        public const string ContentCsv = Folder + "/content.csv";
        public static readonly string[] Codes = { "en", "es" };

        private const char Marker = '';
        private static Dictionary<string, Row>? cache;
        private static DateTime cacheStamp;

        /// <summary>One text: key, English, Spanish and a note for translators.</summary>
        public sealed class Row
        {
            public Row(string key, string en, string es, string note, int line)
            {
                Key = key;
                En = en;
                Es = es;
                Note = note;
                Line = line;
            }

            public string Key { get; }

            public string En { get; }

            public string Es { get; }

            public string Note { get; }

            public int Line { get; }
        }

        /// <summary>A label for the scene builders: the key of a strings.csv row, resolved by <see cref="UiBuilder"/>.</summary>
        public static string K(string key) => Marker + key;

        public static bool TryKey(string text, out string key)
        {
            if (!string.IsNullOrEmpty(text) && text[0] == Marker)
            {
                key = text.Substring(1);
                return true;
            }

            key = "";
            return false;
        }

        /// <summary>The English text of a key; throws on a missing key so a typo fails the scene build.</summary>
        public static string English(string key)
        {
            Dictionary<string, Row> rows = Strings();
            if (!rows.TryGetValue(key, out Row row))
            {
                throw new KeyNotFoundException("strings.csv has no key '" + key + "'");
            }

            return row.En;
        }

        /// <summary>The rows of strings.csv by key (re-read when the file changes).</summary>
        public static Dictionary<string, Row> Strings()
        {
            DateTime stamp = File.GetLastWriteTimeUtc(StringsCsv);
            if (cache == null || stamp != cacheStamp)
            {
                cache = new Dictionary<string, Row>(StringComparer.Ordinal);
                foreach (Row row in ReadStrings())
                {
                    cache[row.Key] = row;
                }

                cacheStamp = stamp;
            }

            return cache;
        }

        public static List<Row> ReadStrings()
        {
            var rows = new List<Row>();
            List<string[]> records = ParseCsv(File.ReadAllText(StringsCsv, Encoding.UTF8));
            for (int i = 1; i < records.Count; i++)
            {
                string[] r = records[i];
                if (r.Length == 0 || r[0].Trim().Length == 0)
                {
                    continue;
                }

                rows.Add(new Row(r[0].Trim(), Cell(r, 1), Cell(r, 2), Cell(r, 3), i + 1));
            }

            return rows;
        }

        public static List<Row> ReadContent()
        {
            var rows = new List<Row>();
            List<string[]> records = ParseCsv(File.ReadAllText(ContentCsv, Encoding.UTF8));
            for (int i = 1; i < records.Count; i++)
            {
                string[] r = records[i];
                if (r.Length == 0 || r[0].Length == 0)
                {
                    continue;
                }

                rows.Add(new Row(r[0], r[0], Cell(r, 1), Cell(r, 2), i + 1));
            }

            return rows;
        }

        /// <summary>RFC 4180: commas, quotes doubled inside quoted cells, line breaks inside quoted cells.</summary>
        public static List<string[]> ParseCsv(string text)
        {
            var records = new List<string[]>();
            var cells = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            int start = text.Length > 0 && text[0] == '﻿' ? 1 : 0;
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"')
                        {
                            cell.Append('"');
                            i++;
                        }
                        else
                        {
                            quoted = false;
                        }
                    }
                    else
                    {
                        cell.Append(c);
                    }
                }
                else if (c == '"')
                {
                    quoted = true;
                }
                else if (c == ',')
                {
                    cells.Add(cell.ToString());
                    cell.Clear();
                }
                else if (c == '\n' || c == '\r')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }

                    cells.Add(cell.ToString());
                    cell.Clear();
                    records.Add(cells.ToArray());
                    cells.Clear();
                }
                else
                {
                    cell.Append(c);
                }
            }

            if (cell.Length > 0 || cells.Count > 0)
            {
                cells.Add(cell.ToString());
                records.Add(cells.ToArray());
            }

            return records;
        }

        [MenuItem("ZSim/Localization/Build tables from CSV")]
        public static void CreateAll()
        {
            AddressableAssetSettings addressables = AddressableAssetSettingsDefaultObject.GetSettings(true);
            addressables.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
            EditorUtility.SetDirty(addressables);

            Directory.CreateDirectory(Folder + "/Locales");
            Directory.CreateDirectory(Folder + "/Tables");

            string settingsPath = Folder + "/LocalizationSettings.asset";
            LocalizationSettings? settings = AssetDatabase.LoadAssetAtPath<LocalizationSettings>(settingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<LocalizationSettings>();
                AssetDatabase.CreateAsset(settings, settingsPath);
            }

            List<IStartupLocaleSelector> selectors = settings.GetStartupLocaleSelectors();
            selectors.Clear();
            selectors.Add(new ZSimLocaleSelector());
            EditorUtility.SetDirty(settings);
            LocalizationEditorSettings.ActiveLocalizationSettings = settings;

            var locales = new List<Locale>();
            foreach (string code in Codes)
            {
                string path = Folder + "/Locales/" + code + ".asset";
                Locale? locale = AssetDatabase.LoadAssetAtPath<Locale>(path);
                if (locale == null)
                {
                    locale = Locale.CreateLocale(code);
                    AssetDatabase.CreateAsset(locale, path);
                }

                LocalizationEditorSettings.AddLocale(locale);
                locales.Add(locale);
            }

            Fill(Collection(Loc.UiTable, locales), ReadStrings());
            Fill(Collection(Loc.ContentTable, locales), ReadContent());
            AssetDatabase.SaveAssets();
            Debug.Log("ZSim localisation tables built: " + ReadStrings().Count + " texts, " + ReadContent().Count + " content texts, locales " + string.Join(", ", Codes));
        }

        private static StringTableCollection Collection(string name, IList<Locale> locales)
        {
            StringTableCollection? collection = LocalizationEditorSettings.GetStringTableCollection(name);
            if (collection == null)
            {
                collection = LocalizationEditorSettings.CreateStringTableCollection(name, Folder + "/Tables", locales);
            }

            foreach (Locale locale in locales)
            {
                if (!collection.ContainsTable(locale.Identifier))
                {
                    collection.AddNewTable(locale.Identifier);
                }
            }

            return collection;
        }

        private static void Fill(StringTableCollection collection, List<Row> rows)
        {
            var keys = new HashSet<string>(rows.Select(r => r.Key), StringComparer.Ordinal);
            foreach (string stale in collection.SharedData.Entries.Select(e => e.Key).Where(k => !keys.Contains(k)).ToList())
            {
                collection.RemoveEntry(stale);
            }

            var en = (StringTable)collection.GetTable(new LocaleIdentifier("en"));
            var es = (StringTable)collection.GetTable(new LocaleIdentifier("es"));
            foreach (Row row in rows)
            {
                en.AddEntry(row.Key, row.En);
                es.AddEntry(row.Key, row.Es);
            }

            foreach (StringTable table in new[] { en, es })
            {
                LocalizationEditorSettings.SetPreloadTableFlag(table, true);
                EditorUtility.SetDirty(table);
            }

            EditorUtility.SetDirty(collection.SharedData);
            EditorUtility.SetDirty(collection);
        }

        private static string Cell(string[] record, int index)
        {
            return index < record.Length ? record[index] : "";
        }
    }
}
