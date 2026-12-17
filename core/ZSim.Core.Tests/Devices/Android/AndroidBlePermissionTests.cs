#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSim.Core.Devices.Android;

namespace ZSim.Core.Tests.Devices.Android
{
    /// <summary>
    /// The runtime-permission decision table per API level (public guide 9.2), the gathering of Unity's
    /// per-permission answers, and the one-line Bluetooth state the Devices screen shows.
    /// </summary>
    [TestFixture]
    public class AndroidBlePermissionTests
    {
        private static readonly string[] NearbyDevices = { AndroidBlePermissionPlan.BluetoothScan, AndroidBlePermissionPlan.BluetoothConnect };
        private static readonly string[] FineLocation = { AndroidBlePermissionPlan.AccessFineLocation };

        [TestCase(31)]
        [TestCase(33)]
        [TestCase(34)]
        [TestCase(35)]
        [TestCase(36)]
        public void Android12AndLaterAskForNearbyDevicesWithoutLocation(int api)
        {
            AndroidBlePermissionPlan plan = AndroidBlePermissionPlan.For(api);

            Assert.Multiple(() =>
            {
                Assert.That(plan.RuntimePermissions, Is.EqualTo(NearbyDevices));
                Assert.That(plan.NeedsLocationServices, Is.False);
                Assert.That(plan.UsesNearbyDevices, Is.True);
            });
        }

        [TestCase(29)]
        [TestCase(30)]
        public void Android10And11AskForFineLocationAndNeedLocationServices(int api)
        {
            AndroidBlePermissionPlan plan = AndroidBlePermissionPlan.For(api);

            Assert.Multiple(() =>
            {
                Assert.That(plan.RuntimePermissions, Is.EqualTo(FineLocation));
                Assert.That(plan.NeedsLocationServices, Is.True);
                Assert.That(plan.UsesNearbyDevices, Is.False);
            });
        }

        [TestCase(23)]
        [TestCase(28)]
        public void Android6To9AlsoUseFineLocation(int api)
        {
            Assert.That(AndroidBlePermissionPlan.For(api).RuntimePermissions, Is.EqualTo(FineLocation));
        }

        [TestCase(21)]
        [TestCase(22)]
        public void BeforeAndroid6NothingIsAskedAtRunTime(int api)
        {
            AndroidBlePermissionPlan plan = AndroidBlePermissionPlan.For(api);

            Assert.That(plan.RuntimePermissions, Is.Empty);
            Assert.That(plan.NeedsLocationServices, Is.False);
        }

        [Test]
        public void MissingKeepsTheRequestOrderAndSkipsWhatIsGranted()
        {
            AndroidBlePermissionPlan plan = AndroidBlePermissionPlan.For(34);
            var granted = new HashSet<string> { AndroidBlePermissionPlan.BluetoothScan };

            Assert.Multiple(() =>
            {
                Assert.That(plan.Missing(granted.Contains), Is.EqualTo(new[] { AndroidBlePermissionPlan.BluetoothConnect }));
                Assert.That(plan.Missing(_ => true), Is.Empty);
                Assert.That(plan.Missing(_ => false), Is.EqualTo(NearbyDevices));
                Assert.That(plan.ToString(), Is.EqualTo("API 34: BLUETOOTH_SCAN, BLUETOOTH_CONNECT"));
                Assert.That(AndroidBlePermissionPlan.For(30).ToString(), Is.EqualTo("API 30: ACCESS_FINE_LOCATION, location services on"));
            });
        }

        [Test]
        public void ARequestCompletesWhenEveryPermissionIsAnswered()
        {
            var request = new AndroidPermissionRequest(NearbyDevices);

            Assert.Multiple(() =>
            {
                Assert.That(request.IsComplete, Is.False);
                Assert.That(request.Record(AndroidBlePermissionPlan.BluetoothScan, granted: true), Is.False);
                Assert.That(request.Record(AndroidBlePermissionPlan.BluetoothScan, granted: false), Is.False, "a second answer is ignored");
                Assert.That(request.Record("android.permission.CAMERA", granted: false), Is.False, "a permission not asked for is ignored");
                Assert.That(request.Record(AndroidBlePermissionPlan.BluetoothConnect, granted: false), Is.True);
                Assert.That(request.IsComplete, Is.True);
                Assert.That(request.Denied, Is.EqualTo(new[] { AndroidBlePermissionPlan.BluetoothConnect }));
                Assert.That(request.Record(AndroidBlePermissionPlan.BluetoothConnect, granted: true), Is.False, "nothing changes once complete");
            });
        }

        [Test]
        public void AnEmptyRequestIsCompleteAndDuplicatesCountOnce()
        {
            var empty = new AndroidPermissionRequest(Array.Empty<string>());
            var duplicated = new AndroidPermissionRequest(new[] { AndroidBlePermissionPlan.AccessFineLocation, AndroidBlePermissionPlan.AccessFineLocation });

            Assert.Multiple(() =>
            {
                Assert.That(empty.IsComplete, Is.True);
                Assert.That(empty.Denied, Is.Empty);
                Assert.That(duplicated.Requested, Has.Count.EqualTo(1));
                Assert.That(duplicated.Record(AndroidBlePermissionPlan.AccessFineLocation, granted: true), Is.True);
                Assert.That(duplicated.Denied, Is.Empty);
            });
        }

        [Test]
        public void TheBluetoothStateSaysTheFirstThingToFix()
        {
            Assert.Multiple(() =>
            {
                Assert.That(State(AndroidAdapterState.On, 34).Describe(), Is.EqualTo("Bluetooth on"));
                Assert.That(State(AndroidAdapterState.On, 34).CanScan, Is.True);
                Assert.That(State(AndroidAdapterState.Off, 34).Describe(), Does.StartWith("Bluetooth is off"));
                Assert.That(State(AndroidAdapterState.TurningOn, 34).Describe(), Does.StartWith("Bluetooth is turning on"));
                Assert.That(State(AndroidAdapterState.Unsupported, 34).Describe(), Is.EqualTo("This phone has no Bluetooth LE"));
                Assert.That(State(AndroidAdapterState.On, 34, missing: NearbyDevices).Describe(), Is.EqualTo("Allow Nearby devices to find your bike"));
                Assert.That(State(AndroidAdapterState.On, 30, missing: FineLocation).Describe(), Does.StartWith("Allow location"));
                Assert.That(State(AndroidAdapterState.On, 30, location: false).Describe(), Does.StartWith("Turn on Location"));
                Assert.That(State(AndroidAdapterState.On, 30, location: false).CanScan, Is.False);
                Assert.That(State(AndroidAdapterState.On, 34, location: false).CanScan, Is.True, "Android 12+ scans without location services");
                Assert.That(State(AndroidAdapterState.Off, 30, missing: FineLocation, location: false).Describe(), Does.StartWith("Bluetooth is off"), "the adapter first");
                Assert.That(State(AndroidAdapterState.On, 34, unavailable: "this device has no Bluetooth LE").Describe(), Is.EqualTo("Bluetooth unavailable: this device has no Bluetooth LE"));
                Assert.That(State(AndroidAdapterState.On, 34, unavailable: "x").IsAdapterPresent, Is.False);
            });
        }

        private static AndroidBluetoothState State(AndroidAdapterState adapter, int api, string[]? missing = null, bool location = true, string? unavailable = null)
        {
            return new AndroidBluetoothState(adapter, api, missing, location, unavailable);
        }
    }
}
