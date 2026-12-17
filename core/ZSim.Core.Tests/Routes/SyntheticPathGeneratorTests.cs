#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Generation;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>The synthetic path generator: determinism, hairpins on steep sections, long bends on flats, and the shape guarantees.</summary>
    [TestFixture]
    public class SyntheticPathGeneratorTests
    {
        private static ElevationProfile Constant(double lengthM, double gradePercent, double startM = 100.0)
        {
            return ElevationProfile.FromGradeSteps(startM, new[] { (lengthM, gradePercent) });
        }

        private static RouteTrack Generate(ElevationProfile profile, int seed = 1, Action<SyntheticPathOptions>? configure = null)
        {
            var options = new SyntheticPathOptions { Seed = seed };
            configure?.Invoke(options);
            return SyntheticPathGenerator.Generate(profile, options);
        }

        // ---- determinism ---------------------------------------------------------------------------------------------

        [Test]
        public void TheSameProfileOptionsAndSeedGiveTheSameRoute()
        {
            ElevationProfile profile = ClimbLibrary.Get("placeholder-steady-pass").Profile;

            RouteTrack first = Generate(profile, 42);
            RouteTrack second = Generate(profile, 42);

            Assert.That(RouteJson.ToJson(second), Is.EqualTo(RouteJson.ToJson(first)));
            Assert.That(second.SampleCount, Is.EqualTo(first.SampleCount));
            for (int i = 0; i < first.SampleCount; i++)
            {
                RouteSample a = first.GetSample(i);
                RouteSample b = second.GetSample(i);
                bool same = a.S == b.S && a.X == b.X && a.Y == b.Y && a.Z == b.Z && a.GradePercent == b.GradePercent && a.BankDeg == b.BankDeg;
                Assert.That(same, Is.True, "sample " + i);
            }
        }

        [Test]
        public void TheSeedChangesTheRoadButNotTheProfile()
        {
            ElevationProfile profile = ClimbLibrary.Get("placeholder-rolling-col").Profile;

            RouteTrack a = Generate(profile, 1);
            RouteTrack b = Generate(profile, 2);

            // Positions are rounded to the millimetre, so lengths and grades agree to within that rounding, not bit for bit.
            Assert.Multiple(() =>
            {
                Assert.That(b.SampleCount, Is.EqualTo(a.SampleCount));
                Assert.That(b.LengthM, Is.EqualTo(a.LengthM).Within(0.05), "same profile, same 3-D length");
                Assert.That(b.AscentM, Is.EqualTo(a.AscentM));
                for (int i = 0; i < a.SampleCount; i++)
                {
                    Assert.That(b.GetSample(i).Y, Is.EqualTo(a.GetSample(i).Y), "elevation, sample " + i);
                    Assert.That(b.GetSample(i).GradePercent, Is.EqualTo(a.GetSample(i).GradePercent).Within(0.02), "grade, sample " + i);
                }

                double farthest = Enumerable.Range(0, a.SampleCount).Max(i => Math.Abs(a.GetSample(i).X - b.GetSample(i).X) + Math.Abs(a.GetSample(i).Z - b.GetSample(i).Z));
                Assert.That(farthest, Is.GreaterThan(50.0), "the two seeds lay the road out differently");
            });
        }

        /// <summary>
        /// Pins the algorithm: these coordinates are what version 1 of the generator produces. Changing the generator (its constants, its
        /// random draws) changes every generated world, so a failure here must be a deliberate decision, with the numbers updated.
        /// </summary>
        [Test]
        public void TheGeneratorStillProducesTheRoadsOfVersionOne()
        {
            var steady = ClimbLibrary.BuildRoute(ClimbLibrary.Get("placeholder-steady-pass"));
            var rolling = ClimbLibrary.BuildRoute(ClimbLibrary.Get("placeholder-rolling-col"));
            var steep = ClimbLibrary.BuildRoute(ClimbLibrary.Get("placeholder-steep-finish"));
            RouteTrack custom = SyntheticPathGenerator.Generate(
                ElevationProfile.FromGradeSteps(100.0, new[] { (2000.0, 3.0), (3000.0, 9.0), (1500.0, -4.0) }),
                new SyntheticPathOptions { Id = "golden", Seed = 12345 });

            Assert.Multiple(() =>
            {
                AssertRoad(steady, 2414, 12036.498, 929.0, -601.41, 2429.891, -863.274, 3579.108);
                AssertRoad(rolling, 1809, 9015.591, 494.673, -1537.788, 4071.303, -3125.497, 6811.042);
                AssertRoad(steep, 1313, 6519.417, 457.5, -781.951, 2921.923, -1027.763, 4238.954);
                AssertRoad(custom, 1309, 6514.195, 329.732, -506.389, 1988.328, -1611.769, 3305.592, thirdIndex: true);
            });
        }

        private static void AssertRoad(RouteTrack road, int count, double length, double ascent, double midX, double midZ, double lastX, double lastZ, bool thirdIndex = false)
        {
            RouteSample mid = road.GetSample(thirdIndex ? road.SampleCount / 3 : road.SampleCount / 2);
            RouteSample last = road.GetSample(road.SampleCount - 1);
            Assert.That(road.SampleCount, Is.EqualTo(count), road.Id + " sample count");
            Assert.That(road.LengthM, Is.EqualTo(length).Within(1e-3), road.Id + " length");
            Assert.That(road.AscentM, Is.EqualTo(ascent).Within(1e-3), road.Id + " ascent");
            Assert.That(mid.X, Is.EqualTo(midX).Within(1e-3), road.Id + " middle x");
            Assert.That(mid.Z, Is.EqualTo(midZ).Within(1e-3), road.Id + " middle z");
            Assert.That(last.X, Is.EqualTo(lastX).Within(1e-3), road.Id + " end x");
            Assert.That(last.Z, Is.EqualTo(lastZ).Within(1e-3), road.Id + " end z");
        }

        // ---- the profile is honoured ---------------------------------------------------------------------------------

        [Test]
        public void TheRouteStartsAtTheOriginAndKeepsTheProfileElevation()
        {
            ElevationProfile profile = ClimbLibrary.Get("placeholder-steep-finish").Profile;

            RouteTrack route = Generate(profile);
            RouteSample first = route.GetSample(0);
            RouteSample last = route.GetSample(route.SampleCount - 1);

            Assert.Multiple(() =>
            {
                Assert.That(first.X, Is.EqualTo(0.0));
                Assert.That(first.Z, Is.EqualTo(0.0));
                Assert.That(first.Y, Is.EqualTo(profile.StartElevationM).Within(1e-3));
                Assert.That(last.Y, Is.EqualTo(profile.EndElevationM).Within(1e-3));
                Assert.That(route.AscentM, Is.EqualTo(profile.AscentM).Within(profile.AscentM * 0.005), "monotonic climbs keep their ascent");
            });
        }

        [Test]
        public void TheLengthIsTheProfileLengthPlusTheSlope()
        {
            RouteTrack route = Generate(Constant(6000.0, 9.0));

            Assert.That(route.LengthM, Is.EqualTo(6000.0 * Math.Sqrt(1.0 + (0.09 * 0.09))).Within(0.5), "road length on a 9 % grade");
        }

        [Test]
        public void TheGradeFollowsTheProfile()
        {
            ElevationProfile profile = ElevationProfile.FromGradeSteps(0.0, new[] { (2000.0, 3.0), (2000.0, 8.0), (2000.0, -5.0), (2000.0, 0.0) });
            RouteTrack route = Generate(profile);

            // Average the grade over the middle of each 2 km stretch, away from the 55 m smoothing at the joins.
            double[] expected = { 3.0, 8.0, -5.0, 0.0 };
            Assert.Multiple(() =>
            {
                for (int stretch = 0; stretch < 4; stretch++)
                {
                    double from = (stretch * 2000.0) + 300.0;
                    double to = ((stretch + 1) * 2000.0) - 300.0;
                    // The road is slightly longer than the plan distance (by about 0.1 to 0.3 %), so find the stretch by plan fraction.
                    double slope = route.LengthM / profile.LengthM;
                    Assert.That(route.AverageGradeBetween(from * slope, to * slope), Is.EqualTo(expected[stretch]).Within(0.1), "stretch " + stretch);
                }
            });
        }

        [Test]
        public void SamplesAreNeverMoreThanFiveMetresApartEvenOnTheSteepest()
        {
            RouteTrack route = Generate(Constant(1000.0, 19.0));

            double widest = 0.0;
            for (int i = 1; i < route.SampleCount; i++)
            {
                widest = Math.Max(widest, route.GetSample(i).S - route.GetSample(i - 1).S);
            }

            Assert.Multiple(() =>
            {
                Assert.That(widest, Is.LessThanOrEqualTo(5.0 + 0.002));
                Assert.That(RouteValidator.Validate(route).IsValid, Is.True);
            });
        }

        [Test]
        public void GradesBeyondTwentyPercentAreClamped()
        {
            RouteTrack route = Generate(Constant(500.0, 30.0));

            Assert.Multiple(() =>
            {
                Assert.That(route.Samples.Max(s => Math.Abs(s.GradePercent)), Is.EqualTo(20.0).Within(1e-9));
                Assert.That(RouteValidator.Validate(route).IsValid, Is.True);
            });
        }

        [Test]
        public void AStepSmallerThanFiveMetresGivesMoreSamples()
        {
            RouteTrack coarse = Generate(Constant(1000.0, 4.0));
            RouteTrack fine = Generate(Constant(1000.0, 4.0), configure: o => o.StepM = 1.0);

            Assert.Multiple(() =>
            {
                Assert.That(fine.SampleCount, Is.GreaterThan(coarse.SampleCount * 4));
                Assert.That(fine.LengthM, Is.EqualTo(coarse.LengthM).Within(0.1));
            });
        }

        // ---- hairpins and bends --------------------------------------------------------------------------------------

        [Test]
        public void FlatRoadsGetLongBendsAndNoHairpins()
        {
            for (int seed = 1; seed <= 5; seed++)
            {
                RouteTrack route = Generate(Constant(10000.0, 1.0), seed);

                double[] headings = PathMetrics.StepHeadingsDeg(route);
                double widest = headings.Max(h => Math.Abs(PathMetrics.Difference(h, 0.0)));
                double sharpest = Enumerable.Range(1, headings.Length - 1).Max(i => Math.Abs(PathMetrics.Difference(headings[i], headings[i - 1])));
                Assert.Multiple(() =>
                {
                    Assert.That(PathMetrics.Hairpins(route), Is.Empty, "seed " + seed);
                    Assert.That(widest, Is.LessThanOrEqualTo(51.0), "the road stays within 50 degrees of north, seed " + seed);
                    Assert.That(sharpest, Is.LessThan(5.0), "between two 5 m steps a long bend turns only a few degrees, seed " + seed);
                    Assert.That(headings.Max() - headings.Min(), Is.GreaterThan(15.0), "but it does bend, seed " + seed);
                });
            }
        }

        [Test]
        public void SteepRoadsGetHairpinsAtTheExpectedRate()
        {
            for (int seed = 1; seed <= 5; seed++)
            {
                RouteTrack route = Generate(Constant(6000.0, 9.0), seed);

                List<double> hairpins = PathMetrics.Hairpins(route);
                double[] headings = PathMetrics.StepHeadingsDeg(route);
                double spacing = route.LengthM / hairpins.Count;
                Assert.Multiple(() =>
                {
                    Assert.That(hairpins.Count, Is.InRange(6, 20), "a 6 km climb at 9 % has a switchback every few hundred metres, seed " + seed);
                    Assert.That(spacing, Is.InRange(300.0, 1000.0), "seed " + seed);
                    Assert.That(headings.Max(), Is.GreaterThan(70.0), "legs run across the slope on both sides, seed " + seed);
                    Assert.That(headings.Min(), Is.LessThan(-70.0), "seed " + seed);
                    Assert.That(headings.Max(), Is.LessThanOrEqualTo(90.5), "never more than 90 degrees off the main direction, seed " + seed);
                    Assert.That(headings.Min(), Is.GreaterThanOrEqualTo(-90.5), "seed " + seed);
                });
            }
        }

        [Test]
        public void SteeperRoadsHaveTighterAndCloserHairpins()
        {
            RouteTrack moderate = Generate(Constant(6000.0, 7.5));
            RouteTrack steep = Generate(Constant(6000.0, 12.0));

            Assert.That(PathMetrics.Hairpins(steep).Count, Is.GreaterThan(PathMetrics.Hairpins(moderate).Count));
        }

        [TestCase(5.0, false)]
        [TestCase(6.5, false)]
        [TestCase(6.9, false)]
        [TestCase(7.2, true)]
        [TestCase(8.0, true)]
        [TestCase(-8.0, true)]
        public void HairpinsAppearWhereTheGradeExceedsSevenPercent(double grade, bool expectHairpins)
        {
            RouteTrack route = Generate(Constant(6000.0, grade));

            Assert.That(PathMetrics.Hairpins(route).Any(), Is.EqualTo(expectHairpins), "grade " + grade + " %");
        }

        [Test]
        public void TheHairpinThresholdIsAnOption()
        {
            RouteTrack defaults = Generate(Constant(6000.0, 5.0));
            RouteTrack lowered = Generate(Constant(6000.0, 5.0), configure: o => o.HairpinGradePercent = 4.0);

            Assert.Multiple(() =>
            {
                Assert.That(PathMetrics.Hairpins(defaults), Is.Empty);
                Assert.That(PathMetrics.Hairpins(lowered), Is.Not.Empty);
            });
        }

        [Test]
        public void HairpinsAreOnlyWhereTheRoadIsSteep()
        {
            // 3 km flat, 3 km at 9 %, 3 km flat.
            ElevationProfile profile = ElevationProfile.FromGradeSteps(100.0, new[] { (3000.0, 0.5), (3000.0, 9.0), (3000.0, 0.5) });
            RouteTrack route = Generate(profile);

            List<double> hairpins = PathMetrics.Hairpins(route);
            double steepStart = 3000.0;
            double steepEnd = 6000.0 * Math.Sqrt(1.0 + (0.09 * 0.09)) / 2.0 * 2.0;

            Assert.Multiple(() =>
            {
                Assert.That(hairpins.Count, Is.GreaterThanOrEqualTo(3));
                Assert.That(hairpins, Is.All.GreaterThan(steepStart - 700.0), "none on the first flat stretch");
                Assert.That(hairpins, Is.All.LessThan(steepEnd + 700.0), "none on the last flat stretch");
            });
        }

        [Test]
        public void TheRoadNeverTurnsMoreThanNinetyDegreesAwayFromTheMainDirection()
        {
            foreach (double startHeading in new[] { 0.0, 90.0, 215.0 })
            {
                RouteTrack route = Generate(ClimbLibrary.Get("placeholder-steady-pass").Profile, 3, o => o.StartHeadingDeg = startHeading);

                double[] headings = PathMetrics.StepHeadingsDeg(route);
                Assert.That(headings.Max(h => Math.Abs(PathMetrics.Difference(h, startHeading))), Is.LessThanOrEqualTo(90.5), "start heading " + startHeading);
            }
        }

        [Test]
        public void TheStartHeadingPointsTheWholeRoute()
        {
            RouteTrack east = Generate(Constant(5000.0, 2.0), 1, o => o.StartHeadingDeg = 90.0);

            RouteSample last = east.GetSample(east.SampleCount - 1);

            Assert.Multiple(() =>
            {
                Assert.That(last.X, Is.GreaterThan(3000.0));
                Assert.That(Math.Abs(last.Z), Is.LessThan(last.X));
            });
        }

        [Test]
        public void TheRoadNeverComesBackNearItself()
        {
            // The main-direction progress guarantee means two parts of the road more than 100 m apart along it stay well clear.
            foreach (ClimbProfile climb in ClimbLibrary.All)
            {
                for (int seed = 1; seed <= 4; seed++)
                {
                    RouteTrack route = ClimbLibrary.BuildRoute(climb, seed);

                    Assert.That(PathMetrics.MinimumClearance(route, 100.0), Is.GreaterThan(15.0), climb.Id + " seed " + seed);
                }
            }
        }

        [Test]
        public void ProgressAlongTheMainDirectionNeverGoesBackwards()
        {
            foreach (double startHeading in new[] { 0.0, 135.0 })
            {
                RouteTrack route = Generate(Constant(8000.0, 9.0), 7, o => o.StartHeadingDeg = startHeading);
                double dx = Math.Sin(startHeading * Math.PI / 180.0);
                double dz = Math.Cos(startHeading * Math.PI / 180.0);

                double previous = double.MinValue;
                for (int i = 0; i < route.SampleCount; i++)
                {
                    RouteSample sample = route.GetSample(i);
                    double along = (sample.X * dx) + (sample.Z * dz);
                    Assert.That(along, Is.GreaterThanOrEqualTo(previous - 0.01), "sample " + i + ", start heading " + startHeading);
                    previous = along;
                }
            }
        }

        // ---- banking -------------------------------------------------------------------------------------------------

        [Test]
        public void BankingFollowsTheTurnAndIsLimited()
        {
            RouteTrack route = Generate(ClimbLibrary.Get("placeholder-steady-pass").Profile, 5);

            double[] headings = PathMetrics.StepHeadingsDeg(route);
            int checkedTurns = 0;
            Assert.Multiple(() =>
            {
                Assert.That(route.Samples.Max(s => Math.Abs(s.BankDeg)), Is.LessThanOrEqualTo(6.0));
                Assert.That(route.Samples.Max(s => Math.Abs(s.BankDeg)), Is.GreaterThan(5.0), "hairpins reach the limit");
                for (int i = 1; i < route.SampleCount - 1; i++)
                {
                    double turn = PathMetrics.Difference(headings[i], headings[i - 1]);
                    if (Math.Abs(turn) > 1.0)
                    {
                        checkedTurns++;
                        Assert.That(Math.Sign(route.GetSample(i).BankDeg), Is.EqualTo(Math.Sign(turn)), "bank sign at sample " + i + ", turning " + turn + " degrees");
                    }
                }

                Assert.That(checkedTurns, Is.GreaterThan(100));
            });
        }

        [Test]
        public void BankingCanBeTurnedOff()
        {
            RouteTrack route = Generate(Constant(3000.0, 9.0), 1, o => o.MaxBankDeg = 0.0);

            Assert.That(route.Samples.Select(s => s.BankDeg), Is.All.EqualTo(0.0));
        }

        // ---- the route that comes out --------------------------------------------------------------------------------

        [Test]
        public void LibraryRoutesAreValidForSeveralSeeds()
        {
            foreach (ClimbProfile climb in ClimbLibrary.All)
            {
                for (int seed = 1; seed <= 6; seed++)
                {
                    RouteValidationResult result = RouteValidator.Validate(ClimbLibrary.BuildRoute(climb, seed));

                    Assert.That(result.Issues, Is.Empty, climb.Id + " seed " + seed + ": " + string.Join("; ", result.Issues));
                }
            }
        }

        [Test]
        public void TheRouteCarriesTheOptionsIdentityAndRoad()
        {
            var options = new SyntheticPathOptions
            {
                Id = "gen_1",
                Name = "Generated 1",
                World = "w7",
                Version = 9,
                Surface = RouteSurface.Gravel,
                WidthM = 4.5,
                LaneCount = 1,
                KomSegmentName = "Top of the world",
            };

            RouteTrack route = SyntheticPathGenerator.Generate(Constant(1500.0, 6.0), options);

            Assert.Multiple(() =>
            {
                Assert.That(route.Id, Is.EqualTo("gen_1"));
                Assert.That(route.Name, Is.EqualTo("Generated 1"));
                Assert.That(route.World, Is.EqualTo("w7"));
                Assert.That(route.Version, Is.EqualTo(9));
                Assert.That(route.Direction, Is.EqualTo(RouteDirection.Forward));
                Assert.That(route.Samples.Select(s => s.Surface), Is.All.EqualTo(RouteSurface.Gravel));
                Assert.That(route.Samples.Select(s => s.WidthM), Is.All.EqualTo(4.5));
                Assert.That(route.Samples.Select(s => s.LaneCount), Is.All.EqualTo(1));
                Assert.That(route.Spawns, Is.EqualTo(new[] { 0.0 }));
                Assert.That(route.Segments.Single().Type, Is.EqualTo(SegmentType.Kom));
                Assert.That(route.Segments.Single().Name, Is.EqualTo("Top of the world"));
                Assert.That(route.Segments.Single().StartS, Is.EqualTo(0.0));
                Assert.That(route.Segments.Single().EndS, Is.EqualTo(route.LengthM));
            });
        }

        [Test]
        public void WithoutAKomNameThereAreNoSegments()
        {
            Assert.That(Generate(Constant(1500.0, 6.0)).Segments, Is.Empty);
        }

        [Test]
        public void AVeryShortProfileIsStillARoute()
        {
            RouteTrack route = Generate(Constant(12.0, 5.0));

            Assert.Multiple(() =>
            {
                Assert.That(route.SampleCount, Is.GreaterThanOrEqualTo(3));
                Assert.That(route.LengthM, Is.EqualTo(12.0 * Math.Sqrt(1.0 + (0.05 * 0.05))).Within(0.05));
                Assert.That(RouteValidator.Validate(route).IsValid, Is.True);
            });
        }

        [Test]
        public void BadOptionsAreRejected()
        {
            ElevationProfile profile = Constant(1000.0, 5.0);

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => Generate(profile, 1, o => o.StepM = 5.5));
                Assert.Throws<ArgumentOutOfRangeException>(() => Generate(profile, 1, o => o.StepM = 0.1));
                Assert.Throws<ArgumentOutOfRangeException>(() => Generate(profile, 1, o => o.WidthM = 0.0));
                Assert.Throws<ArgumentOutOfRangeException>(() => Generate(profile, 1, o => o.LaneCount = 0));
                Assert.Throws<ArgumentOutOfRangeException>(() => Generate(profile, 1, o => o.HairpinGradePercent = 0.0));
                Assert.Throws<ArgumentOutOfRangeException>(() => Generate(profile, 1, o => o.MaxBankDeg = -1.0));
                Assert.Throws<ArgumentNullException>(() => SyntheticPathGenerator.Generate(null!));
            });
        }

        [Test]
        public void TheGeneratedRouteAnswersRouteQueries()
        {
            RouteTrack route = ClimbLibrary.BuildRoute(ClimbLibrary.Get("placeholder-steady-pass"));

            RoutePose pose = route.PoseAt(6000.0);

            Assert.Multiple(() =>
            {
                Assert.That(route.GradeAt(6000.0), Is.InRange(5.0, 10.0));
                Assert.That(pose.Y, Is.InRange(700.0, 1700.0));
                Assert.That(route.TryGetSegmentAt(6000.0, SegmentType.Kom, out RouteSegment? kom), Is.True);
                Assert.That(kom!.Name, Does.Contain("synthetic"));
                Assert.That(route.LapAt(1e6).S, Is.EqualTo(route.LastS), "a climb is point to point: the position stops at the summit");
            });
        }
    }
}
