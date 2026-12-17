#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Gears;
using ZSim.Core.Protocol.Btp;
using ZSim.Core.Tests.Devices.Fakes;
using ZSim.Core.Tests.Gears;

namespace ZSim.Core.Tests.Devices
{
    /// <summary>
    /// Gear resolution: the table from Get Cogs (or the fallbacks), periodic indices looked
    /// up in it, instant ratio octets snapped with the firmware rule, and the reconciliation of the two channels. The fake
    /// bike's cogs are 34/50 × 34-11 (12 sprockets): 24 gears, among them 15 (34/13, 2.615) and 16 (50/19, 2.632), closer
    /// than the 0.03 step of the octet.
    /// </summary>
    [TestFixture]
    public class ZBikeGearTests
    {
        private static ZBikeControllerOptions Instant
        {
            get { return new ZBikeControllerOptions { UseBtpInstantGearEvents = true }; }
        }

        [Test]
        public void TheInfinityGearTableIsBuiltFromTheGetCogsAnswer()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());

            rig.ConnectReady();

            GearTable table = rig.Controller.GearTable!;
            Assert.Multiple(() =>
            {
                Assert.That(table.Count, Is.EqualTo(24));
                Assert.That(table.ChainringCount, Is.EqualTo(2));
                Assert.That(table.SprocketCount, Is.EqualTo(12));
                Assert.That(Ladder(table), Is.EqualTo(Ladder(TestGears.Table(rig.Bike.Cogs))));
            });
        }

        [Test]
        public void TheGearRatiosAreTheToothCountsDivided()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.Bike.Cogs = TestGears.Infinity1x20Cogs();

            rig.ConnectReady();

            GearTable table = rig.Controller.GearTable!;
            Assert.That(table.Count, Is.EqualTo(20));
            Assert.That(table.GetRatio(1), Is.EqualTo(52f / 85f), "52/85, not a hand-rounded 0.61");
        }

        [Test]
        public void ACogAnswerWithoutSprocketsLeavesTheBikeWithoutAGearTable()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.Bike.Cogs = TestGears.Cogs(new[] { 50 }, Array.Empty<int>());

            rig.ConnectReady();

            Assert.That(rig.Controller.GearTable, Is.Null, "no table is made up");
            Assert.That(rig.Diagnostics, Has.Some.Contains("no chainring or no sprocket"));
        }

        [Test]
        public void AMissingGetCogsAnswerLeavesTheBikeWithoutAGearTable()
        {
            BikeProfile profile = BikeProfile.Infinity141();
            profile.MaxMtu = 23;
            var rig = new BikeRig(profile);

            rig.ConnectReady();

            Assert.That(rig.Controller.GearTable, Is.Null, "no table is made up");
            Assert.That(rig.Controller.CurrentGear, Is.Null);
            Assert.That(rig.Diagnostics, Has.Some.Contains("could not be read"));
        }

        [Test]
        public void TheZBike20HasItsFixedFifteenRatioTable()
        {
            var rig = new BikeRig(BikeProfile.ZBike20());

            rig.ConnectReady();

            Assert.That(rig.Controller.GearTable, Is.SameAs(GearTable.ZBike20));
            Assert.That(rig.Controller.GearTable!.Count, Is.EqualTo(15));
        }

        [Test]
        public void ATrainerWithoutAGearTableHasNoGears()
        {
            var options = new ZBikeControllerOptions { UseBtpInstantGearEvents = true, UseBtpGearWrite = true };
            var rig = new BikeRig(BikeProfile.ZDriveMax(), options);
            rig.ConnectReady();
            rig.Controller.SetSimulationAsync(2.0, 0.0, 0.0051, 0.51);
            rig.Advance(TimeSpan.FromSeconds(3));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.GearTable, Is.Null);
                Assert.That(rig.Controller.CurrentGear, Is.Null);
                Assert.That(rig.Controller.ShiftTarget, Is.Null);
                Assert.That(rig.Gears, Is.Empty);
                Assert.That(rig.Controller.Capabilities!.HasGears, Is.False);
                Assert.That(rig.Controller.Capabilities!.GearWrite, Is.False);
                Assert.That(rig.Controller.ShiftToAsync(3).Result, Is.EqualTo(ControlResult.NotSupported));
                Assert.That(rig.Controller.SetRiderAsync(75, 9).Result, Is.EqualTo(ControlResult.NotSupported));
            });
        }

        [Test]
        public void PeriodicEventsCarryTheTableIndexAndRatio()
        {
            var rig = new BikeRig(BikeProfile.Infinity141());
            rig.ConnectReady();
            rig.Bike.SetGear(8);

            rig.Controller.SetSimulationAsync(2.0, 0.0, 0.0051, 0.51);
            rig.Advance(TimeSpan.FromSeconds(0.5));

            GearEvent periodic = rig.Gears.Single();
            GearState state = rig.Controller.CurrentGear!.Value;
            Assert.Multiple(() =>
            {
                Assert.That(periodic.Source, Is.EqualTo(GearEventSource.Periodic));
                Assert.That(periodic.ChainringIndex, Is.EqualTo(1));
                Assert.That(periodic.SprocketIndex, Is.EqualTo(6));
                Assert.That(periodic.TableIndex, Is.EqualTo(8));
                Assert.That(periodic.TableRatio, Is.EqualTo(34f / 19f));
                Assert.That(periodic.RatioByte, Is.Null);
                Assert.That(state.TableIndex, Is.EqualTo(8));
                Assert.That(state.Chainring, Is.EqualTo(1));
                Assert.That(state.Sprocket, Is.EqualTo(6));
                Assert.That(state.Ratio, Is.EqualTo(34f / 19f));
                Assert.That(state.IsConfirmed, Is.True);
            });
        }

        [Test]
        public void AnInstantReportResolvesWithTheSnapRuleAndZycleInformationConfirmsIt()
        {
            var rig = InSimulation(BikeProfile.Infinity141(), Instant, gear: 5);
            rig.Gears.Clear();
            rig.Diagnostics.Clear();

            rig.Bike.ShiftToGear(9);

            Assert.That(rig.Gears, Has.Count.EqualTo(1), "at once, before the next sweep");
            GearEvent instant = rig.Gears[0];
            GearState state = rig.Controller.CurrentGear!.Value;
            Assert.Multiple(() =>
            {
                Assert.That(instant.Source, Is.EqualTo(GearEventSource.Instant));
                Assert.That(instant.RatioByte, Is.EqualTo(61), "50/27 = 1.852 truncated to 61 x 0.03");
                Assert.That(instant.TableIndex, Is.EqualTo(9));
                Assert.That(instant.TableRatio, Is.EqualTo(50f / 27f));
                Assert.That(state.TableIndex, Is.EqualTo(9));
                Assert.That(state.Chainring, Is.EqualTo(2), "from the table entry");
                Assert.That(state.Sprocket, Is.EqualTo(3));
                Assert.That(state.IsConfirmed, Is.False);
            });

            rig.Advance(TimeSpan.FromSeconds(0.25));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Gears.Select(g => g.Source), Is.EqualTo(new[] { GearEventSource.Instant, GearEventSource.Periodic }));
                Assert.That(rig.Gears.Select(g => g.TableIndex), Is.All.EqualTo(9));
                Assert.That(rig.Controller.CurrentGear!.Value.IsConfirmed, Is.True);
                Assert.That(rig.Diagnostics, Has.None.Contains("disagrees"));
            });
        }

        [Test]
        public void AMismatchIsLoggedAndZycleInformationWins()
        {
            var rig = InSimulation(BikeProfile.Infinity141(), Instant, gear: 14);
            rig.Gears.Clear();
            rig.Diagnostics.Clear();

            rig.Bike.ShiftToGear(16);

            // 50/19 = 2.632 is sent as octet 87 (2.61), which the snap rule maps to gear 15 (34/13 = 2.615).
            Assert.That(rig.Gears.Single().RatioByte, Is.EqualTo(87));
            Assert.That(rig.Gears.Single().TableIndex, Is.EqualTo(15));

            rig.Advance(TimeSpan.FromSeconds(0.25));

            GearEvent periodic = rig.Gears.Last();
            Assert.Multiple(() =>
            {
                Assert.That(periodic.Source, Is.EqualTo(GearEventSource.Periodic));
                Assert.That(periodic.TableIndex, Is.EqualTo(16));
                Assert.That(rig.Controller.CurrentGear!.Value.TableIndex, Is.EqualTo(16));
                Assert.That(rig.Controller.CurrentGear!.Value.IsConfirmed, Is.True);
                Assert.That(rig.Diagnostics, Has.One.Contains("disagrees"));
                Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Ready), "logged, never surfaced");
            });

            rig.Advance(TimeSpan.FromSeconds(1));
            Assert.That(rig.Gears, Has.Count.EqualTo(2), "repeats of either report are not events");
        }

        [Test]
        public void AStrayInstantReportIsCorrectedByTheNextPeriodicReportEvenWithoutAChange()
        {
            var rig = InSimulation(BikeProfile.Infinity141(), Instant, gear: 9);
            rig.Gears.Clear();
            rig.Diagnostics.Clear();

            rig.Bike.RatioByte = 70;
            rig.Link.Notify(KnownUuids.BtpCommand, rig.Bike.BtpFrame());
            Assert.That(rig.Controller.CurrentGear!.Value.TableIndex, Is.EqualTo(12), "2.10 snaps to 34/15");

            rig.Advance(TimeSpan.FromSeconds(0.25));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Gears.Select(g => g.Source + " " + g.TableIndex), Is.EqualTo(new[] { "Instant 12", "Periodic 9" }));
                Assert.That(rig.Controller.CurrentGear!.Value.TableIndex, Is.EqualTo(9));
                Assert.That(rig.Diagnostics, Has.One.Contains("disagrees"));
            });
        }

        [Test]
        public void TheZBike20GearComesThroughTheBtpNotificationOnly()
        {
            var rig = InSimulation(BikeProfile.ZBike20(), Instant, gear: 3);
            GearState start = rig.Controller.CurrentGear!.Value;
            rig.Gears.Clear();

            rig.Bike.ShiftToGear(7);
            rig.Advance(TimeSpan.FromSeconds(2.5));

            GearState state = rig.Controller.CurrentGear!.Value;
            Assert.Multiple(() =>
            {
                Assert.That(start.TableIndex, Is.EqualTo(3));
                Assert.That(start.Ratio, Is.EqualTo(1.4f));
                Assert.That(rig.Gears.Select(g => g.Source), Is.EqualTo(new[] { GearEventSource.Instant }), "no periodic channel, and repeats are not events");
                Assert.That(rig.Gears[0].TableIndex, Is.EqualTo(7));
                Assert.That(rig.Gears[0].TableRatio, Is.EqualTo(2.2f));
                Assert.That(state.TableIndex, Is.EqualTo(7));
                Assert.That(state.Chainring, Is.EqualTo(1));
                Assert.That(state.Sprocket, Is.EqualTo(7));
                Assert.That(state.IsConfirmed, Is.False, "nothing periodic to confirm it");
                Assert.That(rig.Controller.Capabilities!.GearReadout, Is.EqualTo(GearReadoutSources.Instant));
            });
        }

        [Test]
        public void EveryZBike20GearResolvesFromTheOctetItsFirmwareSends()
        {
            var rig = InSimulation(BikeProfile.ZBike20(), Instant, gear: 1);

            var resolved = new List<int?>();
            for (int gear = 1; gear <= GearTable.ZBike20.Count; gear++)
            {
                rig.Bike.ShiftToGear(gear);
                resolved.Add(rig.Controller.CurrentGear?.TableIndex);
            }

            Assert.That(resolved, Is.EqualTo(Enumerable.Range(1, 15).Select(k => (int?)k)));
        }

        [Test]
        public void GearReportsWaitForTheGearTableDuringConfiguration()
        {
            var rig = new BikeRig(BikeProfile.Infinity141(), Instant);
            rig.Bike.Mode = FakeBike.ModeSimulation;
            rig.Bike.SetGear(8);

            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(0.5));

            Assert.That(rig.Gears, Is.Not.Empty);
            Assert.That(rig.Gears.Select(g => g.TableIndex), Is.All.EqualTo(8), "no report resolved against a table that was not read yet");
            Assert.That(rig.Diagnostics, Has.None.Contains("does not have"));
        }

        [Test]
        public void IndicesTheTableDoesNotHaveAreReportedUnresolved()
        {
            var rig = InSimulation(BikeProfile.Infinity141(), new ZBikeControllerOptions(), gear: 5);
            rig.Gears.Clear();

            rig.Bike.Chainring = 3;
            rig.Advance(TimeSpan.FromSeconds(0.25));

            Assert.That(rig.Gears.Single().TableIndex, Is.Null);
            Assert.That(rig.Controller.CurrentGear!.Value.Chainring, Is.EqualTo(3));
            Assert.That(rig.Controller.CurrentGear!.Value.TableIndex, Is.Null);
            Assert.That(rig.Diagnostics, Has.Some.Contains("does not have"));
        }

        [Test]
        public void TheGearIsKeptForDisplayWhileLostAndStartsAgainWithTheNextConnection()
        {
            var rig = InSimulation(BikeProfile.Infinity141(), new ZBikeControllerOptions(), gear: 5);

            rig.Link.DropLink();
            Assert.That(rig.Controller.CurrentGear!.Value.TableIndex, Is.EqualTo(5), "kept for display, like the telemetry");

            Assert.That(rig.RunUntil(() => rig.Controller.State == ConnectionState.Configuring, TimeSpan.FromSeconds(2)), Is.True);
            Assert.That(rig.Controller.CurrentGear, Is.Null, "a new connection starts from what the bike reports");

            rig.WaitReady();
            rig.Advance(TimeSpan.FromSeconds(0.5));
            Assert.That(rig.Controller.CurrentGear!.Value.TableIndex, Is.EqualTo(5));
        }

        internal static BikeRig InSimulation(BikeProfile profile, ZBikeControllerOptions options, int gear)
        {
            var rig = new BikeRig(profile, options);
            rig.ConnectReady();
            rig.Bike.SetGear(gear);
            rig.Controller.SetSimulationAsync(2.0, 0.0, 0.0051, 0.51);
            rig.Advance(TimeSpan.FromSeconds(rig.Controller.IsRaceModeActive ? 0.5 : 1.1));
            Assert.That(rig.Controller.CurrentGear?.TableIndex, Is.EqualTo(gear), "set-up: the bike reports gear " + gear);
            return rig;
        }

        private static IEnumerable<string> Ladder(GearTable table)
        {
            return table.Gears.Select(g => g.Chainring + "/" + g.Sprocket + " " + g.Ratio.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
