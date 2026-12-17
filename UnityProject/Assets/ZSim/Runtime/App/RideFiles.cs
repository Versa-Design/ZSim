#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using ZSim.Core.Ride;
using ZSim.Core.RideSummary;

namespace ZSim.Unity.App
{
    /// <summary>
    /// Where finished rides go: persistentDataPath/rides, one FIT activity file and one
    /// summary.json per ride, named ZSim-&lt;local date-time&gt;-&lt;what was ridden&gt;. On Windows that is
    /// %USERPROFILE%\AppData\LocalLow\Zycle\ZSim\rides; on Android Android/data/eu.zycle.zsim/files/rides.
    /// </summary>
    public static class RideFiles
    {
        public const string FolderName = "rides";

        /// <summary>Rides shorter than this (moving time) are not kept: a ride opened and closed again is not an activity.</summary>
        public const double MinimumMovingTimeS = 30.0;

        public const string IndexFileName = "index.json";

        private static RideIndex? index;

        public static string Folder => Path.Combine(Application.persistentDataPath, FolderName);

        /// <summary>
        /// The active rider's rides (and those from before profiles), newest first, from rides/index.json brought in line
        /// with the files on disk (a JSON index, no database).
        /// </summary>
        public static List<RideIndexEntry> History()
        {
            RideIndex current = Index();
            if (Reconcile(current))
            {
                WriteIndex(current);
            }

            return current.ForRider(Riders.Active.Id);
        }

        /// <summary>A saved ride's summary (null when its summary.json is gone or unreadable).</summary>
        public static RideSummaryDto? Open(string stem)
        {
            try
            {
                string path = Path.Combine(Folder, stem + ".summary.json");
                return File.Exists(path) ? RideSummaryReader.Parse(File.ReadAllText(path)) : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                ZSimRuntime.Log.Warning("Rides", "could not read " + stem + ": " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// A ride's name for a list when its summary has none (older rides): the part of the file name after
        /// the date, "ZSim-20261120-1002-old-town-circuit" giving "Old town circuit".
        /// </summary>
        public static string NameFromStem(string stem)
        {
            string[] parts = stem.Split(new[] { '-' }, 4);
            string name = parts.Length == 4 ? parts[3].Replace('-', ' ') : string.Empty;
            return name.Length > 0 ? char.ToUpper(name[0], Loc.Culture) + name.Substring(1) : string.Empty;
        }

        /// <summary>The FIT path of a saved ride's stem.</summary>
        public static string FitPath(string stem) => Path.Combine(Folder, stem + ".fit");

        /// <summary>The stem (file name without extension) of a saved ride's FIT path.</summary>
        public static string StemOf(string fitPath) => Path.GetFileNameWithoutExtension(fitPath);

        /// <summary>Deletes a ride: its FIT file, summary.json, summary image and index entry.</summary>
        public static void Delete(string stem)
        {
            foreach (string extension in new[] { ".fit", ".summary.json", ".png" })
            {
                try
                {
                    string path = Path.Combine(Folder, stem + extension);
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    ZSimRuntime.Log.Warning("Rides", "could not delete " + stem + extension + ": " + e.Message);
                }
            }

            RideIndex current = Index();
            current.Remove(stem);
            WriteIndex(current);
            ZSimRuntime.Log.Info("Rides", "deleted " + stem);
        }

        private static RideIndex Index()
        {
            if (index == null)
            {
                string path = Path.Combine(Folder, IndexFileName);
                try
                {
                    index = File.Exists(path) ? RideIndex.Parse(File.ReadAllText(path)) : new RideIndex();
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    ZSimRuntime.Log.Warning("Rides", "could not read the ride index: " + e.Message);
                    index = new RideIndex();
                }
            }

            return index;
        }

        private static bool Reconcile(RideIndex current)
        {
            if (!Directory.Exists(Folder))
            {
                return current.Reconcile(Array.Empty<string>(), _ => null);
            }

            var stems = new List<string>();
            foreach (string summary in Directory.GetFiles(Folder, "*.summary.json"))
            {
                string name = Path.GetFileName(summary);
                stems.Add(name.Substring(0, name.Length - ".summary.json".Length));
            }

            return current.Reconcile(stems, Open);
        }

        private static void WriteIndex(RideIndex current)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string path = Path.Combine(Folder, IndexFileName);
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, current.ToJson(), new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    File.Replace(temporary, path, null);
                }
                else
                {
                    File.Move(temporary, path);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                ZSimRuntime.Log.Warning("Rides", "could not write the ride index: " + e.Message);
            }
        }

        /// <summary>
        /// Writes the FIT file and its summary.json and returns the FIT path; null when the ride has no recording, was
        /// too short, or the files could not be written (the reason is logged).
        /// </summary>
        public static string? Save(RideResult result, string what, DateTime startLocal)
        {
            if (result.Recording == null || result.FitBytes.Length == 0)
            {
                ZSimRuntime.Log.Info("Rides", "nothing recorded; no FIT file written");
                return null;
            }

            if (result.MovingTimeS < MinimumMovingTimeS)
            {
                ZSimRuntime.Log.Info("Rides", "ride of " + result.MovingTimeS.ToString("F0", CultureInfo.InvariantCulture) + " s moving time not kept (under " + MinimumMovingTimeS + " s)");
                return null;
            }

            try
            {
                Directory.CreateDirectory(Folder);
                string stem = "ZSim-" + startLocal.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + "-" + Slug(what);
                string fit = Unique(Path.Combine(Folder, stem), ".fit");
                File.WriteAllBytes(fit, result.FitBytes);
                File.WriteAllText(Path.ChangeExtension(fit, ".summary.json"), result.SummaryJson, new UTF8Encoding(false));
                ZSimRuntime.Log.Info("Rides", "saved " + fit + " (" + result.FitBytes.Length + " bytes)");
                if (result.Summary != null)
                {
                    RideIndex current = Index();
                    current.Add(RideIndexEntry.FromSummary(StemOf(fit), result.Summary));
                    WriteIndex(current);
                }
                return fit;
            }
            catch (Exception e)
            {
                ZSimRuntime.Log.Error("Rides", "could not save the ride in " + Folder, e);
                return null;
            }
        }

        private static string Unique(string stem, string extension)
        {
            string path = stem + extension;
            for (int n = 2; File.Exists(path); n++)
            {
                path = stem + "-" + n.ToString(CultureInfo.InvariantCulture) + extension;
            }

            return path;
        }

        private static string Slug(string text)
        {
            var slug = new StringBuilder();
            foreach (char c in text.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c))
                {
                    slug.Append(c);
                }
                else if (slug.Length > 0 && slug[slug.Length - 1] != '-')
                {
                    slug.Append('-');
                }
            }

            string result = slug.ToString().Trim('-');
            return result.Length == 0 ? "ride" : (result.Length > 40 ? result.Substring(0, 40) : result);
        }
    }
}
