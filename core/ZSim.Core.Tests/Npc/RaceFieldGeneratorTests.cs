#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Npc;

namespace ZSim.Core.Tests.Npc
{
    [TestFixture]
    public class RaceFieldGeneratorTests
    {
        [TestCase(RaceCategory.A)]
        [TestCase(RaceCategory.B)]
        [TestCase(RaceCategory.C)]
        [TestCase(RaceCategory.D)]
        [TestCase(RaceCategory.E)]
        public void EveryRiderIsInsideItsCategoryBand(RaceCategory category)
        {
            const double reference = 3.0;
            RaceCategoryBand band = RaceFieldGenerator.BandFor(category);
            IReadOnlyList<NpcPersonality> field = RaceFieldGenerator.Generate(new RaceFieldOptions { Category = category, ReferenceFtpWkg = reference, RiderCount = 60, Seed = 11 });
            double[] factors = field.Select(p => p.FtpWkg / reference).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(field.Count, Is.EqualTo(60));
                Assert.That(factors.Min(), Is.GreaterThanOrEqualTo(band.MinFactor - 1e-12));
                Assert.That(factors.Max(), Is.LessThanOrEqualTo(band.MaxFactor + 1e-12));
                Assert.That(factors.Average(), Is.EqualTo(band.CentreFactor).Within(0.03), "centred on the band");
                Assert.That(factors.Max() - factors.Min(), Is.GreaterThan(0.4 * (band.MaxFactor - band.MinFactor)), "spread across the band");
                Assert.That(field.All(p => p.Role == NpcRole.Racer), Is.True);
                Assert.That(field.All(p => p.WeightKg >= 50.0 && p.WeightKg <= 95.0), Is.True);
                Assert.That(field.All(p => p.WPrimeKj >= 9.0 && p.WPrimeKj <= 30.0), Is.True);
                Assert.That(field.All(p => NpcNames.Countries.Contains(p.Country) && NpcNames.Kits.Contains(p.Kit)), Is.True);
                Assert.That(field.Select(p => p.Id).Distinct().Count(), Is.EqualTo(60));
                Assert.That(field.Select(p => p.Name).Distinct().Count(), Is.EqualTo(60));
            });
        }

        [Test]
        public void CategoriesAreOrderedFromHardToEasy()
        {
            double[] centres = Enum.GetValues(typeof(RaceCategory)).Cast<RaceCategory>().Select(c => RaceFieldGenerator.BandFor(c).CentreFactor).ToArray();

            Assert.That(centres, Is.Ordered.Descending);
            Assert.That(RaceFieldGenerator.BandFor(RaceCategory.C).Contains(1.0), Is.True, "C is a field around the player's level");
        }

        [Test]
        public void TheFieldScalesWithTheReferenceFtp()
        {
            IReadOnlyList<NpcPersonality> base2 = RaceFieldGenerator.Generate(new RaceFieldOptions { ReferenceFtpWkg = 2.0, RiderCount = 25, Seed = 5 });
            IReadOnlyList<NpcPersonality> base4 = RaceFieldGenerator.Generate(new RaceFieldOptions { ReferenceFtpWkg = 4.0, RiderCount = 25, Seed = 5 });

            for (int i = 0; i < 25; i++)
            {
                Assert.That(base4[i].FtpWkg, Is.EqualTo(2.0 * base2[i].FtpWkg).Within(1e-12));
                Assert.That(base4[i].Name, Is.EqualTo(base2[i].Name));
            }
        }

        [Test]
        public void TheSameSeedGivesTheSameField()
        {
            var options = new RaceFieldOptions { Category = RaceCategory.A, RiderCount = 40, Seed = 99 };
            IReadOnlyList<NpcPersonality> a = RaceFieldGenerator.Generate(options);
            IReadOnlyList<NpcPersonality> b = RaceFieldGenerator.Generate(options);
            IReadOnlyList<NpcPersonality> c = RaceFieldGenerator.Generate(new RaceFieldOptions { Category = RaceCategory.A, RiderCount = 40, Seed = 100 });

            Assert.That(NpcPersonalityCsv.Format(b), Is.EqualTo(NpcPersonalityCsv.Format(a)));
            Assert.That(NpcPersonalityCsv.Format(c), Is.Not.EqualTo(NpcPersonalityCsv.Format(a)));
            Assert.That(a.Select(p => p.Id).First(), Is.EqualTo("racer_01"));
        }

        [Test]
        public void FieldSizeAndReferenceAreBounded()
        {
            Assert.Multiple(() =>
            {
                Assert.That(RaceFieldGenerator.Generate(new RaceFieldOptions { RiderCount = 20 }).Count, Is.EqualTo(20));
                Assert.That(RaceFieldGenerator.Generate(new RaceFieldOptions { RiderCount = 60 }).Count, Is.EqualTo(60));
                Assert.Throws<ArgumentOutOfRangeException>(() => RaceFieldGenerator.Generate(new RaceFieldOptions { RiderCount = 19 }));
                Assert.Throws<ArgumentOutOfRangeException>(() => RaceFieldGenerator.Generate(new RaceFieldOptions { RiderCount = 61 }));
                Assert.Throws<ArgumentOutOfRangeException>(() => RaceFieldGenerator.Generate(new RaceFieldOptions { ReferenceFtpWkg = 0.5 }));
                Assert.Throws<ArgumentException>(() => RaceFieldGenerator.Generate(new RaceFieldOptions { IdPrefix = "a,b" }));
            });
        }
    }
}
