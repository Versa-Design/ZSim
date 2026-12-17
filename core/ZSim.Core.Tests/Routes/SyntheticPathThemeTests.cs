#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Generation;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>The generator's themes: the default is version 1, every theme is deterministic, loops close, and each layout has its character.</summary>
    [TestFixture]
    public class SyntheticPathThemeTests
    {
        private static ElevationProfile Flat(double lengthM, double elevationM = 20.0)
        {
            return ElevationProfile.FromGradeSteps(elevationM, new[] { (lengthM, 0.0) });
        }

        /// <summary>A gently rolling closed profile: up 2 % and back down, twice.</summary>
        private static ElevationProfile Rolling(double lengthM)
        {
            double flat = (lengthM - 1600.0) / 4.0;
            return ElevationProfile.FromGradeSteps(
                10.0,
                new[] { (flat, 0.0), (400.0, 2.0), (flat, 0.0), (400.0, -2.0), (flat, 0.0), (400.0, 2.0), (flat, 0.0), (400.0, -2.0) });
        }

        private static RouteTrack Generate(ElevationProfile profile, SyntheticPathTheme? theme, int seed = 1, Action<SyntheticPathOptions>? configure = null)
        {
            var options = new SyntheticPathOptions { Seed = seed, Theme = theme };
            configure?.Invoke(options);
            return SyntheticPathGenerator.Generate(profile, options);
        }

        private static IEnumerable<TestCaseData> Presets()
        {
            yield return new TestCaseData(SyntheticPathTheme.City()).SetArgDisplayNames("city");
            yield return new TestCaseData(SyntheticPathTheme.Coast()).SetArgDisplayNames("coast");
            yield return new TestCaseData(SyntheticPathTheme.Mountain()).SetArgDisplayNames("mountain");
        }

        private static IEnumerable<TestCaseData> LoopPresets()
        {
            yield return new TestCaseData(SyntheticPathTheme.City(), 15000.0).SetArgDisplayNames("city 15 km");
            yield return new TestCaseData(SyntheticPathTheme.City(), 3000.0).SetArgDisplayNames("city 3 km");
            yield return new TestCaseData(SyntheticPathTheme.Coast(), 20000.0).SetArgDisplayNames("coast 20 km");
            yield return new TestCaseData(SyntheticPathTheme.Coast(), 8000.0).SetArgDisplayNames("coast 8 km");
        }

        // ---- version 1 and determinism -------------------------------------------------------------------------------

        [Test]
        public void ADefaultThemeIsTheVersionOneRoad()
        {
            ElevationProfile profile = ClimbLibrary.Get("placeholder-rolling-col").Profile;

            string withoutTheme = RouteJson.ToJson(Generate(profile, null, 7));
            string withDefaults = RouteJson.ToJson(Generate(profile, new SyntheticPathTheme(), 7));

            Assert.That(withDefaults, Is.EqualTo(withoutTheme));
        }

        [TestCaseSource(nameof(Presets))]
        public void EveryThemeGivesTheSameRoadForTheSameInput(SyntheticPathTheme theme)
        {
            ElevationProfile profile = theme.IsLoop ? Rolling(12000.0) : ClimbLibrary.Get("placeholder-steady-pass").Profile;

            string first = RouteJson.ToJson(Generate(profile, theme, 42));
            string second = RouteJson.ToJson(Generate(profile, theme.IsLoop ? (theme.Layout == SyntheticPathLayout.CityBlocks ? SyntheticPathTheme.City() : SyntheticPathTheme.Coast()) : SyntheticPathTheme.Mountain(), 42));

            Assert.That(second, Is.EqualTo(first));
        }

        [TestCaseSource(nameof(Presets))]
        public void TheSeedChangesTheRoadButNotTheProfile(SyntheticPathTheme theme)
        {
            ElevationProfile profile = theme.IsLoop ? Rolling(12000.0) : ClimbLibrary.Get("placeholder-steady-pass").Profile;

            RouteTrack a = Generate(profile, theme, 1);
            RouteTrack b = Generate(profile, theme, 2);
            int sameElevation = Math.Min(a.SampleCount, b.SampleCount);

            Assert.Multiple(() =>
            {
                Assert.That(a.Samples.Select(s => (s.X, s.Z)), Is.Not.EqualTo(b.Samples.Select(s => (s.X, s.Z))));
                Assert.That(a.AscentM, Is.EqualTo(b.AscentM).Within(0.5));
                Assert.That(a.SampleCount, Is.EqualTo(b.SampleCount));
                for (int i = 0; i < sameElevation; i += 97)
                {
                    Assert.That(a.GetSample(i).Y, Is.EqualTo(b.GetSample(i).Y).Within(1e-9), "elevation at sample " + i);
                }
            });
        }

        [Test]
        public void TheMountainThemeIsNotTheVersionOneRoad()
        {
            ElevationProfile profile = ClimbLibrary.Get("placeholder-steady-pass").Profile;

            Assert.That(RouteJson.ToJson(Generate(profile, SyntheticPathTheme.Mountain(), 3)), Is.Not.EqualTo(RouteJson.ToJson(Generate(profile, null, 3))));
        }

        // ---- loops ---------------------------------------------------------------------------------------------------

        [TestCaseSource(nameof(LoopPresets))]
        public void ALoopClosesOnItselfWithAnExactLapLength(SyntheticPathTheme theme, double lengthM)
        {
            ElevationProfile profile = Rolling(lengthM);
            RouteTrack route = Generate(profile, theme, 5);
            RouteSample first = route.GetSample(0);
            RouteSample last = route.GetSample(route.SampleCount - 1);

            Assert.Multiple(() =>
            {
                Assert.That(last.X, Is.EqualTo(first.X).Within(1e-9));
                Assert.That(last.Z, Is.EqualTo(first.Z).Within(1e-9));
                Assert.That(last.Y, Is.EqualTo(first.Y).Within(1e-9));
                Assert.That(first.X, Is.EqualTo(0.0));
                Assert.That(first.Z, Is.EqualTo(0.0));
                Assert.That(route.IsClosedLoop, Is.True);
                Assert.That(Math.Abs(LoopMetrics.SeamTurnDeg(route)), Is.LessThan(2.0), "no kink at the finish line");
                Assert.That(route.LengthM, Is.EqualTo(lengthM).Within(0.005 * lengthM), "one lap is the profile length");
                Assert.That(route.Direction, Is.EqualTo(RouteDirection.Clockwise).Or.EqualTo(RouteDirection.CounterClockwise));
                Assert.That(route.LapSegment, Is.Not.Null);
                Assert.That(route.LapSegment!.EndS, Is.EqualTo(route.LengthM));
                Assert.That(RouteValidator.Validate(route).Issues, Is.Empty);
                Assert.That(route.Samples.Zip(route.Samples.Skip(1), (a, b) => b.S - a.S).Max(), Is.LessThanOrEqualTo(5.0 + 1e-9));
            });
        }

        [TestCaseSource(nameof(LoopPresets))]
        public void ALoopFollowsTheProfileSampleBySample(SyntheticPathTheme theme, double lengthM)
        {
            ElevationProfile profile = Rolling(lengthM);
            RouteTrack route = Generate(profile, theme, 9);
            double step = profile.LengthM / (route.SampleCount - 1);
            double worst = 0.0;
            for (int i = 0; i < route.SampleCount; i++)
            {
                worst = Math.Max(worst, Math.Abs(route.GetSample(i).Y - profile.ElevationAt(i * step)));
            }

            Assert.Multiple(() =>
            {
                Assert.That(worst, Is.LessThan(0.3), "only the smoothing of the 2 % ramps' ends");
                Assert.That(route.AscentM, Is.EqualTo(profile.AscentM).Within(0.5));
            });
        }

        [TestCaseSource(nameof(LoopPresets))]
        public void ALoopNeverComesBackNearItself(SyntheticPathTheme theme, double lengthM)
        {
            for (int seed = 1; seed <= 3; seed++)
            {
                RouteTrack route = Generate(Rolling(lengthM), theme, seed);

                Assert.That(LoopMetrics.LoopClearance(route, 200.0), Is.GreaterThan(0.6 * theme.MinClearanceM), "seed " + seed);
            }
        }

        [Test]
        public void ALoopWhoseProfileDoesNotCloseIsLevelledAlongTheLap()
        {
            ElevationProfile climbing = ElevationProfile.FromGradeSteps(10.0, new[] { (2000.0, 0.0), (1000.0, 1.0), (3000.0, 0.0) });

            RouteTrack route = Generate(climbing, SyntheticPathTheme.City(), 3);

            Assert.Multiple(() =>
            {
                Assert.That(route.GetSample(route.SampleCount - 1).Y, Is.EqualTo(route.GetSample(0).Y).Within(1e-9));
                Assert.That(route.Samples.Max(s => s.Y), Is.EqualTo(10.0 + 10.0 - (10.0 * 3000.0 / 6000.0)).Within(0.2), "the 10 m drift is spread linearly");
                Assert.That(RouteValidator.Validate(route).IsValid, Is.True);
            });
        }

        [Test]
        public void CityLoopsTurnAtRightAnglesEveryFewHundredMetres()
        {
            RouteTrack route = Generate(Rolling(15000.0), SyntheticPathTheme.City(), 11);
            List<double> corners = PathMetrics.Hairpins(route, 70.0, 100.0);
            double[] headings = PathMetrics.StepHeadingsDeg(route);
            int straightSteps = 0;
            foreach (double heading in headings)
            {
                // On a straight street the heading sits on the grid (a multiple of 90 degrees from the start heading).
                double offGrid = Math.Abs(PathMetrics.Difference(heading, Math.Round(heading / 90.0) * 90.0));
                if (offGrid < 0.5)
                {
                    straightSteps++;
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(corners.Count, Is.GreaterThanOrEqualTo(20));
                Assert.That(route.LengthM / corners.Count, Is.LessThan(750.0), "a corner every few hundred metres");
                Assert.That(LoopMetrics.MaxTurnWithin(route, 100.0), Is.LessThan(100.0), "corners are right angles, not hairpins");
                Assert.That(straightSteps, Is.GreaterThan(headings.Length * 3 / 4), "straight streets on a grid between the corners");
            });
        }

        [Test]
        public void CoastLoopsCurveGentlyEverywhere()
        {
            for (int seed = 1; seed <= 4; seed++)
            {
                RouteTrack route = Generate(Rolling(20000.0), SyntheticPathTheme.Coast(), seed);

                Assert.Multiple(() =>
                {
                    Assert.That(LoopMetrics.MaxTurnWithin(route, 100.0), Is.LessThan(25.0), "seed " + seed + ": no sharp corner");
                    Assert.That(PathMetrics.Hairpins(route, 45.0, 150.0), Is.Empty, "seed " + seed);
                    Assert.That(route.Samples.Max(s => Math.Abs(s.BankDeg)), Is.LessThan(1.0), "seed " + seed + ": barely banked");
                });
            }
        }

        [Test]
        public void TheMountainThemePutsHairpinsOnTheClimbOnly()
        {
            ElevationProfile profile = ElevationProfile.FromGradeSteps(500.0, new[] { (3000.0, 1.0), (6000.0, 8.5), (3000.0, 1.0) });

            for (int seed = 1; seed <= 3; seed++)
            {
                RouteTrack route = Generate(profile, SyntheticPathTheme.Mountain(), seed);
                List<double> hairpins = PathMetrics.Hairpins(route);
                double[] headings = PathMetrics.StepHeadingsDeg(route);

                Assert.Multiple(() =>
                {
                    Assert.That(hairpins.Count, Is.GreaterThanOrEqualTo(6), "seed " + seed);
                    Assert.That(hairpins.All(s => s > 2800.0 && s < 9300.0), Is.True, "seed " + seed + ": " + string.Join(", ", hairpins));
                    Assert.That(headings.Max(h => Math.Abs(PathMetrics.Difference(h, 0.0))), Is.LessThanOrEqualTo(90.5), "seed " + seed + ": never turns back");
                    Assert.That(RouteValidator.Validate(route).Issues, Is.Empty, "seed " + seed);
                });
            }
        }

        // ---- outlines ------------------------------------------------------------------------------------------------

        [Test]
        public void AnOutlineIsRoundedScaledAndRiddenFromTheMiddleOfItsLongestStraight()
        {
            var outline = new[] { (0.0, 0.0), (0.0, 1000.0), (2000.0, 1000.0), (2000.0, 0.0) };

            RouteTrack route = Generate(Flat(6000.0), SyntheticPathTheme.City(), 1, o =>
            {
                o.Outline = outline;
                o.StartHeadingDeg = 90.0;
            });
            List<double> corners = PathMetrics.Hairpins(route, 70.0, 100.0);
            double width = route.Samples.Max(s => s.X) - route.Samples.Min(s => s.X);
            double depth = route.Samples.Max(s => s.Z) - route.Samples.Min(s => s.Z);

            Assert.Multiple(() =>
            {
                Assert.That(route.LengthM, Is.EqualTo(6000.0).Within(5.0));
                Assert.That(corners.Count, Is.EqualTo(4));
                Assert.That(width / depth, Is.EqualTo(2.0).Within(0.05), "the shape is kept");
                Assert.That(width, Is.InRange(1950.0, 2050.0), "scaled to the 6 km lap (the rounded corners save a little)");
                Assert.That(PathMetrics.StepHeadingsDeg(route)[0], Is.EqualTo(90.0).Within(0.01), "the start heads east");
                Assert.That(route.Samples.Max(s => s.X), Is.EqualTo(1000.0).Within(30.0), "the start is the middle of a long side");
                Assert.That(route.Direction, Is.EqualTo(RouteDirection.Clockwise));
            });
        }

        [Test]
        public void ACounterClockwiseOutlineGivesACounterClockwiseLoop()
        {
            var outline = new[] { (0.0, 0.0), (2000.0, 0.0), (2000.0, 1000.0), (0.0, 1000.0) };

            RouteTrack route = Generate(Flat(6000.0), SyntheticPathTheme.City(), 1, o => o.Outline = outline);

            Assert.Multiple(() =>
            {
                Assert.That(route.Direction, Is.EqualTo(RouteDirection.CounterClockwise));
                Assert.That(route.IsClosedLoop, Is.True);
            });
        }

        [Test]
        public void OutlinesThatCannotMakeALoopAreRejected()
        {
            RouteFormatException Fails(params (double X, double Z)[] outline)
            {
                return Assert.Throws<RouteFormatException>(() => Generate(Flat(6000.0), SyntheticPathTheme.City(), 1, o => o.Outline = outline))!;
            }

            Assert.Multiple(() =>
            {
                Assert.That(Fails((0.0, 0.0), (1000.0, 1000.0), (1000.0, 0.0), (0.0, 1000.0)).Message, Does.Contain("crosses itself"));
                Assert.That(Fails((0.0, 0.0), (1000.0, 0.0)).Message, Does.Contain("three corners"));
                Assert.That(Fails((0.0, 0.0), (1000.0, 0.0), (2000.0, 0.0)).Message, Does.Contain("three corners"));
                Assert.That(Fails((0.0, 0.0), (0.0, 1000.0), (10.0, 0.0)).Message, Does.Contain("more than 160"));
                Assert.That(Fails((0.0, 0.0), (0.0, 10.0), (2000.0, 10.0), (2000.0, 0.0)).Message, Does.Contain("come within"));
                Assert.That(Fails((0.0, 0.0), (double.NaN, 5.0), (100.0, 0.0)).Message, Does.Contain("finite"));
            });
        }

        [Test]
        public void TheOpenRoadIgnoresAnOutline()
        {
            ElevationProfile profile = ClimbLibrary.Get("placeholder-steep-finish").Profile;

            string plain = RouteJson.ToJson(Generate(profile, null, 4));
            string withOutline = RouteJson.ToJson(Generate(profile, null, 4, o => o.Outline = new[] { (0.0, 0.0), (0.0, 10.0), (10.0, 0.0) }));

            Assert.That(withOutline, Is.EqualTo(plain));
        }

        [Test]
        public void ThemeValuesAreChecked()
        {
            void Throws(Action<SyntheticPathTheme> spoil, Func<SyntheticPathTheme> preset)
            {
                SyntheticPathTheme theme = preset();
                spoil(theme);
                Assert.Throws<ArgumentOutOfRangeException>(() => Generate(Rolling(6000.0), theme));
            }

            Assert.Multiple(() =>
            {
                Throws(t => t.StraightMinM = 0.0, SyntheticPathTheme.Mountain);
                Throws(t => t.StraightMaxM = 10.0, SyntheticPathTheme.Mountain);
                Throws(t => t.BendMaxDeg = 60.0, SyntheticPathTheme.Mountain);
                Throws(t => t.HairpinRadiusSteepM = 0.0, SyntheticPathTheme.Mountain);
                Throws(t => t.CornerRadiusMinM = 0.0, SyntheticPathTheme.City);
                Throws(t => t.CornerRadiusMaxM = 5.0, SyntheticPathTheme.City);
                Throws(t => t.JogProbability = 1.5, SyntheticPathTheme.City);
                Throws(t => t.BlockDepthMinM = -1.0, SyntheticPathTheme.City);
                Throws(t => t.ElongationMax = 0.9, SyntheticPathTheme.Coast);
                Throws(t => t.ShoreEdgeM = 0.0, SyntheticPathTheme.Coast);
            });
        }

        [Test]
        public void PresetsAreFreshInstances()
        {
            SyntheticPathTheme city = SyntheticPathTheme.City();
            city.CornerRadiusMaxM = 99.0;

            Assert.Multiple(() =>
            {
                Assert.That(SyntheticPathTheme.City().CornerRadiusMaxM, Is.EqualTo(22.0));
                Assert.That(SyntheticPathTheme.City().IsLoop, Is.True);
                Assert.That(SyntheticPathTheme.Coast().IsLoop, Is.True);
                Assert.That(SyntheticPathTheme.Mountain().IsLoop, Is.False);
                Assert.That(new SyntheticPathTheme().Layout, Is.EqualTo(SyntheticPathLayout.OpenRoad));
            });
        }
    }
}
