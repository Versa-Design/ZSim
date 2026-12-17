#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Routes.Import;

namespace ZSim.Core.Tests.Routes
{
    /// <summary>The geometry and filtering that the GPX importer rests on, checked against independently computed numbers.</summary>
    [TestFixture]
    public class GeoMathAndSmoothingTests
    {
        // Reference values from an independent implementation (Python) of the haversine formula on the same 6371008.8 m sphere.
        [TestCase(0.0, 0.0, 1.0, 0.0, 111195.0802335329)]
        [TestCase(60.0, 0.0, 60.0, 1.0, 55597.01086489692)]
        [TestCase(39.4699, -0.3763, 40.4168, -3.7038, 302557.94408942835)]
        [TestCase(51.5074, -0.1278, 48.8566, 2.3522, 343556.53488088324)]
        [TestCase(0.0, 0.0, 90.0, 0.0, 10007557.221017962)]
        [TestCase(0.0, 0.0, 0.0, 180.0, 20015114.442035925)]
        public void HaversineMatchesTheReferenceValues(double lat1, double lon1, double lat2, double lon2, double expectedM)
        {
            Assert.That(GeoMath.HaversineM(lat1, lon1, lat2, lon2), Is.EqualTo(expectedM).Within(expectedM * 1e-9));
        }

        [Test]
        public void HaversineIsSymmetricAndZeroForTheSamePoint()
        {
            Assert.Multiple(() =>
            {
                Assert.That(GeoMath.HaversineM(10.0, 20.0, 10.0, 20.0), Is.EqualTo(0.0));
                Assert.That(GeoMath.HaversineM(10.0, 20.0, 11.0, 22.0), Is.EqualTo(GeoMath.HaversineM(11.0, 22.0, 10.0, 20.0)).Within(1e-9));
                Assert.That(GeoMath.HaversineM(-33.9, 151.2, 33.9, -151.2), Is.GreaterThan(0.0));
            });
        }

        [Test]
        public void ProjectionPutsEastOnXAndNorthOnZ()
        {
            GeoMath.ToLocal(45.001, 7.0, 45.0, 7.0, out double east, out double north);
            GeoMath.ToLocal(45.0, 7.001, 45.0, 7.0, out double east2, out double north2);

            Assert.Multiple(() =>
            {
                Assert.That(east, Is.EqualTo(0.0).Within(1e-9));
                Assert.That(north, Is.EqualTo(111.1950802335329).Within(1e-6), "0.001 degree of latitude");
                Assert.That(east2, Is.EqualTo(111.1950802335329 * Math.Cos(45.0 * Math.PI / 180.0)).Within(1e-6), "0.001 degree of longitude shrinks by cos(latitude)");
                Assert.That(north2, Is.EqualTo(0.0).Within(1e-9));
            });
        }

        [Test]
        public void ProjectionAndInverseProjectionRoundTrip()
        {
            double[] offsetsM = { -4000.0, -123.456, 0.0, 17.5, 3999.9 };
            foreach (double east in offsetsM)
            {
                foreach (double north in offsetsM)
                {
                    GeoMath.ToGeographic(east, north, 39.5, -0.4, out double lat, out double lon);
                    GeoMath.ToLocal(lat, lon, 39.5, -0.4, out double east2, out double north2);

                    Assert.That(east2, Is.EqualTo(east).Within(1e-6), "east " + east + ", north " + north);
                    Assert.That(north2, Is.EqualTo(north).Within(1e-6), "east " + east + ", north " + north);
                }
            }
        }

        [Test]
        public void TheFlatProjectionAgreesWithTheHaversineDistanceWithinTenthOfAPercentOverFiveKilometres()
        {
            var random = new Random(7);
            for (int i = 0; i < 200; i++)
            {
                double lat1 = 39.5 + ((random.NextDouble() - 0.5) * 0.09);
                double lon1 = -0.4 + ((random.NextDouble() - 0.5) * 0.11);
                double lat2 = 39.5 + ((random.NextDouble() - 0.5) * 0.09);
                double lon2 = -0.4 + ((random.NextDouble() - 0.5) * 0.11);
                GeoMath.ToLocal(lat1, lon1, 39.5, -0.4, out double x1, out double z1);
                GeoMath.ToLocal(lat2, lon2, 39.5, -0.4, out double x2, out double z2);
                double flat = Math.Sqrt(((x2 - x1) * (x2 - x1)) + ((z2 - z1) * (z2 - z1)));
                double great = GeoMath.HaversineM(lat1, lon1, lat2, lon2);

                Assert.That(flat, Is.EqualTo(great).Within((great * 1e-3) + 0.01), "pair " + i);
            }
        }

        // ---- Savitzky-Golay -------------------------------------------------------------------------------------------

        [Test]
        public void AConstantSignalIsUnchanged()
        {
            double[] smoothed = SavitzkyGolay.Smooth(Enumerable.Repeat(42.5, 30).ToArray());

            Assert.That(smoothed, Is.All.EqualTo(42.5).Within(1e-12));
        }

        [Test]
        public void ALinearSignalIsUnchangedEvenAtTheEnds()
        {
            double[] line = Enumerable.Range(0, 40).Select(i => 100.0 + (0.37 * i)).ToArray();

            double[] smoothed = SavitzkyGolay.Smooth(line);

            for (int i = 0; i < line.Length; i++)
            {
                Assert.That(smoothed[i], Is.EqualTo(line[i]).Within(1e-9), "index " + i);
            }
        }

        [Test]
        public void AQuadraticSignalIsUnchangedInTheInterior()
        {
            double[] parabola = Enumerable.Range(0, 60).Select(i => 5.0 + (0.2 * i) + (0.03 * i * i)).ToArray();

            double[] smoothed = SavitzkyGolay.Smooth(parabola);

            for (int i = 5; i < parabola.Length - 5; i++)
            {
                Assert.That(smoothed[i], Is.EqualTo(parabola[i]).Within(1e-9), "index " + i);
            }
        }

        [Test]
        public void TheEndValuesAreAlwaysKept()
        {
            var random = new Random(3);
            double[] data = Enumerable.Range(0, 50).Select(_ => random.NextDouble() * 100.0).ToArray();

            double[] smoothed = SavitzkyGolay.Smooth(data);

            Assert.Multiple(() =>
            {
                Assert.That(smoothed[0], Is.EqualTo(data[0]).Within(1e-9));
                Assert.That(smoothed[data.Length - 1], Is.EqualTo(data[data.Length - 1]).Within(1e-9));
            });
        }

        [Test]
        public void NoiseIsReducedAndTheSlopeIsKept()
        {
            var random = new Random(11);
            double[] clean = Enumerable.Range(0, 400).Select(i => 50.0 + (0.06 * i)).ToArray();
            double[] noisy = clean.Select(v => v + ((random.NextDouble() - 0.5) * 3.0)).ToArray();

            double[] smoothed = SavitzkyGolay.Smooth(noisy);

            double noiseBefore = Math.Sqrt(noisy.Select((v, i) => (v - clean[i]) * (v - clean[i])).Average());
            double noiseAfter = Math.Sqrt(smoothed.Select((v, i) => (v - clean[i]) * (v - clean[i])).Average());
            Assert.Multiple(() =>
            {
                Assert.That(noiseAfter, Is.LessThan(noiseBefore * 0.6), "white noise power drops to the filter's noise gain, 0.2075, so its amplitude to about 0.46");
                Assert.That(smoothed[300] - smoothed[100], Is.EqualTo(clean[300] - clean[100]).Within(0.5), "the 200 sample rise survives");
            });
        }

        [Test]
        public void ASingleSpikeIsFlattenedByTheCentreWeight()
        {
            double[] data = new double[41];
            data[20] = 10.0;

            double[] smoothed = SavitzkyGolay.Smooth(data);

            Assert.That(smoothed[20], Is.EqualTo(10.0 * 89.0 / 429.0).Within(1e-12), "centre weight 89/429");
            Assert.That(smoothed.Max(), Is.EqualTo(smoothed[20]));
        }

        [Test]
        public void TheTotalClimbOfAMonotonicProfileIsPreserved()
        {
            double[] climb = Enumerable.Range(0, 200).Select(i => 300.0 + (i * 0.4) + (3.0 * Math.Sin(i / 20.0) * Math.Sin(i / 20.0))).ToArray();
            for (int i = 1; i < climb.Length; i++)
            {
                Assert.That(climb[i], Is.GreaterThanOrEqualTo(climb[i - 1]), "test data must be monotonic");
            }

            double[] smoothed = SavitzkyGolay.Smooth(climb);

            Assert.That(smoothed[smoothed.Length - 1] - smoothed[0], Is.EqualTo(climb[climb.Length - 1] - climb[0]).Within(1e-9));
        }

        [Test]
        public void ShortInputsAreReturnedAsACopy()
        {
            double[] data = { 1.0, 5.0, 2.0, 8.0 };

            double[] smoothed = SavitzkyGolay.Smooth(data);

            Assert.Multiple(() =>
            {
                Assert.That(smoothed, Is.EqualTo(data));
                Assert.That(smoothed, Is.Not.SameAs(data));
                Assert.That(SavitzkyGolay.Smooth(Array.Empty<double>()), Is.Empty);
                Assert.That(SavitzkyGolay.WindowSize, Is.EqualTo(11));
                Assert.Throws<ArgumentNullException>(() => SavitzkyGolay.Smooth(null!));
            });
        }
    }
}
