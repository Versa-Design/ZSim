#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>
    /// The placement rules of the Zycle and RooDol branding, checked on every
    /// route of W1 and W2.
    /// </summary>
    [TestFixture]
    public class BrandPlacementTests
    {
        private static IEnumerable<TestCaseData> WorldRoutes()
        {
            foreach (WorldNetwork network in new[] { W1CostaAzahar.Network, W2AltaMontana.Network })
            {
                foreach (RouteTrack route in network.Routes)
                {
                    yield return new TestCaseData(network, route.Id).SetName("Brand rules on " + route.Id);
                }
            }
        }

        /// <summary>The input the presentation builds: the arches at the start and the KOM finishes, the climb tops, the villages, the forks.</summary>
        private static BrandPlacementInput InputFor(WorldNetwork network, RouteTrack track, int seed = 17)
        {
            var arches = new List<double> { track.FirstS + 12.0 };
            if (!track.IsClosedLoop)
            {
                arches.Add(track.LastS - 15.0);
            }

            var summits = new List<double>();
            foreach (RouteSegment segment in track.Segments)
            {
                if (segment.Type == SegmentType.Kom || segment.Type == SegmentType.Sprint)
                {
                    arches.Add(segment.EndS);
                }

                if (segment.Type == SegmentType.Kom)
                {
                    summits.Add(segment.EndS);
                }
            }

            return new BrandPlacementInput(track, seed)
            {
                Arches = arches,
                Summits = summits,
                Villages = BrandPlacement.VillageStretches(track, network.Map.Places),
                Forks = network.Map.Places.Select(p => (p.X, p.Z)).ToList(),
            };
        }

        private static RouteTrack Track(WorldNetwork network, string id)
        {
            Assert.That(network.TryGetTrack(id, out RouteTrack? track), Is.True, id);
            return track!;
        }

        [TestCaseSource(nameof(WorldRoutes))]
        public void EveryPieceKeepsTheRules(WorldNetwork network, string routeId)
        {
            RouteTrack track = Track(network, routeId);
            BrandPlacementInput input = InputFor(network, track);
            List<BrandItem> items = BrandPlacement.Place(input);
            var roodol = items.Where(i => i.IsRoodol).ToList();
            var arches = items.Where(i => i.Kind == BrandKind.ZycleArch).ToList();
            TestContext.Out.WriteLine(routeId + " (" + (track.LengthM / 1000.0).ToString("0.0") + " km): villages "
                + string.Join(", ", input.Villages.Select(v => v.FromS.ToString("0") + "-" + v.ToS.ToString("0"))) + "; summits "
                + string.Join(", ", input.Summits.Select(t => t.ToString("0"))) + "; " + string.Join(", ", items.Select(i => i.Kind + "@" + i.S.ToString("0"))));
            Assert.Multiple(() =>
            {
                foreach (BrandItem item in items)
                {
                    Assert.That(BrandPlacement.IsClear(input, item.S), Is.True, item.Kind + " at " + item.S + " is within 30 m of a junction or a fork");
                    Assert.That(item.S, Is.InRange(track.FirstS, track.LastS));
                }

                foreach (BrandItem arch in arches)
                {
                    Assert.That(arch.S, Is.LessThan(track.LastS - BrandPlacement.ArchEndClearM), "no extra arch just before the end");
                    foreach (double other in input.Arches)
                    {
                        Assert.That(BrandPlacement.AlongDistance(track, arch.S, other), Is.GreaterThanOrEqualTo(BrandPlacement.ArchClearM), "an extra arch near another arch");
                    }
                }

                foreach (BrandItem board in roodol)
                {
                    bool inVillage = input.Villages.Any(v => board.S >= v.FromS && board.S <= v.ToS);
                    bool atSummit = input.Summits.Any(top => board.S >= top - BrandPlacement.SummitLeadM - 60.0 && board.S <= top + 40.0);
                    Assert.That(inVillage || atSummit, Is.True, "RooDol at " + board.S + " stands in open country");
                    Assert.That(board.Side, Is.EqualTo(1), "on the right, the side riders keep to");
                }

                for (int i = 0; i < roodol.Count; i++)
                {
                    for (int j = i + 1; j < roodol.Count; j++)
                    {
                        RoutePose a = track.PoseAt(roodol[i].S);
                        RoutePose b = track.PoseAt(roodol[j].S);
                        double straight = Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Z - b.Z) * (a.Z - b.Z)));
                        Assert.That(BrandPlacement.AlongDistance(track, roodol[i].S, roodol[j].S), Is.GreaterThanOrEqualTo(BrandPlacement.RoodolSpacingM), "two RooDol boards too close along the route");
                        Assert.That(straight, Is.GreaterThanOrEqualTo(BrandPlacement.RoodolViewM), "two RooDol boards in one view");
                    }
                }
            });
        }

        [Test]
        public void ExtraArchesComeEveryEightToTenKilometres()
        {
            RouteTrack track = Track(W1CostaAzahar.Network, "w1_gran_fondo");
            List<double> arches = BrandPlacement.Place(InputFor(W1CostaAzahar.Network, track))
                .Where(i => i.Kind == BrandKind.ZycleArch).Select(i => i.S).ToList();
            Assert.That(arches, Has.Count.InRange(3, 5), "about one per 9 km of a 44.9 km route");
            double previous = track.FirstS;
            foreach (double s in arches)
            {
                // A shift around a junction or another arch moves an arch by up to 500 m.
                Assert.That(s - previous, Is.InRange(BrandPlacement.ArchMinSpacingM - BrandPlacement.ArchClearM, BrandPlacement.ArchMaxSpacingM + BrandPlacement.ArchClearM));
                previous = s;
            }
        }

        [Test]
        public void AShortRouteHasNoExtraArch()
        {
            RouteTrack track = Track(W2AltaMontana.Network, "w2_river_loop");
            Assert.That(BrandPlacement.Place(InputFor(W2AltaMontana.Network, track)).Where(i => i.Kind == BrandKind.ZycleArch), Is.Empty);
        }

        [Test]
        public void ThePassHasRoodolInSotoAndBelowTheSummit()
        {
            RouteTrack track = Track(W2AltaMontana.Network, "w2_the_pass");
            BrandPlacementInput input = InputFor(W2AltaMontana.Network, track);
            input.Summits = new[] { track.LastS - 15.0 };
            List<BrandItem> roodol = BrandPlacement.Place(input).Where(i => i.IsRoodol).ToList();
            Assert.Multiple(() =>
            {
                Assert.That(input.Villages, Is.Not.Empty, "the pass starts in Soto");
                Assert.That(roodol.Any(b => b.S < input.Villages[0].ToS), Is.True, "a board in Soto");
                Assert.That(roodol.Any(b => b.Kind == BrandKind.RoodolBoard && b.S > track.LastS - 250.0), Is.True, "a large board below Collada la Braña");
            });
        }

        [Test]
        public void TheVillagesAreVilaAndSoto()
        {
            Assert.Multiple(() =>
            {
                Assert.That(W1CostaAzahar.Network.Map.Places.Where(p => p.IsVillage).Select(p => p.Name).Distinct(), Is.EqualTo(new[] { "Vila" }));
                Assert.That(W2AltaMontana.Network.Map.Places.Where(p => p.IsVillage).Select(p => p.Name), Is.EqualTo(new[] { "Soto" }));
            });
        }

        [Test]
        public void OpenCountryHasNoRoodol()
        {
            RouteTrack track = Track(W1CostaAzahar.Network, "w1_serra_loop");
            BrandPlacementInput input = InputFor(W1CostaAzahar.Network, track);
            input.Villages = Array.Empty<(double, double)>();
            input.Summits = Array.Empty<double>();
            Assert.That(BrandPlacement.Place(input).Where(i => i.IsRoodol), Is.Empty);
        }

        [Test]
        public void NothingStandsOnARepeatedStretch()
        {
            RouteTrack track = Track(W1CostaAzahar.Network, "w1_gran_fondo");
            BrandPlacementInput input = InputFor(W1CostaAzahar.Network, track);
            input.Repeated = _ => true;
            Assert.That(BrandPlacement.Place(input), Is.Empty);
        }

        [Test]
        public void EveryRideOfARouteLooksTheSame()
        {
            RouteTrack track = Track(W1CostaAzahar.Network, "w1_gran_fondo");
            var first = BrandPlacement.Place(InputFor(W1CostaAzahar.Network, track)).Select(i => (i.Kind, i.S, i.Side)).ToList();
            var second = BrandPlacement.Place(InputFor(W1CostaAzahar.Network, track)).Select(i => (i.Kind, i.S, i.Side)).ToList();
            Assert.That(second, Is.EqualTo(first));
        }
    }
}
