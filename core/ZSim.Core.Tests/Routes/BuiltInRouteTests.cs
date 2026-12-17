#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>The shipped routes: they build, validate, match their descriptors, and the three authored ones match their briefs.</summary>
    [TestFixture]
    public class BuiltInRouteTests
    {
        private static IEnumerable<ProfileRoute> EveryBuiltInRoute()
        {
            return AuthoredRoutes.All.Concat(GrandTourRoutes.All);
        }

        private static IEnumerable<TestCaseData> EveryBuiltInRouteCase()
        {
            return EveryBuiltInRoute().Select(r => new TestCaseData(r).SetArgDisplayNames(r.Descriptor.Id));
        }

        [TestCaseSource(nameof(EveryBuiltInRouteCase))]
        public void EveryBuiltInRouteBuildsWithoutAnyValidationIssue(ProfileRoute definition)
        {
            RouteTrack route = definition.Build();
            RouteValidationResult result = RouteValidator.Validate(route);

            Assert.Multiple(() =>
            {
                Assert.That(result.Issues, Is.Empty, string.Join("; ", result.Issues));
                Assert.That(route.Id, Is.EqualTo(definition.Descriptor.Id));
                Assert.That(route.Name, Is.EqualTo(definition.Descriptor.Name));
                Assert.That(route.LastS, Is.EqualTo(route.LengthM).Within(1e-6));
            });
        }

        [TestCaseSource(nameof(EveryBuiltInRouteCase))]
        public void TheDescriptorTotalsMatchTheBuiltTrack(ProfileRoute definition)
        {
            RouteDescriptor descriptor = definition.Descriptor;
            RouteTrack route = definition.Build();

            Assert.Multiple(() =>
            {
                Assert.That(route.LengthM, Is.EqualTo(descriptor.LengthM).Within(0.01 * descriptor.LengthM), "length");
                Assert.That(route.AscentM, Is.EqualTo(descriptor.AscentM).Within(Math.Max(1.0, 0.02 * descriptor.AscentM)), "ascent");
                Assert.That(route.IsClosedLoop, Is.EqualTo(descriptor.IsLoop), "loop");
                Assert.That(descriptor.LengthM, Is.EqualTo(definition.Profile.LengthM).Within(0.1));
                Assert.That(descriptor.AscentM, Is.EqualTo(definition.Profile.AscentM).Within(0.1));
            });
        }

        [TestCaseSource(nameof(EveryBuiltInRouteCase))]
        public void AuthoredDifficultiesStayWithinOneStepOfTheEstimate(ProfileRoute definition)
        {
            int estimate = RouteDifficulty.Estimate(definition.Build());

            Assert.That(definition.Descriptor.Difficulty, Is.InRange(estimate - 1, estimate + 1));
        }

        [Test]
        public void BuildingIsDeterministic()
        {
            foreach (ProfileRoute definition in AuthoredRoutes.All.Concat(new[] { GrandTourRoutes.Get("gt_alpe_dhuez"), GrandTourRoutes.Get("gt_finale_champs_style") }))
            {
                Assert.That(RouteJson.ToJson(definition.Build()), Is.EqualTo(RouteJson.ToJson(definition.Build())), definition.Descriptor.Id);
            }
        }

        [Test]
        public void ProvenanceIsLabelled()
        {
            Assert.Multiple(() =>
            {
                foreach (ProfileRoute authored in AuthoredRoutes.All)
                {
                    Assert.That(authored.Descriptor.Source, Is.EqualTo(RouteSourceKind.Authored), authored.Descriptor.Id);
                    Assert.That(authored.Descriptor.Attribution, Does.Contain("not modelled on a real road"), authored.Descriptor.Id);
                    Assert.That(authored.Published, Is.Null, authored.Descriptor.Id);
                }

                foreach (ProfileRoute approximation in GrandTourRoutes.All)
                {
                    Assert.That(approximation.Descriptor.Source, Is.EqualTo(RouteSourceKind.ProfileApproximation), approximation.Descriptor.Id);
                    Assert.That(approximation.Descriptor.Attribution, Does.StartWith("Profile approximation, not the official route"), approximation.Descriptor.Id);
                    Assert.That(approximation.Descriptor.Category, Is.EqualTo(RouteCategory.GrandTours), approximation.Descriptor.Id);
                    Assert.That(approximation.Published, Is.Not.Null, approximation.Descriptor.Id);
                }
            });
        }

        [Test]
        public void SegmentsAreMovedOntoTheRoadDistance()
        {
            RouteTrack mountain = AuthoredRoutes.Mountains.Build();
            RouteSegment kom = mountain.Segments.Single(s => s.Id == "kom_alta_pass");
            RouteTrack sea = AuthoredRoutes.Sea.Build();

            Assert.Multiple(() =>
            {
                // The road is a little longer than the map distance on the climb, so the KOM ends a little after 16 km of road.
                Assert.That(kom.StartS, Is.EqualTo(4000.0).Within(5.0));
                Assert.That(kom.EndS, Is.InRange(16000.0, 16100.0));
                Assert.That(kom.Type, Is.EqualTo(SegmentType.Kom));
                Assert.That(mountain.ElevationAt(kom.EndS), Is.EqualTo(mountain.Samples.Max(s => s.Y)).Within(3.0), "the KOM ends at the summit");
                Assert.That(sea.Segments.Select(s => s.Id), Is.EquivalentTo(new[] { "lap", "kom_cap_rise", "kom_lighthouse_rise", "sprint_harbour" }));
                Assert.That(sea.Segments.Single(s => s.Id == "kom_cap_rise").StartS, Is.EqualTo(3000.0).Within(3.0));
            });
        }

        [Test]
        public void ProfileRoutesRejectSegmentsOffTheProfile()
        {
            ProfileRoute city = AuthoredRoutes.City;

            Assert.Throws<ArgumentException>(() => new ProfileRoute(
                city.Descriptor,
                city.Profile,
                new ZSim.Core.Routes.Generation.SyntheticPathOptions(),
                new[] { new RouteSegment("too_far", SegmentType.Sprint, 14000.0, 16000.0, "Too far") }));
        }

        // ---- the three briefs ----------------------------------------------------------------------------------------

        [Test]
        public void TheCityRouteIsATwelveToEighteenKilometreLoopOfJunctionCornersAndShortRamps()
        {
            RouteTrack route = AuthoredRoutes.City.Build();
            List<double> corners = PathMetrics.Hairpins(route, 70.0, 100.0);

            Assert.Multiple(() =>
            {
                Assert.That(route.LengthM, Is.InRange(12000.0, 18000.0));
                Assert.That(route.IsClosedLoop, Is.True);
                Assert.That(route.LapSegment, Is.Not.Null);
                Assert.That(corners.Count, Is.GreaterThanOrEqualTo(20), "dense right-angle corners");
                Assert.That(route.Samples.Max(s => Math.Abs(s.GradePercent)), Is.LessThan(5.0), "gentle ramps");
                Assert.That(route.Samples.Max(s => s.Y) - route.Samples.Min(s => s.Y), Is.LessThan(25.0));
                Assert.That(Ramps(route, 1.5).Count, Is.GreaterThanOrEqualTo(5), "several short ramps");
                Assert.That(Ramps(route, 1.5).All(r => r < 600.0), Is.True, "the ramps are short");
                Assert.That(LoopMetrics.LoopClearance(route, 150.0), Is.GreaterThan(30.0));
            });
        }

        [Test]
        public void TheMountainRouteClimbsTwelveKilometresThroughHairpinsAndDescends()
        {
            ProfileRoute definition = AuthoredRoutes.Mountains;
            RouteTrack route = definition.Build();
            RouteSegment climb = route.Segments.Single(s => s.Type == SegmentType.Kom);
            double summitS = route.Samples.OrderByDescending(s => s.Y).First().S;
            List<double> hairpins = PathMetrics.Hairpins(route);

            Assert.Multiple(() =>
            {
                Assert.That(route.LengthM, Is.InRange(25000.0, 30000.0));
                Assert.That(route.IsClosedLoop, Is.False);
                Assert.That(climb.LengthM, Is.EqualTo(12000.0).Within(100.0));
                Assert.That(route.AverageGradeBetween(climb.StartS, climb.EndS), Is.InRange(6.0, 9.0));
                for (double km = 0.0; km < 12.0; km++)
                {
                    double from = climb.StartS + (km * climb.LengthM / 12.0);
                    double grade = route.AverageGradeBetween(from + 50.0, from + (climb.LengthM / 12.0) - 50.0);
                    Assert.That(grade, Is.InRange(5.5, 9.5), "climb kilometre " + (km + 1));
                }

                Assert.That(summitS, Is.InRange(climb.EndS - 100.0, climb.EndS + 600.0), "the summit is at the top of the climb");
                Assert.That(hairpins.Count(s => s > climb.StartS && s < climb.EndS), Is.GreaterThanOrEqualTo(10), "hairpins on the climb");
                Assert.That(hairpins.Count(s => s < climb.StartS - 300.0), Is.EqualTo(0), "no hairpins in the valley");
                Assert.That(route.Samples.Where(s => s.S > summitS).Min(s => s.GradePercent), Is.LessThan(-6.0), "a real descent");
                Assert.That(route.ElevationAt(route.LengthM), Is.LessThan(route.Samples.Max(s => s.Y) - 500.0));
            });
        }

        [Test]
        public void TheSeaRouteIsAFlatTwentyKilometreLoopWithLongCurvesAndTwoShortRises()
        {
            RouteTrack route = AuthoredRoutes.Sea.Build();

            Assert.Multiple(() =>
            {
                Assert.That(route.LengthM, Is.EqualTo(20000.0).Within(100.0));
                Assert.That(route.IsClosedLoop, Is.True);
                Assert.That(LoopMetrics.MaxTurnWithin(route, 100.0), Is.LessThan(25.0), "no sharp corner anywhere");
                Assert.That(LoopMetrics.MaxTurnWithin(route, 2000.0), Is.GreaterThan(30.0), "but it does curve");
                Assert.That(Ramps(route, 2.0).Count, Is.EqualTo(2), "two rises");
                Assert.That(Ramps(route, 2.0).All(r => r <= 700.0), Is.True, "short rises");
                Assert.That(route.AscentM, Is.InRange(35.0, 50.0));
                Assert.That(route.Samples.Max(s => s.Y), Is.LessThan(40.0), "by the sea");
                Assert.That(LoopMetrics.LoopClearance(route, 300.0), Is.GreaterThan(100.0));
            });
        }

        /// <summary>The lengths of the uphill stretches steeper than <paramref name="minGradePercent"/>, in metres.</summary>
        private static List<double> Ramps(RouteTrack route, double minGradePercent)
        {
            var ramps = new List<double>();
            double start = double.NaN;
            foreach (RouteSample sample in route.Samples)
            {
                bool steep = sample.GradePercent >= minGradePercent;
                if (steep && double.IsNaN(start))
                {
                    start = sample.S;
                }
                else if (!steep && !double.IsNaN(start))
                {
                    ramps.Add(sample.S - start);
                    start = double.NaN;
                }
            }

            return ramps;
        }
    }
}
