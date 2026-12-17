#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;

namespace ZSim.Core.Tests.Routes.Worlds
{
    /// <summary>
    /// The W1 routes committed as <c>testdata/routes/w1/&lt;id&gt;.route.json</c> so reviewers and the world validator can read them
    /// without running the builder. The code is the source: these tests rebuild every route and compare it with the committed file
    /// (coordinates to the millimetre). The link tracks are not committed; <see cref="WorldNetworkTests"/> checks them. After an
    /// intended change of the map, regenerate with <c>ZSIM_UPDATE_TESTDATA=1 dotnet test core/ --filter W1RouteFilesTests</c>, bump
    /// the map's version if the geometry changed, and commit the result.
    /// </summary>
    [TestFixture]
    public class W1RouteFilesTests
    {
        private const string UpdateVariable = "ZSIM_UPDATE_TESTDATA";

        private static IEnumerable<TestCaseData> Routes()
        {
            return W1CostaAzahar.Network.Routes.Select(r => new TestCaseData(r.Id).SetArgDisplayNames(r.Id));
        }

        [TestCaseSource(nameof(Routes))]
        public void TheCommittedFileIsWhatTheBuilderWritesToday(string id)
        {
            W1CostaAzahar.Network.TryGetTrack(id, out RouteTrack? built);
            string path = TestRoutes.TestDataPath("routes", "w1", id + ".route.json");
            if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, RouteJson.ToJson(built!), new UTF8Encoding(false));
                Assert.Pass("Regenerated " + path);
            }

            Assert.That(File.Exists(path), Is.True, "missing " + path + "; create it with " + UpdateVariable + "=1");
            RouteTrack committed = RouteJson.LoadFile(path);
            string hint = "; if the change is intended, regenerate with " + UpdateVariable + "=1";
            Assert.Multiple(() =>
            {
                Assert.That((committed.Id, committed.Name, committed.World, committed.Version), Is.EqualTo((built!.Id, built.Name, built.World, built.Version)));
                Assert.That(committed.SampleCount, Is.EqualTo(built.SampleCount), "sample count" + hint);
                Assert.That(
                    committed.Segments.Select(s => (s.Id, s.Type, Math.Round(s.StartS, 1), Math.Round(s.EndS, 1))),
                    Is.EqualTo(built.Segments.Select(s => (s.Id, s.Type, Math.Round(s.StartS, 1), Math.Round(s.EndS, 1)))),
                    "segments" + hint);
                Assert.That(
                    committed.Junctions.Select(j => Math.Round(j.S, 1) + " " + j.Default + " " + j.ContinueTurn + " " + j.ContinueLabel + " " + string.Join(",", j.Branches.Select(b => b.Route + "@" + Math.Round(b.ToS, 1) + " " + b.Turn + " " + b.Label))),
                    Is.EqualTo(built.Junctions.Select(j => Math.Round(j.S, 1) + " " + j.Default + " " + j.ContinueTurn + " " + j.ContinueLabel + " " + string.Join(",", j.Branches.Select(b => b.Route + "@" + Math.Round(b.ToS, 1) + " " + b.Turn + " " + b.Label)))),
                    "junctions" + hint);
            });

            double worst = 0.0;
            for (int i = 0; i < Math.Min(committed.SampleCount, built!.SampleCount); i++)
            {
                RouteSample a = committed.GetSample(i);
                RouteSample b = built.GetSample(i);
                worst = Math.Max(worst, Math.Max(Math.Abs(a.S - b.S), Math.Max(Math.Abs(a.X - b.X), Math.Max(Math.Abs(a.Y - b.Y), Math.Abs(a.Z - b.Z)))));
            }

            Assert.That(worst, Is.LessThanOrEqualTo(0.002), "positions" + hint);
        }

        [Test]
        public void TheFolderHoldsExactlyTheRoutesOfTheMap()
        {
            string folder = TestRoutes.TestDataPath("routes", "w1");
            Assert.That(
                Directory.GetFiles(folder, "*.route.json").Select(f => Path.GetFileName(f)).OrderBy(f => f, StringComparer.Ordinal),
                Is.EqualTo(W1CostaAzahar.Network.Routes.Select(r => r.Id + ".route.json").OrderBy(f => f, StringComparer.Ordinal)));
        }
    }
}
