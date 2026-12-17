#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Garage;

namespace ZSim.Core.Tests.Garage
{
    /// <summary>The frames of the six families in five sizes.</summary>
    [TestFixture]
    public class FrameGeometryTests
    {
        private static readonly FrameFamily[] Families = (FrameFamily[])Enum.GetValues(typeof(FrameFamily));
        private static readonly FrameSize[] Sizes = (FrameSize[])Enum.GetValues(typeof(FrameSize));

        [Test]
        public void EveryFrameHasTheFiguresOfARealBikeOfItsKind()
        {
            foreach (FrameFamily family in Families)
            {
                foreach (FrameSize size in Sizes)
                {
                    FrameGeometry g = FrameGeometry.For(family, size);
                    string who = family + " " + size + ": ";
                    bool mountain = family == FrameFamily.Mountain;
                    Assert.That(g.WheelbaseM, Is.InRange(mountain ? 1.08 : 0.95, mountain ? 1.22 : 1.07), who + "wheelbase");
                    Assert.That(g.TrailM, Is.InRange(mountain ? 0.08 : 0.05, mountain ? 0.12 : 0.075), who + "trail");
                    Assert.That(g.BottomBracket.Y, Is.InRange(0.25, 0.32), who + "bottom bracket height");
                    Assert.That(g.HeadTubeLengthM, Is.InRange(0.045, 0.24), who + "head tube");
                    Assert.That(g.SeatTubeLengthM, Is.InRange(0.34, 0.66), who + "seat tube");
                    Assert.That(g.FrontAxle.Y, Is.EqualTo(g.WheelRadiusM).Within(1e-9), who + "the front wheel stands on the ground");
                    Assert.That(g.RearAxle.Y, Is.EqualTo(g.WheelRadiusM).Within(1e-9), who + "the rear wheel stands on the ground");
                    Assert.That(g.Grip.Z, Is.GreaterThan(g.HeadTubeTop.Z), who + "the hands ahead of the head tube");
                    Assert.That(g.Grip.Y, Is.GreaterThan(g.HeadTubeTop.Y - 0.02), who + "the hands over the head tube");
                    Assert.That(g.GripHalfWidthM, Is.InRange(0.05, 0.36), who + "hands apart");
                    Assert.That(g.ElbowPad.HasValue, Is.EqualTo(g.Bar == BarKind.Extensions), who + "pads only on extensions");
                    Assert.That(g.Cages, Is.InRange(1, 2), who + "bottle cages");
                }
            }
        }

        [Test]
        public void NoFrameSizeOrCageCountPutsTwoBottlesTogether()
        {
            // On the endurance frame at size M the bottles overlapped by about 9 mm before the slide.
            foreach (FrameFamily family in Families)
            {
                foreach (FrameSize size in Sizes)
                {
                    FrameGeometry g = FrameGeometry.For(family, size);
                    for (int cages = 0; cages <= 2; cages++)
                    {
                        BottleLayout layout = g.Bottles(cages);
                        string who = family + " " + size + " with " + cages + " cage(s): ";
                        Assert.That(layout.Cages, Is.EqualTo(Math.Min(cages, g.Cages)), who + "cages in use");
                        Assert.That(layout.GapM, Is.GreaterThanOrEqualTo(BottleLayout.ClearanceM), who + "gap between the bottles");
                        Assert.That(layout.DownSlideM, Is.GreaterThanOrEqualTo(0.0), who + "down-tube cage slides up only");
                        Assert.That(layout.SeatSlideM, Is.GreaterThanOrEqualTo(0.0), who + "seat-tube cage slides up only");
                        double downLength = g.DownTubeTop.DistanceTo(g.BottomBracket);
                        double downAt = layout.DownTubeCage.DistanceTo(g.BottomBracket);
                        double seatAt = layout.SeatTubeCage.DistanceTo(g.BottomBracket);
                        double reach = BottleLayout.TopM - BottleLayout.BelowCageM;
                        Assert.That(downAt + reach, Is.LessThanOrEqualTo(downLength - 0.06 + 1e-9), who + "the bottle stays on the down tube");
                        Assert.That(layout.SeatSlideM == 0.0 || seatAt + reach <= g.SeatTubeLengthM - 0.075 + 1e-9, Is.True, who + "the bottle stays under the top tube");
                        if (cages < 2 || g.Cages < 2)
                        {
                            Assert.That(layout.DownSlideM, Is.EqualTo(0.0), who + "one bottle stays where the frame puts it");
                        }
                    }
                }
            }
        }

        [Test]
        public void TheSlideIsSmallAndTheBottlesStandOnTheirTubes()
        {
            FrameGeometry g = FrameGeometry.For(FrameFamily.Endurance, FrameSize.M);
            BottleLayout two = g.Bottles(2);
            BottleLayout one = g.Bottles(1);
            Assert.That(one.DownTubeCage.DistanceTo(g.DownTubeCage), Is.LessThan(1e-9));
            Assert.That(two.GapBeforeSlideM, Is.EqualTo(0.0086).Within(0.001), "endurance M: 8.6 mm apart, no slide needed");
            Assert.That(two.DownSlideM + two.SeatSlideM, Is.EqualTo(0.0));
            BottleLayout small = FrameGeometry.For(FrameFamily.Endurance, FrameSize.XS).Bottles(2);
            Assert.That(small.GapBeforeSlideM, Is.LessThan(BottleLayout.ClearanceM), "endurance XS: the bottles were too close");
            Assert.That(small.DownSlideM, Is.GreaterThan(0.0));
            Assert.That(small.GapM, Is.LessThan(BottleLayout.ClearanceM + 0.003), "slid just far enough");

            // Each bottle's axis stands off its tube's centre line by the tube's half depth and the stand-off, on the inside.
            (double down, double seat) = FrameGeometry.TubeHalfDepthM(g.Family);
            BikePoint fromBracket = two.DownBottle - g.BottomBracket;
            double off = (fromBracket.Y * BottleLayout.DownSide(two.DownAxis).Y) + (fromBracket.Z * BottleLayout.DownSide(two.DownAxis).Z);
            Assert.That(off, Is.EqualTo(down + BottleLayout.StandOffM).Within(1e-9));
            fromBracket = two.SeatBottle - g.BottomBracket;
            off = (fromBracket.Y * BottleLayout.SeatSide(two.SeatAxis).Y) + (fromBracket.Z * BottleLayout.SeatSide(two.SeatAxis).Z);
            Assert.That(off, Is.EqualTo(seat + BottleLayout.StandOffM).Within(1e-9));

            foreach (FrameFamily family in Families)
            {
                foreach (FrameSize size in Sizes)
                {
                    BottleLayout l = FrameGeometry.For(family, size).Bottles(2);
                    TestContext.WriteLine(family + " " + size + ": gap before " + (l.GapBeforeSlideM * 1000).ToString("0.0") + " mm, slide down " + (l.DownSlideM * 1000).ToString("0") + " mm, seat " + (l.SeatSlideM * 1000).ToString("0") + " mm, gap " + (l.GapM * 1000).ToString("0.0") + " mm");
                }
            }
        }

        [Test]
        public void BiggerSizesFitTallerRiders()
        {
            foreach (FrameFamily family in Families)
            {
                for (int i = 1; i < Sizes.Length; i++)
                {
                    FrameGeometry smaller = FrameGeometry.For(family, Sizes[i - 1]);
                    FrameGeometry bigger = FrameGeometry.For(family, Sizes[i]);
                    Assert.That(bigger.StackM, Is.GreaterThan(smaller.StackM), family + " stack");
                    Assert.That(bigger.ReachM, Is.GreaterThan(smaller.ReachM), family + " reach");
                    Assert.That(bigger.SeatTubeLengthM, Is.GreaterThan(smaller.SeatTubeLengthM), family + " seat tube");
                    Assert.That(bigger.Grip.Z, Is.GreaterThan(smaller.Grip.Z), family + " the hands further forward");
                }
            }

            Assert.That(FrameGeometry.SizeFor(1.55), Is.EqualTo(FrameSize.XS));
            Assert.That(FrameGeometry.SizeFor(1.66), Is.EqualTo(FrameSize.S));
            Assert.That(FrameGeometry.SizeFor(1.75), Is.EqualTo(FrameSize.M));
            Assert.That(FrameGeometry.SizeFor(1.80), Is.EqualTo(FrameSize.L));
            Assert.That(FrameGeometry.SizeFor(1.98), Is.EqualTo(FrameSize.XL));
        }

        [Test]
        public void TheTyresClearTheFrame()
        {
            foreach (FrameFamily family in Families)
            {
                foreach (FrameSize size in Sizes)
                {
                    FrameGeometry g = FrameGeometry.For(family, size);
                    string who = family + " " + size + ": ";
                    double tyre = g.WheelRadiusM + 0.004;
                    double downTube = DistanceToSegment(g.FrontAxle, g.BottomBracket, g.DownTubeTop);
                    Assert.That(downTube - tyre, Is.GreaterThan(0.03), who + "front tyre to the down tube's centre line (half a tube and a gap)");
                    double seatTube = DistanceToSegment(g.RearAxle, g.BottomBracket, g.SeatTubeTop);
                    Assert.That(seatTube - tyre, Is.GreaterThan(0.004), who + "rear tyre to the seat tube");
                }
            }
        }

        [Test]
        public void TheTimeTrialBikeSitsTheRiderForwardAndLow()
        {
            FrameGeometry tt = FrameGeometry.For(FrameFamily.TimeTrial, FrameSize.M);
            FrameGeometry road = FrameGeometry.For(FrameFamily.Endurance, FrameSize.M);
            Assert.That(tt.SaddleAt(0.7).Z, Is.GreaterThan(road.SaddleAt(0.7).Z + 0.04), "a steeper seat tube puts the saddle forward");
            Assert.That(tt.ElbowPad!.Value.Y, Is.LessThan(road.Grip.Y), "the pads lower than the endurance bike's hoods");
            Assert.That(tt.Grip.Z, Is.GreaterThan(road.Grip.Z + 0.15), "the extensions reach forward");
            FrameGeometry mtb = FrameGeometry.For(FrameFamily.Mountain, FrameSize.M);
            Assert.That(mtb.GripHalfWidthM, Is.GreaterThan(0.3), "a wide flat bar");
        }

        [Test]
        public void TheSaddleSlidesAlongTheSeatTubesLine()
        {
            FrameGeometry g = FrameGeometry.For(FrameFamily.Endurance, FrameSize.L);
            BikePoint low = g.SaddleAt(0.65);
            BikePoint high = g.SaddleAt(0.75);
            Assert.That(low.Y - g.BottomBracket.Y, Is.EqualTo(0.65).Within(1e-9));
            Assert.That(high.Y - g.BottomBracket.Y, Is.EqualTo(0.75).Within(1e-9));
            double angle = Math.Atan2(high.Y - low.Y, low.Z - high.Z) * 180.0 / Math.PI;
            Assert.That(angle, Is.EqualTo(g.SeatAngleDeg).Within(1e-6));
        }

        private static double DistanceToSegment(BikePoint p, BikePoint a, BikePoint b)
        {
            BikePoint ab = b - a;
            double t = Math.Max(0.0, Math.Min(1.0, (((p.Y - a.Y) * ab.Y) + ((p.Z - a.Z) * ab.Z)) / ((ab.Y * ab.Y) + (ab.Z * ab.Z))));
            return p.DistanceTo(a + (ab * t));
        }
    }
}
