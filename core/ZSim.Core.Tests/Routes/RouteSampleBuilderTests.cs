#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Import;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>The polyline-to-samples step shared by the GPX importer, the path generator and the future road export.</summary>
    [TestFixture]
    public class RouteSampleBuilderTests
    {
        private static BuiltSamples Build(double[] x, double[] y, double[] z, double[]? bank = null, double window = 5.0, double limit = 20.0)
        {
            return RouteSampleBuilder.Build(x, y, z, bank, RouteSurface.Cobbles, 4.5, 3, window, limit);
        }

        [Test]
        public void DistanceIsThe3DLengthAndGradeIsRiseOverRun()
        {
            // 5 % grade: 0.5 m up for every 10 m north.
            double[] z = { 0.0, 10.0, 20.0, 30.0, 40.0 };
            double[] y = { 0.0, 0.5, 1.0, 1.5, 2.0 };
            double[] x = new double[5];

            BuiltSamples built = Build(x, y, z);

            double step = Math.Sqrt((10.0 * 10.0) + (0.5 * 0.5));
            Assert.Multiple(() =>
            {
                Assert.That(built.Samples.Select(s => s.S), Is.EqualTo(Enumerable.Range(0, 5).Select(i => Math.Round(i * step, 3))).Within(1e-9));
                Assert.That(built.LengthM, Is.EqualTo(Math.Round(4.0 * step, 3)).Within(1e-9));
                Assert.That(built.Samples.Select(s => s.GradePercent), Is.All.EqualTo(5.0).Within(1e-9));
                Assert.That(built.AscentM, Is.EqualTo(2.0));
                Assert.That(built.ClampedGradeCount, Is.EqualTo(0));
            });
        }

        [Test]
        public void TheGradeIsAveragedOverTheWindowAndClamped()
        {
            // A 100 % ramp over the 5 m between the second and third points; with a 5 m window each of them reads 50 %.
            double[] z = { 0.0, 5.0, 10.0, 15.0 };
            double[] y = { 0.0, 0.0, 5.0, 5.0 };
            double[] x = new double[4];

            BuiltSamples unclamped = Build(x, y, z, limit: 100.0);
            BuiltSamples clamped = Build(x, y, z, limit: 20.0);

            Assert.Multiple(() =>
            {
                Assert.That(unclamped.Samples.Select(s => s.GradePercent), Is.EqualTo(new[] { 0.0, 50.0, 50.0, 0.0 }).Within(1e-9));
                Assert.That(unclamped.ClampedGradeCount, Is.EqualTo(0));
                Assert.That(clamped.Samples.Select(s => s.GradePercent), Is.EqualTo(new[] { 0.0, 20.0, 20.0, 0.0 }));
                Assert.That(clamped.ClampedGradeCount, Is.EqualTo(2));
            });
        }

        [Test]
        public void ALongerWindowSpreadsTheGrade()
        {
            double[] z = { 0.0, 5.0, 10.0, 15.0 };
            double[] y = { 0.0, 0.0, 5.0, 5.0 };
            double[] x = new double[4];

            BuiltSamples wide = Build(x, y, z, window: 15.0, limit: 100.0);

            // The window is clipped at the ends of the route: at the first point [0, 7.5] covers 2.5 m of the ramp.
            Assert.Multiple(() =>
            {
                Assert.That(wide.Samples[0].GradePercent, Is.EqualTo(100.0 * 2.5 / 7.5).Within(0.0006), "grades are kept to 0.001 %");
                Assert.That(wide.Samples[1].GradePercent, Is.EqualTo(100.0 * 5.0 / 12.5).Within(0.0006), "[0, 12.5]: the whole ramp");
                Assert.That(wide.Samples[2].GradePercent, Is.EqualTo(100.0 * 5.0 / 12.5).Within(0.0006), "[2.5, 15]");
            });
        }

        [Test]
        public void ADescentHasANegativeGradeAndNoAscent()
        {
            double[] z = { 0.0, 10.0, 20.0 };
            double[] y = { 5.0, 4.0, 3.0 };

            BuiltSamples built = Build(new double[3], y, z);

            Assert.Multiple(() =>
            {
                Assert.That(built.Samples.Select(s => s.GradePercent), Is.All.EqualTo(-10.0).Within(1e-9));
                Assert.That(built.AscentM, Is.EqualTo(0.0));
            });
        }

        [Test]
        public void ValuesAreRoundedToTheMillimetreAndNegativeZeroIsAvoided()
        {
            double[] x = { 0.0, 1.23456, -0.0004 };
            double[] y = { 10.0004, 10.0006, 10.0 };
            double[] z = { 0.0, 4.9996, 9.99949 };

            BuiltSamples built = Build(x, y, z, new[] { 0.0, 7.777, -0.001 });

            Assert.Multiple(() =>
            {
                Assert.That(built.Samples[1].X, Is.EqualTo(1.235));
                Assert.That(built.Samples[0].Y, Is.EqualTo(10.0));
                Assert.That(built.Samples[1].Y, Is.EqualTo(10.001));
                Assert.That(built.Samples[1].Z, Is.EqualTo(5.0));
                Assert.That(built.Samples[2].Z, Is.EqualTo(9.999));
                Assert.That(built.Samples[1].BankDeg, Is.EqualTo(7.78), "banking to 0.01 degrees");
                Assert.That(BitConverter.DoubleToInt64Bits(built.Samples[2].X), Is.EqualTo(0L), "-0.0004 rounds to +0, not -0");
                Assert.That(BitConverter.DoubleToInt64Bits(built.Samples[2].BankDeg), Is.EqualTo(0L), "-0.001 degrees rounds to +0, not -0");
            });
        }

        [Test]
        public void TheRoadPropertiesAreAppliedToEverySample()
        {
            BuiltSamples built = Build(new double[3], new double[3], new[] { 0.0, 5.0, 10.0 });

            Assert.Multiple(() =>
            {
                Assert.That(built.Samples.Select(s => s.Surface), Is.All.EqualTo(RouteSurface.Cobbles));
                Assert.That(built.Samples.Select(s => s.WidthM), Is.All.EqualTo(4.5));
                Assert.That(built.Samples.Select(s => s.LaneCount), Is.All.EqualTo(3));
                Assert.That(built.Samples.Select(s => s.BankDeg), Is.All.EqualTo(0.0), "no banking given: none");
            });
        }

        [Test]
        public void TheBuiltSamplesMakeAValidRoute()
        {
            double[] z = Enumerable.Range(0, 100).Select(i => i * 4.9).ToArray();
            double[] y = Enumerable.Range(0, 100).Select(i => 100.0 + (0.1 * i)).ToArray();

            BuiltSamples built = Build(new double[100], y, z);
            var route = new RouteTrack("built", "Built", "w", 1, RouteDirection.Forward, built.Samples, built.LengthM, built.AscentM);

            Assert.That(RouteValidator.Validate(route).Issues, Is.Empty);
        }

        [Test]
        public void BadInputIsRejected()
        {
            double[] ok = { 0.0, 5.0 };

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentException>(() => Build(new[] { 0.0 }, new[] { 0.0 }, new[] { 0.0 }), "one point");
                Assert.Throws<ArgumentException>(() => Build(ok, new[] { 0.0, 1.0, 2.0 }, ok), "unequal lengths");
                Assert.Throws<ArgumentException>(() => Build(ok, ok, ok, new[] { 0.0 }), "bank of the wrong length");
                Assert.Throws<RouteFormatException>(() => Build(ok, new[] { 0.0, double.NaN }, ok), "NaN elevation");
                Assert.Throws<RouteFormatException>(() => Build(new[] { 0.0, double.PositiveInfinity }, ok, ok), "infinite position");
                Assert.Throws<ArgumentOutOfRangeException>(() => Build(ok, ok, ok, window: 0.0), "no window");
                Assert.Throws<ArgumentOutOfRangeException>(() => Build(ok, ok, ok, limit: 0.0), "no limit");
                Assert.Throws<ArgumentNullException>(() => RouteSampleBuilder.Build(null!, ok, ok, null, RouteSurface.Asphalt, 6.0, 2));
                Assert.Throws<ArgumentNullException>(() => RouteSampleBuilder.Build(ok, null!, ok, null, RouteSurface.Asphalt, 6.0, 2));
                Assert.Throws<ArgumentNullException>(() => RouteSampleBuilder.Build(ok, ok, null!, null, RouteSurface.Asphalt, 6.0, 2));
            });
        }
    }
}
