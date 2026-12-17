#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ZSim.Core.Routes.Library;

namespace ZSim.Core.Routes.Import
{
    /// <summary>The kind of file a <see cref="RouteFileImportResult"/> is about.</summary>
    public enum RouteFileKind
    {
        Gpx = 0,
        RouteJson = 1,
    }

    /// <summary>What happened to one file of the routes folder.</summary>
    public sealed class RouteFileImportResult
    {
        internal RouteFileImportResult(
            string sourcePath,
            RouteFileKind kind,
            RouteTrack? route,
            RouteDescriptor? descriptor,
            string? cachePath,
            bool fromCache,
            string? error,
            IReadOnlyList<string> warnings)
        {
            SourcePath = sourcePath;
            Kind = kind;
            Route = route;
            Descriptor = descriptor;
            CachePath = cachePath;
            FromCache = fromCache;
            Error = error;
            Warnings = warnings;
        }

        /// <summary>The GPX or route.json file.</summary>
        public string SourcePath { get; }

        public string FileName
        {
            get { return Path.GetFileName(SourcePath); }
        }

        public RouteFileKind Kind { get; }

        public bool Succeeded
        {
            get { return Error == null; }
        }

        /// <summary>Why the file could not be used, in plain words; null when it succeeded.</summary>
        public string? Error { get; }

        /// <summary>The route; null when the file failed.</summary>
        public RouteTrack? Route { get; }

        /// <summary>The route's descriptor (category <see cref="RouteCategory.Custom"/>); null when the file failed.</summary>
        public RouteDescriptor? Descriptor { get; }

        /// <summary>For a GPX file, the route.json cache next to it (written or read); null when there is none.</summary>
        public string? CachePath { get; }

        /// <summary>True when a GPX file's route came from its up-to-date cache instead of a new import.</summary>
        public bool FromCache { get; }

        /// <summary>What the importer repaired or assumed, for the import dialog and the log.</summary>
        public IReadOnlyList<string> Warnings { get; }

        public override string ToString()
        {
            return FileName + ": " + (Succeeded ? "ok" + (FromCache ? " (cache)" : string.Empty) : "failed, " + Error);
        }
    }

    /// <summary>The outcome of <see cref="RouteFolderImporter.ImportFolder(string)"/>: one result per file, in file name order.</summary>
    public sealed class RouteFolderImportReport
    {
        internal RouteFolderImportReport(string folderPath, IReadOnlyList<RouteFileImportResult> files)
        {
            FolderPath = folderPath;
            Files = files;
        }

        public string FolderPath { get; }

        public IReadOnlyList<RouteFileImportResult> Files { get; }

        public int SucceededCount
        {
            get { return Files.Count(f => f.Succeeded); }
        }

        public int FailedCount
        {
            get { return Files.Count(f => !f.Succeeded); }
        }

        /// <summary>The files that failed.</summary>
        public IEnumerable<RouteFileImportResult> Failures
        {
            get { return Files.Where(f => !f.Succeeded); }
        }
    }

    /// <summary>
    /// The drop-in routes folder: every <c>*.gpx</c> and <c>*.route.json</c> file in it (not in subfolders) becomes a route of
    /// category <see cref="RouteCategory.Custom"/>, and every file gets a result, so one bad file never stops the others.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item><description><b>GPX</b> files go through <see cref="GpxImporter"/> with <see cref="Options"/> (whose id and name are
    /// replaced: the id is <c>custom_</c> plus the file name in lower case, the name the track's, else the file's) and
    /// <see cref="ElevationFiller"/> for points without elevation. The route is cached next to the file as
    /// <c>&lt;file&gt;.gpx.route.json</c> (<see cref="CachePathFor"/>); the next scan reads the cache instead while it is at
    /// least as new as the GPX file. A cache whose GPX file is gone is ignored.</description></item>
    /// <item><description><b>route.json</b> files are read and validated as they are and keep their own id, which must be a valid
    /// route id.</description></item>
    /// <item><description>Descriptors: <see cref="RouteSourceKind.GpxImport"/> or <see cref="RouteSourceKind.Authored"/>, the scenery
    /// from <see cref="GuessWorldTheme"/>, the difficulty from <see cref="RouteDifficulty.Estimate(RouteTrack)"/>, the credit
    /// "User-supplied file ...". Licensing: only the rider's own files belong here; the app ships no race GPX files.</description></item>
    /// </list>
    /// </remarks>
    public sealed class RouteFolderImporter
    {
        /// <summary>Appended to a GPX file name to name its cache: <c>ride.gpx</c> is cached as <c>ride.gpx.route.json</c>.</summary>
        public const string CacheSuffix = ".route.json";

        /// <summary>The prefix of the ids given to GPX files.</summary>
        public const string IdPrefix = "custom_";

        private const string GpxExtension = ".gpx";

        public RouteFolderImporter(GpxImportOptions? options = null, IElevationFiller? elevationFiller = null)
        {
            Options = options ?? new GpxImportOptions();
            ElevationFiller = elevationFiller ?? NoElevationFiller.Instance;
        }

        /// <summary>The GPX import settings for every file; <see cref="GpxImportOptions.Id"/> and <see cref="GpxImportOptions.Name"/> are ignored.</summary>
        public GpxImportOptions Options { get; }

        /// <summary>Asked for the elevations a GPX file lacks; <see cref="NoElevationFiller"/> by default.</summary>
        public IElevationFiller ElevationFiller { get; }

        /// <summary>Write the route.json cache next to every imported GPX file (default true). A failed write is only a warning.</summary>
        public bool WriteCache { get; set; } = true;

        /// <summary>Read an up-to-date cache instead of importing the GPX file again (default true).</summary>
        public bool UseCache { get; set; } = true;

        /// <summary>The cache file of a GPX file.</summary>
        public static string CachePathFor(string gpxPath)
        {
            if (gpxPath == null)
            {
                throw new ArgumentNullException(nameof(gpxPath));
            }

            return gpxPath + CacheSuffix;
        }

        /// <summary>The route id of a GPX file: <c>custom_</c> plus the file name without extension in lower-case letters, digits and underscores.</summary>
        public static string IdForFile(string fileName)
        {
            if (fileName == null)
            {
                throw new ArgumentNullException(nameof(fileName));
            }

            string slug = GpxImporter.Slug(Path.GetFileNameWithoutExtension(fileName));
            string id = IdPrefix + slug;
            return id.Length <= RouteDescriptor.MaxIdLength ? id : id.Substring(0, RouteDescriptor.MaxIdLength).TrimEnd('_');
        }

        /// <summary>
        /// The scenery for a route nobody described: <see cref="RouteWorldTheme.Mountain"/> when it climbs 15 m per kilometre or more
        /// or has a ramp of 6 % or more, else <see cref="RouteWorldTheme.City"/> for a loop of 10 km or less, else
        /// <see cref="RouteWorldTheme.Coast"/>.
        /// </summary>
        public static RouteWorldTheme GuessWorldTheme(RouteTrack route)
        {
            if (route == null)
            {
                throw new ArgumentNullException(nameof(route));
            }

            double steepest = 0.0;
            foreach (RouteSample sample in route.Samples)
            {
                steepest = Math.Max(steepest, Math.Abs(sample.GradePercent));
            }

            double perKilometre = route.AscentM / Math.Max(route.LengthM / 1000.0, 1e-3);
            if (perKilometre >= 15.0 || steepest >= 6.0)
            {
                return RouteWorldTheme.Mountain;
            }

            return route.IsClosedLoop && route.LengthM <= 10000.0 ? RouteWorldTheme.City : RouteWorldTheme.Coast;
        }

        /// <summary>Imports every route file of the folder. Throws <see cref="DirectoryNotFoundException"/> when the folder does not exist.</summary>
        public RouteFolderImportReport ImportFolder(string folderPath)
        {
            return Import(folderPath, null);
        }

        /// <summary>
        /// Imports every route file of the folder and registers the routes that succeed in <paramref name="library"/> (replacing
        /// custom routes of the same id). A file whose id belongs to a route of another category (a built-in route) fails instead.
        /// </summary>
        public RouteFolderImportReport ImportFolder(string folderPath, RouteLibrary library)
        {
            if (library == null)
            {
                throw new ArgumentNullException(nameof(library));
            }

            return Import(folderPath, library);
        }

        private RouteFolderImportReport Import(string folderPath, RouteLibrary? library)
        {
            if (folderPath == null)
            {
                throw new ArgumentNullException(nameof(folderPath));
            }

            if (!Directory.Exists(folderPath))
            {
                throw new DirectoryNotFoundException("The routes folder '" + folderPath + "' does not exist.");
            }

            string[] names = Directory.GetFiles(folderPath).Select(Path.GetFileName).Where(n => n != null).Select(n => n!).ToArray();
            IEnumerable<string> routeFiles = names
                .Where(n => IsGpx(n) || (IsRouteJson(n) && !IsCache(n)))
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n, StringComparer.Ordinal);

            var ids = new Dictionary<string, string>(StringComparer.Ordinal);
            var results = new List<RouteFileImportResult>();
            foreach (string name in routeFiles)
            {
                string path = Path.Combine(folderPath, name);
                results.Add(IsGpx(name) ? ImportGpx(path, ids, library) : ImportRouteJson(path, ids, library));
            }

            return new RouteFolderImportReport(folderPath, results);
        }

        private RouteFileImportResult ImportGpx(string path, Dictionary<string, string> ids, RouteLibrary? library)
        {
            var warnings = new List<string>();
            string fileName = Path.GetFileName(path);
            string cachePath = CachePathFor(path);
            try
            {
                string id = IdForFile(fileName);
                string? clash = Claim(ids, id, fileName, library);
                if (clash != null)
                {
                    return Failed(path, RouteFileKind.Gpx, clash, warnings);
                }

                RouteTrack? route = UseCache ? ReadCache(path, cachePath, id, warnings) : null;
                bool fromCache = route != null;
                string? writtenCache = fromCache ? cachePath : null;
                if (route == null)
                {
                    string xml = File.ReadAllText(path, Encoding.UTF8);
                    GpxImportOptions options = Options.Clone();
                    options.Id = id;
                    options.Name = GpxImporter.ReadName(xml) ?? Path.GetFileNameWithoutExtension(fileName);
                    GpxImportResult imported = GpxImporter.Import(xml, options, ElevationFiller);
                    warnings.AddRange(imported.Warnings);
                    route = imported.Route;
                    if (WriteCache)
                    {
                        try
                        {
                            RouteJson.SaveFile(route, cachePath);
                            writtenCache = cachePath;
                        }
                        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                        {
                            warnings.Add("The route.json cache could not be written (" + ex.Message + "); the file will be imported again next time.");
                        }
                    }
                }

                RouteDescriptor descriptor = Describe(route, fileName, RouteSourceKind.GpxImport);
                library?.Register(descriptor, route);
                return new RouteFileImportResult(path, RouteFileKind.Gpx, route, descriptor, writtenCache, fromCache, null, warnings);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                return Failed(path, RouteFileKind.Gpx, ex.Message, warnings);
            }
        }

        private static RouteFileImportResult ImportRouteJson(string path, Dictionary<string, string> ids, RouteLibrary? library)
        {
            var warnings = new List<string>();
            string fileName = Path.GetFileName(path);
            try
            {
                RouteTrack route = RouteJson.LoadFile(path);
                if (!RouteDescriptor.IsValidId(route.Id))
                {
                    return Failed(
                        path,
                        RouteFileKind.RouteJson,
                        "The route id '" + route.Id + "' is not valid: use lower-case letters, digits and underscores, starting with a letter.",
                        warnings);
                }

                string? clash = Claim(ids, route.Id, fileName, library);
                if (clash != null)
                {
                    return Failed(path, RouteFileKind.RouteJson, clash, warnings);
                }

                RouteDescriptor descriptor = Describe(route, fileName, RouteSourceKind.Authored);
                library?.Register(descriptor, route);
                return new RouteFileImportResult(path, RouteFileKind.RouteJson, route, descriptor, null, false, null, warnings);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                return Failed(path, RouteFileKind.RouteJson, ex.Message, warnings);
            }
        }

        /// <summary>Reads the cache when it is at least as new as the GPX file and holds a valid route with the expected id.</summary>
        private static RouteTrack? ReadCache(string gpxPath, string cachePath, string id, List<string> warnings)
        {
            if (!File.Exists(cachePath) || File.GetLastWriteTimeUtc(cachePath) < File.GetLastWriteTimeUtc(gpxPath))
            {
                return null;
            }

            try
            {
                RouteTrack cached = RouteJson.LoadFile(cachePath);
                if (string.Equals(cached.Id, id, StringComparison.Ordinal))
                {
                    return cached;
                }

                warnings.Add("The route.json cache held route '" + cached.Id + "' instead of '" + id + "'; the GPX file was imported again.");
            }
            catch (Exception ex) when (ex is RouteFormatException || ex is IOException || ex is UnauthorizedAccessException)
            {
                warnings.Add("The route.json cache could not be read (" + ex.Message + "); the GPX file was imported again.");
            }

            return null;
        }

        /// <summary>Reserves an id for a file; the reason when another file of the folder or a route of another category has it.</summary>
        private static string? Claim(Dictionary<string, string> ids, string id, string fileName, RouteLibrary? library)
        {
            if (ids.TryGetValue(id, out string? owner))
            {
                return "The route id '" + id + "' is already used by " + owner + " in this folder; rename one of the files.";
            }

            if (library != null && library.TryGetDescriptor(id, out RouteDescriptor? existing) && existing.Category != RouteCategory.Custom)
            {
                return "The route id '" + id + "' belongs to the built-in route '" + existing.Name + "'; rename the file.";
            }

            ids.Add(id, fileName);
            return null;
        }

        private static RouteDescriptor Describe(RouteTrack route, string fileName, RouteSourceKind source)
        {
            string distance = (route.LengthM / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " km" + (route.IsClosedLoop ? " loop" : string.Empty);
            string climbing = route.AscentM.ToString("0", CultureInfo.InvariantCulture) + " m of climbing";
            string description = (source == RouteSourceKind.GpxImport ? "Imported from " : "Route file ") + fileName + ": " + distance + ", " + climbing + ".";
            return new RouteDescriptor(
                route.Id,
                string.IsNullOrWhiteSpace(route.Name) ? route.Id : route.Name,
                RouteCategory.Custom,
                GuessWorldTheme(route),
                route.LengthM,
                route.AscentM,
                RouteDifficulty.Estimate(route),
                description,
                source,
                "User-supplied file " + fileName + ".",
                route.IsClosedLoop);
        }

        private static RouteFileImportResult Failed(string path, RouteFileKind kind, string error, List<string> warnings)
        {
            return new RouteFileImportResult(path, kind, null, null, null, false, error, warnings);
        }

        private static bool IsGpx(string name)
        {
            return string.Equals(Path.GetExtension(name), GpxExtension, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRouteJson(string name)
        {
            return name.EndsWith(CacheSuffix, StringComparison.OrdinalIgnoreCase) && name.Length > CacheSuffix.Length;
        }

        /// <summary>A GPX cache (<c>x.gpx.route.json</c>): read with its GPX file, never as a route of its own.</summary>
        private static bool IsCache(string name)
        {
            return name.EndsWith(GpxExtension + CacheSuffix, StringComparison.OrdinalIgnoreCase);
        }
    }
}
