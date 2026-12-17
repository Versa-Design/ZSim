#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSim.Core.Routes;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>The minimap's projection: full fit, the window, the scale bar and the thinning.</summary>
    [TestFixture]
    public sealed class MinimapProjectionTests
    {
        private const double W = 440.0;
        private const double H = 295.0;
        private const double Margin = 24.0;

        [Test]
        public void AShortLoopFitsInFullInsideTheMarginAndKeepsItsShape()
        {
            RouteTrack loop = Ellipse(800.0, 400.0, 360);
            Assert.That(loop.LengthM, Is.LessThan(MinimapProjection.FullMaxM));
            MinimapProjection map = MinimapProjection.For(loop, false, W, H, Margin);
            Assert.That(map.Framing, Is.EqualTo(MinimapFraming.Full));
            double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
            foreach (RouteSample s in loop.Samples)
            {
                map.ToPanel(s.X, s.Z, out double px, out double py);
                minX = Math.Min(minX, px);
                maxX = Math.Max(maxX, px);
                minY = Math.Min(minY, py);
                maxY = Math.Max(maxY, py);
            }

            Assert.Multiple(() =>
            {
                Assert.That(minX, Is.GreaterThanOrEqualTo(Margin - 1e-6), "left margin");
                Assert.That(maxX, Is.LessThanOrEqualTo(W - Margin + 1e-6), "right margin");
                Assert.That(minY, Is.GreaterThanOrEqualTo(Margin - 1e-6), "bottom margin");
                Assert.That(maxY, Is.LessThanOrEqualTo(H - Margin + 1e-6), "top margin");
                Assert.That((minX + maxX) * 0.5, Is.EqualTo(W * 0.5).Within(1e-6), "centred across");
                Assert.That((minY + maxY) * 0.5, Is.EqualTo(H * 0.5).Within(1e-6), "centred up and down");
                Assert.That((maxX - minX) / (maxY - minY), Is.EqualTo(2.0).Within(0.02), "one scale for both axes");
            });
        }

        [Test]
        public void NorthIsUpAndEastIsRight()
        {
            RouteTrack loop = Ellipse(500.0, 500.0, 360);
            MinimapProjection map = MinimapProjection.For(loop, false, W, H, Margin);
            map.ToPanel(0.0, 0.0, out double cx, out double cy);
            map.ToPanel(100.0, 0.0, out double ex, out double ey);
            map.ToPanel(0.0, 100.0, out double nx, out double ny);
            Assert.Multiple(() =>
            {
                Assert.That(ex, Is.GreaterThan(cx), "east to the right");
                Assert.That(ey, Is.EqualTo(cy).Within(1e-9));
                Assert.That(ny, Is.GreaterThan(cy), "north up");
                Assert.That(nx, Is.EqualTo(cx).Within(1e-9));
            });
        }

        [Test]
        public void AFullMapDoesNotFollowTheRider()
        {
            MinimapProjection map = MinimapProjection.For(Ellipse(600.0, 300.0, 180), false, W, H, Margin);
            map.ToPanel(100.0, 50.0, out double before, out _);
            map.Follow(400.0, 200.0);
            map.ToPanel(100.0, 50.0, out double after, out _);
            Assert.That(after, Is.EqualTo(before));
        }

        [Test]
        public void WholeFitsALongRouteInFullToo()
        {
            RouteTrack longRoute = TestRoutes.FlatNorth(13000.0);
            MinimapProjection whole = MinimapProjection.Whole(longRoute, W, H, Margin);
            RouteSample first = longRoute.GetSample(0);
            RouteSample last = longRoute.GetSample(longRoute.Samples.Count - 1);
            whole.ToPanel(first.X, first.Z, out double x0, out double y0);
            whole.ToPanel(last.X, last.Z, out double x1, out double y1);
            Assert.Multiple(() =>
            {
                Assert.That(whole.Framing, Is.EqualTo(MinimapFraming.Full));
                Assert.That(whole.OnPanel(x0, y0, 0.0) && whole.OnPanel(x1, y1, 0.0), Is.True, "both ends on the panel");
                Assert.That(Math.Abs(y1 - y0), Is.EqualTo(H - (2.0 * Margin)).Within(1e-6), "13 km fill the height");
                Assert.That(() => MinimapProjection.Whole(longRoute, 0.0, H, Margin), Throws.TypeOf<ArgumentOutOfRangeException>());
            });
        }

        [Test]
        public void ALongRouteOrANetworkRideShowsAWindowCentredOnTheRider()
        {
            RouteTrack longRoute = TestRoutes.FlatNorth(13000.0);
            MinimapProjection window = MinimapProjection.For(longRoute, false, W, H, Margin);
            MinimapProjection network = MinimapProjection.For(Ellipse(600.0, 300.0, 180), true, W, H, Margin);
            Assert.Multiple(() =>
            {
                Assert.That(window.Framing, Is.EqualTo(MinimapFraming.Window));
                Assert.That(network.Framing, Is.EqualTo(MinimapFraming.Window), "a network ride always follows the rider");
                Assert.That(window.PixelsPerMetre * MinimapProjection.WindowM, Is.EqualTo(W).Within(1e-9), "3 km across the width");
            });

            window.Follow(0.0, 6500.0);
            window.ToPanel(0.0, 6500.0, out double px, out double py);
            window.ToPanel(0.0, 6500.0 + 1500.0, out _, out double edge);
            Assert.Multiple(() =>
            {
                Assert.That(px, Is.EqualTo(W * 0.5).Within(1e-9));
                Assert.That(py, Is.EqualTo(H * 0.5).Within(1e-9));
                Assert.That(edge, Is.GreaterThan(H), "1.5 km ahead is past the top of a 295 px panel");
                Assert.That(window.OnPanel(px, py, 0.0), Is.True);
                Assert.That(window.OnPanel(px, edge, 0.0), Is.False);
            });
        }

        [Test]
        public void MapPlusOffsetIsThePanelPoint()
        {
            MinimapProjection map = MinimapProjection.For(TestRoutes.FlatNorth(13000.0), false, W, H, Margin);
            map.Follow(120.0, 4000.0);
            map.ToMap(300.0, 4100.0, out double mx, out double my);
            map.ToPanel(300.0, 4100.0, out double px, out double py);
            Assert.That(mx + map.OffsetX, Is.EqualTo(px).Within(1e-9));
            Assert.That(my + map.OffsetY, Is.EqualTo(py).Within(1e-9));
        }

        [Test]
        public void TheScaleBarIsOneKilometreOrOneMileWhenItFits()
        {
            MinimapProjection window = MinimapProjection.For(TestRoutes.FlatNorth(13000.0), false, W, H, Margin);
            MinimapScale km = window.ScaleBar(160.0, false);
            MinimapScale mi = window.ScaleBar(160.0, true);
            Assert.Multiple(() =>
            {
                Assert.That(km.Metres, Is.EqualTo(1000.0));
                Assert.That(km.Value, Is.EqualTo(1.0));
                Assert.That(km.Pixels, Is.EqualTo(1000.0 * W / MinimapProjection.WindowM).Within(1e-9));
                Assert.That(mi.Imperial, Is.True);
                Assert.That(mi.Value, Is.EqualTo(0.5), "a mile is 235 px here, more than 160: half a mile");
                Assert.That(mi.Metres, Is.EqualTo(0.5 * MinimapProjection.MetresPerMile).Within(1e-9));
            });
        }

        [Test]
        public void TheScaleBarShrinksOnAZoomedInMapAndGrowsOnAZoomedOutOne()
        {
            MinimapProjection small = MinimapProjection.For(Ellipse(300.0, 150.0, 180), false, W, H, Margin);
            MinimapScale bar = small.ScaleBar(160.0, false);
            Assert.That(bar.Metres, Is.LessThan(1000.0));
            Assert.That(bar.Pixels, Is.LessThanOrEqualTo(160.0));

            MinimapProjection wide = MinimapProjection.For(Ellipse(1900.0, 1200.0, 720), false, W, H, Margin);
            Assert.That(wide.Framing, Is.EqualTo(MinimapFraming.Full));
            MinimapScale wideBar = wide.ScaleBar(160.0, false);
            Assert.That(wideBar.Pixels, Is.LessThanOrEqualTo(160.0));
            Assert.That(wideBar.Pixels, Is.GreaterThanOrEqualTo(40.0), "1 km on a 12 km loop still reads");
        }

        [Test]
        public void ThinningKeepsTheEndsAndStaysWithinTheTolerance()
        {
            var x = new List<double>();
            var z = new List<double>();
            for (int i = 0; i <= 720; i++)
            {
                double a = i * Math.PI / 360.0;
                x.Add(500.0 * Math.Cos(a));
                z.Add(500.0 * Math.Sin(a));
            }

            var keep = new List<int>();
            MinimapProjection.Simplify(x, z, 2.0, keep);
            Assert.That(keep[0], Is.EqualTo(0));
            Assert.That(keep[keep.Count - 1], Is.EqualTo(720));
            Assert.That(keep.Count, Is.LessThan(100), "a 500 m circle needs few points at 2 m");
            for (int k = 1; k < keep.Count; k++)
            {
                Assert.That(keep[k], Is.GreaterThan(keep[k - 1]), "in order");
                for (int i = keep[k - 1] + 1; i < keep[k]; i++)
                {
                    double d = Math.Sqrt(MinimapProjection.Distance2ToSegment(x[i], z[i], x[keep[k - 1]], z[keep[k - 1]], x[keep[k]], z[keep[k]]));
                    Assert.That(d, Is.LessThanOrEqualTo(2.0 + 1e-9), "point " + i);
                }
            }
        }

        [Test]
        public void AStraightLineThinsToItsEnds()
        {
            var x = new List<double>();
            var z = new List<double>();
            for (int i = 0; i < 200; i++)
            {
                x.Add(3.0 * i);
                z.Add(-2.0 * i);
            }

            var keep = new List<int>();
            MinimapProjection map = MinimapProjection.For(TestRoutes.FlatNorth(13000.0), false, W, H, Margin);
            map.Thin(x, z, 0.5, keep);
            Assert.That(keep, Is.EqualTo(new[] { 0, 199 }));
        }

        [Test]
        public void FollowingAndProjectingAllocateNothing()
        {
            MinimapProjection map = MinimapProjection.For(TestRoutes.FlatNorth(13000.0), false, W, H, Margin);
            double sum = 0.0;
            map.Follow(1.0, 2.0);
            map.ToPanel(3.0, 4.0, out double warmX, out _);
            sum += warmX;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++)
            {
                map.Follow(i, 2.0 * i);
                map.ToPanel(i + 5.0, i - 5.0, out double px, out double py);
                sum += px + py + (map.OnPanel(px, py, 4.0) ? 1.0 : 0.0);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.EqualTo(0));
            Assert.That(sum, Is.Not.NaN);
        }

        /// <summary>A closed ellipse with the given half axes along x and z, centred on the origin.</summary>
        private static RouteTrack Ellipse(double rx, double rz, int points)
        {
            var list = new List<(double X, double Y, double Z)>(points + 1);
            for (int i = 0; i <= points; i++)
            {
                double a = 2.0 * Math.PI * i / points;
                list.Add((rx * Math.Cos(a), 0.0, rz * Math.Sin(a)));
            }

            return TestRoutes.FromPolyline(list);
        }
    }
}
