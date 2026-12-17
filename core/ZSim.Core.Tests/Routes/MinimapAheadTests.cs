#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>The heading-up minimap: the rider fixed low in the panel, the map turned with the road.</summary>
    [TestFixture]
    public sealed class MinimapAheadTests
    {
        // The ride's map viewport: a 260 x 200 panel less a 4 px inset.
        private const double W = 252.0;
        private const double H = 192.0;

        [Test]
        public void TheRiderSitsLowInTheMiddleWith500MetresAheadAnd100Behind()
        {
            MinimapProjection map = MinimapProjection.Ahead(W, H);
            Assert.Multiple(() =>
            {
                Assert.That(map.Framing, Is.EqualTo(MinimapFraming.Ahead));
                Assert.That(map.AnchorX, Is.EqualTo(W * 0.5).Within(1e-9));
                Assert.That(map.AnchorY, Is.EqualTo(H / 6.0).Within(1e-9), "100 m of 600 below the rider");
                Assert.That(map.PixelsPerMetre * (MinimapProjection.AheadM + MinimapProjection.BehindM), Is.EqualTo(H).Within(1e-9));
                Assert.That(() => MinimapProjection.Ahead(0.0, H), Throws.TypeOf<ArgumentOutOfRangeException>());
            });
        }

        [TestCase(0.0)]
        [TestCase(90.0)]
        [TestCase(137.0)]
        [TestCase(270.0)]
        public void TheRoadAheadPointsUpWhateverTheHeading(double headingDeg)
        {
            RouteTrack road = Straight(headingDeg, 1000.0);
            MinimapProjection map = MinimapProjection.Ahead(W, H);
            double s = 200.0;
            road.LaneToWorld(s, 0.0, out double x, out _, out double z);
            map.Follow(x, z, MinimapProjection.ViewHeading(road, s));
            map.ToPanel(x, z, out double riderX, out double riderY);
            road.LaneToWorld(s + 400.0, 0.0, out double ax, out _, out double az);
            map.ToPanel(ax, az, out double aheadX, out double aheadY);
            road.LaneToWorld(s + 0.0, 5.0, out double lx, out _, out double lz);
            map.ToPanel(lx, lz, out double laneX, out _);
            Assert.Multiple(() =>
            {
                Assert.That(MinimapProjection.ViewHeading(road, s) * 180.0 / Math.PI, Is.EqualTo(headingDeg).Within(1e-6));
                Assert.That(riderX, Is.EqualTo(map.AnchorX).Within(1e-6), "the rider at the anchor");
                Assert.That(riderY, Is.EqualTo(map.AnchorY).Within(1e-6));
                Assert.That(aheadX, Is.EqualTo(map.AnchorX).Within(1e-6), "400 m ahead straight above");
                Assert.That(aheadY, Is.EqualTo(map.AnchorY + (400.0 * map.PixelsPerMetre)).Within(1e-6));
                Assert.That(laneX, Is.GreaterThan(riderX), "the right-hand lane stays on the right");
                Assert.That(map.Rotation, Is.EqualTo(headingDeg * Math.PI / 180.0).Within(1e-9), "north turns by the heading");
            });
        }

        [Test]
        public void TheScaleBarIs200Metres()
        {
            MinimapProjection map = MinimapProjection.Ahead(W, H);
            MinimapScale metric = map.ScaleBar(80.0, false);
            MinimapScale imperial = map.ScaleBar(80.0, true);
            Assert.Multiple(() =>
            {
                Assert.That(metric.Metres, Is.EqualTo(200.0));
                Assert.That(imperial.Value, Is.EqualTo(0.1));
            });
        }

        [Test]
        public void TheOtherFramingsDoNotTurn()
        {
            MinimapProjection window = MinimapProjection.For(TestRoutes.FlatNorth(13000.0), false, 440.0, 295.0, 22.0);
            window.Follow(100.0, 200.0, 1.0);
            window.ToPanel(100.0, 300.0, out double px, out double py);
            Assert.Multiple(() =>
            {
                Assert.That(window.Rotation, Is.EqualTo(0.0));
                Assert.That(px, Is.EqualTo(220.0).Within(1e-9));
                Assert.That(py, Is.GreaterThan(147.5));
            });
        }

        /// <summary>
        /// On every W1 and W2 route, every 20 m, the next 500 m of road stay on the panel. Only a road that doubles back
        /// within 500 m (a hairpin's far leg) can run below the rider or off the side, so the share is measured, not assumed.
        /// </summary>
        [Test]
        public void TheNext500MetresStayOnThePanelOnEveryHeroRoute()
        {
            int positions = 0;
            int whole = 0;
            int firstHalf = 0;
            double worstShare = 1.0;
            var worst = new List<string>();
            foreach (HeroWorld world in HeroWorlds.All)
            {
                foreach (RouteTrack route in world.Network.Routes)
                {
                    MinimapProjection map = MinimapProjection.Ahead(W, H);
                    int routePositions = 0;
                    int routeWhole = 0;
                    for (double s = route.FirstS; s + MinimapProjection.AheadM <= route.LastS; s += 20.0)
                    {
                        route.LaneToWorld(s, 0.0, out double x, out _, out double z);
                        map.Follow(x, z, MinimapProjection.ViewHeading(route, s));
                        double inside = MinimapProjection.AheadM;
                        for (double d = 0.0; d <= MinimapProjection.AheadM; d += 10.0)
                        {
                            route.LaneToWorld(s + d, 0.0, out double ax, out _, out double az);
                            map.ToPanel(ax, az, out double px, out double py);
                            if (!map.OnPanel(px, py, 0.0))
                            {
                                inside = d;
                                break;
                            }
                        }

                        routePositions++;
                        routeWhole += inside >= MinimapProjection.AheadM ? 1 : 0;
                        firstHalf += inside >= 250.0 ? 1 : 0;
                    }

                    worstShare = Math.Min(worstShare, (double)routeWhole / Math.Max(1, routePositions));
                    positions += routePositions;
                    whole += routeWhole;
                    worst.Add(route.Id + " " + (100.0 * routeWhole / Math.Max(1, routePositions)).ToString("0.0") + " %");
                }
            }

            double share = (double)whole / positions;
            double halfShare = (double)firstHalf / positions;
            TestContext.WriteLine("next 500 m on the panel: " + (100.0 * share).ToString("0.0") + " % of " + positions + " positions; next 250 m: " + (100.0 * halfShare).ToString("0.0") + " %");
            foreach (string line in worst)
            {
                TestContext.WriteLine("  " + line);
            }

            // Measured on 9 Dec 2026: 94.0 % overall, the worst route W2 The Pass at 86.2 %; the next 250 m always.
            Assert.That(positions, Is.GreaterThan(1000));
            Assert.That(share, Is.GreaterThanOrEqualTo(0.92), "the next 500 m");
            Assert.That(worstShare, Is.GreaterThanOrEqualTo(0.85), "the next 500 m on the twistiest route");
            Assert.That(halfShare, Is.EqualTo(1.0), "the next 250 m, always");
        }

        /// <summary>A straight road of <paramref name="lengthM"/> on a heading, clockwise from north.</summary>
        private static RouteTrack Straight(double headingDeg, double lengthM)
        {
            double h = headingDeg * Math.PI / 180.0;
            var points = new List<(double X, double Y, double Z)>();
            for (double d = 0.0; d <= lengthM; d += 10.0)
            {
                points.Add((d * Math.Sin(h), 0.0, d * Math.Cos(h)));
            }

            return TestRoutes.FromPolyline(points);
        }

        [Test]
        public void FollowingAndProjectingHeadingUpAllocateNothing()
        {
            MinimapProjection map = MinimapProjection.Ahead(W, H);
            double sum = 0.0;
            map.Follow(1.0, 2.0, 0.5);
            map.ToPanel(3.0, 4.0, out double warmX, out _);
            sum += warmX;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++)
            {
                map.Follow(i, 2.0 * i, i * 0.001);
                map.ToPanel(i + 5.0, i - 5.0, out double px, out double py);
                sum += px + py + (map.OnPanel(px, py, 4.0) ? 1.0 : 0.0);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.EqualTo(0));
            Assert.That(sum, Is.Not.NaN);
        }
    }
}
