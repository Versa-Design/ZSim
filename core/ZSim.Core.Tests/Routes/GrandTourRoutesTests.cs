#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Generation;
using ZSim.Core.Routes.Library;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>
    /// The Grand Tours starter set: the requested climbs and finales are there, and every profile's totals agree with the published
    /// figures it approximates within 5 % (length, height gain, average gradient, steepest gradient).
    /// </summary>
    [TestFixture]
    public class GrandTourRoutesTests
    {
        private const double Tolerance = 0.05;

        private static IEnumerable<TestCaseData> Climbs()
        {
            return GrandTourRoutes.All.Where(r => !r.Descriptor.IsLoop).Select(r => new TestCaseData(r).SetArgDisplayNames(r.Descriptor.Id));
        }

        private static IEnumerable<TestCaseData> Circuits()
        {
            return GrandTourRoutes.All.Where(r => r.Descriptor.IsLoop).Select(r => new TestCaseData(r).SetArgDisplayNames(r.Descriptor.Id));
        }

        [Test]
        public void TheStarterSetHasTheRequestedClimbsAndFinales()
        {
            Assert.That(
                GrandTourRoutes.All.Select(r => r.Descriptor.Name),
                Is.EqualTo(new[]
                {
                    "Alpe d'Huez", "Col du Tourmalet (Sainte-Marie-de-Campan)", "Mont Ventoux (Bédoin)", "Col du Galibier (Valloire)",
                    "Passo dello Stelvio (Bormio)", "Mortirolo (Mazzo di Valtellina)", "Passo di Gavia (Ponte di Legno)", "Monte Zoncolan (Ovaro)",
                    "Alto de l'Angliru (La Vega de Riosa)", "Lagos de Covadonga", "Alto de Velefique", "Puerto de Ancares",
                    "Champs-Élysées Style Finale", "Madrid Style Finale",
                }));
        }

        [TestCaseSource(nameof(Climbs))]
        public void AClimbsProfileMatchesItsPublishedFigures(ProfileRoute climb)
        {
            PublishedClimbFigures published = climb.Published!;
            ElevationProfile profile = climb.Profile;
            double gain = profile.EndElevationM - profile.StartElevationM;

            Assert.Multiple(() =>
            {
                Assert.That(profile.LengthM, Is.EqualTo(published.LengthKm * 1000.0).Within(Tolerance * published.LengthKm * 1000.0), "length");
                Assert.That(gain, Is.EqualTo(published.AscentM).Within(Tolerance * published.AscentM), "height gain");
                Assert.That(profile.AverageGradePercent, Is.EqualTo(published.AverageGradePercent).Within(Tolerance * published.AverageGradePercent), "average gradient");
                Assert.That(profile.MaxGradePercent, Is.EqualTo(published.MaxGradePercent).Within(Tolerance * published.MaxGradePercent), "steepest gradient");
                Assert.That(profile.AscentM, Is.EqualTo(published.AscentM).Within(Tolerance * published.AscentM), "total climbing");
            });
        }

        [TestCaseSource(nameof(Circuits))]
        public void ACircuitsProfileMatchesItsReferenceFigures(ProfileRoute circuit)
        {
            PublishedClimbFigures reference = circuit.Published!;
            ElevationProfile profile = circuit.Profile;

            Assert.Multiple(() =>
            {
                Assert.That(profile.LengthM, Is.EqualTo(reference.LengthKm * 1000.0).Within(Tolerance * reference.LengthKm * 1000.0), "lap length");
                Assert.That(profile.AscentM, Is.EqualTo(reference.AscentM).Within(Tolerance * reference.AscentM), "climbing per lap");
                Assert.That(profile.EndElevationM, Is.EqualTo(profile.StartElevationM).Within(1e-9), "a lap ends where it starts");
                Assert.That(profile.AverageGradePercent, Is.EqualTo(reference.AverageGradePercent).Within(0.01), "net gradient");
                Assert.That(profile.MaxGradePercent, Is.EqualTo(reference.MaxGradePercent).Within(Tolerance * reference.MaxGradePercent), "steepest gradient");
            });
        }

        [TestCaseSource(nameof(Climbs))]
        public void AClimbIsOneKomOnAMountainRoad(ProfileRoute climb)
        {
            RouteTrack route = climb.Build();
            RouteSegment kom = route.Segments.Single();

            Assert.Multiple(() =>
            {
                Assert.That(climb.Descriptor.WorldTheme, Is.EqualTo(RouteWorldTheme.Mountain));
                Assert.That(climb.Descriptor.Difficulty, Is.InRange(4, 5), "every climb of the set is hard");
                Assert.That(kom.Type, Is.EqualTo(SegmentType.Kom));
                Assert.That(kom.StartS, Is.EqualTo(0.0));
                Assert.That(kom.EndS, Is.EqualTo(route.LengthM).Within(1e-6));
                Assert.That(kom.Name, Is.EqualTo(climb.Descriptor.Name));
                Assert.That(route.IsClosedLoop, Is.False);
                Assert.That(route.ElevationAt(route.LengthM) - route.ElevationAt(0.0), Is.EqualTo(climb.Published!.AscentM).Within(Tolerance * climb.Published.AscentM));
            });
        }

        [TestCaseSource(nameof(Circuits))]
        public void AFinaleIsAFlatCityLoop(ProfileRoute circuit)
        {
            RouteTrack route = circuit.Build();

            Assert.Multiple(() =>
            {
                Assert.That(circuit.Descriptor.WorldTheme, Is.EqualTo(RouteWorldTheme.City));
                Assert.That(circuit.Descriptor.IsLoop, Is.True);
                Assert.That(circuit.Descriptor.Difficulty, Is.EqualTo(1));
                Assert.That(route.IsClosedLoop, Is.True);
                Assert.That(route.LapSegment, Is.Not.Null);
                Assert.That(route.Samples.Max(s => Math.Abs(s.GradePercent)), Is.LessThan(2.0));
                Assert.That(LoopMetrics.LoopClearance(route, 200.0), Is.GreaterThan(60.0), "the U-turn's two carriageways stay apart");
                Assert.That(PathMetrics.Hairpins(route, 150.0, 150.0).Count, Is.EqualTo(1), "one U-turn per lap");
            });
        }

        [Test]
        public void RampsBeyondTheSimulatorsLimitStayInTheProfileButAreRiddenAtTwentyPercent()
        {
            foreach (string id in new[] { "gt_zoncolan_ovaro", "gt_angliru_la_vega" })
            {
                ProfileRoute climb = GrandTourRoutes.Get(id);
                RouteTrack route = climb.Build();

                Assert.Multiple(() =>
                {
                    Assert.That(climb.Profile.MaxGradePercent, Is.GreaterThan(20.0), id);
                    Assert.That(route.Samples.Max(s => s.GradePercent), Is.EqualTo(RouteTrack.MaxGradePercent).Within(1e-9), id);
                    Assert.That(route.Samples.Count(s => s.GradePercent >= RouteTrack.MaxGradePercent), Is.LessThan(route.SampleCount / 50), id + ": only the short ramp");
                });
            }
        }

        [Test]
        public void TheSteepestPitchKeepsItsKilometresAverage()
        {
            // Alpe d'Huez: the second kilometre averages 10.4 % with its 300 m pitch at 11.5 % in the middle.
            ElevationProfile profile = GrandTourRoutes.Get("gt_alpe_dhuez").Profile;

            Assert.Multiple(() =>
            {
                Assert.That(profile.ElevationAt(2000.0) - profile.ElevationAt(1000.0), Is.EqualTo(104.0).Within(1e-6));
                Assert.That((profile.ElevationAt(1650.0) - profile.ElevationAt(1350.0)) / 3.0, Is.EqualTo(11.5).Within(1e-6));
                Assert.That(profile.ElevationAt(1000.0) - profile.ElevationAt(0.0), Is.EqualTo(101.0).Within(1e-6));
            });
        }

        [Test]
        public void ClimbsCanBeLookedUpById()
        {
            Assert.Multiple(() =>
            {
                Assert.That(GrandTourRoutes.Get("gt_mortirolo_mazzo").Descriptor.Name, Is.EqualTo("Mortirolo (Mazzo di Valtellina)"));
                Assert.That(GrandTourRoutes.TryGet("gt_unknown", out ProfileRoute? missing), Is.False);
                Assert.That(missing, Is.Null);
                Assert.Throws<KeyNotFoundException>(() => GrandTourRoutes.Get("gt_unknown"));
            });
        }

        [Test]
        public void MaxGradePercentIsTheSteepestRise()
        {
            ElevationProfile profile = ElevationProfile.FromGradeSteps(100.0, new[] { (500.0, 4.0), (100.0, 12.5), (400.0, -15.0) });
            ElevationProfile downhill = ElevationProfile.FromGradeSteps(100.0, new[] { (500.0, -4.0) });

            Assert.Multiple(() =>
            {
                Assert.That(profile.MaxGradePercent, Is.EqualTo(12.5).Within(1e-9));
                Assert.That(downhill.MaxGradePercent, Is.EqualTo(0.0));
            });
        }
    }
}
