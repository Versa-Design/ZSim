#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Generation;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>Distance/elevation profiles and the placeholder climb library.</summary>
    [TestFixture]
    public class ElevationProfileTests
    {
        /// <summary>A join becomes a parabola of 12 m per point of grade change, the lines outside it untouched.</summary>
        [Test]
        public void VerticalCurvesRoundTheJoinsAndLeaveTheRestAlone()
        {
            ElevationProfile linear = ElevationProfile.FromGradeSteps(100.0, new[] { (1000.0, 0.2), (1000.0, 7.0), (1000.0, -3.0) });
            ElevationProfile rounded = linear.WithVerticalCurves(flatEnds: false);
            double first = 12.0 * 6.8;
            Assert.Multiple(() =>
            {
                Assert.That(rounded.HasVerticalCurves, Is.True);
                Assert.That(linear.HasVerticalCurves, Is.False);
                Assert.That(rounded.ElevationAt(0.0), Is.EqualTo(100.0));
                Assert.That(rounded.ElevationAt(3000.0), Is.EqualTo(linear.EndElevationM).Within(1e-9));
                Assert.That(rounded.ElevationAt(1000.0 - (first * 0.5) - 1.0), Is.EqualTo(linear.ElevationAt(1000.0 - (first * 0.5) - 1.0)).Within(1e-9), "before the curve");
                Assert.That(rounded.ElevationAt(1000.0 + (first * 0.5) + 1.0), Is.EqualTo(linear.ElevationAt(1000.0 + (first * 0.5) + 1.0)).Within(1e-9), "after it");
                Assert.That(rounded.ElevationAt(1000.0), Is.GreaterThan(linear.ElevationAt(1000.0)), "a sag rides above its corner");
                Assert.That(rounded.ElevationAt(2000.0), Is.LessThan(linear.ElevationAt(2000.0)), "a crest below it");
                Assert.That(rounded.AscentM, Is.EqualTo(linear.AscentM), "the points, so the ascent, are the same");
                double previous = double.NaN;
                double worst = 0.0;
                for (double d = 0.0; d + 7.0 <= 3000.0; d += 1.0)
                {
                    double grade = 100.0 * (rounded.ElevationAt(d + 7.0) - rounded.ElevationAt(d)) / 7.0;
                    if (!double.IsNaN(previous))
                    {
                        worst = Math.Max(worst, Math.Abs(grade - previous));
                    }

                    previous = grade;
                }

                Assert.That(worst, Is.LessThan(0.1), "per metre the grade changes by 1/12 of a point");
            });
        }

        /// <summary>With flat ends the profile lands level at both ends, at the same heights.</summary>
        [Test]
        public void FlatEndsLandLevelAtTheSameHeights()
        {
            ElevationProfile rounded = ElevationProfile.FromGradeSteps(250.0, new[] { (900.0, 6.0), (600.0, -4.0) }).WithVerticalCurves(flatEnds: true);
            Assert.Multiple(() =>
            {
                Assert.That(rounded.ElevationAt(0.0), Is.EqualTo(250.0));
                Assert.That(rounded.ElevationAt(1500.0), Is.EqualTo(250.0 + 54.0 - 24.0).Within(1e-9));
                Assert.That(rounded.ElevationAt(0.5) - rounded.ElevationAt(0.0), Is.LessThan(0.002), "level at the start");
                Assert.That(rounded.ElevationAt(1500.0) - rounded.ElevationAt(1499.5), Is.LessThan(0.002).And.GreaterThan(-0.002), "level at the end");
                Assert.That(rounded.Points.Count, Is.EqualTo(5), "a landing point next to each end");
            });
        }

        [Test]
        public void GradeStepsBecomeAProfile()
        {
            ElevationProfile profile = ElevationProfile.FromGradeSteps(100.0, new[] { (1000.0, 5.0), (500.0, -2.0), (1500.0, 8.0) });

            Assert.Multiple(() =>
            {
                Assert.That(profile.Points, Has.Count.EqualTo(4));
                Assert.That(profile.LengthM, Is.EqualTo(3000.0));
                Assert.That(profile.StartElevationM, Is.EqualTo(100.0));
                Assert.That(profile.Points[1].ElevationM, Is.EqualTo(150.0).Within(1e-9));
                Assert.That(profile.Points[2].ElevationM, Is.EqualTo(140.0).Within(1e-9));
                Assert.That(profile.EndElevationM, Is.EqualTo(260.0).Within(1e-9));
                Assert.That(profile.AscentM, Is.EqualTo(50.0 + 120.0).Within(1e-9));
                Assert.That(profile.AverageGradePercent, Is.EqualTo(100.0 * 160.0 / 3000.0).Within(1e-9));
            });
        }

        [Test]
        public void ElevationIsLinearBetweenPointsAndFlatBeyondTheEnds()
        {
            ElevationProfile profile = ElevationProfile.FromPairs(new[] { 0.0, 100.0, 300.0 }, new[] { 10.0, 20.0, 0.0 });

            Assert.Multiple(() =>
            {
                Assert.That(profile.ElevationAt(0.0), Is.EqualTo(10.0));
                Assert.That(profile.ElevationAt(50.0), Is.EqualTo(15.0).Within(1e-9));
                Assert.That(profile.ElevationAt(100.0), Is.EqualTo(20.0));
                Assert.That(profile.ElevationAt(200.0), Is.EqualTo(10.0).Within(1e-9));
                Assert.That(profile.ElevationAt(300.0), Is.EqualTo(0.0));
                Assert.That(profile.ElevationAt(-5.0), Is.EqualTo(10.0));
                Assert.That(profile.ElevationAt(1e6), Is.EqualTo(0.0));
                Assert.That(profile.ElevationAt(double.NaN), Is.EqualTo(10.0));
            });
        }

        [Test]
        public void DistancesAreMeasuredFromTheFirstPoint()
        {
            ElevationProfile profile = ElevationProfile.FromPairs(new[] { 12500.0, 12600.0, 13000.0 }, new[] { 10.0, 20.0, 30.0 });

            Assert.Multiple(() =>
            {
                Assert.That(profile.Points[0].DistanceM, Is.EqualTo(0.0));
                Assert.That(profile.LengthM, Is.EqualTo(500.0));
                Assert.That(profile.ElevationAt(100.0), Is.EqualTo(20.0));
            });
        }

        [Test]
        public void ProfilesAreBuiltFromPointsToo()
        {
            var profile = new ElevationProfile(new[] { new ProfilePoint(0.0, 5.0), new ProfilePoint(10.0, 6.0) });

            Assert.Multiple(() =>
            {
                Assert.That(profile.LengthM, Is.EqualTo(10.0));
                Assert.That(profile.AverageGradePercent, Is.EqualTo(10.0).Within(1e-9));
            });
        }

        [Test]
        public void ProfilesThatAreNotProfilesAreRejected()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<RouteFormatException>(() => ElevationProfile.FromPairs(new[] { 0.0 }, new[] { 1.0 }), "one point");
                Assert.Throws<RouteFormatException>(() => ElevationProfile.FromPairs(new[] { 0.0, 10.0, 10.0 }, new[] { 1.0, 2.0, 3.0 }), "repeated distance");
                Assert.Throws<RouteFormatException>(() => ElevationProfile.FromPairs(new[] { 0.0, 10.0, 5.0 }, new[] { 1.0, 2.0, 3.0 }), "going back");
                Assert.Throws<RouteFormatException>(() => ElevationProfile.FromPairs(new[] { 0.0, 10.0 }, new[] { 1.0, double.NaN }), "NaN");
                Assert.Throws<RouteFormatException>(() => ElevationProfile.FromPairs(new[] { 0.0, double.PositiveInfinity }, new[] { 1.0, 2.0 }), "infinite");
                Assert.Throws<RouteFormatException>(() => ElevationProfile.FromPairs(new[] { 0.0, 10.0, 20.0 }, new[] { 1.0, 2.0 }), "unequal lists");
                Assert.Throws<RouteFormatException>(() => ElevationProfile.FromGradeSteps(0.0, new[] { (100.0, 5.0), (0.0, 5.0) }), "zero length step");
                Assert.Throws<RouteFormatException>(() => ElevationProfile.FromGradeSteps(0.0, Array.Empty<(double, double)>()), "no steps");
                Assert.Throws<ArgumentNullException>(() => ElevationProfile.FromPairs(null!, new[] { 1.0 }));
                Assert.Throws<ArgumentNullException>(() => new ElevationProfile(null!));
            });
        }

        // ---- the climb library ---------------------------------------------------------------------------------------

        [Test]
        public void TheLibraryHasThreeClearlyMarkedPlaceholders()
        {
            IReadOnlyList<ClimbProfile> all = ClimbLibrary.All;

            Assert.Multiple(() =>
            {
                Assert.That(all, Has.Count.EqualTo(3));
                Assert.That(all.Select(c => c.Id).Distinct().Count(), Is.EqualTo(3), "unique ids");
                Assert.That(all.Select(c => c.IsPlaceholder), Is.All.True);
                Assert.That(all.Select(c => c.Name), Is.All.Contain("Placeholder").And.All.Contain("synthetic"));
                Assert.That(all.Select(c => c.Source), Is.All.Contain("Synthetic approximation").And.All.Contain("not DEM data"));
                Assert.That(all.Select(c => c.Id), Is.All.StartWith("placeholder-"));
                Assert.That(all.Select(c => c.Description), Is.All.Not.Empty);
            });
        }

        [Test]
        public void ThePlaceholderProfilesAreWhatTheirDescriptionsSay()
        {
            ClimbProfile pass = ClimbLibrary.Get("placeholder-steady-pass");
            ClimbProfile col = ClimbLibrary.Get("placeholder-rolling-col");
            ClimbProfile finish = ClimbLibrary.Get("placeholder-steep-finish");

            Assert.Multiple(() =>
            {
                Assert.That(pass.Profile.LengthM, Is.EqualTo(12000.0));
                Assert.That(pass.Profile.AverageGradePercent, Is.EqualTo(7.74).Within(0.01));
                Assert.That(col.Profile.LengthM, Is.EqualTo(9000.0));
                Assert.That(col.Profile.AverageGradePercent, Is.EqualTo(5.36).Within(0.01));
                Assert.That(col.Profile.AscentM, Is.GreaterThan(col.Profile.EndElevationM - col.Profile.StartElevationM), "the short descent counts as lost height");
                Assert.That(finish.Profile.LengthM, Is.EqualTo(6500.0));
                Assert.That(finish.Profile.AverageGradePercent, Is.EqualTo(7.04).Within(0.01));
                Assert.That(finish.Profile.ElevationAt(6500.0) - finish.Profile.ElevationAt(5000.0), Is.GreaterThan(0.1 * 1500.0), "over 10 % in the last 1.5 km");
            });
        }

        [Test]
        public void ClimbsCanBeLookedUpById()
        {
            Assert.Multiple(() =>
            {
                Assert.That(ClimbLibrary.TryGet("placeholder-rolling-col", out ClimbProfile? found), Is.True);
                Assert.That(found!.Id, Is.EqualTo("placeholder-rolling-col"));
                Assert.That(ClimbLibrary.TryGet("alpe-d-huez", out ClimbProfile? missing), Is.False);
                Assert.That(missing, Is.Null);
                Assert.Throws<KeyNotFoundException>(() => ClimbLibrary.Get("tourmalet"));
                Assert.Throws<ArgumentNullException>(() => ClimbLibrary.BuildRoute(null!));
            });
        }

        [Test]
        public void ABuiltClimbIsARouteWithItsOwnSummitSegment()
        {
            foreach (ClimbProfile climb in ClimbLibrary.All)
            {
                RouteTrack route = ClimbLibrary.BuildRoute(climb);

                Assert.Multiple(() =>
                {
                    Assert.That(route.Id, Is.EqualTo(climb.Id));
                    Assert.That(route.Name, Is.EqualTo(climb.Name));
                    Assert.That(route.World, Is.EqualTo("any-route"));
                    Assert.That(route.LengthM, Is.GreaterThanOrEqualTo(climb.Profile.LengthM));
                    Assert.That(route.LengthM, Is.LessThan(climb.Profile.LengthM * 1.01));
                    Assert.That(route.Segments.Single().Type, Is.EqualTo(SegmentType.Kom));
                    Assert.That(route.Segments.Single().Name, Is.EqualTo(climb.Name));
                    Assert.That(RouteValidator.Validate(route).Issues, Is.Empty);
                });
            }
        }

        [Test]
        public void TheDefaultSeedGivesTheCanonicalRoadAndAnotherSeedAnotherOne()
        {
            ClimbProfile climb = ClimbLibrary.Get("placeholder-steep-finish");

            RouteTrack canonical = ClimbLibrary.BuildRoute(climb);
            RouteTrack again = ClimbLibrary.BuildRoute(climb, climb.DefaultSeed);
            RouteTrack other = ClimbLibrary.BuildRoute(climb, climb.DefaultSeed + 1);

            Assert.Multiple(() =>
            {
                Assert.That(RouteJson.ToJson(again), Is.EqualTo(RouteJson.ToJson(canonical)));
                Assert.That(RouteJson.ToJson(other), Is.Not.EqualTo(RouteJson.ToJson(canonical)));
            });
        }
    }
}
