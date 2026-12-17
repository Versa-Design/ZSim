#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Gears;

namespace ZSim.Core.Tests.Gears
{
    [TestFixture]
    public class GearTableTests
    {
        private static readonly int[] TwentySprockets = { 85, 73, 61, 52, 44, 38, 33, 29, 26, 23, 21, 19, 17, 15, 14, 13, 12, 11, 10, 9 };

        private static readonly float[] ZBike20Ratios =
        {
            1.0f, 1.2f, 1.4f, 1.5f, 1.7f, 1.9f, 2.2f, 2.4f, 2.7f, 3.0f, 3.3f, 3.7f, 4.0f, 4.4f, 4.8f,
        };

        // ---------------------------------------------------------------- a one-chainring cassette and the fixed table of the ZBike 2.0

        [Test]
        public void OneChainringGivesOneGearPerSprocketFromTheLargest()
        {
            GearTable table = TestGears.Infinity1x20;

            Assert.Multiple(() =>
            {
                Assert.That(table.Count, Is.EqualTo(20));
                Assert.That(table.ChainringCount, Is.EqualTo(1));
                Assert.That(table.SprocketCount, Is.EqualTo(20));
                for (int k = 1; k <= 20; k++)
                {
                    GearTableEntry gear = table.GetGear(k);
                    Assert.That(gear.Index, Is.EqualTo(k));
                    Assert.That(gear.Chainring, Is.EqualTo(1), "gear " + k + " chainring");
                    Assert.That(gear.Sprocket, Is.EqualTo(k), "gear " + k + " sprocket");
                    Assert.That(gear.Ratio, Is.EqualTo((double)(52 / (float)TwentySprockets[k - 1])), "gear " + k + " ratio");
                    Assert.That(table.GetRatio(k), Is.EqualTo(gear.Ratio));
                }
            });
        }

        [Test]
        public void TheRatiosOfTheOneByTwentyCassetteToTwoDecimals()
        {
            double[] twoDecimals = { 0.61, 0.71, 0.85, 1.00, 1.18, 1.37, 1.58, 1.79, 2.00, 2.26, 2.48, 2.74, 3.06, 3.47, 3.71, 4.00, 4.33, 4.73, 5.20, 5.78 };

            Assert.That(TestGears.Infinity1x20.Gears.Select(g => g.Ratio), Is.EqualTo(twoDecimals).Within(0.005));
        }

        [Test]
        public void TheZBike20IsTheFixedTableOfFifteenRatios()
        {
            GearTable table = GearTable.ZBike20;

            Assert.Multiple(() =>
            {
                Assert.That(table.Count, Is.EqualTo(15));
                Assert.That(table.ChainringCount, Is.EqualTo(1), "one virtual chainring");
                Assert.That(table.SprocketCount, Is.EqualTo(15), "the gear number as the sprocket");
                for (int k = 1; k <= 15; k++)
                {
                    Assert.That(table.GetGear(k).Ratio, Is.EqualTo((double)ZBike20Ratios[k - 1]), "gear " + k);
                    Assert.That(table.GetGear(k).Chainring, Is.EqualTo(1));
                    Assert.That(table.GetGear(k).Sprocket, Is.EqualTo(k));
                }
            });
        }

        [Test]
        public void TheZBike20RatiosReadAsTheValuesOfTheFirmware()
        {
            double[] firmware = { 1.0, 1.2, 1.4, 1.5, 1.7, 1.9, 2.2, 2.4, 2.7, 3.0, 3.3, 3.7, 4.0, 4.4, 4.8 };

            Assert.That(GearTable.ZBike20.Gears.Select(g => g.Ratio), Is.EqualTo(firmware).Within(1e-6));
        }

        [Test]
        public void BothFixedTablesAscend()
        {
            Assert.Multiple(() =>
            {
                AssertAscending(TestGears.Infinity1x20);
                AssertAscending(GearTable.ZBike20);
            });
        }

        [Test]
        public void TheGearsListMirrorsGetGear()
        {
            GearTable table = TestGears.Infinity1x20;

            Assert.Multiple(() =>
            {
                Assert.That(table.Gears, Has.Count.EqualTo(table.Count));
                for (int k = 1; k <= table.Count; k++)
                {
                    Assert.That(table.Gears[k - 1].Index, Is.EqualTo(k));
                    Assert.That(table.Gears[k - 1].Ratio, Is.EqualTo(table.GetGear(k).Ratio));
                }
            });
        }

        [Test]
        public void GetGearRefusesNumbersOutsideTheTable()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => TestGears.Infinity1x20.GetGear(0), "gear numbers are 1-based");
                Assert.Throws<ArgumentOutOfRangeException>(() => TestGears.Infinity1x20.GetGear(21));
                Assert.Throws<ArgumentOutOfRangeException>(() => GearTable.ZBike20.GetGear(16));
                Assert.Throws<ArgumentOutOfRangeException>(() => GearTable.ZBike20.GetRatio(-1));
            });
        }

        // ---------------------------------------------------------------- building from cogs

        [Test]
        public void EveryRatioIsTheToothCountsDividedInSinglePrecision()
        {
            int[] cogs = { 34, 52, 34, 30, 27, 24, 21, 19, 17, 15, 14, 13, 12, 11 };
            GearTable table = TestGears.Table(Cogs(cogs));
            int[] sprockets = cogs.Skip(2).ToArray();

            Assert.Multiple(() =>
            {
                foreach (GearTableEntry gear in table.Gears)
                {
                    int ring = cogs[gear.Chainring - 1];
                    int sprocket = sprockets[gear.Sprocket - 1];
                    Assert.That(gear.Ratio, Is.EqualTo((double)(ring / (float)sprocket)), gear.ToString());
                }
            });
        }

        [Test]
        public void TwoChainringsMakeEveryCombinationOnceSortedAscending()
        {
            int[] cogs = { 34, 52, 34, 30, 27, 24, 21, 19, 17, 15, 14, 13, 12, 11 };

            bool ok = GearTable.TryCreate(Cogs(cogs), out GearTable? table);

            Assert.That(ok, Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(table!.Count, Is.EqualTo(24));
                Assert.That(table.ChainringCount, Is.EqualTo(2));
                Assert.That(table.SprocketCount, Is.EqualTo(12));
                AssertAscending(table);
                AssertEveryPairOnce(table, 2, 12);
                Assert.That(table.GetGear(1).Chainring, Is.EqualTo(1), "34/34 = 1.0 is the easiest");
                Assert.That(table.GetGear(1).Sprocket, Is.EqualTo(1));
                Assert.That(table.GetRatio(1), Is.EqualTo(1.0));
                Assert.That(table.GetGear(24).Chainring, Is.EqualTo(2), "52/11 = 4.73 is the hardest");
                Assert.That(table.GetGear(24).Sprocket, Is.EqualTo(12));
                Assert.That(table.GetRatio(24), Is.EqualTo((double)(52 / 11f)));
            });
        }

        [Test]
        public void TheOrderIsTheRatioLadderNotChainringThenSprocket()
        {
            // Gear 5 of the 34/52 table is chainring 2 sprocket 1: 52/34 = 1.53 lies between 34/24 = 1.42 (gear 4) and 34/21 = 1.62 (gear 6).
            GearTable table = TestGears.Table(Cogs(34, 52, 34, 30, 27, 24, 21, 19, 17, 15, 14, 13, 12, 11));

            Assert.That(Order(table).Take(8), Is.EqualTo(new[] { "1.1", "1.2", "1.3", "1.4", "2.1", "1.5", "2.2", "1.6" }));
        }

        [Test]
        public void GearPositionAndChainringSprocketPairMapBothWays()
        {
            GearTable table = TestGears.Table(Cogs(34, 52, 34, 30, 27, 24, 21, 19, 17, 15, 14, 13, 12, 11));

            Assert.Multiple(() =>
            {
                foreach (GearTableEntry gear in table.Gears)
                {
                    Assert.That(table.TryGetGearIndex(gear.Chainring, gear.Sprocket, out int index), Is.True, gear.ToString());
                    Assert.That(index, Is.EqualTo(gear.Index), gear.ToString());
                }

                Assert.That(table.TryGetGearIndex(1, 1, out int first), Is.True);
                Assert.That(first, Is.EqualTo(1));
                Assert.That(table.TryGetGearIndex(2, 12, out int last), Is.True);
                Assert.That(last, Is.EqualTo(24));
            });
        }

        [TestCase(0, 1)]
        [TestCase(1, 0)]
        [TestCase(3, 1)]
        [TestCase(1, 13)]
        [TestCase(2, 13)]
        [TestCase(-1, -1)]
        public void APairTheTableDoesNotHaveIsNotFound(int chainring, int sprocket)
        {
            GearTable table = TestGears.Table(Cogs(34, 52, 34, 30, 27, 24, 21, 19, 17, 15, 14, 13, 12, 11));

            Assert.That(table.TryGetGearIndex(chainring, sprocket, out int index), Is.False);
            Assert.That(index, Is.EqualTo(0));
        }

        [Test]
        public void TheDefaultTableMapsRingOneSprocketNToGearN()
        {
            for (int n = 1; n <= 20; n++)
            {
                Assert.That(TestGears.Infinity1x20.TryGetGearIndex(1, n, out int index), Is.True);
                Assert.That(index, Is.EqualTo(n));
            }

            Assert.That(TestGears.Infinity1x20.TryGetGearIndex(2, 1, out _), Is.False);
            Assert.That(TestGears.Infinity1x20.TryGetGearIndex(1, 21, out _), Is.False);
        }

        [Test]
        public void CogsWithoutAChainringOrWithoutASprocketGiveNoTable()
        {
            Assert.Multiple(() =>
            {
                Assert.That(GearTable.TryCreate(new byte[26], out GearTable? none), Is.False, "all zero");
                Assert.That(none, Is.Null);
                Assert.That(GearTable.TryCreate(ReadOnlySpan<byte>.Empty, out _), Is.False, "empty");
                Assert.That(GearTable.TryCreate(Cogs(50), out _), Is.False, "a chainring and no sprocket");
                Assert.That(GearTable.TryCreate(Cogs(0, 0, 28, 25, 23), out _), Is.False, "sprockets and no chainring");
            });
        }

        [Test]
        public void TheTableIsWhatTheBikeSaysItHasWithoutJudgingIt()
        {
            // Which cassettes a bike accepts is the bike's business. The app shows what it is told: eight sprockets here.
            bool ok = GearTable.TryCreate(Cogs(50, 0, 28, 25, 23, 21, 19, 17, 15, 14), out GearTable? table);

            Assert.That(ok, Is.True);
            Assert.That(table!.Count, Is.EqualTo(8));
            Assert.That(table.ChainringCount, Is.EqualTo(1));
        }

        [Test]
        public void EveryCassetteGivesItsOwnTable()
        {
            GearTable table = TestGears.Table(Cogs(50, 0, 28, 25, 23, 21, 19, 17, 15, 14, 13, 12, 11));

            Assert.Multiple(() =>
            {
                Assert.That(table, Is.Not.SameAs(TestGears.Infinity1x20));
                Assert.That(table.Count, Is.EqualTo(11));
                Assert.That(table.GetRatio(1), Is.EqualTo((double)(50 / 28f)));
                Assert.That(table.GetRatio(11), Is.EqualTo((double)(50 / 11f)));
            });
        }

        // ---------------------------------------------------------------- equal ratios: the smaller chainring first

        [Test]
        public void EqualRatiosKeepTheSmallerChainringFirst()
        {
            // 34/17 and 50/25 are both 2.0: chainring 1 sprocket 6 comes before chainring 2 sprocket 2.
            GearTable table = TestGears.Table(Cogs(34, 50, 28, 25, 23, 21, 19, 17, 15, 14, 13, 12, 11));

            Assert.Multiple(() =>
            {
                Assert.That(
                    string.Join(" ", Order(table)),
                    Is.EqualTo("1.1 1.2 1.3 1.4 2.1 1.5 1.6 2.2 2.3 1.7 2.4 1.8 1.9 2.5 1.10 2.6 1.11 2.7 2.8 2.9 2.10 2.11"));
                Assert.That(table.GetRatio(7), Is.EqualTo(2.0));
                Assert.That(table.GetRatio(8), Is.EqualTo(2.0));
                Assert.That(table.TryGetGearIndex(1, 6, out int thirtyFourOverSeventeen), Is.True);
                Assert.That(thirtyFourOverSeventeen, Is.EqualTo(7));
                Assert.That(table.TryGetGearIndex(2, 2, out int fiftyOverTwentyFive), Is.True);
                Assert.That(fiftyOverTwentyFive, Is.EqualTo(8));
            });
        }

        [Test]
        public void ManyEqualRatiosAreOrderedTheSameWay()
        {
            // 36/48 with sprockets in the ratio 3:4 (12/16, 15/20, 18/24, 21/28, 24/32): six pairs of equal ratios.
            GearTable table = TestGears.Table(Cogs(36, 48, 32, 28, 24, 21, 20, 18, 16, 15, 12, 11, 10, 9));

            Assert.That(
                string.Join(" ", Order(table)),
                Is.EqualTo("1.1 1.2 1.3 2.1 1.4 2.2 1.5 1.6 2.3 1.7 2.4 1.8 2.5 2.6 1.9 2.7 2.8 1.10 1.11 1.12 2.9 2.10 2.11 2.12"));
        }

        [Test]
        public void EveryTableIsSortedAndMadeOfEveryPairWhateverTheCogs()
        {
            var random = new Random(20261015);
            int built = 0;
            for (int attempt = 0; attempt < 400; attempt++)
            {
                bool two = random.Next(2) == 0;
                int ring1 = random.Next(24, 60);
                var cogs = new List<int> { ring1, two ? ring1 + random.Next(1, 25) : 0 };
                int count = random.Next(9, two ? 13 : 25);
                cogs.AddRange(Enumerable.Range(9, 60).OrderBy(_ => random.Next()).Take(count).OrderByDescending(t => t));

                if (!GearTable.TryCreate(Cogs(cogs.ToArray()), out GearTable? table))
                {
                    continue;
                }

                built++;
                Assert.That(table!.Count, Is.EqualTo((two ? 2 : 1) * count));
                AssertAscending(table);
                AssertEveryPairOnce(table, two ? 2 : 1, count);
            }

            Assert.That(built, Is.GreaterThan(200), "the generator should produce mostly valid configurations");
        }

        [Test]
        public void ToStringSummarisesTheTable()
        {
            Assert.That(TestGears.Infinity1x20.ToString(), Is.EqualTo("20 gears (1 x 20), ratio 0.61 to 5.78"));
        }

        // ---------------------------------------------------------------- helpers

        private static byte[] Cogs(params int[] teeth)
        {
            byte[] cogs = new byte[GearTable.CogsLength];
            for (int i = 0; i < teeth.Length; i++)
            {
                cogs[i] = (byte)teeth[i];
            }

            return cogs;
        }

        private static IEnumerable<string> Order(GearTable table)
        {
            return table.Gears.Select(g => g.Chainring + "." + g.Sprocket);
        }

        private static void AssertAscending(GearTable table)
        {
            for (int k = 2; k <= table.Count; k++)
            {
                Assert.That(table.GetRatio(k), Is.GreaterThanOrEqualTo(table.GetRatio(k - 1)), "gear " + k);
            }
        }

        private static void AssertEveryPairOnce(GearTable table, int chainrings, int sprockets)
        {
            var pairs = table.Gears.Select(g => (g.Chainring, g.Sprocket)).ToList();

            Assert.That(pairs, Is.Unique);
            for (int ring = 1; ring <= chainrings; ring++)
            {
                for (int sprocket = 1; sprocket <= sprockets; sprocket++)
                {
                    Assert.That(pairs, Does.Contain((ring, sprocket)), ring + "." + sprocket);
                }
            }
        }
    }
}
