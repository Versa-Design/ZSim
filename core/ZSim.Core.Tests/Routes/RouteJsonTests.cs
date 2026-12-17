#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Generation;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>route.json load/save: the documented example, round trips, tolerance and error reporting.</summary>
    [TestFixture]
    public class RouteJsonTests
    {
        /// <summary>The route.json example, with its "..." filled in by two more samples.</summary>
        private const string AppendixC = @"{ ""id"": ""w1_coast_loop"", ""name"": ""Coast Loop"", ""world"": ""w1"", ""version"": 3, ""lengthM"": 10, ""ascentM"": 0.2,
  ""samples"": [ { ""s"": 0, ""x"": 0, ""y"": 12.3, ""z"": 0, ""grade"": 0.0, ""surface"": ""asphalt"", ""width"": 6.0, ""bank"": 0 },
                 { ""s"": 5, ""x"": 0, ""y"": 12.4, ""z"": 5, ""grade"": 2.0, ""surface"": ""asphalt"", ""width"": 6.0, ""bank"": 0 },
                 { ""s"": 10, ""x"": 0, ""y"": 12.5, ""z"": 10, ""grade"": 2.0, ""surface"": ""cobbles"", ""width"": 6.0, ""bank"": 0 } ],
  ""segments"": [ { ""id"": ""sprint_marina"", ""type"": ""sprint"", ""startS"": 2, ""endS"": 8, ""name"": ""Marina Sprint"" } ],
  ""junctions"": [ { ""s"": 5, ""branches"": [ { ""route"": ""w1_climb"", ""lane"": 1 } ], ""default"": ""continue"" } ],
  ""spawns"": [ 0, 4 ], ""cameras"": [ { ""s"": 5, ""type"": ""landmark"", ""pos"": [10, 8, -20] } ],
  ""defaults"": { ""timeOfDay"": ""17:30"", ""weather"": ""clear"" } }";

        // ---- reading -------------------------------------------------------------------------------------------------

        [Test]
        public void TheAppendixCExampleLoads()
        {
            RouteTrack route = RouteJson.Parse(AppendixC);

            Assert.Multiple(() =>
            {
                Assert.That(route.Id, Is.EqualTo("w1_coast_loop"));
                Assert.That(route.Name, Is.EqualTo("Coast Loop"));
                Assert.That(route.World, Is.EqualTo("w1"));
                Assert.That(route.Version, Is.EqualTo(3));
                Assert.That(route.Direction, Is.EqualTo(RouteDirection.Forward), "the example has no direction: forward");
                Assert.That(route.LengthM, Is.EqualTo(10.0));
                Assert.That(route.AscentM, Is.EqualTo(0.2));
                Assert.That(route.SampleCount, Is.EqualTo(3));
                Assert.That(route.GetSample(0).Y, Is.EqualTo(12.3));
                Assert.That(route.GetSample(0).LaneCount, Is.EqualTo(2), "no laneCount in the example: two lanes");
                Assert.That(route.GetSample(2).Surface, Is.EqualTo(RouteSurface.Cobbles));
                Assert.That(route.Segments, Has.Count.EqualTo(1));
                Assert.That(route.Segments[0].Id, Is.EqualTo("sprint_marina"));
                Assert.That(route.Segments[0].Type, Is.EqualTo(SegmentType.Sprint));
                Assert.That(route.Segments[0].StartS, Is.EqualTo(2.0));
                Assert.That(route.Segments[0].Name, Is.EqualTo("Marina Sprint"));
                Assert.That(route.Junctions[0].S, Is.EqualTo(5.0));
                Assert.That(route.Junctions[0].Branches[0].Route, Is.EqualTo("w1_climb"));
                Assert.That(route.Junctions[0].Branches[0].Lane, Is.EqualTo(1));
                Assert.That(route.Junctions[0].Default, Is.EqualTo("continue"));
                Assert.That(route.Spawns, Is.EqualTo(new[] { 0.0, 4.0 }));
                Assert.That(route.Cameras[0].Type, Is.EqualTo("landmark"));
                Assert.That(new[] { route.Cameras[0].X, route.Cameras[0].Y, route.Cameras[0].Z }, Is.EqualTo(new[] { 10.0, 8.0, -20.0 }));
                Assert.That(route.Defaults.TimeOfDayText, Is.EqualTo("17:30"));
                Assert.That(route.Defaults.Weather, Is.EqualTo("clear"));
            });
        }

        [Test]
        public void OnlyIdAndSamplesAreRequired()
        {
            const string minimal = @"{ ""id"": ""x"", ""samples"": [ { ""s"": 0, ""x"": 0, ""y"": 0, ""z"": 0, ""grade"": 0 }, { ""s"": 5, ""x"": 0, ""y"": 0, ""z"": 5, ""grade"": 0 } ] }";

            RouteTrack route = RouteJson.Parse(minimal);

            Assert.Multiple(() =>
            {
                Assert.That(route.Name, Is.EqualTo("x"), "the name defaults to the id");
                Assert.That(route.World, Is.Empty);
                Assert.That(route.Version, Is.EqualTo(1));
                Assert.That(route.LengthM, Is.EqualTo(5.0), "derived from the samples");
                Assert.That(route.GetSample(1).WidthM, Is.EqualTo(6.0));
                Assert.That(route.GetSample(1).LaneCount, Is.EqualTo(2));
                Assert.That(route.GetSample(1).BankDeg, Is.EqualTo(0.0));
                Assert.That(route.Segments, Is.Empty);
                Assert.That(route.Defaults, Is.SameAs(RouteDefaults.Standard));
            });
        }

        [Test]
        public void UnknownPropertiesAreIgnoredSoNewerFilesStillLoad()
        {
            const string json = @"{ ""id"": ""x"", ""future"": { ""a"": [1, 2, { ""b"": null }] }, ""samples"": [
  { ""s"": 0, ""x"": 0, ""y"": 0, ""z"": 0, ""grade"": 0, ""wetness"": 0.3, ""tags"": [""a""] },
  { ""s"": 5, ""x"": 0, ""y"": 0, ""z"": 5, ""grade"": 0 } ],
  ""segments"": [ { ""id"": ""a"", ""type"": ""kom"", ""startS"": 0, ""endS"": 5, ""name"": ""A"", ""icon"": ""peak"" } ],
  ""junctions"": [ { ""s"": 2, ""label"": ""fork"", ""branches"": [ { ""route"": ""r"", ""lane"": 0, ""sign"": ""left"" } ] } ],
  ""cameras"": [ { ""s"": 2, ""pos"": [1, 2, 3], ""fov"": 40 } ],
  ""defaults"": { ""timeOfDay"": ""06:00"", ""season"": ""summer"" } }";

            RouteTrack route = RouteJson.Parse(json, validate: false);

            Assert.Multiple(() =>
            {
                Assert.That(route.SampleCount, Is.EqualTo(2));
                Assert.That(route.Segments[0].Type, Is.EqualTo(SegmentType.Kom));
                Assert.That(route.Junctions[0].Branches[0].Route, Is.EqualTo("r"));
                Assert.That(route.Cameras[0].Type, Is.EqualTo("landmark"), "the camera type defaults to landmark");
                Assert.That(route.Defaults.TimeOfDayText, Is.EqualTo("06:00"));
                Assert.That(route.Junctions[0].Default, Is.EqualTo("continue"));
            });
        }

        [Test]
        public void NumbersMayBeWrittenAsIntegersOrDecimals()
        {
            const string json = @"{ ""id"": ""x"", ""samples"": [ { ""s"": 0, ""x"": 1e1, ""y"": -2, ""z"": 0.5E0, ""grade"": 0 }, { ""s"": 5, ""x"": 10.0, ""y"": -2.0, ""z"": 5, ""grade"": -1.5e0 } ] }";

            RouteTrack route = RouteJson.Parse(json);

            Assert.Multiple(() =>
            {
                Assert.That(route.GetSample(0).X, Is.EqualTo(10.0));
                Assert.That(route.GetSample(0).Y, Is.EqualTo(-2.0));
                Assert.That(route.GetSample(0).Z, Is.EqualTo(0.5));
                Assert.That(route.GetSample(1).GradePercent, Is.EqualTo(-1.5));
            });
        }

        [Test]
        public void ParsingIsIndependentOfTheCurrentCulture()
        {
            CultureInfo original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("es-ES");
                RouteTrack route = RouteJson.Parse(AppendixC);
                string written = RouteJson.ToJson(route);

                Assert.Multiple(() =>
                {
                    Assert.That(route.GetSample(0).Y, Is.EqualTo(12.3));
                    Assert.That(written, Does.Contain("12.3"));
                    Assert.That(written, Does.Not.Contain("12,3"));
                });
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }

        // ---- errors --------------------------------------------------------------------------------------------------

        [TestCase("", "JSON")]
        [TestCase("[]", "must be a JSON object")]
        [TestCase("{ \"id\": \"x\" ", "JSON")]
        [TestCase("{ \"id\": \"x\", \"samples\": [ ", "JSON")]
        [TestCase("{ \"samples\": [] }", "'id'")]
        [TestCase("{ \"id\": \"x\" }", "'samples'")]
        [TestCase("{ \"id\": \"x\", \"samples\": [] }", "at least two")]
        [TestCase("{ \"id\": 7, \"samples\": [] }", "expected a string")]
        [TestCase("{ \"id\": \"x\", \"samples\": {} }", "expected an array")]
        [TestCase("{ \"id\": \"x\", \"samples\": [ 5 ] }", "each sample must be an object")]
        [TestCase("{ \"id\": \"x\", \"samples\": [ { \"s\": \"0\", \"x\": 0, \"y\": 0, \"z\": 0, \"grade\": 0 } ] }", "expected a number")]
        [TestCase("{ \"id\": \"x\", \"samples\": [ { \"s\": 0, \"x\": 0, \"y\": 0, \"z\": 0 } ] }", "needs s, x, y, z and grade")]
        [TestCase("{ \"id\": \"x\", \"samples\": [ { \"s\": 0, \"x\": 0, \"y\": 0, \"z\": 0, \"grade\": 0, \"surface\": \"ice\" } ] }", "unknown surface 'ice'")]
        [TestCase("{ \"id\": \"x\", \"version\": 1.5, \"samples\": [] }", "expected an integer")]
        [TestCase("{ \"id\": \"x\", \"direction\": \"sideways\", \"samples\": [] }", "unknown direction 'sideways'")]
        [TestCase("{ \"id\": \"x\", \"samples\": [] } trailing", "JSON")]
        [TestCase("{ \"id\": \"x\", \"samples\": [] } {}", "JSON")]
        [TestCase("{ \"id\": \"x\", \"samples\": [] } // done", "unexpected content")]
        [TestCase("{ \"id\": \"x\", /* note */ \"samples\": [] }", "expected a property name")]
        public void MalformedRoutesAreRejectedWithAMessageThatNamesTheProblem(string json, string expectedFragment)
        {
            var ex = Assert.Throws<RouteFormatException>(() => RouteJson.Parse(json));

            Assert.That(ex!.Message, Does.Contain(expectedFragment));
        }

        [Test]
        public void SegmentJunctionAndCameraErrorsAreReported()
        {
            const string prefix = @"{ ""id"": ""x"", ""samples"": [ { ""s"": 0, ""x"": 0, ""y"": 0, ""z"": 0, ""grade"": 0 }, { ""s"": 5, ""x"": 0, ""y"": 0, ""z"": 5, ""grade"": 0 } ], ";

            Assert.Multiple(() =>
            {
                Assert.That(
                    Assert.Throws<RouteFormatException>(() => RouteJson.Parse(prefix + @"""segments"": [ { ""id"": ""a"", ""type"": ""sprint"", ""startS"": 0 } ] }"))!.Message,
                    Does.Contain("needs id, type, startS and endS"));
                Assert.That(
                    Assert.Throws<RouteFormatException>(() => RouteJson.Parse(prefix + @"""segments"": [ { ""id"": ""a"", ""type"": ""relay"", ""startS"": 0, ""endS"": 4 } ] }"))!.Message,
                    Does.Contain("unknown segment type 'relay'"));
                Assert.That(
                    Assert.Throws<RouteFormatException>(() => RouteJson.Parse(prefix + @"""junctions"": [ { ""branches"": [] } ] }"))!.Message,
                    Does.Contain("needs s"));
                Assert.That(
                    Assert.Throws<RouteFormatException>(() => RouteJson.Parse(prefix + @"""junctions"": [ { ""s"": 2, ""branches"": [ { ""lane"": 1 } ] } ] }"))!.Message,
                    Does.Contain("needs route"));
                Assert.That(
                    Assert.Throws<RouteFormatException>(() => RouteJson.Parse(prefix + @"""cameras"": [ { ""s"": 2, ""pos"": [1, 2] } ] }"))!.Message,
                    Does.Contain("exactly three numbers"));
                Assert.That(
                    Assert.Throws<RouteFormatException>(() => RouteJson.Parse(prefix + @"""cameras"": [ { ""s"": 2 } ] }"))!.Message,
                    Does.Contain("needs s and pos"));
                Assert.That(
                    Assert.Throws<RouteFormatException>(() => RouteJson.Parse(prefix + @"""defaults"": { ""timeOfDay"": ""25:00"" } }"))!.Message,
                    Does.Contain("not HH:mm"));
            });
        }

        [Test]
        public void SyntaxErrorsCarryTheLineNumber()
        {
            const string json = "{\n  \"id\": \"x\",\n  \"samples\": [\n    { \"s\": 0,, }\n  ]\n}";

            var ex = Assert.Throws<RouteFormatException>(() => RouteJson.Parse(json));

            Assert.That(ex!.Message, Does.Contain("line 4"));
        }

        [Test]
        public void SchemaErrorsCarryThePathAndTheLine()
        {
            const string json = "{\n  \"id\": \"x\",\n  \"samples\": [\n    { \"s\": 0, \"x\": 0, \"y\": 0, \"z\": 0, \"grade\": 0, \"surface\": \"ice\" }\n  ]\n}";

            var ex = Assert.Throws<RouteFormatException>(() => RouteJson.Parse(json));

            Assert.That(ex!.Message, Does.Contain("samples[0].surface").And.Contain("line 4"));
        }

        [Test]
        public void ARouteThatBreaksTheRulesFailsToLoadUnlessValidationIsSwitchedOff()
        {
            const string steep = @"{ ""id"": ""x"", ""samples"": [ { ""s"": 0, ""x"": 0, ""y"": 0, ""z"": 0, ""grade"": 0 }, { ""s"": 5, ""x"": 0, ""y"": 0, ""z"": 5, ""grade"": 25 } ] }";

            var ex = Assert.Throws<RouteFormatException>(() => RouteJson.Parse(steep));
            RouteTrack lenient = RouteJson.Parse(steep, validate: false);

            Assert.Multiple(() =>
            {
                Assert.That(ex!.Message, Does.Contain("failed validation").And.Contain("grade 25"));
                Assert.That(lenient.GetSample(1).GradePercent, Is.EqualTo(25.0));
            });
        }

        [Test]
        public void NullTextIsAnArgumentError()
        {
            Assert.Throws<ArgumentNullException>(() => RouteJson.Parse(null!));
            Assert.Throws<ArgumentNullException>(() => RouteJson.ToJson(null!));
        }

        // ---- writing and round trips ---------------------------------------------------------------------------------

        [Test]
        public void ARouteWithEveryFieldRoundTripsExactly()
        {
            RouteSample[] samples =
            {
                new RouteSample(0.0, -1234.5678, 0.1 + 0.2, 99999.123456789, -19.999, RouteSurface.Gravel, 3.5, -7.25, 1),
                new RouteSample(4.999999999, 1e-7, -0.0001, 0.0, 0.0, RouteSurface.Wood, 6.0, 0.0, 3),
                new RouteSample(9.5, 12.0, 100.0, 7.7, 20.0, RouteSurface.Dirt, 4.0, 5.5, 2),
                new RouteSample(14.0, 12.5, 100.5, 11.0, 3.0, RouteSurface.Cobbles, 8.0, 0.01, 4),
            };
            var original = new RouteTrack(
                "round_trip",
                "Round \"trip\" áé 中",
                "w\\2",
                7,
                RouteDirection.CounterClockwise,
                samples,
                14.0,
                1.234,
                new[]
                {
                    new RouteSegment("k", SegmentType.Kom, 1.5, 9.25, "Climb"),
                    new RouteSegment("s", SegmentType.Sprint, 10.0, 12.0, "Sprint, \"quoted\""),
                    new RouteSegment("lap", SegmentType.Lap, 0.0, 14.0, "Lap"),
                },
                new[]
                {
                    new RouteJunction(6.0, new[] { new RouteBranch("a", 0, 2.5, RouteTurn.Left, "Alt de la Serra"), new RouteBranch("b", 3, 0.0, RouteTurn.Straight) }, "b"),
                    new RouteJunction(12.0, new[] { new RouteBranch("c", 1) }, RouteJunction.ContinueId, RouteTurn.Right, "Vila"),
                },
                new[] { 0.0, 7.125 },
                new[] { new RouteCamera(3.0, "landmark", -10.5, 8.25, 1e3), new RouteCamera(11.0, "finish", 0.0, 0.0, 0.0) },
                new RouteDefaults((6 * 60) + 5, "fog"));

            RouteTrack restored = RouteJson.Parse(RouteJson.ToJson(original), validate: false);

            AssertSameRoute(original, restored);
        }

        [Test]
        public void BranchEntryPointTurnAndLabelAreReadAsTheRouteFormatDescribes()
        {
            string json = @"{ ""id"": ""r"", ""samples"": [ { ""s"": 0, ""x"": 0, ""y"": 0, ""z"": 0, ""grade"": 0 }, { ""s"": 5, ""x"": 0, ""y"": 0, ""z"": 5, ""grade"": 0 } ],
  ""junctions"": [ { ""s"": 2, ""branches"": [ { ""route"": ""loop"", ""lane"": 1, ""toS"": 812.5, ""turn"": ""right"", ""label"": ""Vila"" }, { ""route"": ""plain"" } ] } ] }";
            RouteTrack route = RouteJson.Parse(json, validate: false);
            RouteBranch full = route.Junctions[0].Branches[0];
            RouteBranch plain = route.Junctions[0].Branches[1];

            Assert.Multiple(() =>
            {
                Assert.That((full.ToS, full.Turn, full.Label), Is.EqualTo((812.5, RouteTurn.Right, "Vila")));
                Assert.That((plain.ToS, plain.Turn, plain.Label), Is.EqualTo((0.0, RouteTurn.None, (string?)null)));
                Assert.That(RouteJson.ToJson(route), Does.Contain(@"""toS"":812.5").And.Contain(@"""turn"":""right""").And.Not.Contain(@"""toS"":0"));
                Assert.Throws<RouteFormatException>(() => RouteJson.Parse(json.Replace(@"""right""", @"""backwards"""), validate: false));
            });
        }

        [Test]
        public void GeneratedRoutesRoundTripExactly()
        {
            foreach (ClimbProfile climb in ClimbLibrary.All)
            {
                RouteTrack original = ClimbLibrary.BuildRoute(climb);

                RouteTrack restored = RouteJson.Parse(RouteJson.ToJson(original));

                AssertSameRoute(original, restored);
            }
        }

        [Test]
        public void WritingIsDeterministicAndStable()
        {
            RouteTrack route = RouteJson.Parse(AppendixC);

            string first = RouteJson.ToJson(route);
            string second = RouteJson.ToJson(RouteJson.Parse(first));

            Assert.Multiple(() =>
            {
                Assert.That(second, Is.EqualTo(first), "writing a route that was just read gives the same text");
                Assert.That(first, Does.Not.Contain("\r"), "LF line ends on every platform");
                Assert.That(first, Does.EndWith("}\n"));
                Assert.That(first.TrimStart(), Does.StartWith("{\n  \"id\": \"w1_coast_loop\""));
            });
        }

        [Test]
        public void TheWriterPutsOneSamplePerLine()
        {
            RouteTrack route = RouteJson.Parse(AppendixC);

            string[] lines = RouteJson.ToJson(route).Split('\n');

            Assert.That(lines.Count(l => l.TrimStart().StartsWith("{\"s\":", StringComparison.Ordinal) && l.Contains("\"laneCount\":")), Is.EqualTo(3));
        }

        [Test]
        public void FilesAreSavedAsUtf8WithoutAByteOrderMark()
        {
            string path = Path.Combine(Path.GetTempPath(), "zsim-route-" + Guid.NewGuid().ToString("N") + ".route.json");
            try
            {
                RouteTrack route = RouteJson.Parse(AppendixC);
                RouteJson.SaveFile(route, path);

                byte[] bytes = File.ReadAllBytes(path);
                RouteTrack loaded = RouteJson.LoadFile(path);

                Assert.Multiple(() =>
                {
                    Assert.That(bytes.Take(3), Is.Not.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF }), "no BOM");
                    Assert.That(bytes[0], Is.EqualTo((byte)'{'));
                    AssertSameRoute(route, loaded);
                });
            }
            finally
            {
                File.Delete(path);
            }
        }

        // ---- the fixture file in testdata/routes ---------------------------------------------------------------------

        [Test]
        public void TheFixtureFileLoadsAndDescribesAnEllipse()
        {
            string text = File.ReadAllText(TestRoutes.TestDataPath("routes", "fixture-coast-loop.route.json"));

            RouteTrack route = RouteJson.Parse(text);

            Assert.Multiple(() =>
            {
                Assert.That(route.Id, Is.EqualTo("fixture_coast_loop"));
                Assert.That(route.World, Is.EqualTo("fixture"));
                Assert.That(route.Version, Is.EqualTo(3));
                Assert.That(route.Direction, Is.EqualTo(RouteDirection.Clockwise));
                Assert.That(route.SampleCount, Is.EqualTo(406));
                Assert.That(route.LengthM, Is.EqualTo(2002.276).Within(1e-9));
                Assert.That(route.AscentM, Is.EqualTo(40.0).Within(0.01));
                Assert.That(route.IsClosedLoop, Is.True);
                Assert.That(route.Segments.Select(s => s.Id), Is.EqualTo(new[] { "lap", "kom_hill", "sprint_marina" }));
                Assert.That(route.LapSegment!.EndS, Is.EqualTo(route.LengthM));
                Assert.That(route.Junctions.Single().Branches.Single().Route, Is.EqualTo("fixture_climb"));
                Assert.That(route.Junctions.Single().Resolve(null).Continues, Is.True);
                Assert.That(route.Spawns, Is.EqualTo(new[] { 0.0, 1000.0 }));
                Assert.That(route.Cameras.Single().Type, Is.EqualTo("landmark"));
                Assert.That(route.Defaults.TimeOfDayText, Is.EqualTo("17:30"));
                Assert.That(RouteValidator.Validate(route).Issues, Is.Empty);
            });
        }

        [Test]
        public void TheFixtureFileIsWhatTheWriterProduces()
        {
            string text = File.ReadAllText(TestRoutes.TestDataPath("routes", "fixture-coast-loop.route.json"));

            Assert.That(RouteJson.ToJson(RouteJson.Parse(text)), Is.EqualTo(text));
        }

        [Test]
        public void TheFixtureRouteFollowsTheEllipseItWasBuiltFrom()
        {
            // x = 380 sin t, z = 250 cos t: the samples must lie on it and the heading must be its tangent.
            RouteTrack route = RouteJson.Parse(File.ReadAllText(TestRoutes.TestDataPath("routes", "fixture-coast-loop.route.json")));

            Assert.Multiple(() =>
            {
                for (int i = 1; i < route.SampleCount - 1; i++)
                {
                    RouteSample sample = route.GetSample(i);
                    double onEllipse = ((sample.X * sample.X) / (380.0 * 380.0)) + ((sample.Z * sample.Z) / (250.0 * 250.0));
                    Assert.That(onEllipse, Is.EqualTo(1.0).Within(2e-5), "sample " + i);

                    double t = Math.Atan2(sample.X / 380.0, sample.Z / 250.0);
                    double tangent = Math.Atan2(380.0 * Math.Cos(t), -250.0 * Math.Sin(t));
                    double heading = route.HeadingAt(sample.S);
                    double difference = Math.Abs(Math.IEEERemainder(heading - tangent, 2.0 * Math.PI));
                    Assert.That(difference, Is.LessThan(0.01), "heading at sample " + i);
                }

                // Between samples the position is on the chord, inside the ellipse by at most the sagitta (about 5 mm here).
                for (double s = 0.3; s < route.LengthM; s += 1.7)
                {
                    RoutePose pose = route.PoseAt(s);
                    double value = ((pose.X * pose.X) / (380.0 * 380.0)) + ((pose.Z * pose.Z) / (250.0 * 250.0));
                    Assert.That(value, Is.InRange(1.0 - 1e-4, 1.0 + 2e-5), "s = " + s);
                }
            });
        }

        [Test]
        public void TheFixtureRouteAnswersTheQueriesItsAuthorMeant()
        {
            RouteTrack route = RouteJson.Parse(File.ReadAllText(TestRoutes.TestDataPath("routes", "fixture-coast-loop.route.json")));

            Assert.Multiple(() =>
            {
                Assert.That(route.PoseAt(0.0).Z, Is.EqualTo(250.0), "starts at the northern end");
                Assert.That(route.PoseAt(0.0).HeadingDeg, Is.EqualTo(90.0).Within(0.01), "heading east: clockwise");
                Assert.That(route.PoseAt(route.LastS).HeadingDeg, Is.EqualTo(90.0).Within(0.01), "the loop closes exactly, so the heading is the same at the finish line");
                Assert.That(route.PoseAt(950.0).Surface, Is.EqualTo(RouteSurface.Cobbles));
                Assert.That(route.PoseAt(1100.0).Surface, Is.EqualTo(RouteSurface.Asphalt));
                Assert.That(route.TryGetSegmentAt(700.0, SegmentType.Sprint, out RouteSegment? sprint), Is.True);
                Assert.That(sprint!.Name, Is.EqualTo("Marina Sprint"));
                Assert.That(route.ElevationAt(route.LengthM * 0.5), Is.EqualTo(52.0).Within(0.1), "top of the hill: 12 + 40 m");
                Assert.That(route.GradeAt(300.0), Is.GreaterThan(3.0));
                Assert.That(route.GradeAt(1700.0), Is.LessThan(-3.0));
                Assert.That(route.PoseAt(300.0).BankDeg, Is.GreaterThan(0.0), "right-hand bends bank positive");
                Assert.That(route.TryGetNextJunction(1000.0, false, out RouteJunction? junction, out double distance), Is.True);
                Assert.That(junction!.S, Is.EqualTo(1200.0));
                Assert.That(distance, Is.EqualTo(200.0));
                Assert.That(route.LapAt(route.LengthM + 10.0).S, Is.EqualTo(10.0).Within(1e-9));
                Assert.That(route.LapAt((2.0 * route.LengthM) + 10.0).LapIndex, Is.EqualTo(2));
            });
        }

        // ---- helpers -------------------------------------------------------------------------------------------------

        private static void AssertSameRoute(RouteTrack expected, RouteTrack actual)
        {
            Assert.Multiple(() =>
            {
                Assert.That(actual.Id, Is.EqualTo(expected.Id));
                Assert.That(actual.Name, Is.EqualTo(expected.Name));
                Assert.That(actual.World, Is.EqualTo(expected.World));
                Assert.That(actual.Version, Is.EqualTo(expected.Version));
                Assert.That(actual.Direction, Is.EqualTo(expected.Direction));
                Assert.That(actual.LengthM, Is.EqualTo(expected.LengthM));
                Assert.That(actual.AscentM, Is.EqualTo(expected.AscentM));
                Assert.That(actual.SampleCount, Is.EqualTo(expected.SampleCount));
                for (int i = 0; i < Math.Min(expected.SampleCount, actual.SampleCount); i++)
                {
                    RouteSample e = expected.GetSample(i);
                    RouteSample a = actual.GetSample(i);
                    bool same = e.S == a.S && e.X == a.X && e.Y == a.Y && e.Z == a.Z && e.GradePercent == a.GradePercent
                        && e.Surface == a.Surface && e.WidthM == a.WidthM && e.BankDeg == a.BankDeg && e.LaneCount == a.LaneCount;
                    Assert.That(same, Is.True, "sample " + i + " differs: s " + e.S + " vs " + a.S + ", y " + e.Y + " vs " + a.Y);
                }

                Assert.That(actual.Segments.Select(s => (s.Id, s.Type, s.StartS, s.EndS, s.Name)), Is.EqualTo(expected.Segments.Select(s => (s.Id, s.Type, s.StartS, s.EndS, s.Name))));
                Assert.That(
                    actual.Junctions.Select(j => (j.S, j.Default + ":" + j.ContinueTurn + ":" + j.ContinueLabel, string.Join(",", j.Branches.Select(b => b.Route + ":" + b.Lane + ":" + b.ToS + ":" + b.Turn + ":" + b.Label)))),
                    Is.EqualTo(expected.Junctions.Select(j => (j.S, j.Default + ":" + j.ContinueTurn + ":" + j.ContinueLabel, string.Join(",", j.Branches.Select(b => b.Route + ":" + b.Lane + ":" + b.ToS + ":" + b.Turn + ":" + b.Label))))));
                Assert.That(actual.Spawns, Is.EqualTo(expected.Spawns));
                Assert.That(actual.Cameras.Select(c => (c.S, c.Type, c.X, c.Y, c.Z)), Is.EqualTo(expected.Cameras.Select(c => (c.S, c.Type, c.X, c.Y, c.Z))));
                Assert.That(actual.Defaults.TimeOfDayMinutes, Is.EqualTo(expected.Defaults.TimeOfDayMinutes));
                Assert.That(actual.Defaults.Weather, Is.EqualTo(expected.Defaults.Weather));
            });
        }
    }
}
