#nullable enable
using System;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Gears;
using ZSim.Core.Protocol.Btp;
using ZSim.Core.Tests.Protocol;

namespace ZSim.Core.Tests.Gears
{
    /// <summary>
    /// The ratio-to-gear snap the firmware applies to a ratio written through BTP page 0x37, and
    /// the choice of a ratio octet that
    /// reaches a wanted gear.
    /// </summary>
    [TestFixture]
    public class GearSnapTests
    {
        // ---------------------------------------------------------------- the snap rule: first gear with ratio >= request - 0.01

        [TestCase(0.01, 1)]
        [TestCase(0.50, 1)]
        [TestCase(0.60, 1)]
        [TestCase(0.61, 1)]
        [TestCase(0.63, 2)]
        [TestCase(0.71, 2)]
        [TestCase(0.725, 3)]
        [TestCase(1.00, 4)]
        [TestCase(1.37, 6)]
        [TestCase(1.38, 7)]
        [TestCase(1.58, 7)]
        [TestCase(1.59, 8)]
        [TestCase(5.78, 20)]
        public void TheSnapTakesTheFirstGearAtLeastTheRequestMinusOneHundredth(double requested, int expected)
        {
            Assert.That(TestGears.Infinity1x20.SnapToGear(requested), Is.EqualTo(expected));
        }

        [Test]
        public void ARequestEqualToAGearsRatioSelectsThatGear()
        {
            GearTable table = TestGears.Infinity1x20;

            for (int k = 1; k <= table.Count; k++)
            {
                Assert.That(table.SnapToGear(table.GetRatio(k)), Is.EqualTo(k), "gear " + k);
            }
        }

        [Test]
        public void TheToleranceIsOneHundredthBelowTheGearsRatio()
        {
            // Gear 4 is 1.00: a request up to 1.01 still selects it; just above, the next gear (1.18) is the first that qualifies.
            GearTable table = TestGears.Infinity1x20;

            Assert.Multiple(() =>
            {
                Assert.That(table.SnapToGear(1.0099), Is.EqualTo(4));
                Assert.That(table.SnapToGear(1.0101), Is.EqualTo(5));
                Assert.That(table.SnapToGear(0.9901), Is.EqualTo(4));
                Assert.That(table.SnapToGear(0.9), Is.EqualTo(4), "0.9 is above 52/61 + 0.01: gear 3 is too easy");
                Assert.That(table.SnapToGear(0.8624), Is.EqualTo(3), "just inside 52/61 + 0.01 = 0.8625");
                Assert.That(table.SnapToGear(0.8626), Is.EqualTo(4), "just outside it");
            });
        }

        [Test]
        public void ARequestAboveEveryGearSelectsTheHardestOne()
        {
            Assert.Multiple(() =>
            {
                Assert.That(TestGears.Infinity1x20.SnapToGear(6.0), Is.EqualTo(20));
                Assert.That(TestGears.Infinity1x20.SnapToGear(7.65), Is.EqualTo(20));
                Assert.That(GearTable.ZBike20.SnapToGear(4.8), Is.EqualTo(15));
                Assert.That(GearTable.ZBike20.SnapToGear(4.9), Is.EqualTo(15), "none qualifies: the hardest");
                Assert.That(GearTable.ZBike20.SnapToGear(5.0), Is.EqualTo(15));
            });
        }

        [TestCase(0.0)]
        [TestCase(-0.5)]
        [TestCase(-1000.0)]
        [TestCase(7.66)]
        [TestCase(8.0)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(double.NegativeInfinity)]
        [TestCase(double.NaN)]
        public void ARequestOutOfBoundsIsReplacedByOnePointZero(double requested)
        {
            // Not (0 < ratio < 7.66): the bike takes 1.0 instead.
            Assert.Multiple(() =>
            {
                Assert.That(TestGears.Infinity1x20.SnapToGear(requested), Is.EqualTo(4), "52/52 on the 1 x 20 cassette");
                Assert.That(GearTable.ZBike20.SnapToGear(requested), Is.EqualTo(1), "1.0 in the ZBike 2.0 table");
            });
        }

        [Test]
        public void TheZBike20SnapsLikeTheInfinity()
        {
            GearTable table = GearTable.ZBike20;

            Assert.Multiple(() =>
            {
                Assert.That(table.SnapToGear(0.1), Is.EqualTo(1));
                Assert.That(table.SnapToGear(1.19), Is.EqualTo(2), "1.19 <= 1.2 + 0.01");
                Assert.That(table.SnapToGear(1.22), Is.EqualTo(3), "above 1.21");
                Assert.That(table.SnapToGear(2.0), Is.EqualTo(7), "first gear with ratio >= 1.99 is 2.2");
                Assert.That(table.SnapToGear(4.4), Is.EqualTo(14));
            });
        }

        [Test]
        public void TheSnapNeverReturnsAnIndexOutsideTheTable()
        {
            var tables = new[] { TestGears.Infinity1x20, GearTable.ZBike20, TestGears.Table(Cogs(34, 52, 34, 30, 27, 24, 21, 19, 17, 15, 14, 13, 12, 11)) };
            foreach (GearTable table in tables)
            {
                for (int octet = 0; octet <= 255; octet++)
                {
                    int gear = table.SnapToGear(BtpCommandCodec.GearRatioFromByte((byte)octet));
                    Assert.That(gear, Is.InRange(1, table.Count), table + " octet " + octet);
                }
            }
        }

        [Test]
        public void TheSnapNeverGoesBackwardsAsTheRatioOctetGrows()
        {
            foreach (GearTable table in new[] { TestGears.Infinity1x20, GearTable.ZBike20 })
            {
                int previous = 0;
                for (int octet = 1; octet <= 255; octet++)
                {
                    int gear = table.SnapToGear(BtpCommandCodec.GearRatioFromByte((byte)octet));
                    Assert.That(gear, Is.GreaterThanOrEqualTo(previous), "octet " + octet);
                    previous = gear;
                }
            }
        }

        // ---------------------------------------------------------------- frames

        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.BtpGearVectors))]
        public void TheFixtureFramesSelectTheGearTheyAreSaidTo(ProtocolVector v)
        {
            // Writes: the bike snaps the ratio to a gear. Notifications: the bike sends its gear's ratio truncated to the
            // octet, and the same snap rule maps it back to the gear it is in.
            BtpCommand command = BtpCommandCodec.Decode(v.Bytes);

            Assert.That(TestGears.Infinity1x20.SnapToGear(command.GearRatio!.Value), Is.EqualTo(v.Int("infinity_default_gear")), v.Note ?? string.Empty);
        }

        [Test]
        public void ADecodedNotificationSnapsBackToItsGearForEveryGearOfTheDefaultTable()
        {
            // The bike builds byte 7 as the ratio times 33.333333, truncated, so
            // the decoded ratio is up to 0.03 low. Snapping it must still land on the gear, or the instant gear event is wrong.
            GearTable table = TestGears.Infinity1x20;

            for (int k = 1; k <= table.Count; k++)
            {
                byte sent = BikeNotificationOctet((float)table.GetRatio(k));
                double decoded = BtpCommandCodec.GearRatioFromByte(sent);

                Assert.That(decoded, Is.LessThanOrEqualTo(table.GetRatio(k) + 1e-6).And.GreaterThan(table.GetRatio(k) - BtpCommandCodec.GearRatioStep - 1e-6), "gear " + k);
                Assert.That(table.SnapToGear(decoded), Is.EqualTo(k), "gear " + k + " sent as octet " + sent);
            }
        }

        // ---------------------------------------------------------------- an octet that reaches a wanted gear

        [TestCase(1, 20)]
        [TestCase(4, 33)]
        [TestCase(6, 45)]
        [TestCase(7, 52)]
        [TestCase(9, 66)]
        [TestCase(20, 193)]
        public void TheOctetForAGearIsTheNearestOneTheSnapMapsBackToItWithRoomToSpare(int gear, int expectedOctet)
        {
            bool found = TestGears.Infinity1x20.TryGetBtpRatioByte(gear, out byte octet);

            Assert.That(found, Is.True);
            Assert.That(octet, Is.EqualTo(expectedOctet));
        }

        [Test]
        public void TheNearestOctetIsNotOfferedWhenItFallsOutsideTheGearsWindow()
        {
            // Gear 6 is 52/38 = 1.368 and takes requests up to 1.378. The nearest octet, 46 (1.38), is already gear 7;
            // the helper offers 45 (1.35), which is well inside the window.
            GearTable table = TestGears.Infinity1x20;

            Assert.Multiple(() =>
            {
                Assert.That(table.SnapToGear(46 * 0.03), Is.EqualTo(7));
                Assert.That(table.SnapToGear(45 * 0.03), Is.EqualTo(6));
                Assert.That(table.TryGetBtpRatioByte(6, out byte six), Is.True);
                Assert.That(six, Is.EqualTo(45));
                Assert.That(table.TryGetBtpRatioByte(7, out byte seven), Is.True);
                Assert.That(seven, Is.EqualTo(52));
            });
        }

        [Test]
        public void TheOctetOfferedKeepsItsGearWhenTheRequestMovesByTheMargin()
        {
            foreach (GearTable table in new[] { TestGears.Infinity1x20, GearTable.ZBike20 })
            {
                for (int k = 1; k <= table.Count; k++)
                {
                    Assert.That(table.TryGetBtpRatioByte(k, out byte octet), Is.True);
                    double ratio = BtpCommandCodec.GearRatioFromByte(octet);

                    Assert.That(table.SnapToGear(ratio - GearTable.RatioOctetMargin), Is.EqualTo(k), table + ", gear " + k + " below");
                    Assert.That(table.SnapToGear(ratio + GearTable.RatioOctetMargin), Is.EqualTo(k), table + ", gear " + k + " above");
                }
            }
        }

        [Test]
        public void EveryGearOfTheDefaultTableCanBeReachedThroughTheRatioOctet()
        {
            GearTable table = TestGears.Infinity1x20;

            for (int k = 1; k <= table.Count; k++)
            {
                Assert.That(table.TryGetBtpRatioByte(k, out byte octet), Is.True, "gear " + k);
                Assert.That(table.SnapToGear(BtpCommandCodec.GearRatioFromByte(octet)), Is.EqualTo(k), "gear " + k + " via octet " + octet);
                Assert.That(Math.Abs((octet * BtpCommandCodec.GearRatioStep) - table.GetRatio(k)), Is.LessThanOrEqualTo(BtpCommandCodec.GearRatioStep), "octet " + octet + " is within one step of gear " + k);
            }
        }

        [Test]
        public void EveryGearOfTheZBike20CanBeReachedThroughTheRatioOctet()
        {
            GearTable table = GearTable.ZBike20;

            for (int k = 1; k <= table.Count; k++)
            {
                Assert.That(table.TryGetBtpRatioByte(k, out byte octet), Is.True, "gear " + k);
                Assert.That(table.SnapToGear(BtpCommandCodec.GearRatioFromByte(octet)), Is.EqualTo(k), "gear " + k + " via octet " + octet);
            }
        }

        [Test]
        public void TheOctetsOfSuccessiveGearsAreStrictlyIncreasing()
        {
            GearTable table = TestGears.Infinity1x20;
            int previous = 0;

            for (int k = 1; k <= table.Count; k++)
            {
                table.TryGetBtpRatioByte(k, out byte octet);
                Assert.That(octet, Is.GreaterThan(previous), "gear " + k);
                previous = octet;
            }
        }

        [Test]
        public void ASecondGearWithTheSameRatioCannotBeReached()
        {
            // Gears 3 and 4 of this table are both 1.5 (48/32 and 36/24): the snap always finds the first, so no octet selects the second.
            GearTable table = TestGears.Table(Cogs(36, 48, 32, 28, 24, 21, 20, 18, 16, 15, 12, 11, 10, 9));

            Assert.Multiple(() =>
            {
                Assert.That(table.GetRatio(3), Is.EqualTo(table.GetRatio(4)));
                Assert.That(table.TryGetBtpRatioByte(3, out byte first), Is.True);
                Assert.That(table.SnapToGear(BtpCommandCodec.GearRatioFromByte(first)), Is.EqualTo(3));
                Assert.That(table.TryGetBtpRatioByte(4, out byte second), Is.False);
                Assert.That(second, Is.EqualTo(0), "no octet is offered");
            });
        }

        [Test]
        public void WheneverAnOctetIsOfferedItSnapsToTheWantedGear()
        {
            var tables = new[]
            {
                TestGears.Table(Cogs(34, 52, 34, 30, 27, 24, 21, 19, 17, 15, 14, 13, 12, 11)),
                TestGears.Table(Cogs(36, 48, 32, 28, 24, 21, 20, 18, 16, 15, 12, 11, 10, 9)),
                TestGears.Table(Cogs(34, 50, 28, 25, 23, 21, 19, 17, 15, 14, 13, 12, 11)),
            };
            foreach (GearTable table in tables)
            {
                int reachable = 0;
                for (int k = 1; k <= table.Count; k++)
                {
                    if (table.TryGetBtpRatioByte(k, out byte octet))
                    {
                        reachable++;
                        Assert.That(table.SnapToGear(BtpCommandCodec.GearRatioFromByte(octet)), Is.EqualTo(k), table + ", gear " + k);
                    }
                }

                Assert.That(reachable, Is.GreaterThan(table.Count / 2), table + ": most gears are reachable");
            }
        }

        [TestCase(0)]
        [TestCase(-1)]
        [TestCase(21)]
        public void NoOctetIsOfferedForAGearOutsideTheTable(int gear)
        {
            Assert.That(TestGears.Infinity1x20.TryGetBtpRatioByte(gear, out byte octet), Is.False);
            Assert.That(octet, Is.EqualTo(0));
        }

        [Test]
        public void TheRatioOctetPreservesTheCurrentGearWhenTheMassesAreWritten()
        {
            // Write the rider mass with the ratio octet of the CURRENT gear so that the gear does not change.
            GearTable table = TestGears.Infinity1x20;
            table.TryGetBtpRatioByte(9, out byte octet);

            byte[] frame = BtpCommandCodec.EncodeUserConfigurationWithRatioByte(82.5, 9.0, 0.70, octet);
            BtpCommand sent = BtpCommandCodec.Decode(frame);

            Assert.Multiple(() =>
            {
                Assert.That(sent.UserWeightKg, Is.EqualTo(82.5).Within(1e-9));
                Assert.That(table.SnapToGear(sent.GearRatio!.Value), Is.EqualTo(9));
            });
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>byte 7 of the bike's simulation-mode BTP notification: the ratio times 33.333333, truncated.</summary>
        private static byte BikeNotificationOctet(float gearRatio)
        {
            return (byte)(uint)(gearRatio * 33.333333);
        }

        private static byte[] Cogs(params int[] teeth)
        {
            byte[] cogs = new byte[GearTable.CogsLength];
            for (int i = 0; i < teeth.Length; i++)
            {
                cogs[i] = (byte)teeth[i];
            }

            return cogs;
        }
    }
}
