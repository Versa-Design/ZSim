#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Npc;

namespace ZSim.Core.Tests.Npc
{
    [TestFixture]
    public class NpcPersonalityTests
    {
        [Test]
        public void TheAppendixCExampleBuildsWithItsDerivedPhysiology()
        {
            NpcPersonality carmen = NpcCatalog.PacerFor(2.5);

            Assert.Multiple(() =>
            {
                Assert.That(carmen.Id, Is.EqualTo("pacer_carmen"));
                Assert.That(carmen.Name, Is.EqualTo("Carmen V."));
                Assert.That(carmen.Country, Is.EqualTo("ES"));
                Assert.That(carmen.Kit, Is.EqualTo("zycle_red"));
                Assert.That(carmen.BikeType, Is.EqualTo(NpcBikeType.Road));
                Assert.That(carmen.FtpW, Is.EqualTo(3.2 * 58.0).Within(1e-9));
                Assert.That(carmen.CriticalPowerW, Is.EqualTo(carmen.FtpW));
                Assert.That(carmen.WPrimeJ, Is.EqualTo(18000.0));
                Assert.That(carmen.TargetPowerW, Is.EqualTo(145.0).Within(1e-9));
                Assert.That(carmen.PeakPowerW, Is.EqualTo(carmen.FtpW * (3.0 + (1.5 * 0.2))).Within(1e-9));
                Assert.That(carmen.RubberBand, Is.EqualTo(NpcRubberBand.WithMaxGap(40.0)));
                Assert.That(carmen.Traits, Is.EqualTo(new NpcTraits(0.9, 0.2, 0.7, 0.8, 0.2, 0.8, 0.6)));
            });
        }

        [Test]
        public void InvalidPhysiologyAndTraitsAreRefused()
        {
            NpcTraits traits = NpcTraits.Neutral;
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => new NpcTraits(1.1, 0, 0, 0, 0, 0, 0));
                Assert.Throws<ArgumentOutOfRangeException>(() => new NpcTraits(0, 0, 0, 0, 0, 0, double.NaN));
                Assert.Throws<ArgumentOutOfRangeException>(() => new NpcPersonality("x", "X", "ES", "k", NpcBikeType.Road, 0.0, 70, 175, 20, traits, NpcRole.Racer));
                Assert.Throws<ArgumentOutOfRangeException>(() => new NpcPersonality("x", "X", "ES", "k", NpcBikeType.Road, 3.0, 300, 175, 20, traits, NpcRole.Racer));
                Assert.Throws<ArgumentOutOfRangeException>(() => new NpcPersonality("x", "X", "ES", "k", NpcBikeType.Road, 3.0, 70, 175, 0, traits, NpcRole.Racer));
                Assert.Throws<ArgumentOutOfRangeException>(() => new NpcPersonality("x", "X", "ES", "k", NpcBikeType.Road, 3.0, 70, 175, 20, traits, NpcRole.Pacer), "a pacer needs a target");
                Assert.Throws<ArgumentException>(() => new NpcPersonality(" ", "X", "ES", "k", NpcBikeType.Road, 3.0, 70, 175, 20, traits, NpcRole.Racer));
                Assert.Throws<ArgumentOutOfRangeException>(() => new NpcRubberBand(true, 0.0));
                Assert.That(NpcRubberBand.Disabled.Enabled, Is.False);
            });
        }

        [Test]
        public void TheSixPacersCoverOneAndAHalfToFourWattsPerKilogram()
        {
            IReadOnlyList<NpcPersonality> pacers = NpcCatalog.Pacers;

            Assert.Multiple(() =>
            {
                Assert.That(pacers.Select(p => p.TargetWkg), Is.EqualTo(new[] { 1.5, 2.0, 2.5, 3.0, 3.5, 4.0 }));
                Assert.That(pacers.All(p => p.Role == NpcRole.Pacer), Is.True);
                Assert.That(pacers.All(p => p.RubberBand.Enabled), Is.True);
                Assert.That(pacers.All(p => p.TargetWkg <= 0.8 * p.FtpWkg + 1e-9 && p.TargetWkg >= 0.7 * p.FtpWkg), Is.True, "targets at 70-80 % of FTP");
                Assert.That(pacers.Select(p => p.Id).Distinct().Count(), Is.EqualTo(6));
                Assert.That(pacers.Select(p => p.Name).Distinct().Count(), Is.EqualTo(6));
                Assert.That(pacers.Select(p => p.Kit).Distinct().Count(), Is.EqualTo(6));
                Assert.That(NpcCatalog.PacerFor(3.8).TargetWkg, Is.EqualTo(4.0));
                Assert.That(NpcCatalog.PacerFor(0.0).TargetWkg, Is.EqualTo(1.5));
            });
        }

        [Test]
        public void TheTestdataFileLoadsAndHoldsTheCatalogPacers()
        {
            IReadOnlyList<NpcPersonality> loaded = NpcPersonalityCsv.Load(TestDataFiles.Find("testdata/npc/personalities.csv"));

            Assert.That(loaded.Count, Is.EqualTo(15));
            Assert.That(loaded.Select(p => p.Role).Distinct(), Is.EquivalentTo(new[] { NpcRole.Pacer, NpcRole.Companion, NpcRole.Racer, NpcRole.Traffic }));
            Assert.That(loaded.Single(p => p.Id == "traffic_reto").BikeType, Is.EqualTo(NpcBikeType.TimeTrial));
            Assert.That(loaded.Single(p => p.Id == "companion_tom").RubberBand.Enabled, Is.False);
            foreach (NpcPersonality pacer in NpcCatalog.Pacers)
            {
                AssertSame(loaded.Single(p => p.Id == pacer.Id), pacer);
            }
        }

        [Test]
        public void FormatThenParseIsLossless()
        {
            IReadOnlyList<NpcPersonality> loaded = NpcPersonalityCsv.Load(TestDataFiles.Find("testdata/npc/personalities.csv"));
            IReadOnlyList<NpcPersonality> again = NpcPersonalityCsv.Parse(NpcPersonalityCsv.Format(loaded));

            Assert.That(again.Count, Is.EqualTo(loaded.Count));
            for (int i = 0; i < loaded.Count; i++)
            {
                AssertSame(again[i], loaded[i]);
            }
        }

        [Test]
        public void ColumnsMayComeInAnyOrderAndOptionalOnesMayBeMissing()
        {
            const string text =
                "# reordered, no targetWkg / rubberBandMaxGapM columns\n" +
                "\n" +
                "role,id,name,country,kit,bikeType,ftpWkg,weightKg,heightCm,wPrimeKj,steadiness,aggression,draftSeeking,climber,sprinter,sociability,fatigueResistance\n" +
                "RACER,r1,Ana B.,ES,zycle_red,Aero,3.5,60,168,18,0.5,0.6,0.9,0.7,0.3,0.4,0.6\n";

            NpcPersonality rider = NpcPersonalityCsv.Parse(text).Single();

            Assert.That(rider.Role, Is.EqualTo(NpcRole.Racer));
            Assert.That(rider.BikeType, Is.EqualTo(NpcBikeType.Aero));
            Assert.That(rider.TargetWkg, Is.EqualTo(0.0));
            Assert.That(rider.RubberBand.Enabled, Is.False);
        }

        [Test]
        public void ErrorsNameTheLineAndTheProblem()
        {
            const string header = "id,name,country,kit,bikeType,role,ftpWkg,weightKg,heightCm,wPrimeKj,steadiness,aggression,draftSeeking,climber,sprinter,sociability,fatigueResistance\n";
            const string good = "r1,Ana B.,ES,zycle_red,road,racer,3.5,60,168,18,0.5,0.6,0.9,0.7,0.3,0.4,0.6\n";

            Assert.Multiple(() =>
            {
                Assert.That(Assert.Throws<FormatException>(() => NpcPersonalityCsv.Parse("id,name\n"))!.Message, Does.Contain("country"));
                Assert.That(Assert.Throws<FormatException>(() => NpcPersonalityCsv.Parse(header + good.Replace("3.5", "fast")))!.Message, Does.Contain("line 2"));
                Assert.That(Assert.Throws<FormatException>(() => NpcPersonalityCsv.Parse(header + good.Replace("racer", "boss")))!.Message, Does.Contain("role"));
                Assert.That(Assert.Throws<FormatException>(() => NpcPersonalityCsv.Parse(header + good.Replace("road", "unicycle")))!.Message, Does.Contain("bike type"));
                Assert.That(Assert.Throws<FormatException>(() => NpcPersonalityCsv.Parse(header + good + good))!.Message, Does.Contain("line 3").And.Contain("duplicate"));
                Assert.That(Assert.Throws<FormatException>(() => NpcPersonalityCsv.Parse(header + good.Replace(",0.6\n", ",1.6\n")))!.Message, Does.Contain("line 2"));
                Assert.That(Assert.Throws<FormatException>(() => NpcPersonalityCsv.Parse(header + "r1,Ana B.\n"))!.Message, Does.Contain("missing field"));
                Assert.Throws<FormatException>(() => NpcPersonalityCsv.Parse("# only a comment\n"));
            });
        }

        private static void AssertSame(NpcPersonality actual, NpcPersonality expected)
        {
            Assert.Multiple(() =>
            {
                Assert.That(actual.Id, Is.EqualTo(expected.Id));
                Assert.That(actual.Name, Is.EqualTo(expected.Name));
                Assert.That(actual.Country, Is.EqualTo(expected.Country));
                Assert.That(actual.Kit, Is.EqualTo(expected.Kit));
                Assert.That(actual.BikeType, Is.EqualTo(expected.BikeType));
                Assert.That(actual.Role, Is.EqualTo(expected.Role));
                Assert.That(actual.FtpWkg, Is.EqualTo(expected.FtpWkg));
                Assert.That(actual.WeightKg, Is.EqualTo(expected.WeightKg));
                Assert.That(actual.HeightCm, Is.EqualTo(expected.HeightCm));
                Assert.That(actual.WPrimeKj, Is.EqualTo(expected.WPrimeKj));
                Assert.That(actual.Traits, Is.EqualTo(expected.Traits));
                Assert.That(actual.TargetWkg, Is.EqualTo(expected.TargetWkg));
                Assert.That(actual.RubberBand, Is.EqualTo(expected.RubberBand));
            });
        }
    }
}
