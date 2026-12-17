#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Android;

namespace ZSim.Core.Tests.Devices
{
    /// <summary>
    /// The Devices screen's Bluetooth state: an off radio, a missing or refused permission, Location, a
    /// failed scan or the throttle's wait show instead of "Scanning", first problem first; RESCAN shows for 3 s.
    /// </summary>
    [TestFixture]
    public class BluetoothScanStatusTests
    {
        private static readonly string[] NearbyPermissions = { AndroidBlePermissionPlan.BluetoothScan, AndroidBlePermissionPlan.BluetoothConnect };

        [Test]
        public void ABuildWithoutAStackSaysWhy()
        {
            BluetoothScanStatus status = BluetoothScanStatus.Evaluate(false, "no stack", null, null, false, 0, TimeSpan.Zero, null);
            Assert.That(status.State, Is.EqualTo(BluetoothScanState.Unavailable));
            Assert.That(status.Detail, Is.EqualTo("no stack"));
            Assert.That(status.IsProblem, Is.True);
        }

        [Test]
        public void TheTabletOfThe11thOfDecemberShowsBluetoothOffNotScanning()
        {
            // Seen on a tablet: radio off, permissions granted, Location on, the bike scan waiting for the radio.
            var android = new AndroidBluetoothState(AndroidAdapterState.Off, 34, null, true);
            BluetoothScanStatus status = Evaluate(android, Activity(), scanning: true, nearby: 0, age: 30);
            Assert.That(status.State, Is.EqualTo(BluetoothScanState.Off));
            Assert.That(status.IsProblem, Is.True);
        }

        [TestCase(AndroidAdapterState.TurningOff, BluetoothScanState.Off)]
        [TestCase(AndroidAdapterState.TurningOn, BluetoothScanState.TurningOn)]
        [TestCase(AndroidAdapterState.Unsupported, BluetoothScanState.NoBluetoothLe)]
        public void TheAdapterComesFirst(AndroidAdapterState adapter, BluetoothScanState expected)
        {
            var android = new AndroidBluetoothState(adapter, 34, NearbyPermissions, false);
            Assert.That(Evaluate(android, Activity(refused: true), true, 0, 30).State, Is.EqualTo(expected));
        }

        [Test]
        public void APluginThatFailedToLoadIsUnavailable()
        {
            var android = new AndroidBluetoothState(AndroidAdapterState.Unsupported, 34, null, true, "plugin failed");
            BluetoothScanStatus status = Evaluate(android, null, true, 0, 0);
            Assert.That(status.State, Is.EqualTo(BluetoothScanState.Unavailable));
            Assert.That(status.Detail, Is.EqualTo("plugin failed"));
        }

        [Test]
        public void MissingPermissionsArePendingWhileThePromptIsUpAndRefusedAfterADenial()
        {
            var android = new AndroidBluetoothState(AndroidAdapterState.On, 34, NearbyPermissions, true);
            Assert.Multiple(() =>
            {
                Assert.That(Evaluate(android, Activity(promptUp: true), true, 0, 1).State, Is.EqualTo(BluetoothScanState.PermissionPending));
                Assert.That(Evaluate(android, Activity(), true, 0, 1).State, Is.EqualTo(BluetoothScanState.PermissionPending), "not asked yet");
                Assert.That(Evaluate(android, Activity(refused: true), true, 0, 1).State, Is.EqualTo(BluetoothScanState.PermissionRefused));
                Assert.That(Evaluate(android, Activity(promptUp: true, refused: true), true, 0, 1).State, Is.EqualTo(BluetoothScanState.PermissionPending), "asked again");
            });
        }

        [Test]
        public void Android10And11NeedLocationOn()
        {
            var android = new AndroidBluetoothState(AndroidAdapterState.On, 30, null, false);
            Assert.That(Evaluate(android, Activity(), true, 0, 0).State, Is.EqualTo(BluetoothScanState.LocationNeeded));
        }

        [Test]
        public void TheThrottlesWaitShowsItsSecondsRoundedUp()
        {
            var android = new AndroidBluetoothState(AndroidAdapterState.On, 34, null, true);
            BluetoothScanStatus status = Evaluate(android, Activity(wait: 12.2), true, 40, 5);
            Assert.That(status.State, Is.EqualTo(BluetoothScanState.WaitingToStart));
            Assert.That(status.Seconds, Is.EqualTo(13));
        }

        [Test]
        public void AFailedScanShowsUntilAStartSucceedsAndAndroidsOwnThrottleIsAWait()
        {
            var android = new AndroidBluetoothState(AndroidAdapterState.On, 34, null, true);
            BluetoothScanStatus failed = Evaluate(android, Activity(failure: "SCAN_FAILED_INTERNAL_ERROR (3)"), true, 0, 5);
            BluetoothScanStatus tooOften = Evaluate(android, Activity(failure: "SCAN_FAILED_SCANNING_TOO_FREQUENTLY (6)"), true, 0, 5);
            BluetoothScanStatus notScanning = Evaluate(android, Activity(failure: "SCAN_FAILED_INTERNAL_ERROR (3)"), false, 0, 5);
            Assert.Multiple(() =>
            {
                Assert.That(failed.State, Is.EqualTo(BluetoothScanState.ScanFailed));
                Assert.That(failed.Detail, Does.Contain("INTERNAL_ERROR"));
                Assert.That(tooOften.State, Is.EqualTo(BluetoothScanState.WaitingToStart));
                Assert.That(tooOften.Seconds, Is.EqualTo(0));
                Assert.That(notScanning.State, Is.EqualTo(BluetoothScanState.Idle), "no scan wanted, nothing to report");
            });
        }

        [Test]
        public void NothingHeardWithLocationOffOnAndroid12SuggestsLocationAfterTenSeconds()
        {
            var android = new AndroidBluetoothState(AndroidAdapterState.On, 34, null, false);
            var located = new AndroidBluetoothState(AndroidAdapterState.On, 34, null, true);
            Assert.Multiple(() =>
            {
                Assert.That(Evaluate(android, Activity(), true, 0, 9.9).State, Is.EqualTo(BluetoothScanState.Scanning));
                Assert.That(Evaluate(android, Activity(), true, 0, 10).State, Is.EqualTo(BluetoothScanState.LocationSuggested));
                Assert.That(Evaluate(android, Activity(), true, 1, 60).State, Is.EqualTo(BluetoothScanState.Scanning), "something heard: Location is not needed");
                Assert.That(Evaluate(located, Activity(), true, 0, 60).State, Is.EqualTo(BluetoothScanState.Scanning));
            });
        }

        [Test]
        public void RescanShowsForThreeSecondsThenTheCount()
        {
            var android = new AndroidBluetoothState(AndroidAdapterState.On, 34, null, true);
            BluetoothScanStatus restarted = BluetoothScanStatus.Evaluate(true, null, android, Activity(), true, 4, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
            BluetoothScanStatus later = BluetoothScanStatus.Evaluate(true, null, android, Activity(), true, 85, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
            Assert.Multiple(() =>
            {
                Assert.That(restarted.State, Is.EqualTo(BluetoothScanState.Restarted));
                Assert.That(restarted.Nearby, Is.EqualTo(4));
                Assert.That(restarted.IsProblem, Is.False);
                Assert.That(later.State, Is.EqualTo(BluetoothScanState.Scanning));
                Assert.That(later.Nearby, Is.EqualTo(85));
            });
        }

        [Test]
        public void ARescanWithTheRadioOffStillSaysOff()
        {
            var android = new AndroidBluetoothState(AndroidAdapterState.Off, 34, null, true);
            BluetoothScanStatus status = BluetoothScanStatus.Evaluate(true, null, android, Activity(), true, 0, TimeSpan.Zero, TimeSpan.Zero);
            Assert.That(status.State, Is.EqualTo(BluetoothScanState.Off));
        }

        [Test]
        public void OffAndroidTheScanIsScanningOrIdle()
        {
            Assert.Multiple(() =>
            {
                Assert.That(BluetoothScanStatus.Evaluate(true, null, null, null, true, 48, TimeSpan.FromMinutes(1), null).State, Is.EqualTo(BluetoothScanState.Scanning));
                Assert.That(BluetoothScanStatus.Evaluate(true, null, null, null, false, 0, TimeSpan.Zero, null).State, Is.EqualTo(BluetoothScanState.Idle));
                Assert.That(BluetoothScanStatus.Evaluate(true, null, null, null, true, 0, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)).State, Is.EqualTo(BluetoothScanState.Restarted));
            });
        }

        private static BluetoothScanStatus Evaluate(AndroidBluetoothState android, AndroidScanActivity? activity, bool scanning, int nearby, double age)
        {
            return BluetoothScanStatus.Evaluate(true, null, android, activity, scanning, nearby, TimeSpan.FromSeconds(age), null);
        }

        private static AndroidScanActivity Activity(bool promptUp = false, bool refused = false, string? failure = null, double wait = 0)
        {
            return new AndroidScanActivity(2, failure == null && wait == 0, promptUp, refused, failure, TimeSpan.FromSeconds(wait));
        }
    }
}
