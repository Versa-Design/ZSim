#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ZSim.Core.Workouts.Zwo
{
    /// <summary>Why a file of the workouts folder could not be used; the app shows a translated line for each.</summary>
    public enum WorkoutFileProblem
    {
        /// <summary>The file was imported.</summary>
        None = 0,

        /// <summary>Larger than <see cref="WorkoutFolderImporter.MaxFileBytes"/>.</summary>
        TooLarge = 1,

        /// <summary>The file could not be opened or read (locked, no permission, gone).</summary>
        Unreadable = 2,

        /// <summary>Not a valid .zwo workout: not XML, the wrong root, an unknown block, a bad attribute, no blocks.</summary>
        Invalid = 3,

        /// <summary>Another file of the folder gives the same workout id.</summary>
        DuplicateName = 4,
    }

    /// <summary>What happened to one .zwo file of the workouts folder.</summary>
    public sealed class WorkoutFileImportResult
    {
        internal WorkoutFileImportResult(string sourcePath, Workout? workout, WorkoutFileProblem problem, string? error, IReadOnlyList<string> warnings)
        {
            SourcePath = sourcePath;
            Workout = workout;
            Problem = problem;
            Error = error;
            Warnings = warnings;
        }

        public string SourcePath { get; }

        public string FileName
        {
            get { return Path.GetFileName(SourcePath); }
        }

        /// <summary>The workout; null when the file failed.</summary>
        public Workout? Workout { get; }

        public bool Succeeded
        {
            get { return Problem == WorkoutFileProblem.None; }
        }

        public WorkoutFileProblem Problem { get; }

        /// <summary>The detail of the failure in plain English (the parser names the element and line); null when it succeeded.</summary>
        public string? Error { get; }

        /// <summary>What the parser ignored or defaulted, for the log.</summary>
        public IReadOnlyList<string> Warnings { get; }

        public override string ToString()
        {
            return FileName + ": " + (Succeeded ? "ok" : "failed (" + Problem + "), " + Error);
        }
    }

    /// <summary>The outcome of <see cref="WorkoutFolderImporter.ImportFolder"/>: one result per .zwo file, in file name order.</summary>
    public sealed class WorkoutFolderImportReport
    {
        internal WorkoutFolderImportReport(string folderPath, IReadOnlyList<WorkoutFileImportResult> files)
        {
            FolderPath = folderPath;
            Files = files;
            Workouts = files.Where(f => f.Succeeded).Select(f => f.Workout!).ToList().AsReadOnly();
            Failures = files.Where(f => !f.Succeeded).ToList().AsReadOnly();
        }

        public string FolderPath { get; }

        public IReadOnlyList<WorkoutFileImportResult> Files { get; }

        /// <summary>The imported workouts, in file name order.</summary>
        public IReadOnlyList<Workout> Workouts { get; }

        /// <summary>The files that failed, in file name order.</summary>
        public IReadOnlyList<WorkoutFileImportResult> Failures { get; }
    }

    /// <summary>
    /// The drop-in workouts folder: every <c>*.zwo</c> file in it (not in subfolders, extension in any case) is read with
    /// <see cref="ZwoParser"/> and becomes a workout on <see cref="WorkoutCategory.Imported"/>; every file gets a result, so one bad
    /// file never stops the others.
    /// </summary>
    /// <remarks>
    /// The id of an imported workout is <see cref="IdPrefix"/> plus the file name as a slug (<see cref="IdForFile"/>), so it never
    /// equals a built-in id and <see cref="WorkoutLibrary.CategoryOf"/> files it under Imported. Two files that give the same id: the
    /// first in name order wins, the other fails with <see cref="WorkoutFileProblem.DuplicateName"/>. A workout without a name takes
    /// its file name. The rider's text (name, description, tags, messages) is kept as written. Files above <see cref="MaxFileBytes"/>
    /// are refused before reading.
    /// </remarks>
    public static class WorkoutFolderImporter
    {
        /// <summary>The prefix of every imported workout id.</summary>
        public const string IdPrefix = "imported-";

        public const string Extension = ".zwo";

        /// <summary>The largest file read: the biggest real workouts are a few tens of kilobytes.</summary>
        public const long MaxFileBytes = 1024 * 1024;

        /// <summary>The longest slug after the prefix.</summary>
        public const int MaxSlugLength = 60;

        /// <summary>The start of <see cref="ZwoParser"/>'s warning for a file without a name; the importer names it after the file instead.</summary>
        private const string NoNameWarning = "The workout has no name";

        public static bool IsImportedId(string id)
        {
            return id != null && id.StartsWith(IdPrefix, StringComparison.Ordinal);
        }

        public static bool IsWorkoutFile(string fileName)
        {
            return fileName != null && string.Equals(Path.GetExtension(fileName), Extension, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The workout id of a file: <see cref="IdPrefix"/> plus the file name without extension in lower-case ASCII letters and digits
        /// joined by single hyphens (accents dropped, anything else a hyphen), at most <see cref="MaxSlugLength"/> characters;
        /// <c>imported-workout</c> when nothing is left.
        /// </summary>
        public static string IdForFile(string fileName)
        {
            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            return IdPrefix + Slug(Path.GetFileNameWithoutExtension(fileName));
        }

        /// <summary>
        /// A text as lower-case ASCII letters and digits joined by single hyphens (accents dropped, anything else a hyphen), at most
        /// <see cref="MaxSlugLength"/> characters; <c>workout</c> when nothing is left.
        /// </summary>
        public static string Slug(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            string decomposed = text.Normalize(NormalizationForm.FormD);
            var slug = new StringBuilder(decomposed.Length);
            bool hyphen = false;
            foreach (char c in decomposed)
            {
                if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }

                char lower = char.ToLowerInvariant(c);
                if ((lower >= 'a' && lower <= 'z') || (lower >= '0' && lower <= '9'))
                {
                    if (hyphen && slug.Length > 0)
                    {
                        slug.Append('-');
                    }

                    slug.Append(lower);
                    hyphen = false;
                }
                else
                {
                    hyphen = true;
                }
            }

            string result = slug.Length > MaxSlugLength ? slug.ToString(0, MaxSlugLength).TrimEnd('-') : slug.ToString();
            return result.Length > 0 ? result : "workout";
        }

        /// <summary>
        /// Where the builder saves a workout called <paramref name="name"/>: <c>&lt;slug&gt;.zwo</c> in the folder, or
        /// <c>&lt;slug&gt;-2.zwo</c>, <c>-3</c> ... when another file has that name. <paramref name="ownPath"/> is the file the workout
        /// was opened from (null for a new one): it counts as free, so saving a workout under its own name replaces its file. The slug
        /// is kept short enough for the suffix to survive in the id.
        /// </summary>
        public static string FileNameFor(string name, string folderPath, string? ownPath = null)
        {
            if (folderPath == null)
            {
                throw new ArgumentNullException(nameof(folderPath));
            }

            string stem = Slug(name ?? string.Empty);
            if (stem.Length > MaxSlugLength - 4)
            {
                stem = stem.Substring(0, MaxSlugLength - 4).TrimEnd('-');
            }

            string? own = ownPath != null ? Path.GetFullPath(ownPath) : null;
            for (int n = 1; ; n++)
            {
                string candidate = Path.Combine(folderPath, (n == 1 ? stem : stem + "-" + n) + Extension);
                bool isOwn = own != null && string.Equals(Path.GetFullPath(candidate), own, StringComparison.OrdinalIgnoreCase);
                if (isOwn || !File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        /// <summary>Imports every .zwo file of the folder. Throws <see cref="DirectoryNotFoundException"/> when the folder does not exist.</summary>
        public static WorkoutFolderImportReport ImportFolder(string folderPath)
        {
            if (folderPath == null)
            {
                throw new ArgumentNullException(nameof(folderPath));
            }

            if (!Directory.Exists(folderPath))
            {
                throw new DirectoryNotFoundException("The workouts folder '" + folderPath + "' does not exist.");
            }

            IEnumerable<string> names = Directory.GetFiles(folderPath)
                .Select(Path.GetFileName)
                .Where(n => n != null && IsWorkoutFile(n))
                .Select(n => n!)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n, StringComparer.Ordinal);

            var owners = new Dictionary<string, string>(StringComparer.Ordinal);
            var results = new List<WorkoutFileImportResult>();
            foreach (string name in names)
            {
                results.Add(ImportFile(Path.Combine(folderPath, name), owners));
            }

            return new WorkoutFolderImportReport(folderPath, results.AsReadOnly());
        }

        /// <summary>
        /// Copies a .zwo file into the folder (created if needed), replacing a file of the same name, and returns the copy's path; a file
        /// already in the folder is left as it is. Throws <see cref="ArgumentException"/> for a file that is not .zwo and
        /// <see cref="FileNotFoundException"/> when it does not exist.
        /// </summary>
        public static string CopyIntoFolder(string sourcePath, string folderPath)
        {
            if (sourcePath == null)
            {
                throw new ArgumentNullException(nameof(sourcePath));
            }

            if (folderPath == null)
            {
                throw new ArgumentNullException(nameof(folderPath));
            }

            if (!IsWorkoutFile(sourcePath))
            {
                throw new ArgumentException("Only workout files (" + Extension + ") can be imported, not '" + Path.GetFileName(sourcePath) + "'.", nameof(sourcePath));
            }

            if (!File.Exists(sourcePath))
            {
                throw new FileNotFoundException("The workout file '" + sourcePath + "' does not exist.", sourcePath);
            }

            Directory.CreateDirectory(folderPath);
            string target = Path.Combine(folderPath, Path.GetFileName(sourcePath));
            if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(sourcePath, target, true);
            }

            return target;
        }

        private static WorkoutFileImportResult ImportFile(string path, Dictionary<string, string> owners)
        {
            string fileName = Path.GetFileName(path);
            string id = IdForFile(fileName);
            if (owners.TryGetValue(id, out string? owner))
            {
                return Failed(path, WorkoutFileProblem.DuplicateName, "The file " + owner + " already gives the workout id '" + id + "'; rename one of the files.");
            }

            owners.Add(id, fileName);
            string xml;
            try
            {
                long length = new FileInfo(path).Length;
                if (length > MaxFileBytes)
                {
                    return Failed(path, WorkoutFileProblem.TooLarge, "The file is " + (length / 1024) + " KB; a workout file may be at most " + (MaxFileBytes / 1024) + " KB.");
                }

                xml = File.ReadAllText(path, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
            {
                return Failed(path, WorkoutFileProblem.Unreadable, ex.Message);
            }

            try
            {
                ZwoParseResult parsed = ZwoParser.ParseWithWarnings(xml, id);
                Workout workout = parsed.Workout;
                var warnings = parsed.Warnings.ToList();
                int unnamed = warnings.FindIndex(w => w.StartsWith(NoNameWarning, StringComparison.Ordinal));
                if (unnamed >= 0)
                {
                    string name = Path.GetFileNameWithoutExtension(fileName);
                    workout = new Workout(workout.Id, name, workout.Blocks, workout.Author, workout.Description, workout.SportType, workout.Tags);
                    warnings[unnamed] = "The workout has no name; it is called '" + name + "' after its file.";
                }

                return new WorkoutFileImportResult(path, workout, WorkoutFileProblem.None, null, warnings.AsReadOnly());
            }
            catch (Exception ex) when (ex is WorkoutFormatException || ex is ArgumentException || ex is FormatException || ex is OverflowException)
            {
                return Failed(path, WorkoutFileProblem.Invalid, ex.Message);
            }
        }

        private static WorkoutFileImportResult Failed(string path, WorkoutFileProblem problem, string error)
        {
            return new WorkoutFileImportResult(path, null, problem, error, Array.Empty<string>());
        }
    }
}
