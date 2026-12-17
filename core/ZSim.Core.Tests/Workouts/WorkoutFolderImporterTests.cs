#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ZSim.Core.Workouts;
using ZSim.Core.Workouts.Zwo;

namespace ZSim.Core.Tests.Workouts
{
    /// <summary>The drop-in workouts folder: the corpus, broken files, ids, the folder rules and the copy of a picked file.</summary>
    [TestFixture]
    public class WorkoutFolderImporterTests
    {
        private const string Steady = "<workout_file><name>Steady</name><workout><SteadyState Duration=\"600\" Power=\"0.7\"/></workout></workout_file>";

        private string _folder = string.Empty;

        [SetUp]
        public void CreateFolder()
        {
            _folder = Path.Combine(Path.GetTempPath(), "zsim-workouts-" + Guid.NewGuid().ToString("N"));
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

        private string Write(string name, string text)
        {
            string path = Path.Combine(_folder, name);
            File.WriteAllText(path, text, new UTF8Encoding(false));
            return path;
        }

        private void CopyCorpus()
        {
            foreach (string file in WorkoutTestSupport.CorpusFiles())
            {
                File.Copy(file, Path.Combine(_folder, Path.GetFileName(file)));
            }
        }

        // ---- the corpus ----------------------------------------------------------------------------------------------

        [Test]
        public void TheCorpusImportsAndTheMalformedFileFailsWithItsLine()
        {
            CopyCorpus();

            WorkoutFolderImportReport report = WorkoutFolderImporter.ImportFolder(_folder);

            Assert.Multiple(() =>
            {
                Assert.That(report.Files.Select(f => f.FileName), Is.EqualTo(WorkoutTestSupport.CorpusFiles().Select(Path.GetFileName)));
                Assert.That(report.Workouts, Has.Count.EqualTo(5));
                Assert.That(report.Failures, Has.Count.EqualTo(1));
                WorkoutFileImportResult malformed = report.Failures[0];
                Assert.That(malformed.FileName, Is.EqualTo("malformed-unclosed-block.zwo"));
                Assert.That(malformed.Problem, Is.EqualTo(WorkoutFileProblem.Invalid));
                Assert.That(malformed.Workout, Is.Null);
                Assert.That(malformed.Error, Does.Contain("line").IgnoreCase);
                Assert.That(report.Workouts.All(w => w.Id.StartsWith(WorkoutFolderImporter.IdPrefix, StringComparison.Ordinal)), Is.True);
                Assert.That(report.Workouts.All(w => WorkoutLibrary.CategoryOf(w) == WorkoutCategory.Imported), Is.True);
            });
        }

        [Test]
        public void AnImportedWorkoutKeepsItsOwnTextAndNeverTakesABuiltInId()
        {
            File.Copy(WorkoutTestSupport.CorpusFile("sweet-spot-2x20.zwo"), Path.Combine(_folder, "sweet-spot-2x20.zwo"));

            Workout imported = WorkoutFolderImporter.ImportFolder(_folder).Workouts.Single();
            Workout parsed = ZwoParser.ParseFile(WorkoutTestSupport.CorpusFile("sweet-spot-2x20.zwo")).Workout;

            Assert.Multiple(() =>
            {
                Assert.That(WorkoutLibrary.TryGet("sweet-spot-2x20", out _), Is.True, "the built-in id the file name would clash with");
                Assert.That(imported.Id, Is.EqualTo("imported-sweet-spot-2x20"));
                Assert.That(WorkoutLibrary.TryGet(imported.Id, out _), Is.False);
                Assert.That(imported.Name, Is.EqualTo("Sweet Spot 2x20 (corpus)"));
                Assert.That(imported.Description, Is.EqualTo(parsed.Description));
                Assert.That(imported.Tags, Is.EqualTo(parsed.Tags));
                Assert.That(imported.TotalDurationS, Is.EqualTo(parsed.TotalDurationS));
                Assert.That(imported.Blocks.Count, Is.EqualTo(parsed.Blocks.Count));
            });
        }

        [Test]
        public void TwoScansGiveTheSameWorkouts()
        {
            CopyCorpus();

            WorkoutFolderImportReport first = WorkoutFolderImporter.ImportFolder(_folder);
            WorkoutFolderImportReport second = WorkoutFolderImporter.ImportFolder(_folder);

            Assert.That(second.Files.Select(f => f.ToString()), Is.EqualTo(first.Files.Select(f => f.ToString())));
            Assert.That(second.Workouts.Select(w => w.Id + " " + w.TotalDurationS), Is.EqualTo(first.Workouts.Select(w => w.Id + " " + w.TotalDurationS)));
        }

        // ---- broken files --------------------------------------------------------------------------------------------

        [TestCase("empty.zwo", "")]
        [TestCase("not-xml.zwo", "this is not a workout")]
        [TestCase("wrong-root.zwo", "<gpx><trk/></gpx>")]
        [TestCase("no-workout.zwo", "<workout_file><name>x</name></workout_file>")]
        [TestCase("no-blocks.zwo", "<workout_file><name>x</name><workout></workout></workout_file>")]
        [TestCase("unknown-block.zwo", "<workout_file><name>x</name><workout><Swim Duration=\"60\"/></workout></workout_file>")]
        [TestCase("bad-duration.zwo", "<workout_file><name>x</name><workout><SteadyState Duration=\"-5\" Power=\"0.7\"/></workout></workout_file>")]
        [TestCase("dtd.zwo", "<?xml version=\"1.0\"?><!DOCTYPE a [<!ENTITY e \"x\">]><workout_file/>")]
        public void ABrokenFileIsInvalidAndTheOthersStillImport(string name, string text)
        {
            Write(name, text);
            Write("zz-good.zwo", Steady);

            WorkoutFolderImportReport report = WorkoutFolderImporter.ImportFolder(_folder);

            Assert.Multiple(() =>
            {
                Assert.That(report.Files, Has.Count.EqualTo(2));
                Assert.That(report.Files[0].Problem, Is.EqualTo(WorkoutFileProblem.Invalid));
                Assert.That(report.Files[0].Error, Is.Not.Null.And.Not.Empty);
                Assert.That(report.Workouts.Single().Name, Is.EqualTo("Steady"));
            });
        }

        [Test]
        public void ABinaryFileIsInvalid()
        {
            File.WriteAllBytes(Path.Combine(_folder, "garbage.zwo"), Enumerable.Range(0, 4096).Select(i => (byte)(i * 37 % 256)).ToArray());

            WorkoutFileImportResult result = WorkoutFolderImporter.ImportFolder(_folder).Files.Single();

            Assert.That(result.Problem, Is.EqualTo(WorkoutFileProblem.Invalid));
        }

        [Test]
        public void AFileAboveTheLimitIsRefusedBeforeReading()
        {
            var text = new StringBuilder("<workout_file><name>Huge</name><workout>");
            while (text.Length <= WorkoutFolderImporter.MaxFileBytes)
            {
                text.Append("<SteadyState Duration=\"60\" Power=\"0.7\"/>");
            }

            Write("huge.zwo", text.Append("</workout></workout_file>").ToString());

            WorkoutFileImportResult result = WorkoutFolderImporter.ImportFolder(_folder).Files.Single();

            Assert.Multiple(() =>
            {
                Assert.That(result.Problem, Is.EqualTo(WorkoutFileProblem.TooLarge));
                Assert.That(result.Error, Does.Contain("KB"));
            });
        }

        [Test]
        public void TwoFilesWithTheSameIdKeepTheFirstInNameOrder()
        {
            Write("Sweet Spot.zwo", Steady);
            Write("sweet-spot.zwo", Steady);

            WorkoutFolderImportReport report = WorkoutFolderImporter.ImportFolder(_folder);

            Assert.Multiple(() =>
            {
                Assert.That(report.Files.Select(f => f.FileName), Is.EqualTo(new[] { "Sweet Spot.zwo", "sweet-spot.zwo" }));
                Assert.That(report.Files[0].Succeeded, Is.True);
                Assert.That(report.Files[1].Problem, Is.EqualTo(WorkoutFileProblem.DuplicateName));
                Assert.That(report.Files[1].Error, Does.Contain("Sweet Spot.zwo"));
            });
        }

        [Test]
        public void AFileThatCannotBeOpenedIsUnreadable()
        {
            string path = Write("locked.zwo", Steady);
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                WorkoutFileImportResult result = WorkoutFolderImporter.ImportFolder(_folder).Files.Single();

                Assert.That(result.Problem, Is.EqualTo(WorkoutFileProblem.Unreadable));
            }
        }

        [Test]
        public void AWorkoutWithoutANameIsNamedAfterItsFile()
        {
            Write("My Tuesday Session.zwo", "<workout_file><workout><SteadyState Duration=\"600\" Power=\"0.7\"/></workout></workout_file>");

            WorkoutFileImportResult result = WorkoutFolderImporter.ImportFolder(_folder).Files.Single();

            Assert.Multiple(() =>
            {
                Assert.That(result.Workout!.Name, Is.EqualTo("My Tuesday Session"));
                Assert.That(result.Warnings.Single(), Does.Contain("My Tuesday Session"));
            });
        }

        // ---- the folder ----------------------------------------------------------------------------------------------

        [Test]
        public void OnlyZwoFilesOfTheFolderItselfAreRead()
        {
            Write("a.zwo", Steady);
            Write("b.ZWO", Steady);
            Write("c.zwo.txt", Steady);
            Write("readme.txt", "hello");
            Directory.CreateDirectory(Path.Combine(_folder, "old"));
            File.WriteAllText(Path.Combine(_folder, "old", "d.zwo"), Steady);

            WorkoutFolderImportReport report = WorkoutFolderImporter.ImportFolder(_folder);

            Assert.That(report.Files.Select(f => f.FileName), Is.EqualTo(new[] { "a.zwo", "b.ZWO" }));
        }

        [Test]
        public void AnEmptyFolderGivesNothingAndAMissingOneThrows()
        {
            Assert.That(WorkoutFolderImporter.ImportFolder(_folder).Files, Is.Empty);
            Assert.Throws<DirectoryNotFoundException>(() => WorkoutFolderImporter.ImportFolder(Path.Combine(_folder, "missing")));
        }

        [TestCase("Sweet Spot 2x20.zwo", "imported-sweet-spot-2x20")]
        [TestCase("Umbral 3×10 (versión fácil).zwo", "imported-umbral-3-10-version-facil")]
        [TestCase("--__.zwo", "imported-workout")]
        [TestCase("ÁRBOL.ZWO", "imported-arbol")]
        public void IdsAreSlugsOfTheFileName(string fileName, string id)
        {
            Assert.That(WorkoutFolderImporter.IdForFile(fileName), Is.EqualTo(id));
        }

        [Test]
        public void ALongFileNameGivesAnIdOfBoundedLength()
        {
            string id = WorkoutFolderImporter.IdForFile(string.Join(" ", Enumerable.Repeat("interval", 20)) + ".zwo");

            Assert.Multiple(() =>
            {
                Assert.That(id.Length, Is.LessThanOrEqualTo(WorkoutFolderImporter.IdPrefix.Length + WorkoutFolderImporter.MaxSlugLength));
                Assert.That(id, Does.Not.EndWith("-"));
                Assert.That(WorkoutFolderImporter.IsImportedId(id), Is.True);
                Assert.That(WorkoutFolderImporter.IsImportedId("sweet-spot-2x20"), Is.False);
            });
        }

        // ---- copying a picked file -------------------------------------------------------------------------------------

        [Test]
        public void APickedFileIsCopiedIntoANewFolderAndReplacesOneOfTheSameName()
        {
            string target = Path.Combine(_folder, "workouts");
            string source = Write("pick.zwo", Steady);

            string copy = WorkoutFolderImporter.CopyIntoFolder(source, target);
            File.WriteAllText(source, Steady.Replace("<name>Steady</name>", "<name>Changed</name>"));
            WorkoutFolderImporter.CopyIntoFolder(source, target);

            Assert.Multiple(() =>
            {
                Assert.That(copy, Is.EqualTo(Path.Combine(target, "pick.zwo")));
                Assert.That(WorkoutFolderImporter.ImportFolder(target).Workouts.Single().Name, Is.EqualTo("Changed"));
            });
        }

        [Test]
        public void AFileAlreadyInTheFolderIsLeftAsItIs()
        {
            string source = Write("here.zwo", Steady);

            Assert.That(WorkoutFolderImporter.CopyIntoFolder(source, _folder), Is.EqualTo(source));
            Assert.That(File.ReadAllText(source), Is.EqualTo(Steady));
        }

        [Test]
        public void OnlyExistingZwoFilesCanBeCopied()
        {
            string text = Write("route.gpx", "<gpx/>");

            Assert.Throws<ArgumentException>(() => WorkoutFolderImporter.CopyIntoFolder(text, Path.Combine(_folder, "w")));
            Assert.Throws<FileNotFoundException>(() => WorkoutFolderImporter.CopyIntoFolder(Path.Combine(_folder, "gone.zwo"), Path.Combine(_folder, "w")));
        }
    }
}
