#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using ZSim.Core.Workouts;
using ZSim.Core.Workouts.Builder;
using ZSim.Core.Workouts.Zwo;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The rider's own workouts: the drop folder persistentDataPath/workouts, whose .zwo files core
    /// <see cref="WorkoutFolderImporter"/> reads each time the Workouts panel opens; they are listed under MY WORKOUTS (and
    /// at the end of ALL) with their own text, never translated. The builder saves its workouts there too.
    /// </summary>
    public static class AppWorkouts
    {
        public const string FolderName = "workouts";

        /// <summary>Another folder instead of the drop folder (PlayMode test, UI tour); null for the real one.</summary>
        public static string? FolderOverride { get; set; }

        public static string Folder => FolderOverride ?? Path.Combine(Application.persistentDataPath, FolderName);

        /// <summary>The last read of the folder, failures included; null before the first one or when the folder could not be read.</summary>
        public static WorkoutFolderImportReport? LastImport { get; private set; }

        /// <summary>The imported workouts of the last read, in file name order.</summary>
        public static IReadOnlyList<Workout> Imported => LastImport?.Workouts ?? (IReadOnlyList<Workout>)Array.Empty<Workout>();

        /// <summary>The files of the last read that could not be used, in file name order.</summary>
        public static IReadOnlyList<WorkoutFileImportResult> Failures => LastImport?.Failures ?? (IReadOnlyList<WorkoutFileImportResult>)Array.Empty<WorkoutFileImportResult>();

        /// <summary>The folder can be filled from the app (IMPORT .ZWO: the Windows open window, Android's file picker).</summary>
        public static bool CanPickFiles => FileExport.CanPick;

        /// <summary>The folder can be opened in the system file browser (desktop).</summary>
        public static bool CanOpenFolder => Application.platform != RuntimePlatform.Android && Application.platform != RuntimePlatform.IPhonePlayer;

        /// <summary>Re-reads the folder (creating it), logging the files that could not be used.</summary>
        public static void Refresh()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                LastImport = WorkoutFolderImporter.ImportFolder(Folder);
                foreach (WorkoutFileImportResult failure in LastImport.Failures)
                {
                    ZSimRuntime.Log.Warning("Workouts", "imported workout " + failure.FileName + " skipped (" + failure.Problem + "): " + failure.Error);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                LastImport = null;
                ZSimRuntime.Log.Warning("Workouts", "workouts folder " + Folder + ": " + e.Message);
            }
        }

        /// <summary>Copies picked .zwo files into the folder; returns the workout ids they will have (failed copies are logged and left out).</summary>
        public static IReadOnlyList<string> CopyIn(IEnumerable<string> paths)
        {
            var ids = new List<string>();
            foreach (string path in paths)
            {
                try
                {
                    string copy = WorkoutFolderImporter.CopyIntoFolder(path, Folder);
                    ids.Add(WorkoutFolderImporter.IdForFile(copy));
                    ZSimRuntime.Log.Info("Workouts", "imported " + path + " into " + Folder);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
                {
                    ZSimRuntime.Log.Warning("Workouts", "could not import " + path + ": " + e.Message);
                }
            }

            return ids;
        }

        /// <summary>
        /// Saves a builder draft as a .zwo file in the folder: named after the workout (<see cref="WorkoutFolderImporter.FileNameFor"/>),
        /// replacing <paramref name="ownPath"/> when it was opened from a file (a renamed workout moves to its new name). The author is the
        /// active rider. Re-reads the folder; returns the file, or null with the reason when it could not be written.
        /// </summary>
        public static string? Save(WorkoutDraft draft, string? ownPath, out string? error)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(Folder);
                string path = WorkoutFolderImporter.FileNameFor(draft.Name, Folder, ownPath);
                Workout workout = draft.ToWorkout(WorkoutFolderImporter.IdForFile(path), Riders.Active.Name);
                ZwoWriter.WriteFile(workout, path);
                if (ownPath != null && File.Exists(ownPath) && !string.Equals(Path.GetFullPath(ownPath), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(ownPath);
                }

                draft.MarkSaved();
                ZSimRuntime.Log.Info("Workouts", "saved " + workout.Id + " (" + draft.Count + " blocks, " + Math.Round(draft.TotalS) + " s) to " + path);
                Refresh();
                return path;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException || e is InvalidOperationException)
            {
                error = e.Message;
                ZSimRuntime.Log.Warning("Workouts", "could not save " + draft.Name + ": " + e.Message);
                return null;
            }
        }

        /// <summary>Deletes one of the rider's files and re-reads the folder; false (logged) when it could not be deleted.</summary>
        public static bool Delete(string path)
        {
            try
            {
                File.Delete(path);
                ZSimRuntime.Log.Info("Workouts", "deleted " + path);
                Refresh();
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                ZSimRuntime.Log.Warning("Workouts", "could not delete " + path + ": " + e.Message);
                return false;
            }
        }

        /// <summary>The file an imported workout was read from (by id, in the last read); null for a built-in workout.</summary>
        public static string? FileOf(Workout? workout)
        {
            if (workout == null || LastImport == null)
            {
                return null;
            }

            foreach (WorkoutFileImportResult file in LastImport.Files)
            {
                if (file.Workout != null && string.Equals(file.Workout.Id, workout.Id, StringComparison.Ordinal))
                {
                    return file.SourcePath;
                }
            }

            return null;
        }

        /// <summary>The workout read from a file in the last read; null when that file is not there or failed.</summary>
        public static Workout? FindByFile(string path)
        {
            if (LastImport == null)
            {
                return null;
            }

            string full = Path.GetFullPath(path);
            foreach (WorkoutFileImportResult file in LastImport.Files)
            {
                if (file.Workout != null && string.Equals(Path.GetFullPath(file.SourcePath), full, StringComparison.OrdinalIgnoreCase))
                {
                    return file.Workout;
                }
            }

            return null;
        }

        /// <summary>
        /// The .zwo file for EXPORT .ZWO: the rider's own file as it is, or a built-in workout written by
        /// <see cref="ZwoWriter"/> into the cache (Zycle as author); null with the reason when it could not be written.
        /// </summary>
        public static string? ExportFile(Workout workout, out string? error)
        {
            error = null;
            string? own = FileOf(workout);
            if (own != null && File.Exists(own))
            {
                return own;
            }

            try
            {
                string folder = Path.Combine(Application.temporaryCachePath, "export");
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }

                Directory.CreateDirectory(folder);
                string path = WorkoutFolderImporter.FileNameFor(workout.Name, folder);
                ZwoWriter.WriteFile(workout.Author.Length > 0 ? workout : new Workout(workout.Id, workout.Name, workout.Blocks, "Zycle", workout.Description, workout.SportType, workout.Tags, workout.TestProtocol), path);
                ZSimRuntime.Log.Info("Workouts", "exported " + workout.Id + " to " + path);
                return path;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException || e is InvalidOperationException)
            {
                error = e.Message;
                ZSimRuntime.Log.Warning("Workouts", "could not export " + workout.Id + ": " + e.Message);
                return null;
            }
        }

        public static void OpenFolder()
        {
            Directory.CreateDirectory(Folder);
            Application.OpenURL("file:///" + Folder.Replace('\\', '/'));
        }

        public static bool IsImported(Workout? workout)
        {
            return workout != null && WorkoutLibrary.CategoryOf(workout) == WorkoutCategory.Imported;
        }

        /// <summary>A workout's own text for the screen: translated for built-in workouts, as written for imported ones.</summary>
        public static string Text(Workout? workout, string text)
        {
            return IsImported(workout) ? text : Loc.Text(text);
        }

        /// <summary>The short translated reason for a failed file.</summary>
        public static string ProblemText(WorkoutFileProblem problem)
        {
            switch (problem)
            {
                case WorkoutFileProblem.TooLarge: return Loc.T("workouts.import.problem.too_large");
                case WorkoutFileProblem.Unreadable: return Loc.T("workouts.import.problem.unreadable");
                case WorkoutFileProblem.DuplicateName: return Loc.T("workouts.import.problem.duplicate");
                default: return Loc.T("workouts.import.problem.invalid");
            }
        }
    }
}
