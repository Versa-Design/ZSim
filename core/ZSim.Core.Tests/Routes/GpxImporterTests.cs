#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Import;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>GPX import end to end: length, ascent, grade clamp, loops, repairs and errors.</summary>
    [TestFixture]
    public class GpxImporterTests
    {
        private static double WidestSpacing(RouteTrack route)
        {
            double widest = 0.0;
            for (int i = 1; i < route.SampleCount; i++)
            {
                widest = Math.Max(widest, route.GetSample(i).S - route.GetSample(i - 1).S);
            }

            return widest;
        }

        // ---- geometry ------------------------------------------------------------------------------------------------

        [Test]
        public void AStraightClimbKeepsItsLengthAscentAndGrade()
        {
            // 1000 m due north at a constant 5 %, a GPS point every 25 m.
            GpxImportResult result = GpxImporter.Import(GpxText.Track(GpxText.NorthLine(41, 25.0, 100.0, 1.25)));
            RouteTrack route = result.Route;

            Assert.Multiple(() =>
            {
                Assert.That(result.RawPointCount, Is.EqualTo(41));
                Assert.That(result.RawLengthM, Is.EqualTo(1000.0).Within(0.01));
                Assert.That(route.LengthM, Is.EqualTo(1000.0 * Math.Sqrt(1.0 + (0.05 * 0.05))).Within(0.1), "the road length is the 3-D length");
                Assert.That(route.AscentM, Is.EqualTo(50.0).Within(0.02));
                Assert.That(route.GetSample(0).Y, Is.EqualTo(100.0).Within(0.001));
                Assert.That(route.GetSample(route.SampleCount - 1).Y, Is.EqualTo(150.0).Within(0.001));
                Assert.That(route.Samples.Select(s => s.GradePercent), Is.All.EqualTo(5.0).Within(0.05));
                Assert.That(route.Samples.Select(s => s.X), Is.All.EqualTo(0.0).Within(0.01), "due north");
                Assert.That(route.GetSample(0).Z, Is.EqualTo(-500.0).Within(0.05), "the origin is the centroid of the track");
                Assert.That(route.GetSample(route.SampleCount - 1).Z, Is.EqualTo(500.0).Within(0.05));
                Assert.That(route.HeadingAt(500.0), Is.EqualTo(0.0).Within(1e-3));
                Assert.That(WidestSpacing(route), Is.LessThanOrEqualTo(5.0 + 0.002), "samples at most 5 m apart in 3-D too");
                Assert.That(WidestSpacing(route), Is.GreaterThan(4.9));
                Assert.That(result.IsLoop, Is.False);
                Assert.That(result.ClampedGradeSampleCount, Is.EqualTo(0));
                Assert.That(result.Warnings, Is.Empty);
                Assert.That(RouteValidator.Validate(route).Issues, Is.Empty);
            });
        }

        [Test]
        public void ARouteGoingEastHasXIncreasing()
        {
            List<GpxText.Point> points = Enumerable.Range(0, 41).Select(i => GpxText.Local(25.0 * i, 0.0, 10.0)).ToList();

            RouteTrack route = GpxImporter.Import(GpxText.Track(points)).Route;

            Assert.Multiple(() =>
            {
                Assert.That(route.LengthM, Is.EqualTo(1000.0).Within(0.05));
                Assert.That(route.GetSample(0).X, Is.EqualTo(-500.0).Within(0.05));
                Assert.That(route.GetSample(route.SampleCount - 1).X, Is.EqualTo(500.0).Within(0.05));
                Assert.That(route.HeadingAt(500.0), Is.EqualTo(Math.PI / 2.0).Within(1e-3));
                Assert.That(route.Samples.Select(s => s.Z), Is.All.EqualTo(0.0).Within(0.01));
            });
        }

        [Test]
        public void TheStepCanBeSmallerThanFiveMetres()
        {
            var options = new GpxImportOptions { StepM = 1.0 };

            RouteTrack route = GpxImporter.Import(GpxText.Track(GpxText.NorthLine(21, 25.0, 50.0, 0.0)), options).Route;

            Assert.Multiple(() =>
            {
                Assert.That(WidestSpacing(route), Is.LessThanOrEqualTo(1.0 + 0.002));
                Assert.That(route.SampleCount, Is.InRange(500, 502));
            });
        }

        [Test]
        public void AVerySteepClimbShrinksTheStepSoThe3DSpacingStaysWithinLimit()
        {
            // 20 % for 500 m: a 5 m horizontal step would be 5.1 m of road.
            RouteTrack route = GpxImporter.Import(GpxText.Track(GpxText.NorthLine(26, 20.0, 0.0, 4.0))).Route;

            Assert.Multiple(() =>
            {
                Assert.That(WidestSpacing(route), Is.LessThanOrEqualTo(5.0 + 0.002));
                Assert.That(WidestSpacing(route), Is.GreaterThan(4.9));
                Assert.That(route.Samples.Select(s => s.GradePercent), Is.All.EqualTo(20.0).Within(0.05));
                Assert.That(RouteValidator.Validate(route).IsValid, Is.True);
            });
        }

        // ---- elevation -----------------------------------------------------------------------------------------------

        [Test]
        public void ASpikeInTheElevationDoesNotSurviveSmoothing()
        {
            List<GpxText.Point> points = GpxText.NorthLine(100, 5.0, 100.0, 0.0);
            points[50] = GpxText.Local(0.0, 250.0, 110.0);
            string gpx = GpxText.Track(points);

            double smoothed = GpxImporter.Import(gpx).Route.Samples.Max(s => s.Y) - 100.0;
            double raw = GpxImporter.Import(gpx, new GpxImportOptions { SmoothElevation = false }).Route.Samples.Max(s => s.Y) - 100.0;

            Assert.Multiple(() =>
            {
                Assert.That(raw, Is.GreaterThan(8.0), "without smoothing the spike is there");
                Assert.That(smoothed, Is.LessThan(4.0), "with the Savitzky-Golay filter it is flattened");
            });
        }

        [Test]
        public void AlternatingElevationNoiseIsRemoved()
        {
            List<GpxText.Point> points = Enumerable.Range(0, 100).Select(i => GpxText.Local(0.0, 5.0 * i, 100.0 + (i % 2 == 0 ? 1.0 : -1.0))).ToList();
            string gpx = GpxText.Track(points);

            RouteTrack smoothed = GpxImporter.Import(gpx).Route;
            RouteTrack raw = GpxImporter.Import(gpx, new GpxImportOptions { SmoothElevation = false }).Route;

            // The filter keeps the two end values as they are, so look at the samples between them.
            Assert.Multiple(() =>
            {
                Assert.That(smoothed.Samples.Skip(6).Take(smoothed.SampleCount - 12).Max(s => Math.Abs(s.Y - 100.0)), Is.LessThan(0.5));
                Assert.That(raw.Samples.Skip(6).Take(raw.SampleCount - 12).Max(s => Math.Abs(s.Y - 100.0)), Is.GreaterThan(0.5));
                Assert.That(smoothed.AscentM, Is.LessThan(raw.AscentM / 3.0), "the noise no longer counts as climbing");
            });
        }

        [Test]
        public void MorePassesSmoothFurther()
        {
            List<GpxText.Point> points = Enumerable.Range(0, 200).Select(i => GpxText.Local(0.0, 5.0 * i, 100.0 + (i % 4 < 2 ? 1.0 : -1.0))).ToList();
            string gpx = GpxText.Track(points);

            double onePass = GpxImporter.Import(gpx).Route.Samples.Skip(20).Take(150).Max(s => Math.Abs(s.Y - 100.0));
            double threePasses = GpxImporter.Import(gpx, new GpxImportOptions { SmoothingPasses = 3 }).Route.Samples.Skip(20).Take(150).Max(s => Math.Abs(s.Y - 100.0));

            Assert.That(threePasses, Is.LessThan(onePass));
        }

        [Test]
        public void GradesBeyondTwentyPercentAreClamped()
        {
            // 400 m flat, a 200 m wall at 40 %, 400 m flat; a point every 10 m.
            List<GpxText.Point> points = Enumerable.Range(0, 101)
                .Select(i => GpxText.Local(0.0, 10.0 * i, 100.0 + (4.0 * Math.Max(0, Math.Min(20, i - 40)))))
                .ToList();
            string gpx = GpxText.Track(points);

            GpxImportResult clamped = GpxImporter.Import(gpx);
            GpxImportResult free = GpxImporter.Import(gpx, new GpxImportOptions { MaxGradePercent = 60.0 });

            Assert.Multiple(() =>
            {
                Assert.That(clamped.ClampedGradeSampleCount, Is.GreaterThan(20));
                Assert.That(clamped.Route.Samples.Max(s => Math.Abs(s.GradePercent)), Is.EqualTo(20.0).Within(1e-9));
                Assert.That(clamped.Route.Samples.Count(s => s.GradePercent == 20.0), Is.GreaterThan(15));
                Assert.That(RouteValidator.Validate(clamped.Route).IsValid, Is.True);
                Assert.That(free.ClampedGradeSampleCount, Is.EqualTo(0));
                Assert.That(free.Route.Samples.Max(s => s.GradePercent), Is.InRange(37.0, 45.0), "the wall is really 40 % (the filter overshoots the corners a little)");
                Assert.That(clamped.Route.AscentM, Is.EqualTo(free.Route.AscentM).Within(1e-9), "clamping the grade does not change the elevation");
            });
        }

        [Test]
        public void MissingElevationsAreInterpolatedAndReported()
        {
            List<GpxText.Point> points = GpxText.NorthLine(20, 25.0, 100.0, 1.0); // 4 % all the way
            for (int i = 5; i <= 9; i++)
            {
                points[i] = new GpxText.Point(points[i].Lat, points[i].Lon, null);
            }

            GpxImportResult result = GpxImporter.Import(GpxText.Track(points));

            Assert.Multiple(() =>
            {
                Assert.That(result.Warnings, Has.Some.Contain("5 points had no elevation"));
                Assert.That(result.Route.Samples.Select(s => s.GradePercent), Is.All.EqualTo(4.0).Within(0.05));
                Assert.That(result.Route.AscentM, Is.EqualTo(19.0).Within(0.05));
            });
        }

        [Test]
        public void ATrackWithoutAnyElevationIsFlat()
        {
            List<GpxText.Point> points = GpxText.NorthLine(20, 25.0, 0.0, 0.0).Select(p => new GpxText.Point(p.Lat, p.Lon, null)).ToList();

            GpxImportResult result = GpxImporter.Import(GpxText.Track(points));

            Assert.Multiple(() =>
            {
                Assert.That(result.Warnings, Has.Some.Contain("no elevation data"));
                Assert.That(result.Route.AscentM, Is.EqualTo(0.0));
                Assert.That(result.Route.Samples.Max(s => Math.Abs(s.Y)), Is.EqualTo(0.0));
                Assert.That(result.Route.Samples.Max(s => Math.Abs(s.GradePercent)), Is.EqualTo(0.0));
            });
        }

        [Test]
        public void ElevationValuesThatAreNotNumbersAreIgnoredWithAWarning()
        {
            string gpx = "<gpx xmlns=\"" + GpxText.Gpx11 + "\"><trk><trkseg>"
                + "<trkpt lat=\"45.0\" lon=\"7.0\"><ele>100</ele></trkpt>"
                + "<trkpt lat=\"45.0005\" lon=\"7.0\"><ele>oops</ele></trkpt>"
                + "<trkpt lat=\"45.001\" lon=\"7.0\"><ele>104</ele></trkpt>"
                + "</trkseg></trk></gpx>";

            GpxImportResult result = GpxImporter.Import(gpx);

            Assert.Multiple(() =>
            {
                Assert.That(result.Warnings, Has.Some.Contain("were not numbers"));
                Assert.That(result.Route.ElevationAt(result.Route.LastS / 2.0), Is.EqualTo(102.0).Within(0.05));
            });
        }

        // ---- loops ---------------------------------------------------------------------------------------------------

        [Test]
        public void AClockwiseLoopIsClosedGetsALapAndADirection()
        {
            List<GpxText.Point> loop = GpxText.Circle(100.0, 126, clockwise: true, stopShortM: 10.0, f => 100.0);

            GpxImportResult result = GpxImporter.Import(GpxText.Track(loop));
            RouteTrack route = result.Route;
            RouteSample first = route.GetSample(0);
            RouteSample last = route.GetSample(route.SampleCount - 1);

            Assert.Multiple(() =>
            {
                Assert.That(result.IsLoop, Is.True);
                Assert.That(route.Direction, Is.EqualTo(RouteDirection.Clockwise));
                Assert.That(route.IsClosedLoop, Is.True);
                Assert.That(route.LapSegment, Is.Not.Null);
                Assert.That(route.LapSegment!.StartS, Is.EqualTo(0.0));
                Assert.That(route.LapSegment.EndS, Is.EqualTo(route.LengthM));
                Assert.That(Math.Abs(first.X - last.X) + Math.Abs(first.Z - last.Z), Is.LessThan(1e-6), "the loop is closed exactly");
                Assert.That(result.Warnings, Has.Some.Contain("closed with a straight"));
                Assert.That(result.RawLengthM, Is.EqualTo((2.0 * Math.PI * 100.0) - 10.0 + 10.0).Within(2.0), "the closing link adds about the 10 m it spans");
                Assert.That(route.LapAt(route.LengthM + 25.0).S, Is.EqualTo(25.0).Within(1e-6));
                Assert.That(route.PoseAt(0.0).X, Is.EqualTo(route.PoseAt(route.LastS).X).Within(1e-6), "no jump at the finish line");
                Assert.That(route.PoseAt(0.0).HeadingRad, Is.EqualTo(route.PoseAt(route.LastS).HeadingRad).Within(1e-9), "nor in the heading");
            });
        }

        [Test]
        public void ALoopThatIsAlreadyClosedIsMadeExactlyClosedWithoutALink()
        {
            List<GpxText.Point> loop = GpxText.Circle(100.0, 126, clockwise: true, stopShortM: 0.2, f => 100.0);

            GpxImportResult result = GpxImporter.Import(GpxText.Track(loop));
            RouteSample first = result.Route.GetSample(0);
            RouteSample last = result.Route.GetSample(result.Route.SampleCount - 1);

            Assert.Multiple(() =>
            {
                Assert.That(result.IsLoop, Is.True);
                Assert.That(result.Warnings, Has.None.Contain("closed with a straight"));
                Assert.That(first.X, Is.EqualTo(last.X));
                Assert.That(first.Z, Is.EqualTo(last.Z));
                Assert.That(first.Y, Is.EqualTo(last.Y));
            });
        }

        [Test]
        public void ACounterClockwiseLoopIsRecognisedAsSuch()
        {
            List<GpxText.Point> loop = GpxText.Circle(100.0, 126, clockwise: false, stopShortM: 10.0, f => 100.0);

            RouteTrack route = GpxImporter.Import(GpxText.Track(loop)).Route;

            Assert.That(route.Direction, Is.EqualTo(RouteDirection.CounterClockwise));
        }

        [Test]
        public void ATrackThatEndsFarFromItsStartIsNotALoop()
        {
            List<GpxText.Point> almost = GpxText.Circle(100.0, 126, clockwise: true, stopShortM: 120.0, f => 100.0);

            GpxImportResult result = GpxImporter.Import(GpxText.Track(almost));

            Assert.Multiple(() =>
            {
                Assert.That(result.IsLoop, Is.False);
                Assert.That(result.Route.LapSegment, Is.Null);
                Assert.That(result.Route.Direction, Is.EqualTo(RouteDirection.Forward));
                Assert.That(result.Route.IsClosedLoop, Is.False);
            });
        }

        [Test]
        public void LoopDetectionCanBeSwitchedOff()
        {
            List<GpxText.Point> loop = GpxText.Circle(100.0, 126, clockwise: true, stopShortM: 10.0, f => 100.0);

            GpxImportResult result = GpxImporter.Import(GpxText.Track(loop), new GpxImportOptions { DetectLoop = false });

            Assert.Multiple(() =>
            {
                Assert.That(result.IsLoop, Is.False);
                Assert.That(result.Route.LapSegment, Is.Null);
            });
        }

        [Test]
        public void ATinyCircleIsNotTreatedAsALoop()
        {
            // A 20 m circle whose end is near its start is a parking-lot wobble, not a circuit.
            List<GpxText.Point> wobble = GpxText.Circle(10.0, 40, clockwise: true, stopShortM: 1.0, f => 100.0);

            Assert.That(GpxImporter.Import(GpxText.Track(wobble)).IsLoop, Is.False);
        }

        [Test]
        public void TheNetElevationDriftOfALoopIsSpreadAlongTheLap()
        {
            // The loop ends 3 m higher than it starts, which a real circuit cannot do.
            List<GpxText.Point> loop = GpxText.Circle(100.0, 126, clockwise: true, stopShortM: 10.0, f => 100.0 + (3.0 * f));

            GpxImportResult result = GpxImporter.Import(GpxText.Track(loop));
            RouteTrack route = result.Route;

            Assert.Multiple(() =>
            {
                Assert.That(route.GetSample(route.SampleCount - 1).Y, Is.EqualTo(route.GetSample(0).Y).Within(0.002));
                Assert.That(route.AscentM, Is.LessThan(0.5), "a flat circuit has no climbing once the drift is removed");
                Assert.That(result.Warnings, Has.Some.Contain("above its start"));
            });
        }

        // ---- the file structure --------------------------------------------------------------------------------------

        [Test]
        public void SeveralTrackSegmentsAreJoinedInOrder()
        {
            IEnumerable<GpxText.Point> first = Enumerable.Range(0, 20).Select(i => GpxText.Local(0.0, 25.0 * i, 10.0));
            IEnumerable<GpxText.Point> second = Enumerable.Range(0, 21).Select(i => GpxText.Local(0.0, 500.0 + (25.0 * i), 10.0));

            GpxImportResult result = GpxImporter.Import(GpxText.TrackSegments("Two segments", GpxText.Gpx11, first, second));

            Assert.Multiple(() =>
            {
                Assert.That(result.RawPointCount, Is.EqualTo(41));
                Assert.That(result.Route.LengthM, Is.EqualTo(1000.0).Within(0.05), "the 25 m gap between the segments is bridged");
                Assert.That(result.Route.GetSample(0).Z, Is.LessThan(result.Route.GetSample(result.Route.SampleCount - 1).Z));
            });
        }

        [Test]
        public void ARouteIsUsedWhenThereIsNoTrack()
        {
            GpxImportResult result = GpxImporter.Import(GpxText.Route(GpxText.NorthLine(21, 50.0, 10.0, 1.0), "Planned route"));

            Assert.Multiple(() =>
            {
                Assert.That(result.Route.Name, Is.EqualTo("Planned route"));
                Assert.That(result.Route.LengthM, Is.EqualTo(Math.Sqrt((1000.0 * 1000.0) + (20.0 * 20.0))).Within(0.1));
                Assert.That(result.Warnings, Is.Empty);
            });
        }

        [Test]
        public void ATrackWinsOverARouteInTheSameFile()
        {
            string gpx = GpxText.TrackAndRoute(GpxText.NorthLine(21, 25.0, 10.0, 0.0), GpxText.NorthLine(21, 100.0, 10.0, 0.0));

            GpxImportResult result = GpxImporter.Import(gpx);

            Assert.Multiple(() =>
            {
                Assert.That(result.Route.Name, Is.EqualTo("The track"));
                Assert.That(result.Route.LengthM, Is.EqualTo(500.0).Within(0.05));
                Assert.That(result.Warnings, Has.Some.Contain("both a track and a route"));
            });
        }

        [TestCase("http://www.topografix.com/GPX/1/1")]
        [TestCase("http://www.topografix.com/GPX/1/0")]
        [TestCase(null)]
        public void TheXmlNamespaceDoesNotMatter(string? ns)
        {
            RouteTrack route = GpxImporter.Import(GpxText.Track(GpxText.NorthLine(21, 25.0, 10.0, 0.0), "Any namespace", ns)).Route;

            Assert.That(route.LengthM, Is.EqualTo(500.0).Within(0.05));
        }

        [Test]
        public void TheRouteIsNamedAfterTheTrackAndGetsAnIdFromTheName()
        {
            string gpx = GpxText.Track(GpxText.NorthLine(21, 25.0, 10.0, 0.0), "Alpe d'Huez — Climb #1");

            RouteTrack route = GpxImporter.Import(gpx).Route;

            Assert.Multiple(() =>
            {
                Assert.That(route.Name, Is.EqualTo("Alpe d'Huez — Climb #1"));
                Assert.That(route.Id, Is.EqualTo("alpe_d_huez_climb_1"));
                Assert.That(route.World, Is.EqualTo("any-route"));
                Assert.That(route.Version, Is.EqualTo(1));
                Assert.That(route.Spawns, Is.EqualTo(new[] { 0.0 }));
                Assert.That(route.Defaults, Is.SameAs(RouteDefaults.Standard));
            });
        }

        [Test]
        public void TheNameFallsBackToTheMetadataAndThenToAGenericOne()
        {
            string points = "<trkpt lat=\"45.0\" lon=\"7.0\"><ele>1</ele></trkpt><trkpt lat=\"45.001\" lon=\"7.0\"><ele>2</ele></trkpt>";
            string withMetadata = "<gpx xmlns=\"" + GpxText.Gpx11 + "\"><metadata><name>From metadata</name></metadata><trk><trkseg>" + points + "</trkseg></trk></gpx>";
            string nameless = "<gpx xmlns=\"" + GpxText.Gpx11 + "\"><trk><trkseg>" + points + "</trkseg></trk></gpx>";

            RouteTrack named = GpxImporter.Import(withMetadata).Route;
            RouteTrack generic = GpxImporter.Import(nameless).Route;

            Assert.Multiple(() =>
            {
                Assert.That(named.Name, Is.EqualTo("From metadata"));
                Assert.That(named.Id, Is.EqualTo("from_metadata"));
                Assert.That(generic.Name, Is.EqualTo("Imported route"));
                Assert.That(generic.Id, Is.EqualTo("imported_route"));
            });
        }

        [Test]
        public void TheOptionsDecideTheIdentityAndTheRoadOfTheRoute()
        {
            var options = new GpxImportOptions
            {
                Id = "my_id",
                Name = "My name",
                World = "w9",
                Version = 4,
                Surface = RouteSurface.Gravel,
                WidthM = 4.0,
                LaneCount = 1,
            };

            RouteTrack route = GpxImporter.Import(GpxText.Track(GpxText.NorthLine(21, 25.0, 10.0, 0.0), "Ignored"), options).Route;

            Assert.Multiple(() =>
            {
                Assert.That(route.Id, Is.EqualTo("my_id"));
                Assert.That(route.Name, Is.EqualTo("My name"));
                Assert.That(route.World, Is.EqualTo("w9"));
                Assert.That(route.Version, Is.EqualTo(4));
                Assert.That(route.Samples.Select(s => s.Surface), Is.All.EqualTo(RouteSurface.Gravel));
                Assert.That(route.Samples.Select(s => s.WidthM), Is.All.EqualTo(4.0));
                Assert.That(route.Samples.Select(s => s.LaneCount), Is.All.EqualTo(1));
            });
        }

        [Test]
        public void PointsThatDoNotMoveAreDropped()
        {
            List<GpxText.Point> points = GpxText.NorthLine(21, 25.0, 10.0, 0.0);
            points.Insert(5, points[5]);
            points.Insert(5, points[5]);
            points.Add(points[points.Count - 1]);

            GpxImportResult result = GpxImporter.Import(GpxText.Track(points));

            Assert.Multiple(() =>
            {
                Assert.That(result.RawPointCount, Is.EqualTo(24));
                Assert.That(result.Warnings, Has.Some.Contain("3 points that did not move the track on were dropped"));
                Assert.That(result.Route.LengthM, Is.EqualTo(500.0).Within(0.05));
                Assert.That(result.Route.Samples.Select(s => s.GradePercent), Is.All.EqualTo(0.0));
            });
        }

        [Test]
        public void ReadPointsGivesTheRawPoints()
        {
            List<GpxText.Point> points = GpxText.NorthLine(5, 25.0, 10.0, 2.0);
            points[2] = new GpxText.Point(points[2].Lat, points[2].Lon, null);

            IReadOnlyList<GpxPoint> read = GpxImporter.ReadPoints(GpxText.Track(points));

            Assert.Multiple(() =>
            {
                Assert.That(read, Has.Count.EqualTo(5));
                Assert.That(read[0].LatDeg, Is.EqualTo(points[0].Lat));
                Assert.That(read[1].ElevationM, Is.EqualTo(12.0));
                Assert.That(read[2].HasElevation, Is.False);
                Assert.That(double.IsNaN(read[2].ElevationM), Is.True);
            });
        }

        // ---- errors --------------------------------------------------------------------------------------------------

        [TestCase("", "well-formed")]
        [TestCase("this is not xml", "well-formed")]
        [TestCase("<gpx><trk>", "well-formed")]
        [TestCase("<kml xmlns=\"x\"/>", "not GPX")]
        [TestCase("<gpx xmlns=\"http://www.topografix.com/GPX/1/1\"><trk><trkseg/></trk></gpx>", "no track points")]
        [TestCase("<gpx><wpt lat=\"1\" lon=\"2\"/></gpx>", "no track points")]
        [TestCase("<gpx><trk><trkseg><trkpt lat=\"91\" lon=\"0\"/></trkseg></trk></gpx>", "invalid lat ('91')")]
        [TestCase("<gpx><trk><trkseg><trkpt lat=\"10\" lon=\"181\"/></trkseg></trk></gpx>", "invalid lon ('181')")]
        [TestCase("<gpx><trk><trkseg><trkpt lat=\"abc\" lon=\"0\"/></trkseg></trk></gpx>", "invalid lat ('abc')")]
        [TestCase("<gpx><trk><trkseg><trkpt lat=\"10\"/></trkseg></trk></gpx>", "missing or invalid lon")]
        [TestCase("<gpx><trk><trkseg><trkpt lat=\"NaN\" lon=\"0\"/></trkseg></trk></gpx>", "invalid lat")]
        public void BrokenFilesAreRejectedWithAMessageThatNamesTheProblem(string xml, string expectedFragment)
        {
            var ex = Assert.Throws<RouteFormatException>(() => GpxImporter.Import(xml));

            Assert.That(ex!.Message, Does.Contain(expectedFragment));
        }

        [Test]
        public void AnInvalidPointNamesItsLine()
        {
            string xml = "<gpx>\n<trk>\n<trkseg>\n<trkpt lat=\"10\" lon=\"10\"/>\n<trkpt lat=\"x\" lon=\"10\"/>\n</trkseg>\n</trk>\n</gpx>";

            var ex = Assert.Throws<RouteFormatException>(() => GpxImporter.Import(xml));

            Assert.That(ex!.Message, Does.Contain("line 5"));
        }

        [Test]
        public void ATrackThatIsTooShortIsRejected()
        {
            var ex = Assert.Throws<RouteFormatException>(() => GpxImporter.Import(GpxText.Track(GpxText.NorthLine(2, 5.0, 10.0, 0.0))));

            Assert.That(ex!.Message, Does.Contain("only 5 m long"));
        }

        [Test]
        public void ATrackOfOnePointIsRejected()
        {
            var ex = Assert.Throws<RouteFormatException>(() => GpxImporter.Import(GpxText.Track(GpxText.NorthLine(1, 5.0, 10.0, 0.0))));

            Assert.That(ex!.Message, Does.Contain("needs at least"));
        }

        [Test]
        public void ADocumentTypeDeclarationIsRefusedSoNoExternalEntityCanBeRead()
        {
            string xml = "<?xml version=\"1.0\"?><!DOCTYPE gpx [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]><gpx><trk><name>&xxe;</name><trkseg>"
                + "<trkpt lat=\"1\" lon=\"1\"/><trkpt lat=\"1.001\" lon=\"1\"/></trkseg></trk></gpx>";

            var ex = Assert.Throws<RouteFormatException>(() => GpxImporter.Import(xml));

            Assert.That(ex!.Message, Does.Contain("well-formed").And.Contain("DTD"));
        }

        [Test]
        public void NullInputAndBadOptionsAreArgumentErrors()
        {
            string gpx = GpxText.Track(GpxText.NorthLine(21, 25.0, 10.0, 0.0));

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentNullException>(() => GpxImporter.Import(null!));
                Assert.Throws<ArgumentOutOfRangeException>(() => GpxImporter.Import(gpx, new GpxImportOptions { StepM = 5.01 }));
                Assert.Throws<ArgumentOutOfRangeException>(() => GpxImporter.Import(gpx, new GpxImportOptions { StepM = 0.4 }));
                Assert.Throws<ArgumentOutOfRangeException>(() => GpxImporter.Import(gpx, new GpxImportOptions { SmoothingPasses = 11 }));
                Assert.Throws<ArgumentOutOfRangeException>(() => GpxImporter.Import(gpx, new GpxImportOptions { WidthM = 0.0 }));
                Assert.Throws<ArgumentOutOfRangeException>(() => GpxImporter.Import(gpx, new GpxImportOptions { LaneCount = 0 }));
            });
        }

        // ---- the two files in testdata/routes ------------------------------------------------------------------------

        [Test]
        public void TheHillLoopFileBecomesAClosedClockwiseCircuit()
        {
            string path = TestRoutes.TestDataPath("routes", "synthetic-hill-loop.gpx");

            GpxImportResult result = GpxImporter.ImportFile(path);
            RouteTrack route = result.Route;

            // Reference numbers from the generator script (independent haversine sum): 379 points, 3004.170 m between them,
            // 6.925 m from the last point back to the first.
            Assert.Multiple(() =>
            {
                Assert.That(result.RawPointCount, Is.EqualTo(379));
                Assert.That(result.RawLengthM, Is.EqualTo(3004.170 + 6.925).Within(0.05));
                Assert.That(result.IsLoop, Is.True);
                Assert.That(route.Name, Is.EqualTo("Synthetic hill loop"));
                Assert.That(route.Id, Is.EqualTo("synthetic_hill_loop"));
                Assert.That(route.Direction, Is.EqualTo(RouteDirection.Clockwise));
                Assert.That(route.LapSegment, Is.Not.Null);
                Assert.That(route.IsClosedLoop, Is.True);
                Assert.That(route.LengthM, Is.InRange(3011.0, 3025.0), "the horizontal length plus the slope: the hill adds a few metres of road");
                Assert.That(route.AscentM, Is.InRange(50.0, 62.0), "a 55 m hill; the 77 m the raw noisy elevations add up to is gone");
                Assert.That(route.Samples.Max(s => Math.Abs(s.GradePercent)), Is.InRange(5.0, 12.0));
                Assert.That(route.Samples.Max(s => s.Y) - route.Samples.Min(s => s.Y), Is.InRange(50.0, 58.0));
                Assert.That(WidestSpacing(route), Is.LessThanOrEqualTo(5.0 + 0.002));
                Assert.That(route.Samples.Average(s => s.X), Is.EqualTo(0.0).Within(0.01), "the origin is the centroid");
                Assert.That(route.Samples.Average(s => s.Z), Is.EqualTo(0.0).Within(0.01));
                Assert.That(route.GetSample(0).Y, Is.EqualTo(route.GetSample(route.SampleCount - 1).Y).Within(1e-6));
                Assert.That(RouteValidator.Validate(route).IsValid, Is.True);
            });
        }

        [Test]
        public void TheWallRouteFileIsClampedAndKeepsItsClimb()
        {
            string path = TestRoutes.TestDataPath("routes", "synthetic-wall-route.gpx");

            GpxImportResult result = GpxImporter.ImportFile(path);
            RouteTrack route = result.Route;

            // Reference numbers from the generator script: 29 route points, 2399.894 m of haversine distance, 67.5 m of climbing
            // (a 150 m wall at 30 %, then 3 % up, then 6 % down).
            Assert.Multiple(() =>
            {
                Assert.That(result.RawPointCount, Is.EqualTo(29));
                Assert.That(result.RawLengthM, Is.EqualTo(2399.894).Within(0.01));
                Assert.That(result.IsLoop, Is.False);
                Assert.That(route.Name, Is.EqualTo("Synthetic wall route"));
                Assert.That(route.Direction, Is.EqualTo(RouteDirection.Forward));
                Assert.That(route.LengthM, Is.InRange(2407.0, 2410.0));
                Assert.That(route.AscentM, Is.InRange(66.0, 70.0));
                Assert.That(result.ClampedGradeSampleCount, Is.GreaterThan(10));
                Assert.That(route.Samples.Max(s => Math.Abs(s.GradePercent)), Is.EqualTo(20.0).Within(1e-9), "the 30 % wall is clamped to 20 %");
                Assert.That(route.Samples.Min(s => s.GradePercent), Is.InRange(-7.0, -5.0), "the descent is 6 %");
                Assert.That(route.Samples.Max(s => s.Y), Is.InRange(186.5, 187.6));
                Assert.That(route.Samples.Select(s => s.Y).First(), Is.EqualTo(120.0).Within(0.001));
                Assert.That(route.Samples.Select(s => s.Y).Last(), Is.EqualTo(133.5).Within(0.001));
                Assert.That(RouteValidator.Validate(route).IsValid, Is.True);
            });
        }

        [Test]
        public void ImportedRoutesSurviveTheJsonRoundTrip()
        {
            foreach (string file in new[] { "synthetic-hill-loop.gpx", "synthetic-wall-route.gpx" })
            {
                RouteTrack route = GpxImporter.ImportFile(TestRoutes.TestDataPath("routes", file)).Route;

                RouteTrack restored = RouteJson.Parse(RouteJson.ToJson(route));

                Assert.Multiple(() =>
                {
                    Assert.That(restored.SampleCount, Is.EqualTo(route.SampleCount), file);
                    Assert.That(restored.LengthM, Is.EqualTo(route.LengthM), file);
                    Assert.That(restored.AscentM, Is.EqualTo(route.AscentM), file);
                    Assert.That(restored.Direction, Is.EqualTo(route.Direction), file);
                    Assert.That(restored.Segments.Count, Is.EqualTo(route.Segments.Count), file);
                    for (int i = 0; i < route.SampleCount; i++)
                    {
                        Assert.That(restored.GetSample(i).S, Is.EqualTo(route.GetSample(i).S), file + " sample " + i);
                        Assert.That(restored.GetSample(i).GradePercent, Is.EqualTo(route.GetSample(i).GradePercent), file + " sample " + i);
                    }
                });
            }
        }

        [Test]
        public void ImportingTheSameFileTwiceGivesTheSameRoute()
        {
            string text = File.ReadAllText(TestRoutes.TestDataPath("routes", "synthetic-hill-loop.gpx"));

            string first = RouteJson.ToJson(GpxImporter.Import(text).Route);
            string second = RouteJson.ToJson(GpxImporter.Import(text).Route);

            Assert.That(second, Is.EqualTo(first));
        }
    }
}
