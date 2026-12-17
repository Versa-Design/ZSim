#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>
    /// The authored routes committed as <c>testdata/routes/library/&lt;id&gt;.route.json</c>, so the Unity side, the world validator and
    /// reviewers can read them without running the generator. The code is the source: these tests rebuild every route and compare it
    /// with the committed file (coordinates to the millimetre, so another runtime's last-bit trigonometry cannot fail them). After an
    /// intended change of a route or of the generator, regenerate the files with the environment variable <c>ZSIM_UPDATE_TESTDATA=1</c>
    /// (<c>ZSIM_UPDATE_TESTDATA=1 dotnet test core/ --filter LibraryRouteFilesTests</c>), bump the route's version if its geometry
    /// changed, and commit the result.
    /// </summary>
    [TestFixture]
    public class LibraryRouteFilesTests
    {
        private const string UpdateVariable = "ZSIM_UPDATE_TESTDATA";

        private static IEnumerable<TestCaseData> AuthoredRouteCases()
        {
            return AuthoredRoutes.All.Select(r => new TestCaseData(r).SetArgDisplayNames(r.Descriptor.Id));
        }

        private static string FilePath(ProfileRoute route)
        {
            return TestRoutes.TestDataPath("routes", "library", route.Descriptor.Id + ".route.json");
        }

        [TestCaseSource(nameof(AuthoredRouteCases))]
        public void TheCommittedFileIsWhatTheGeneratorWritesToday(ProfileRoute definition)
        {
            string path = FilePath(definition);
            RouteTrack built = definition.Build();

            if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, RouteJson.ToJson(built), new UTF8Encoding(false));
                Assert.Pass("Regenerated " + path);
            }

            Assert.That(File.Exists(path), Is.True, "missing " + path + "; create it with " + UpdateVariable + "=1");
            RouteTrack committed = RouteJson.LoadFile(path);
            string hint = "; if the change is intended, regenerate with " + UpdateVariable + "=1";

            Assert.Multiple(() =>
            {
                Assert.That(committed.Id, Is.EqualTo(built.Id));
                Assert.That(committed.Name, Is.EqualTo(built.Name));
                Assert.That(committed.World, Is.EqualTo(built.World));
                Assert.That(committed.Version, Is.EqualTo(built.Version));
                Assert.That(committed.Direction, Is.EqualTo(built.Direction));
                Assert.That(committed.SampleCount, Is.EqualTo(built.SampleCount), "sample count" + hint);
                Assert.That(committed.LengthM, Is.EqualTo(built.LengthM).Within(0.01), "length" + hint);
                Assert.That(committed.AscentM, Is.EqualTo(built.AscentM).Within(0.01), "ascent" + hint);
                Assert.That(
                    committed.Segments.Select(s => (s.Id, s.Type, s.Name)),
                    Is.EqualTo(built.Segments.Select(s => (s.Id, s.Type, s.Name))),
                    "segments" + hint);
                Assert.That(committed.Segments.Select(s => s.StartS), Is.EqualTo(built.Segments.Select(s => s.StartS)).Within(0.01));
                Assert.That(committed.Segments.Select(s => s.EndS), Is.EqualTo(built.Segments.Select(s => s.EndS)).Within(0.01));
            });

            int count = Math.Min(committed.SampleCount, built.SampleCount);
            double worstPosition = 0.0;
            double worstGrade = 0.0;
            double worstBank = 0.0;
            for (int i = 0; i < count; i++)
            {
                RouteSample a = committed.GetSample(i);
                RouteSample b = built.GetSample(i);
                worstPosition = Math.Max(worstPosition, Math.Max(Math.Abs(a.S - b.S), Math.Max(Math.Abs(a.X - b.X), Math.Max(Math.Abs(a.Y - b.Y), Math.Abs(a.Z - b.Z)))));
                worstGrade = Math.Max(worstGrade, Math.Abs(a.GradePercent - b.GradePercent));
                worstBank = Math.Max(worstBank, Math.Abs(a.BankDeg - b.BankDeg));
                Assert.That(a.Surface, Is.EqualTo(b.Surface), "surface at sample " + i);
                Assert.That(a.WidthM, Is.EqualTo(b.WidthM), "width at sample " + i);
            }

            Assert.Multiple(() =>
            {
                Assert.That(worstPosition, Is.LessThanOrEqualTo(0.002), "positions" + hint);
                Assert.That(worstGrade, Is.LessThanOrEqualTo(0.002), "grades" + hint);
                Assert.That(worstBank, Is.LessThanOrEqualTo(0.011), "banking" + hint);
            });
        }

        [TestCaseSource(nameof(AuthoredRouteCases))]
        public void TheCommittedFileLoadsAndValidatesCleanly(ProfileRoute definition)
        {
            string path = FilePath(definition);
            Assert.That(File.Exists(path), Is.True, "missing " + path);
            byte[] bytes = File.ReadAllBytes(path);
            RouteTrack route = RouteJson.LoadFile(path);

            Assert.Multiple(() =>
            {
                Assert.That(RouteValidator.Validate(route).Issues, Is.Empty);
                Assert.That(bytes.Take(3), Is.Not.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF }), "no byte order mark");
                Assert.That(bytes.Contains((byte)'\r'), Is.False, "LF line ends");
                Assert.That(route.LengthM, Is.EqualTo(definition.Descriptor.LengthM).Within(0.01 * definition.Descriptor.LengthM));
            });
        }
    }
}
