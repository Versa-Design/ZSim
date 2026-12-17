#nullable enable
using System.IO;
using NUnit.Framework;
using UnityEngine;
using ZSim.Core.Workouts;
using ZSim.Core.Workouts.Zwo;
using ZSim.Unity.App;

namespace ZSim.Unity.Tests.Editor
{
    /// <summary>Files out of the app, on the paths the editor can run (the Android plugin needs a device).</summary>
    public class FileExportEditModeTests
    {
        /// <summary>The runtime's logger is made before the first scene loads, which EditMode never does.</summary>
        [SetUp]
        public void GiveTheRuntimeALogger()
        {
            if (ZSimRuntime.Log == null)
            {
                typeof(ZSimRuntime).GetProperty(nameof(ZSimRuntime.Log))!.SetValue(null, new ZSim.Core.Diagnostics.StructuredLogger());
            }
        }

        [Test]
        public void ABuiltInWorkoutExportsToAZwoThatImportsWithTheSameBlocks()
        {
            foreach (Workout workout in WorkoutLibrary.All)
            {
                string? path = AppWorkouts.ExportFile(workout, out string? error);
                Assert.That(path, Is.Not.Null, workout.Id + ": " + error);
                Assert.That(Path.GetExtension(path), Is.EqualTo(".zwo"));
                Workout again = ZwoParser.Parse(File.ReadAllText(path!), workout.Id);
                Assert.That(again.Name, Is.EqualTo(workout.Name), workout.Id);
                Assert.That(again.Blocks.Count, Is.EqualTo(workout.Blocks.Count), workout.Id);
                Assert.That(again.TotalDurationS, Is.EqualTo(workout.TotalDurationS).Within(0.5), workout.Id);
                for (int i = 0; i < workout.Blocks.Count; i++)
                {
                    Assert.That(again.Blocks[i].Type, Is.EqualTo(workout.Blocks[i].Type), workout.Id + " block " + i);
                    Assert.That(again.Blocks[i].DurationS, Is.EqualTo(workout.Blocks[i].DurationS).Within(0.5), workout.Id + " block " + i);
                }
            }
        }

        [Test]
        public void SavingAFileThatIsNotThereSaysSoInOneLine()
        {
            FileOutcome outcome = FileExport.Save(Path.Combine(Application.temporaryCachePath, "no-such-ride.fit"), FileKind.Ride);

            Assert.That(outcome.Ok, Is.False);
            Assert.That(outcome.Message, Does.Contain("no-such-ride.fit"));
            Assert.That(outcome.Message, Does.Not.Contain("\n"));
        }

        [Test]
        public void TheEditorHasNoShareMenuAndSavesToDownloadOrPictures()
        {
            Assert.That(FileExport.CanShare, Is.False, "SHARE is Android's share menu");
            Assert.That(FileExport.Share("any.fit", FileKind.Ride).Ok, Is.False);
            Assert.That(FileExport.SaveFolder(FileKind.Ride), Is.EqualTo("Download/ZSim"));
            Assert.That(FileExport.SaveFolder(FileKind.Workout), Is.EqualTo("Download/ZSim"));
            Assert.That(FileExport.SaveFolder(FileKind.Image), Is.EqualTo("Pictures/ZSim"));
        }
    }
}
