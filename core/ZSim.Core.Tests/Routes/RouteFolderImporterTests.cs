#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Import;
using ZSim.Core.Routes.Library;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>The drop-in routes folder: GPX and route.json files, the cache, the elevation filler, failures and library registration.</summary>
    [TestFixture]
    public class RouteFolderImporterTests
    {
        private const string HillLoop = "synthetic-hill-loop.gpx";
        private const string WallRoute = "synthetic-wall-route.gpx";
        private const string CoastFixture = "fixture-coast-loop.route.json";

        private string _folder = string.Empty;

        [SetUp]
        public void CreateFolder()
        {
            _folder = Path.Combine(Path.GetTempPath(), "zsim-routes-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
        }

        [TearDown]
        public void DeleteFolder()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        private string Copy(string fixture, string? asName = null)
        {
            string target = Path.Combine(_folder, asName ?? fixture);
            File.Copy(TestRoutes.TestDataPath("routes", fixture), target);
            return target;
        }

        private string Write(string name, string text)
        {
            string path = Path.Combine(_folder, name);
            File.WriteAllText(path, text, new UTF8Encoding(false));
            return path;
        }

        /// <summary>A 2 km straight track north from the GPX test origin without any elevation.</summary>
        private static string FlatTrackWithoutElevation(string name = "No elevation")
        {
            return GpxText.Track(Enumerable.Range(0, 81).Select(i => GpxText.Local(0.0, 25.0 * i, null)), name);
        }

        // ---- GPX files -----------------------------------------------------------------------------------------------

        [Test]
        public void TheTwoFixturesImportAndAMalformedFileFailsOnItsOwn()
        {
            Copy(HillLoop);
            Copy(WallRoute);
            Write("broken.gpx", "<?xml version=\"1.0\"?><gpx version=\"1.1\"><trk><trkseg><trkpt lat=\"45\" lon=\"7\"></trkseg></gpx>");

            RouteFolderImportReport report = new RouteFolderImporter().ImportFolder(_folder);

            Assert.That(report.Files.Select(f => f.FileName), Is.EqualTo(new[] { "broken.gpx", HillLoop, WallRoute }));
            RouteFileImportResult broken = report.Files[0];
            RouteFileImportResult hill = report.Files[1];
            RouteFileImportResult wall = report.Files[2];
            Assert.Multiple(() =>
            {
                Assert.That(report.SucceededCount, Is.EqualTo(2));
                Assert.That(report.FailedCount, Is.EqualTo(1));
                Assert.That(report.Failures.Single(), Is.SameAs(broken));
                Assert.That(broken.Succeeded, Is.False);
                Assert.That(broken.Error, Does.Contain("not well-formed"));
                Assert.That(broken.Route, Is.Null);
                Assert.That(broken.Descriptor, Is.Null);
                Assert.That(broken.Kind, Is.EqualTo(RouteFileKind.Gpx));

                Assert.That(hill.Succeeded, Is.True, hill.Error);
                Assert.That(hill.Route!.Id, Is.EqualTo("custom_synthetic_hill_loop"));
                Assert.That(hill.Route.Name, Is.EqualTo("Synthetic hill loop"), "the track's name");
                Assert.That(hill.Route.IsClosedLoop, Is.True);
                Assert.That(hill.Route.AscentM, Is.InRange(50.0, 62.0));
                Assert.That(RouteValidator.Validate(hill.Route).IsValid, Is.True);
                Assert.That(hill.FromCache, Is.False);

                Assert.That(wall.Succeeded, Is.True, wall.Error);
                Assert.That(wall.Route!.Id, Is.EqualTo("custom_synthetic_wall_route"));
                Assert.That(wall.Warnings, Has.None.Contain("cache"));
            });
        }

        [Test]
        public void ImportedFilesGetCustomDescriptors()
        {
            Copy(HillLoop);
            Copy(WallRoute);

            RouteFolderImportReport report = new RouteFolderImporter().ImportFolder(_folder);
            RouteDescriptor hill = report.Files[0].Descriptor!;
            RouteDescriptor wall = report.Files[1].Descriptor!;

            Assert.Multiple(() =>
            {
                Assert.That(hill.Id, Is.EqualTo("custom_synthetic_hill_loop"));
                Assert.That(hill.Category, Is.EqualTo(RouteCategory.Custom));
                Assert.That(hill.Source, Is.EqualTo(RouteSourceKind.GpxImport));
                Assert.That(hill.Attribution, Is.EqualTo("User-supplied file " + HillLoop + "."));
                Assert.That(hill.Description, Does.StartWith("Imported from " + HillLoop + ": 3.0 km loop, "));
                Assert.That(hill.IsLoop, Is.True);
                Assert.That(hill.LengthM, Is.EqualTo(report.Files[0].Route!.LengthM));
                Assert.That(hill.AscentM, Is.EqualTo(report.Files[0].Route!.AscentM));
                Assert.That(hill.Difficulty, Is.EqualTo(1));
                Assert.That(hill.WorldTheme, Is.EqualTo(RouteWorldTheme.Mountain), "18 m of climbing per kilometre");
                Assert.That(wall.IsLoop, Is.False);
                Assert.That(wall.Name, Is.EqualTo("Synthetic wall route"));
                Assert.That(wall.WorldTheme, Is.EqualTo(RouteWorldTheme.Mountain), "a 30 % wall");
            });
        }

        [Test]
        public void TheCacheIsWrittenNextToTheFileAndReadOnTheNextScan()
        {
            string gpx = Copy(HillLoop);
            var importer = new RouteFolderImporter();

            RouteFileImportResult first = importer.ImportFolder(_folder).Files.Single();
            string cache = gpx + ".route.json";

            Assert.Multiple(() =>
            {
                Assert.That(first.CachePath, Is.EqualTo(cache));
                Assert.That(RouteFolderImporter.CachePathFor(gpx), Is.EqualTo(cache));
                Assert.That(File.Exists(cache), Is.True);
                Assert.That(File.ReadAllText(cache), Is.EqualTo(RouteJson.ToJson(first.Route!)));
            });

            RouteFolderImportReport second = importer.ImportFolder(_folder);

            Assert.Multiple(() =>
            {
                Assert.That(second.Files.Count, Is.EqualTo(1), "the cache is not a route of its own");
                Assert.That(second.Files[0].FromCache, Is.True);
                Assert.That(second.Files[0].CachePath, Is.EqualTo(cache));
                Assert.That(RouteJson.ToJson(second.Files[0].Route!), Is.EqualTo(RouteJson.ToJson(first.Route!)));
                Assert.That(second.Files[0].Descriptor!.Source, Is.EqualTo(RouteSourceKind.GpxImport));
            });
        }

        [Test]
        public void AGpxFileNewerThanItsCacheIsImportedAgain()
        {
            string gpx = Copy(HillLoop);
            var importer = new RouteFolderImporter();
            importer.ImportFolder(_folder);
            File.SetLastWriteTimeUtc(RouteFolderImporter.CachePathFor(gpx), File.GetLastWriteTimeUtc(gpx).AddMinutes(-10));

            RouteFileImportResult result = importer.ImportFolder(_folder).Files.Single();

            Assert.Multiple(() =>
            {
                Assert.That(result.Succeeded, Is.True);
                Assert.That(result.FromCache, Is.False);
                Assert.That(File.GetLastWriteTimeUtc(RouteFolderImporter.CachePathFor(gpx)), Is.GreaterThanOrEqualTo(File.GetLastWriteTimeUtc(gpx)), "the cache was rewritten");
            });
        }

        [Test]
        public void AnUnreadableCacheIsRebuilt()
        {
            string gpx = Copy(HillLoop);
            string cache = Write(HillLoop + ".route.json", "{ this is not json");
            File.SetLastWriteTimeUtc(cache, File.GetLastWriteTimeUtc(gpx).AddMinutes(5));

            RouteFileImportResult result = new RouteFolderImporter().ImportFolder(_folder).Files.Single();

            Assert.Multiple(() =>
            {
                Assert.That(result.Succeeded, Is.True);
                Assert.That(result.FromCache, Is.False);
                Assert.That(result.Warnings, Has.Some.Contain("cache could not be read"));
                Assert.That(RouteJson.LoadFile(cache).Id, Is.EqualTo("custom_synthetic_hill_loop"));
            });
        }

        [Test]
        public void TheCacheCanBeSwitchedOff()
        {
            string gpx = Copy(HillLoop);

            RouteFileImportResult unwritten = new RouteFolderImporter { WriteCache = false }.ImportFolder(_folder).Files.Single();

            Assert.Multiple(() =>
            {
                Assert.That(unwritten.Succeeded, Is.True);
                Assert.That(unwritten.CachePath, Is.Null);
                Assert.That(File.Exists(RouteFolderImporter.CachePathFor(gpx)), Is.False);
            });

            new RouteFolderImporter().ImportFolder(_folder);
            RouteFileImportResult unused = new RouteFolderImporter { UseCache = false }.ImportFolder(_folder).Files.Single();

            Assert.That(unused.FromCache, Is.False);
        }

        [Test]
        public void ACacheWhoseGpxFileIsGoneIsIgnored()
        {
            string gpx = Copy(HillLoop);
            new RouteFolderImporter().ImportFolder(_folder);
            File.Delete(gpx);

            RouteFolderImportReport report = new RouteFolderImporter().ImportFolder(_folder);

            Assert.Multiple(() =>
            {
                Assert.That(report.Files, Is.Empty);
                Assert.That(File.Exists(RouteFolderImporter.CachePathFor(gpx)), Is.True, "the importer never deletes files in the rider's folder");
            });
        }

        [Test]
        public void TwoFilesWithTheSameIdKeepTheFirst()
        {
            Copy(HillLoop, "my-ride.gpx");
            Copy(WallRoute, "my_ride.gpx");

            RouteFolderImportReport report = new RouteFolderImporter().ImportFolder(_folder);

            Assert.Multiple(() =>
            {
                Assert.That(report.Files.Select(f => f.FileName), Is.EqualTo(new[] { "my-ride.gpx", "my_ride.gpx" }));
                Assert.That(report.Files[0].Succeeded, Is.True);
                Assert.That(report.Files[0].Route!.Id, Is.EqualTo("custom_my_ride"));
                Assert.That(report.Files[1].Succeeded, Is.False);
                Assert.That(report.Files[1].Error, Does.Contain("custom_my_ride").And.Contain("my-ride.gpx"));
            });
        }

        [Test]
        public void IdsComeFromTheFileName()
        {
            Assert.Multiple(() =>
            {
                Assert.That(RouteFolderImporter.IdForFile("Mi Ruta 2.GPX"), Is.EqualTo("custom_mi_ruta_2"));
                Assert.That(RouteFolderImporter.IdForFile("2026-06-14 Morning ride.gpx"), Is.EqualTo("custom_2026_06_14_morning_ride"));
                Assert.That(RouteFolderImporter.IdForFile("ñ.gpx"), Is.EqualTo("custom_route"));
                Assert.That(RouteFolderImporter.IdForFile(new string('x', 100) + ".gpx").Length, Is.EqualTo(RouteDescriptor.MaxIdLength));
                Assert.That(RouteDescriptor.IsValidId(RouteFolderImporter.IdForFile(new string('x', 100) + ".gpx")), Is.True);
            });
        }

        // ---- route.json files ----------------------------------------------------------------------------------------

        [Test]
        public void RouteJsonFilesAreLoadedAsTheyAre()
        {
            Copy(CoastFixture);

            RouteFileImportResult result = new RouteFolderImporter().ImportFolder(_folder).Files.Single();

            Assert.Multiple(() =>
            {
                Assert.That(result.Succeeded, Is.True, result.Error);
                Assert.That(result.Kind, Is.EqualTo(RouteFileKind.RouteJson));
                Assert.That(result.Route!.Id, Is.EqualTo("fixture_coast_loop"));
                Assert.That(result.CachePath, Is.Null);
                Assert.That(result.Descriptor!.Category, Is.EqualTo(RouteCategory.Custom));
                Assert.That(result.Descriptor.Source, Is.EqualTo(RouteSourceKind.Authored));
                Assert.That(result.Descriptor.Name, Is.EqualTo("Coast Loop (test fixture)"));
                Assert.That(result.Descriptor.Attribution, Is.EqualTo("User-supplied file " + CoastFixture + "."));
                Assert.That(result.Descriptor.Description, Does.StartWith("Route file " + CoastFixture));
            });
        }

        [Test]
        public void ABrokenOrBadlyNamedRouteJsonFails()
        {
            Write("broken.route.json", "{ \"id\": \"broken\", \"samples\": [ ");
            string valid = File.ReadAllText(TestRoutes.TestDataPath("routes", CoastFixture));
            Write("renamed.route.json", valid.Replace("\"fixture_coast_loop\"", "\"Coast-Loop\""));

            RouteFolderImportReport report = new RouteFolderImporter().ImportFolder(_folder);

            Assert.Multiple(() =>
            {
                Assert.That(report.FailedCount, Is.EqualTo(2));
                Assert.That(report.Files[0].Error, Does.Contain("not valid JSON"));
                Assert.That(report.Files[1].Error, Does.Contain("'Coast-Loop' is not valid"));
            });
        }

        // ---- the library ---------------------------------------------------------------------------------------------

        [Test]
        public void SuccessfulFilesAreRegisteredAsCustomRoutes()
        {
            Copy(HillLoop);
            Copy(CoastFixture);
            Write("broken.gpx", "not xml at all");
            RouteLibrary library = RouteLibrary.CreateBuiltIn();

            RouteFolderImportReport report = new RouteFolderImporter().ImportFolder(_folder, library);

            Assert.Multiple(() =>
            {
                Assert.That(report.SucceededCount, Is.EqualTo(2));
                Assert.That(library.GetByCategory(RouteCategory.Custom).Select(d => d.Id), Is.EquivalentTo(new[] { "custom_synthetic_hill_loop", "fixture_coast_loop" }));
                Assert.That(library.IsLoaded("custom_synthetic_hill_loop"), Is.True);
                Assert.That(library.GetRoute("fixture_coast_loop"), Is.SameAs(report.Files.Single(f => f.Kind == RouteFileKind.RouteJson).Route));
                Assert.That(library.Count, Is.EqualTo(31));
            });

            new RouteFolderImporter().ImportFolder(_folder, library);

            Assert.That(library.Count, Is.EqualTo(31), "a rescan replaces the custom routes");
        }

        [Test]
        public void ABuiltInIdCannotBeTakenOver()
        {
            string valid = File.ReadAllText(TestRoutes.TestDataPath("routes", CoastFixture));
            Write("impostor.route.json", valid.Replace("\"fixture_coast_loop\"", "\"city_old_town\""));
            RouteLibrary library = RouteLibrary.CreateBuiltIn();

            RouteFileImportResult result = new RouteFolderImporter().ImportFolder(_folder, library).Files.Single();

            Assert.Multiple(() =>
            {
                Assert.That(result.Succeeded, Is.False);
                Assert.That(result.Error, Does.Contain("built-in route 'Old Town Circuit'"));
                Assert.That(library.TryGetDescriptor("city_old_town", out RouteDescriptor? kept), Is.True);
                Assert.That(kept!.Category, Is.EqualTo(RouteCategory.Others));
            });
        }

        [Test]
        public void AMissingFolderIsAnError()
        {
            var importer = new RouteFolderImporter();

            Assert.Multiple(() =>
            {
                Assert.Throws<DirectoryNotFoundException>(() => importer.ImportFolder(Path.Combine(_folder, "nope")));
                Assert.Throws<ArgumentNullException>(() => importer.ImportFolder(null!));
                Assert.Throws<ArgumentNullException>(() => importer.ImportFolder(_folder, null!));
            });
        }

        [Test]
        public void OtherFilesAreIgnored()
        {
            Write("notes.txt", "hello");
            Write("ride.fit", "binary");
            Directory.CreateDirectory(Path.Combine(_folder, "sub"));
            File.Copy(TestRoutes.TestDataPath("routes", HillLoop), Path.Combine(_folder, "sub", HillLoop));

            Assert.That(new RouteFolderImporter().ImportFolder(_folder).Files, Is.Empty);
        }

        // ---- elevation ------------------------------------------------------------------------------------------------

        [Test]
        public void MissingElevationsAreAskedOfTheFiller()
        {
            Write("flat.gpx", FlatTrackWithoutElevation());
            var filler = new RampFiller();

            RouteFileImportResult filled = new RouteFolderImporter(null, filler).ImportFolder(_folder).Files.Single();

            Assert.Multiple(() =>
            {
                Assert.That(filler.Calls, Is.EqualTo(1));
                Assert.That(filled.Succeeded, Is.True, filled.Error);
                Assert.That(filled.Route!.AscentM, Is.EqualTo(100.0).Within(1.0), "the filler's 5 % ramp over 2 km");
                Assert.That(filled.Warnings, Has.Some.Contain("81 of the 81 missing elevations were filled in by ramp"));
            });
        }

        [Test]
        public void WithoutAFillerAFileWithoutElevationImportsFlat()
        {
            Write("flat.gpx", FlatTrackWithoutElevation());

            RouteFileImportResult result = new RouteFolderImporter().ImportFolder(_folder).Files.Single();

            Assert.Multiple(() =>
            {
                Assert.That(result.Succeeded, Is.True, result.Error);
                Assert.That(result.Route!.AscentM, Is.EqualTo(0.0));
                Assert.That(result.Warnings, Has.Some.Contain("no elevation data"));
                Assert.That(new RouteFolderImporter().ElevationFiller, Is.SameAs(NoElevationFiller.Instance));
                Assert.That(NoElevationFiller.Instance.Name, Is.EqualTo("none"));
            });
        }

        [Test]
        public void TheFillerOnlyReplacesMissingElevations()
        {
            var points = Enumerable.Range(0, 41).Select(i => GpxText.Local(0.0, 25.0 * i, i < 20 ? 300.0 : (double?)null)).ToList();
            string gpx = GpxText.Track(points, "Half known");

            GpxImportResult result = GpxImporter.Import(gpx, null, new ConstantFiller(305.0));

            Assert.Multiple(() =>
            {
                Assert.That(result.Route.GetSample(0).Y, Is.EqualTo(300.0).Within(0.01), "known elevations are kept");
                Assert.That(result.Route.GetSample(result.Route.SampleCount - 1).Y, Is.EqualTo(305.0).Within(0.01), "missing ones are filled");
                Assert.That(result.Warnings, Has.Some.Contain("21 of the 21 missing elevations were filled in by constant"));
            });
        }

        [Test]
        public void TheFillerIsNotAskedWhenNothingIsMissing()
        {
            var filler = new RampFiller();

            GpxImporter.Import(GpxText.Track(GpxText.NorthLine(21, 25.0, 10.0, 0.5)), null, filler);

            Assert.That(filler.Calls, Is.EqualTo(0));
        }

        [Test]
        public void AFillerThatLosesPointsIsAnError()
        {
            Assert.Throws<InvalidOperationException>(() => GpxImporter.Import(FlatTrackWithoutElevation(), null, new DroppingFiller()));
        }

        [Test]
        public void TheGpxNameCanBeReadOnItsOwn()
        {
            Assert.Multiple(() =>
            {
                Assert.That(GpxImporter.ReadName(GpxText.Track(GpxText.NorthLine(3, 25.0, 0.0, 0.0), "Morning loop")), Is.EqualTo("Morning loop"));
                Assert.That(GpxImporter.ReadName(GpxText.Track(GpxText.NorthLine(3, 25.0, 0.0, 0.0), null)), Is.Null);
            });
        }

        // ---- scenery guess -------------------------------------------------------------------------------------------

        [Test]
        public void TheSceneryIsGuessedFromTheShapeOfTheRoute()
        {
            RouteTrack hill = GpxImporter.ImportFile(TestRoutes.TestDataPath("routes", HillLoop)).Route;
            RouteTrack flatLoop = GpxImporter.Import(GpxText.Track(GpxText.Circle(800.0, 200, true, 3.0, _ => 5.0))).Route;
            RouteTrack flatRoad = GpxImporter.Import(GpxText.Track(GpxText.NorthLine(601, 25.0, 5.0, 0.0))).Route;

            Assert.Multiple(() =>
            {
                Assert.That(RouteFolderImporter.GuessWorldTheme(hill), Is.EqualTo(RouteWorldTheme.Mountain));
                Assert.That(flatLoop.IsClosedLoop, Is.True);
                Assert.That(RouteFolderImporter.GuessWorldTheme(flatLoop), Is.EqualTo(RouteWorldTheme.City), "a flat 5 km loop");
                Assert.That(RouteFolderImporter.GuessWorldTheme(flatRoad), Is.EqualTo(RouteWorldTheme.Coast), "a flat 15 km road");
            });
        }

        /// <summary>Fills every missing elevation with a 5 % ramp northwards from 100 m at the test origin.</summary>
        private sealed class RampFiller : IElevationFiller
        {
            public int Calls { get; private set; }

            public string Name
            {
                get { return "ramp"; }
            }

            public IReadOnlyList<GpxPoint> Fill(IReadOnlyList<GpxPoint> points)
            {
                Calls++;
                return points
                    .Select(p => new GpxPoint(p.LatDeg, p.LonDeg, 100.0 + (0.05 * (p.LatDeg - GpxText.OriginLat) * GpxText.MetresPerDegree)))
                    .ToList();
            }
        }

        private sealed class ConstantFiller : IElevationFiller
        {
            private readonly double _elevationM;

            public ConstantFiller(double elevationM)
            {
                _elevationM = elevationM;
            }

            public string Name
            {
                get { return "constant"; }
            }

            public IReadOnlyList<GpxPoint> Fill(IReadOnlyList<GpxPoint> points)
            {
                return points.Select(p => new GpxPoint(p.LatDeg, p.LonDeg, _elevationM)).ToList();
            }
        }

        private sealed class DroppingFiller : IElevationFiller
        {
            public string Name
            {
                get { return "dropping"; }
            }

            public IReadOnlyList<GpxPoint> Fill(IReadOnlyList<GpxPoint> points)
            {
                return points.Skip(1).ToList();
            }
        }
    }
}
