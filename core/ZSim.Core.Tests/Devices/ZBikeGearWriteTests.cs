#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Gears;
using ZSim.Core.Protocol.Btp;
using ZSim.Core.Tests.Devices.Fakes;
using ZSim.Core.Tests.Gears;

namespace ZSim.Core.Tests.Devices
{
    /// <summary>
    /// The interim gear and rider-mass write: BTP page 0x37, write without response, behind
    /// UseBtpGearWrite, debounced to the final target at 10 Hz at most, never the same ratio octet twice in a row, masses
    /// alone carried with an octet of the current gear. The fake bike applies the page as the firmware does.
    /// </summary>
    [TestFixture]
    public class ZBikeGearWriteTests
    {
        private static ZBikeControllerOptions GearWrite
        {
            get { return new ZBikeControllerOptions { UseBtpGearWrite = true }; }
        }

        [Test]
        public void WhileTheFlagIsOffShiftingAndRiderMassesAreNotSupported()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), new ZBikeControllerOptions(), gear: 5);

            Task<ControlResult> shift = rig.Controller.ShiftToAsync(9);
            Task<ControlResult> rider = rig.Controller.SetRiderAsync(68.5, 8.2);
            rig.Advance(TimeSpan.FromSeconds(0.5));

            Assert.Multiple(() =>
            {
                Assert.That(shift.Result, Is.EqualTo(ControlResult.NotSupported));
                Assert.That(rider.Result, Is.EqualTo(ControlResult.NotSupported));
                Assert.That(rig.Bike.BtpWrites, Is.Empty);
                Assert.That(rig.Controller.Capabilities!.GearWrite, Is.False);
                Assert.That(new BikeRig(BikeProfile.Infinity141()).Controller.ShiftToAsync(3).Result, Is.EqualTo(ControlResult.NotSupported), "the flag is checked first");
            });
        }

        [Test]
        public void AShiftWritesPage37WithTheOctetOfTheTargetGear()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 5);
            GearTable table = rig.Controller.GearTable!;
            Assert.That(table.TryGetBtpRatioByte(9, out byte octet), Is.True);

            Task<ControlResult> shift = rig.Controller.ShiftToAsync(9);
            rig.Advance(TimeSpan.FromMilliseconds(90));
            Assert.That(rig.Bike.BtpWrites, Is.Empty, "debounced");
            Assert.That(shift.IsCompleted, Is.False);
            rig.Advance(TimeSpan.FromMilliseconds(20));

            Assert.Multiple(() =>
            {
                Assert.That(shift.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(octet, Is.EqualTo(61));
                Assert.That(rig.Link.Log, Does.Contain("write f03ee002 37 4C 1D FF 8F 0C 46 3D (no rsp)"), "75 kg, 10 kg, 0.70 m, octet 61; write without response");
                Assert.That(rig.Bike.GearIndex, Is.EqualTo(9));
                Assert.That(rig.Controller.Capabilities!.GearWrite, Is.True);
            });

            rig.Advance(TimeSpan.FromSeconds(0.4));
            Assert.That(rig.Controller.CurrentGear!.Value.TableIndex, Is.EqualTo(9));
            Assert.That(rig.Controller.CurrentGear!.Value.IsConfirmed, Is.True);
        }

        [Test]
        public void ABurstOfShiftsWritesOnlyTheFinalTarget()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 5);
            var shifts = new List<Task<ControlResult>>();

            foreach (int gear in new[] { 6, 7, 8, 9 })
            {
                shifts.Add(rig.Controller.ShiftToAsync(gear));
                rig.Advance(TimeSpan.FromMilliseconds(15));
            }

            rig.Advance(TimeSpan.FromSeconds(0.3));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Bike.BtpWrites, Has.Count.EqualTo(1));
                Assert.That(rig.Controller.GearTable!.SnapToGear(BtpCommandCodec.GearRatioFromByte(rig.Bike.BtpWrites[0][7])), Is.EqualTo(9));
                Assert.That(shifts.Select(s => s.Result), Is.All.EqualTo(ControlResult.Success), "every caller of the burst gets the result of the write");
                Assert.That(rig.Bike.GearIndex, Is.EqualTo(9));
            });
        }

        [Test]
        public void ContinuousRequestsAreWrittenAtTenHertzAtMost()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 5);
            int last = 0;

            for (int i = 0; i < 50; i++)
            {
                last = 6 + (i % 6);
                rig.Controller.ShiftToAsync(last);
                rig.Advance(TimeSpan.FromMilliseconds(20));
            }

            rig.Advance(TimeSpan.FromSeconds(0.5));

            List<TimeSpan> times = rig.Bike.BtpWriteTimes;
            IEnumerable<double> gaps = times.Zip(times.Skip(1), (a, b) => (b - a).TotalMilliseconds);
            Assert.Multiple(() =>
            {
                Assert.That(times, Has.Count.InRange(5, 11));
                Assert.That(gaps, Is.All.GreaterThanOrEqualTo(100.0));
                Assert.That(rig.Bike.GearIndex, Is.EqualTo(last), "the final target wins");
                Assert.That(rig.Bike.IgnoredRatioWrites, Is.Zero);
            });
        }

        [Test]
        public void TheSameRatioOctetIsNeverWrittenTwiceInARow()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 5);
            rig.Controller.ShiftToAsync(9);
            rig.Advance(TimeSpan.FromSeconds(0.5));
            rig.Bike.ShiftToGear(11);
            rig.Advance(TimeSpan.FromSeconds(0.5));
            Assert.That(rig.Controller.CurrentGear!.Value.TableIndex, Is.EqualTo(11), "the rider used the levers");

            Task<ControlResult> back = rig.Controller.ShiftToAsync(9);
            rig.Advance(TimeSpan.FromSeconds(0.5));

            byte first = rig.Bike.BtpWrites[0][7];
            byte second = rig.Bike.BtpWrites[1][7];
            Assert.Multiple(() =>
            {
                Assert.That(back.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(second, Is.Not.EqualTo(first), "the firmware would ignore the same ratio");
                Assert.That(rig.Controller.GearTable!.SnapToGear(BtpCommandCodec.GearRatioFromByte(second)), Is.EqualTo(9));
                Assert.That(rig.Bike.IgnoredRatioWrites, Is.Zero);
                Assert.That(rig.Bike.GearIndex, Is.EqualTo(9));
            });
        }

        [Test]
        public void AGearOnlyTheLastOctetReachesCannotBeSelectedAgainRightAway()
        {
            // Gear 16 (50/19 = 2.632) is 0.016 above gear 15: octet 88 alone lands on it.
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 14);
            Task<ControlResult> first = rig.Controller.ShiftToAsync(16);
            rig.Advance(TimeSpan.FromSeconds(0.5));
            Assert.That(first.Result, Is.EqualTo(ControlResult.Success));
            Assert.That(rig.Bike.BtpWrites.Single()[7], Is.EqualTo(88));
            rig.Bike.ShiftToGear(18);
            rig.Advance(TimeSpan.FromSeconds(0.5));

            Task<ControlResult> again = rig.Controller.ShiftToAsync(16);
            rig.Advance(TimeSpan.FromSeconds(0.5));

            Assert.Multiple(() =>
            {
                Assert.That(again.Result, Is.EqualTo(ControlResult.OperationFailed));
                Assert.That(rig.Bike.BtpWrites, Has.Count.EqualTo(1), "nothing the firmware would ignore is sent");
                Assert.That(rig.Diagnostics, Has.Some.Contains("cannot be selected now"));
                Assert.That(rig.Bike.GearIndex, Is.EqualTo(18));
            });
        }

        [Test]
        public void AGearTheRatioOctetCannotReachIsAnInvalidParameter()
        {
            // 34/17 and 52/26 are both 2.0: the firmware's snap always stops at the first of the two.
            var rig = new BikeRig(BikeProfile.Infinity141(), GearWrite);
            rig.Bike.Cogs = TestGears.Cogs(new[] { 34, 52 }, new[] { 34, 30, 26, 23, 20, 17, 15, 13, 11 });
            rig.ConnectReady();
            GearTable table = rig.Controller.GearTable!;
            int unreachable = Enumerable.Range(1, table.Count).First(k => !table.TryGetBtpRatioByte(k, out _));

            Assert.That(rig.Controller.ShiftToAsync(unreachable).Result, Is.EqualTo(ControlResult.InvalidParameter));
        }

        [Test]
        public void ShiftingToTheGearTheBikeIsInWritesNothing()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 7);

            Task<ControlResult> shift = rig.Controller.ShiftToAsync(7);
            rig.Advance(TimeSpan.FromSeconds(0.3));

            Assert.That(shift.Result, Is.EqualTo(ControlResult.Success));
            Assert.That(rig.Bike.BtpWrites, Is.Empty);
        }

        [Test]
        public void QuickPressesAddUpThroughTheShiftTarget()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 5);

            rig.Controller.ShiftToAsync(rig.Controller.ShiftTarget!.Value + 1);
            rig.Controller.ShiftToAsync(rig.Controller.ShiftTarget!.Value + 1);
            Assert.That(rig.Controller.ShiftTarget, Is.EqualTo(7));
            rig.Advance(TimeSpan.FromMilliseconds(110));
            Assert.That(rig.Controller.ShiftTarget, Is.EqualTo(7), "written, not reported back yet");
            rig.Controller.ShiftToAsync(rig.Controller.ShiftTarget!.Value + 1);
            rig.Advance(TimeSpan.FromSeconds(0.5));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Bike.BtpWrites, Has.Count.EqualTo(2));
                Assert.That(rig.Bike.GearIndex, Is.EqualTo(8));
                Assert.That(rig.Controller.ShiftTarget, Is.EqualTo(8));
            });
        }

        [Test]
        public void RiderMassesAloneCarryTheCurrentGearSoItDoesNotMove()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 5);

            Task<ControlResult> rider = rig.Controller.SetRiderAsync(68.5, 8.2);
            rig.Advance(TimeSpan.FromSeconds(0.3));

            byte[] page = rig.Bike.BtpWrites.Single();
            Assert.Multiple(() =>
            {
                Assert.That(rider.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(FakeGattClient.Hex(page.Take(7).ToArray()), Is.EqualTo("37 C2 1A FF 4F 0A 46"), "6850 x 0.01 kg, 164 x 0.05 kg, 0.70 m");
                Assert.That(rig.Controller.GearTable!.SnapToGear(BtpCommandCodec.GearRatioFromByte(page[7])), Is.EqualTo(5));
                Assert.That(rig.Bike.GearIndex, Is.EqualTo(5));
                Assert.That(rig.Bike.UserMassKg, Is.EqualTo(68.5f));
                Assert.That(rig.Bike.BikeMassKg, Is.EqualTo(8.2f).Within(1e-5));
            });
        }

        [Test]
        public void RiderMassesAfterAShiftUseAnotherOctetOfTheSameGear()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 5);
            rig.Controller.ShiftToAsync(9);
            rig.Advance(TimeSpan.FromSeconds(0.5));

            Task<ControlResult> rider = rig.Controller.SetRiderAsync(70.0, 9.0);
            rig.Advance(TimeSpan.FromSeconds(0.3));

            Assert.Multiple(() =>
            {
                Assert.That(rider.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Bike.BtpWrites[1][7], Is.Not.EqualTo(rig.Bike.BtpWrites[0][7]));
                Assert.That(rig.Controller.GearTable!.SnapToGear(BtpCommandCodec.GearRatioFromByte(rig.Bike.BtpWrites[1][7])), Is.EqualTo(9));
                Assert.That(rig.Bike.GearIndex, Is.EqualTo(9));
                Assert.That(rig.Bike.UserMassKg, Is.EqualTo(70.0f));
            });
        }

        [Test]
        public void RiderMassesWaitUntilTheBikeReportsItsGear()
        {
            var rig = new BikeRig(BikeProfile.Infinity141(), GearWrite);
            rig.ConnectReady();

            Task<ControlResult> rider = rig.Controller.SetRiderAsync(70.0, 9.0);
            rig.Advance(TimeSpan.FromSeconds(1));
            Assert.That(rig.Bike.BtpWrites, Is.Empty, "basic mode: no gear reported, so no current ratio to carry");
            Assert.That(rider.IsCompleted, Is.False);
            Assert.That(rig.Diagnostics, Has.Some.Contains("wait for the bike to report its gear"));

            rig.Controller.SetSimulationAsync(2.0, 0.0, 0.0051, 0.51);
            rig.Advance(TimeSpan.FromSeconds(0.5));

            Assert.Multiple(() =>
            {
                Assert.That(rider.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Bike.BtpWrites, Has.Count.EqualTo(1));
                Assert.That(rig.Bike.GearIndex, Is.EqualTo(6), "the fake bike starts on chainring 1, sprocket 5");
                Assert.That(rig.Bike.UserMassKg, Is.EqualTo(70.0f));
            });
        }

        [Test]
        public void AShiftCarriesTheRiderMasses()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 5);

            Task<ControlResult> rider = rig.Controller.SetRiderAsync(68.5, 8.2);
            Task<ControlResult> shift = rig.Controller.ShiftToAsync(9);
            rig.Advance(TimeSpan.FromSeconds(0.3));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Bike.BtpWrites, Has.Count.EqualTo(1), "one page for both");
                Assert.That(FakeGattClient.Hex(rig.Bike.BtpWrites[0]), Is.EqualTo("37 C2 1A FF 4F 0A 46 3D"));
                Assert.That(rider.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(shift.Result, Is.EqualTo(ControlResult.Success));
            });

            rig.Controller.ShiftToAsync(12);
            rig.Advance(TimeSpan.FromSeconds(0.3));
            Assert.That(FakeGattClient.Hex(rig.Bike.BtpWrites[1].Take(7).ToArray()), Is.EqualTo("37 C2 1A FF 4F 0A 46"), "later shifts keep the rider's masses");
        }

        [Test]
        public void RiderMassesAreWrittenAgainAfterAReconnection()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 5);
            rig.Controller.SetRiderAsync(68.5, 8.2);
            rig.Advance(TimeSpan.FromSeconds(0.3));
            Assert.That(rig.Bike.BtpWrites, Has.Count.EqualTo(1));

            rig.Link.DropLink();
            rig.WaitReady();
            rig.Advance(TimeSpan.FromSeconds(0.6));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Bike.BtpWrites, Has.Count.EqualTo(2));
                Assert.That(FakeGattClient.Hex(rig.Bike.BtpWrites[1].Take(7).ToArray()), Is.EqualTo("37 C2 1A FF 4F 0A 46"));
                Assert.That(rig.Bike.BtpWrites[1][7], Is.Not.EqualTo(rig.Bike.BtpWrites[0][7]), "never the same octet twice in a row");
                Assert.That(rig.Bike.GearIndex, Is.EqualTo(5), "the gear stays");
                Assert.That(rig.Bike.IgnoredRatioWrites, Is.Zero);
            });
        }

        [Test]
        public void RiderMassesGivenBeforeConnectingAreWrittenOnceConnected()
        {
            var rig = new BikeRig(BikeProfile.Infinity141(), GearWrite);
            rig.Bike.Mode = FakeBike.ModeSimulation;
            rig.Bike.SetGear(5);

            Assert.That(rig.Controller.SetRiderAsync(68.5, 8.2).Result, Is.EqualTo(ControlResult.Disconnected), "kept for the connection");
            Assert.That(rig.Controller.SetRiderAsync(250.0, 8.2).Result, Is.EqualTo(ControlResult.InvalidParameter), "refused, and the kept masses stay");
            rig.ConnectReady();
            rig.Advance(TimeSpan.FromSeconds(0.5));

            byte[] page = rig.Bike.BtpWrites.Single();
            Assert.That(FakeGattClient.Hex(page.Take(7).ToArray()), Is.EqualTo("37 C2 1A FF 4F 0A 46"));
            Assert.That(rig.Controller.GearTable!.SnapToGear(BtpCommandCodec.GearRatioFromByte(page[7])), Is.EqualTo(5));
            Assert.That(rig.Bike.GearIndex, Is.EqualTo(5));
        }

        [Test]
        public void WithoutRiderMassesShiftsKeepWhatAnotherAppSetWithoutDrifting()
        {
            var options = new ZBikeControllerOptions { UseBtpGearWrite = true, UseBtpInstantGearEvents = true };
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), options, gear: 5);
            rig.Bike.UserMassKg = 82.35f;
            rig.Bike.BikeMassKg = 9.15f;
            rig.Advance(TimeSpan.FromSeconds(0.3));

            for (int i = 0; i < 10; i++)
            {
                rig.Controller.ShiftToAsync(i % 2 == 0 ? 9 : 5);
                rig.Advance(TimeSpan.FromSeconds(0.5));
            }

            Assert.Multiple(() =>
            {
                Assert.That(rig.Bike.BtpWrites, Has.Count.EqualTo(10));
                Assert.That(rig.Bike.UserMassKg, Is.EqualTo(82.35f).Within(0.011), "at most the one step the first echo loses");
                Assert.That(rig.Bike.BikeMassKg, Is.EqualTo(9.15f).Within(0.051));
                Assert.That(rig.Bike.GearIndex, Is.EqualTo(5));
            });
        }

        [Test]
        public void OutOfRangeRequestsAreRefusedBeforeWriting()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 5);

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.ShiftToAsync(0).Result, Is.EqualTo(ControlResult.InvalidParameter));
                Assert.That(rig.Controller.ShiftToAsync(25).Result, Is.EqualTo(ControlResult.InvalidParameter));
                Assert.That(rig.Controller.SetRiderAsync(0.0, 9.0).Result, Is.EqualTo(ControlResult.InvalidParameter));
                Assert.That(rig.Controller.SetRiderAsync(200.0, 9.0).Result, Is.EqualTo(ControlResult.InvalidParameter));
                Assert.That(rig.Controller.SetRiderAsync(75.0, 50.0).Result, Is.EqualTo(ControlResult.InvalidParameter));
                Assert.That(rig.Controller.SetRiderAsync(double.NaN, 9.0).Result, Is.EqualTo(ControlResult.InvalidParameter));
            });

            rig.Advance(TimeSpan.FromSeconds(0.3));
            Assert.That(rig.Bike.BtpWrites, Is.Empty);
        }

        [Test]
        public void TheZBike20ShiftsThroughThePageAndReportsThroughItsNotification()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.ZBike20(), GearWrite, gear: 3);

            Task<ControlResult> shift = rig.Controller.ShiftToAsync(10);
            rig.Advance(TimeSpan.FromSeconds(1.2));

            Assert.Multiple(() =>
            {
                Assert.That(rig.Controller.Capabilities!.GearReadout, Is.EqualTo(GearReadoutSources.Instant), "the gear-write flag subscribes the only readout of the 2.0");
                Assert.That(rig.Controller.Capabilities!.GearWrite, Is.True);
                Assert.That(shift.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(rig.Bike.BtpWrites.Single()[7], Is.EqualTo(100), "3.0 / 0.03");
                Assert.That(rig.Bike.GearIndex, Is.EqualTo(10));
                Assert.That(rig.Gears.Last().Source, Is.EqualTo(GearEventSource.Instant));
                Assert.That(rig.Gears.Last().TableIndex, Is.EqualTo(10));
                Assert.That(rig.Controller.CurrentGear!.Value.Ratio, Is.EqualTo(3.0f));
            });
        }

        [Test]
        public void AFailedWriteIsReportedAsOperationFailed()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 5);
            FakeGattClient.Hold hold = rig.Link.HoldNext("write f03ee002");

            Task<ControlResult> shift = rig.Controller.ShiftToAsync(9);
            rig.Advance(TimeSpan.FromMilliseconds(150));
            Assert.That(hold.Reached, Is.True);
            Assert.That(shift.IsCompleted, Is.False, "completes with the write");

            hold.Fail(new InvalidOperationException("GATT error 0x85"));
            rig.Pump();

            Assert.That(shift.Result, Is.EqualTo(ControlResult.OperationFailed));
            Assert.That(rig.Diagnostics, Has.Some.Contains("GATT error 0x85"));
        }

        [Test]
        public void ALinkLossCompletesPendingRequestsWithDisconnected()
        {
            var rig = ZBikeGearTests.InSimulation(BikeProfile.Infinity141(), GearWrite, gear: 5);
            Task<ControlResult> shift = rig.Controller.ShiftToAsync(9);

            rig.Link.DropLink();

            Assert.That(shift.Result, Is.EqualTo(ControlResult.Disconnected));
            rig.Advance(TimeSpan.FromSeconds(0.3));
            Assert.That(rig.Bike.BtpWrites, Is.Empty);
            Assert.That(rig.Controller.ShiftToAsync(9).Result, Is.EqualTo(ControlResult.Disconnected));
        }
    }
}
