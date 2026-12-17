#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>The validation rules: monotonic s, spacing, grade limit, segment and junction bounds.</summary>
    [TestFixture]
    public class RouteValidatorTests
    {
        private static RouteSample Sample(double s, double grade = 0.0, double width = 6.0, int lanes = 2, double bank = 0.0, double y = 0.0)
        {
            return new RouteSample(s, 0.0, y, s, grade, RouteSurface.Asphalt, width, bank, lanes);
        }

        private static RouteTrack Build(
            IReadOnlyList<RouteSample> samples,
            double? length = null,
            double? ascent = null,
            IEnumerable<RouteSegment>? segments = null,
            IEnumerable<RouteJunction>? junctions = null,
            IEnumerable<double>? spawns = null,
            IEnumerable<RouteCamera>? cameras = null,
            RouteDefaults? defaults = null,
            string id = "r1",
            string name = "Route",
            string world = "w",
            int version = 1)
        {
            return new RouteTrack(id, name, world, version, RouteDirection.Forward, samples, length, ascent, segments, junctions, spawns, cameras, defaults);
        }

        private static RouteSample[] Line(int count, double spacing = 5.0)
        {
            return Enumerable.Range(0, count).Select(i => Sample(i * spacing)).ToArray();
        }

        [Test]
        public void AWellFormedRouteHasNoIssues()
        {
            RouteTrack route = Build(
                Line(201),
                segments: new[]
                {
                    new RouteSegment("s1", SegmentType.Sprint, 100.0, 200.0, "Sprint"),
                    new RouteSegment("k1", SegmentType.Kom, 300.0, 600.0, "KOM"),
                    new RouteSegment("lap", SegmentType.Lap, 0.0, 1000.0, "Lap"),
                },
                junctions: new[] { new RouteJunction(500.0, new[] { new RouteBranch("other", 1) }, "continue") },
                spawns: new[] { 0.0, 400.0 },
                cameras: new[] { new RouteCamera(250.0, "landmark", 1.0, 2.0, 3.0) });

            RouteValidationResult result = RouteValidator.Validate(route);

            Assert.Multiple(() =>
            {
                Assert.That(result.IsValid, Is.True, string.Join("; ", result.Issues));
                Assert.That(result.Issues, Is.Empty);
                Assert.That(result.DescribeErrors(), Is.Empty);
            });
        }

        [Test]
        public void DistanceMustIncreaseFromSampleToSample()
        {
            RouteSample[] samples = { Sample(0.0), Sample(5.0), Sample(5.0), Sample(10.0), Sample(8.0), Sample(13.0) };
            RouteValidationResult result = RouteValidator.Validate(Build(samples));

            Assert.Multiple(() =>
            {
                Assert.That(result.IsValid, Is.False);
                Assert.That(result.Errors.Count(e => e.Code == RouteIssueCodes.DistanceNotMonotonic), Is.EqualTo(2), "5 -> 5 and 10 -> 8");
                Assert.That(result.Errors.First(e => e.Code == RouteIssueCodes.DistanceNotMonotonic).Message, Does.Contain("sample 1"));
            });
        }

        [Test]
        public void TheFirstSampleMustBeAtZero()
        {
            RouteValidationResult result = RouteValidator.Validate(Build(new[] { Sample(2.0), Sample(7.0), Sample(12.0) }));

            Assert.That(result.Has(RouteIssueCodes.FirstDistanceNotZero), Is.True);
        }

        [TestCase(5.0, false)]
        [TestCase(5.005, false)]
        [TestCase(5.02, true)]
        [TestCase(5.5, true)]
        [TestCase(12.0, true)]
        [TestCase(1.0, false)]
        public void SamplesMayBeAtMostFiveMetresApart(double spacing, bool tooFar)
        {
            RouteValidationResult result = RouteValidator.Validate(Build(Line(5, spacing)));

            Assert.That(result.Has(RouteIssueCodes.SpacingTooLarge), Is.EqualTo(tooFar));
        }

        [TestCase(0.0, true)]
        [TestCase(19.99, true)]
        [TestCase(20.0, true)]
        [TestCase(-20.0, true)]
        [TestCase(20.01, false)]
        [TestCase(-20.01, false)]
        [TestCase(35.0, false)]
        public void GradeMustStayWithinTwentyPercent(double grade, bool valid)
        {
            RouteSample[] samples = { Sample(0.0), Sample(5.0, grade), Sample(10.0) };
            RouteValidationResult result = RouteValidator.Validate(Build(samples));

            Assert.That(result.Has(RouteIssueCodes.GradeOutOfRange), Is.Not.EqualTo(valid));
            Assert.That(result.IsValid, Is.EqualTo(valid));
        }

        [Test]
        public void ValuesThatAreNotNumbersAreRejected()
        {
            RouteSample[] samples = { Sample(0.0), Sample(5.0, double.NaN), Sample(10.0, y: double.PositiveInfinity) };

            RouteValidationResult result = RouteValidator.Validate(Build(samples));

            Assert.That(result.Errors.Count(e => e.Code == RouteIssueCodes.SampleNotFinite), Is.EqualTo(2));
        }

        [Test]
        public void WidthLanesAndBankingAreChecked()
        {
            RouteSample[] samples =
            {
                Sample(0.0),
                Sample(5.0, width: 0.0),
                Sample(10.0, lanes: 0),
                Sample(15.0, bank: 75.0),
                Sample(20.0, width: 45.0),
                Sample(25.0, lanes: 12),
                Sample(30.0, bank: 42.0),
            };

            RouteValidationResult result = RouteValidator.Validate(Build(samples));

            Assert.Multiple(() =>
            {
                Assert.That(result.Errors.Select(e => e.Code), Is.SupersetOf(new[] { RouteIssueCodes.WidthInvalid, RouteIssueCodes.LaneCountInvalid, RouteIssueCodes.BankOutOfRange }));
                Assert.That(result.Errors.Count, Is.EqualTo(3), "zero width, zero lanes, 75 degrees of bank");
                Assert.That(result.Warnings.Count, Is.EqualTo(2), "a 45 m road and 12 lanes look wrong but are not errors; a 42 degree bank is a velodrome");
            });
        }

        [Test]
        public void TheDeclaredLengthMustMatchTheSamples()
        {
            RouteSample[] samples = Line(21);

            Assert.Multiple(() =>
            {
                Assert.That(RouteValidator.Validate(Build(samples, length: 100.0)).IsValid, Is.True);
                Assert.That(RouteValidator.Validate(Build(samples, length: 100.5)).IsValid, Is.True, "within a metre");
                Assert.That(RouteValidator.Validate(Build(samples, length: 150.0)).Has(RouteIssueCodes.LengthMismatch), Is.True);
                Assert.That(RouteValidator.Validate(Build(samples, length: 60.0)).Has(RouteIssueCodes.LengthMismatch), Is.True);
            });
        }

        [Test]
        public void ADeclaredAscentThatDisagreesIsAWarningNotAnError()
        {
            RouteSample[] samples = { Sample(0.0, y: 0.0), Sample(5.0, y: 2.0), Sample(10.0, y: 4.0), Sample(15.0, y: 4.0) };

            RouteValidationResult result = RouteValidator.Validate(Build(samples, ascent: 40.0));

            Assert.Multiple(() =>
            {
                Assert.That(result.Has(RouteIssueCodes.AscentMismatch), Is.True);
                Assert.That(result.IsValid, Is.True);
                Assert.That(RouteValidator.Validate(Build(samples, ascent: 4.0)).Has(RouteIssueCodes.AscentMismatch), Is.False);
            });
        }

        [Test]
        public void ADistanceThatDisagreesWithThePositionsIsAWarning()
        {
            RouteSample[] samples =
            {
                new RouteSample(0.0, 0.0, 0.0, 0.0, 0.0, RouteSurface.Asphalt, 6.0, 0.0, 2),
                new RouteSample(5.0, 0.0, 0.0, 5.0, 0.0, RouteSurface.Asphalt, 6.0, 0.0, 2),
                new RouteSample(10.0, 0.0, 0.0, 12.0, 0.0, RouteSurface.Asphalt, 6.0, 0.0, 2),
            };

            RouteValidationResult result = RouteValidator.Validate(Build(samples));

            Assert.Multiple(() =>
            {
                Assert.That(result.Warnings.Select(w => w.Code), Is.EqualTo(new[] { RouteIssueCodes.DistanceInconsistentWithGeometry }));
                Assert.That(result.IsValid, Is.True);
            });
        }

        // ---- segments ------------------------------------------------------------------------------------------------

        [Test]
        public void SegmentsMustLieInsideTheRoute()
        {
            RouteSample[] samples = Line(21); // 100 m
            RouteSegment[] segments =
            {
                new RouteSegment("ok", SegmentType.Sprint, 10.0, 100.0, "Ends at the finish"),
                new RouteSegment("past_end", SegmentType.Kom, 50.0, 100.5, "Too long"),
                new RouteSegment("before_start", SegmentType.Kom, -1.0, 20.0, "Starts early"),
            };

            RouteValidationResult result = RouteValidator.Validate(Build(samples, segments: segments));

            Assert.Multiple(() =>
            {
                Assert.That(result.Errors.Count(e => e.Code == RouteIssueCodes.SegmentBounds), Is.EqualTo(2));
                Assert.That(string.Join(" ", result.Errors.Select(e => e.Message)), Does.Contain("past_end").And.Contain("before_start"));
                Assert.That(string.Join(" ", result.Errors.Select(e => e.Message)), Does.Not.Contain("'ok'"));
            });
        }

        [TestCase(50.0, 50.0)]
        [TestCase(60.0, 40.0)]
        public void ASegmentMustEndAfterItStarts(double start, double end)
        {
            RouteValidationResult result = RouteValidator.Validate(
                Build(Line(21), segments: new[] { new RouteSegment("bad", SegmentType.Sprint, start, end, "Bad") }));

            Assert.That(result.Has(RouteIssueCodes.SegmentInverted), Is.True);
        }

        [Test]
        public void SegmentIdsMustBeUniqueAndNotEmpty()
        {
            RouteSegment[] segments =
            {
                new RouteSegment("same", SegmentType.Sprint, 10.0, 20.0, "One"),
                new RouteSegment("same", SegmentType.Kom, 30.0, 40.0, "Two"),
                new RouteSegment(string.Empty, SegmentType.Kom, 50.0, 60.0, "Three"),
            };

            RouteValidationResult result = RouteValidator.Validate(Build(Line(21), segments: segments));

            Assert.Multiple(() =>
            {
                Assert.That(result.Has(RouteIssueCodes.SegmentIdDuplicate), Is.True);
                Assert.That(result.Has(RouteIssueCodes.SegmentIdEmpty), Is.True);
            });
        }

        [Test]
        public void ARouteHasAtMostOneLap()
        {
            RouteSegment[] segments =
            {
                new RouteSegment("lap1", SegmentType.Lap, 0.0, 50.0, "Lap"),
                new RouteSegment("lap2", SegmentType.Lap, 50.0, 100.0, "Lap again"),
            };

            Assert.That(RouteValidator.Validate(Build(Line(21), segments: segments)).Has(RouteIssueCodes.SegmentMultipleLaps), Is.True);
        }

        [Test]
        public void OverlappingSegmentsOfTheSameTypeAreFlagged()
        {
            RouteSegment[] overlapping =
            {
                new RouteSegment("a", SegmentType.Sprint, 10.0, 40.0, "A"),
                new RouteSegment("b", SegmentType.Sprint, 30.0, 60.0, "B"),
            };
            RouteSegment[] differentTypes =
            {
                new RouteSegment("a", SegmentType.Sprint, 10.0, 40.0, "A"),
                new RouteSegment("b", SegmentType.Kom, 30.0, 60.0, "B"),
                new RouteSegment("lap", SegmentType.Lap, 0.0, 100.0, "Lap"),
            };

            Assert.Multiple(() =>
            {
                RouteValidationResult flagged = RouteValidator.Validate(Build(Line(21), segments: overlapping));
                Assert.That(flagged.Has(RouteIssueCodes.SegmentOverlap), Is.True);
                Assert.That(flagged.IsValid, Is.True, "an overlap is a warning");
                Assert.That(RouteValidator.Validate(Build(Line(21), segments: differentTypes)).Issues, Is.Empty);
            });
        }

        // ---- junctions, spawns, cameras, defaults --------------------------------------------------------------------

        [Test]
        public void JunctionsMustLieInsideTheRouteAndHaveBranches()
        {
            RouteJunction[] junctions =
            {
                new RouteJunction(500.0, new[] { new RouteBranch("a", 0) }),
                new RouteJunction(-5.0, new[] { new RouteBranch("a", 0) }),
                new RouteJunction(50.0, Array.Empty<RouteBranch>()),
            };

            RouteValidationResult result = RouteValidator.Validate(Build(Line(21), junctions: junctions));

            Assert.Multiple(() =>
            {
                Assert.That(result.Errors.Count(e => e.Code == RouteIssueCodes.JunctionBounds), Is.EqualTo(2));
                Assert.That(result.Has(RouteIssueCodes.JunctionNoBranches), Is.True);
            });
        }

        [Test]
        public void AJunctionDefaultMustBeContinueOrABranchRoute()
        {
            RouteJunction[] good =
            {
                new RouteJunction(100.0, new[] { new RouteBranch("x", 0) }, "continue"),
                new RouteJunction(300.0, new[] { new RouteBranch("x", 0), new RouteBranch("y", 1) }, "y"),
            };
            RouteJunction[] bad = { new RouteJunction(100.0, new[] { new RouteBranch("x", 0) }, "z") };

            Assert.Multiple(() =>
            {
                Assert.That(RouteValidator.Validate(Build(Line(81), junctions: good)).Issues, Is.Empty);
                Assert.That(RouteValidator.Validate(Build(Line(81), junctions: bad)).Has(RouteIssueCodes.JunctionDefaultUnknown), Is.True);
            });
        }

        [Test]
        public void BranchesNeedARouteAndANonNegativeLane()
        {
            RouteJunction[] junctions =
            {
                new RouteJunction(20.0, new[] { new RouteBranch(string.Empty, 0) }),
                new RouteJunction(60.0, new[] { new RouteBranch("continue", 0) }),
                new RouteJunction(80.0, new[] { new RouteBranch("x", -1) }),
            };

            RouteValidationResult result = RouteValidator.Validate(Build(Line(21), junctions: junctions));

            Assert.That(result.Errors.Count(e => e.Code == RouteIssueCodes.JunctionBranchInvalid), Is.EqualTo(3));
        }

        [Test]
        public void JunctionsCloserThanThePromptDistanceAreFlagged()
        {
            RouteJunction[] junctions =
            {
                new RouteJunction(20.0, new[] { new RouteBranch("x", 0) }),
                new RouteJunction(100.0, new[] { new RouteBranch("x", 0) }),
            };

            RouteValidationResult result = RouteValidator.Validate(Build(Line(21), junctions: junctions));

            Assert.Multiple(() =>
            {
                Assert.That(result.Has(RouteIssueCodes.JunctionTooClose), Is.True);
                Assert.That(result.IsValid, Is.True);
            });
        }

        [Test]
        public void SpawnPointsAndCamerasMustLieOnTheRoute()
        {
            RouteValidationResult result = RouteValidator.Validate(
                Build(
                    Line(21),
                    spawns: new[] { 0.0, 50.0, 50.0, 120.0 },
                    cameras: new[] { new RouteCamera(250.0, "landmark", 0, 0, 0), new RouteCamera(10.0, " ", 0, 0, 0) }));

            Assert.Multiple(() =>
            {
                Assert.That(result.Errors.Count(e => e.Code == RouteIssueCodes.SpawnBounds), Is.EqualTo(1));
                Assert.That(result.Warnings.Count(w => w.Code == RouteIssueCodes.SpawnDuplicate), Is.EqualTo(1));
                Assert.That(result.Has(RouteIssueCodes.CameraBounds), Is.True);
                Assert.That(result.Has(RouteIssueCodes.CameraTypeEmpty), Is.True);
            });
        }

        [Test]
        public void TheDefaultTimeAndWeatherAreChecked()
        {
            Assert.Multiple(() =>
            {
                Assert.That(RouteValidator.Validate(Build(Line(5), defaults: new RouteDefaults(24 * 60, "clear"))).Has(RouteIssueCodes.DefaultsTimeInvalid), Is.True);
                Assert.That(RouteValidator.Validate(Build(Line(5), defaults: new RouteDefaults(-1, "clear"))).Has(RouteIssueCodes.DefaultsTimeInvalid), Is.True);
                Assert.That(RouteValidator.Validate(Build(Line(5), defaults: new RouteDefaults(600, ""))).Has(RouteIssueCodes.DefaultsWeatherEmpty), Is.True);
                Assert.That(RouteValidator.Validate(Build(Line(5), defaults: new RouteDefaults(600, "rain"))).Issues, Is.Empty);
            });
        }

        [Test]
        public void TheHeaderIsChecked()
        {
            RouteValidationResult result = RouteValidator.Validate(Build(Line(5), id: " ", name: "", world: "", version: 0));

            Assert.Multiple(() =>
            {
                Assert.That(result.Has(RouteIssueCodes.IdEmpty), Is.True);
                Assert.That(result.Has(RouteIssueCodes.VersionInvalid), Is.True);
                Assert.That(result.Warnings.Select(w => w.Code), Is.EquivalentTo(new[] { RouteIssueCodes.NameEmpty, RouteIssueCodes.WorldEmpty }));
            });
        }

        // ---- reporting -----------------------------------------------------------------------------------------------

        [Test]
        public void ARepeatedProblemIsListedFewTimesAndThenSummarised()
        {
            RouteSample[] samples = Enumerable.Range(0, 100).Select(i => Sample(i * 5.0, grade: 30.0)).ToArray();

            RouteValidationResult result = RouteValidator.Validate(Build(samples));

            Assert.Multiple(() =>
            {
                Assert.That(result.Errors.Count(e => e.Code == RouteIssueCodes.GradeOutOfRange), Is.EqualTo(9), "8 listed and one summary line");
                Assert.That(result.Errors.Last().Message, Does.Contain("92 more"));
            });
        }

        [Test]
        public void DescribeErrorsJoinsAndTruncates()
        {
            RouteSample[] samples = Enumerable.Range(0, 20).Select(i => Sample(i * 5.0, grade: 30.0)).ToArray();

            string description = RouteValidator.Validate(Build(samples)).DescribeErrors(3);

            Assert.Multiple(() =>
            {
                Assert.That(description, Does.StartWith("Sample 0"));
                Assert.That(description, Does.Contain("; "));
                Assert.That(description, Does.EndWith("more"));
            });
        }

        [Test]
        public void AnIssueReadsAsSeverityCodeAndMessage()
        {
            var issue = new RouteIssue(RouteIssueSeverity.Warning, RouteIssueCodes.NameEmpty, "No name.");

            Assert.That(issue.ToString(), Is.EqualTo("Warning name.empty: No name."));
        }

        [Test]
        public void ValidatingNothingIsAnError()
        {
            Assert.Throws<ArgumentNullException>(() => RouteValidator.Validate(null!));
        }
    }
}
