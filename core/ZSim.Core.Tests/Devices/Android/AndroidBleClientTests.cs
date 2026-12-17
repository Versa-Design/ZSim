#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Android;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Diagnostics;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices.Android
{
    /// <summary>
    /// The core side of the Android plugin against a scripted plugin: the shared scan (union, coalescing, throttle, retry,
    /// refresh), the permission flow, connecting (normalised address, 133 policy, timeouts, cancellation), GATT round trips,
    /// notifications, disconnection, malformed lines and disposal, with every callback going through a queued dispatcher.
    /// </summary>
    [TestFixture]
    public class AndroidBleClientTests
    {
        private const string Address = "C8:10:2E:00:00:01";
        private const string Ftms = "00001826-0000-1000-8000-00805f9b34fb";
        private const string HeartRate = "0000180d-0000-1000-8000-00805f9b34fb";
        private const string ControlPoint = "00002ad9-0000-1000-8000-00805f9b34fb";

        private static readonly BleScanFilter BikeFilter = new BleScanFilter(new[] { KnownUuids.FtmsService }, new[] { "ZInfinity", "ZBike2.0" });
        private static readonly BleScanFilter HeartRateFilter = new BleScanFilter(new[] { KnownUuids.HeartRateService }, null);
        private static readonly BleScanFilter Everything = new BleScanFilter(null, null);

        [Test]
        public void ThePluginIsInitialisedWithItsTimeouts()
        {
            var f = new Fixture();

            Assert.Multiple(() =>
            {
                Assert.That(f.Plugin.InitializeCount, Is.EqualTo(1));
                Assert.That(f.Plugin.Timeouts, Is.EqualTo((8000, 15000, 3000)));
                Assert.That(f.Client.InitializationError, Is.Null);
                Assert.That(f.Client.AdapterState, Is.EqualTo(AndroidAdapterState.On));
            });
        }

        [Test]
        public void APluginThatCannotStartLeavesScansIdleAndRefusesConnections()
        {
            var f = new Fixture(plugin => plugin.InitializeFailure = "this device has no Bluetooth LE");
            using IDisposable scan = f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Advance(TimeSpan.FromSeconds(1));
            Task<IGattClient> connect = f.Client.Connector.ConnectAsync(Address, CancellationToken.None);

            Assert.Multiple(() =>
            {
                Assert.That(f.Client.InitializationError, Is.EqualTo("this device has no Bluetooth LE"));
                Assert.That(f.Client.AdapterState, Is.EqualTo(AndroidAdapterState.Unsupported));
                Assert.That(f.Plugin.ScanStarts, Is.Empty);
                Assert.That(Error(connect).Error, Is.EqualTo(AndroidBleError.Unsupported));
                Assert.That(f.Client.Log.Snapshot().Any(entry => entry.Level == LogLevel.Error && entry.Message.Contains("no Bluetooth LE")), Is.True);
            });
        }

        [Test]
        public void SubscriptionsMadeTogetherCostOneScanStartWithTheUnionOfTheirFilters()
        {
            var f = new Fixture();
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Client.Scanner.StartScan(HeartRateFilter, _ => { });
            f.Pump();
            Assert.That(f.Plugin.ScanStarts, Is.Empty, "a start waits for the restart delay");

            f.Advance(TimeSpan.FromMilliseconds(200));

            AndroidScanCall start = f.Plugin.ScanStarts.Single();
            Assert.Multiple(() =>
            {
                Assert.That(start.ServiceUuids, Is.EquivalentTo(new[] { Ftms, HeartRate }));
                Assert.That(start.Names, Is.EquivalentTo(new[] { "ZInfinity", "ZBike2.0" }));
                Assert.That(start.Mode, Is.EqualTo(AndroidBleProtocol.ScanModeLowLatency));
                Assert.That(f.Client.IsScanning, Is.True);
            });
        }

        [Test]
        public void ASubscriptionWithoutCriteriaScansWithoutFilters()
        {
            var f = new Fixture();
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Client.Scanner.StartScan(Everything, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(200));

            AndroidScanCall start = f.Plugin.ScanStarts.Single();
            Assert.That(start.ServiceUuids, Is.Empty);
            Assert.That(start.Names, Is.Empty);
        }

        [Test]
        public void ScanResultsReachOnlyTheMatchingSubscriptionsThroughTheDispatcher()
        {
            var f = new Fixture();
            var bikes = new List<BleAdvertisement>();
            var sensors = new List<BleAdvertisement>();
            f.Client.Scanner.StartScan(BikeFilter, bikes.Add);
            f.Client.Scanner.StartScan(HeartRateFilter, sensors.Add);
            f.Advance(TimeSpan.FromMilliseconds(200));

            f.Plugin.Emit(AndroidBleEvent.FormatScan(Address, -58, true, "ZInfinity", new[] { KnownUuids.FtmsService, BleUuid.FromUInt16(0x1818) }, null));
            f.Plugin.Emit(AndroidBleEvent.FormatScan("E4:5F:01:AA:BB:CC", -70, true, "HR Strap", new[] { KnownUuids.HeartRateService }, null));
            f.Plugin.Emit(AndroidBleEvent.FormatScan("11:22:33:44:55:66", -90, false, null, null, null));
            Assert.That(bikes.Count + sensors.Count, Is.Zero, "nothing is delivered on the plugin thread");
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(bikes.Select(advertisement => advertisement.LocalName), Is.EqualTo(new[] { "ZInfinity" }));
                Assert.That(bikes[0].PlatformId, Is.EqualTo(Address));
                Assert.That(bikes[0].Rssi, Is.EqualTo(-58));
                Assert.That(sensors.Select(advertisement => advertisement.LocalName), Is.EqualTo(new[] { "HR Strap" }));
            });
        }

        [Test]
        public void DisposingTheLastSubscriptionStopsTheScanAtOnce()
        {
            var f = new Fixture();
            IDisposable bike = f.Client.Scanner.StartScan(BikeFilter, _ => { });
            IDisposable nearby = f.Client.Scanner.StartScan(Everything, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(200));

            nearby.Dispose();
            bike.Dispose();
            bike.Dispose();

            Assert.Multiple(() =>
            {
                Assert.That(f.Plugin.ScanStops, Is.EqualTo(1));
                Assert.That(f.Client.IsScanning, Is.False);
                Assert.That(f.Client.ScanSubscriptionCount, Is.Zero);
            });
            f.Advance(TimeSpan.FromSeconds(1));
            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(1), "no restart once nobody scans");
        }

        [Test]
        public void ANarrowerSetOfSubscriptionsRestartsTheScanWithTheNarrowerFilter()
        {
            var f = new Fixture();
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            IDisposable nearby = f.Client.Scanner.StartScan(Everything, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(200));

            nearby.Dispose();
            f.Advance(TimeSpan.FromMilliseconds(200));

            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(2));
            Assert.That(f.Plugin.ScanStarts[1].ServiceUuids, Is.EqualTo(new[] { Ftms }));
        }

        [Test]
        public void ScanStartsStayWithinFivePerThirtySeconds()
        {
            var f = new Fixture();
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            IDisposable? toggled = null;
            for (int second = 0; second < 12; second++)
            {
                if (toggled == null)
                {
                    toggled = f.Client.Scanner.StartScan(Everything, _ => { });
                }
                else
                {
                    toggled.Dispose();
                    toggled = null;
                }

                f.Advance(TimeSpan.FromSeconds(1));
            }

            List<TimeSpan> starts = f.Plugin.ScanStarts.Select(call => call.At).ToList();
            for (int i = 5; i < starts.Count; i++)
            {
                Assert.That(starts[i] - starts[i - 5], Is.GreaterThanOrEqualTo(TimeSpan.FromSeconds(30)), "start " + (i + 1));
            }

            Assert.That(starts, Has.Count.EqualTo(5), "the sixth change waits for the window");
            Assert.That(f.Client.Log.Snapshot().Any(entry => entry.Message.Contains("deferred")), Is.True);

            f.Advance(TimeSpan.FromSeconds(31));
            Assert.That(f.Plugin.ScanStarts.Count, Is.EqualTo(6), "the last wanted filter starts once the window allows it");
            Assert.That(f.Plugin.ScanStarts.Last().ServiceUuids, Is.EqualTo(new[] { Ftms }), "subscriptions at the end: the bike only");
        }

        [Test]
        public void AFailedScanIsRetriedAfterTheRetryDelay()
        {
            var f = new Fixture();
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(200));

            f.Plugin.Emit(AndroidBleEvent.FormatScanFailed(2));
            f.Advance(TimeSpan.FromSeconds(1.9));
            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(1));
            Assert.That(f.Client.IsScanning, Is.False);

            f.Advance(TimeSpan.FromSeconds(0.5));
            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(2));
            Assert.That(f.Client.Log.Snapshot().Any(entry => entry.Message.Contains("SCAN_FAILED_APPLICATION_REGISTRATION_FAILED")), Is.True);
        }

        [Test]
        public void AScanThePluginRefusesIsRetried()
        {
            var f = new Fixture();
            f.Plugin.NextResult = AndroidBlePluginCodes.AdapterOff;
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(200));
            Assert.That(f.Client.IsScanning, Is.False);

            f.Advance(TimeSpan.FromSeconds(2.5));
            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(2));
            Assert.That(f.Client.IsScanning, Is.True);
        }

        [Test]
        public void ScanningWaitsForBluetoothAndResumesWhenItComesBack()
        {
            var f = new Fixture(plugin => plugin.AdapterState = (int)AndroidAdapterState.Off);
            var changes = new List<AndroidAdapterState>();
            f.Client.AdapterStateChanged += changes.Add;
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Advance(TimeSpan.FromSeconds(1));
            Assert.That(f.Plugin.ScanStarts, Is.Empty);

            f.Plugin.Emit(AndroidBleEvent.FormatAdapter(AndroidAdapterState.On));
            f.Advance(TimeSpan.FromMilliseconds(200));
            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(1));

            f.Plugin.Emit(AndroidBleEvent.FormatAdapter(AndroidAdapterState.Off));
            f.Pump();
            Assert.That(f.Client.IsScanning, Is.False, "the radio took the OS scan with it");
            f.Plugin.Emit(AndroidBleEvent.FormatAdapter(AndroidAdapterState.On));
            f.Advance(TimeSpan.FromMilliseconds(200));

            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(2));
            Assert.That(changes, Is.EqualTo(new[] { AndroidAdapterState.On, AndroidAdapterState.Off, AndroidAdapterState.On }));
        }

        [Test]
        public void MissingPermissionsAreRequestedBeforeTheFirstScanThatStartsOnceGranted()
        {
            var f = new Fixture();
            f.Permissions.NotGranted.AddRange(new[] { AndroidBlePermissionPlan.BluetoothScan, AndroidBlePermissionPlan.BluetoothConnect });
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Advance(TimeSpan.FromSeconds(1));

            Assert.That(f.Permissions.Requests, Is.EqualTo(1));
            Assert.That(f.Plugin.ScanStarts, Is.Empty, "no scan before the rider answers");
            f.Client.Scanner.StartScan(HeartRateFilter, _ => { });
            f.Advance(TimeSpan.FromSeconds(1));
            Assert.That(f.Permissions.Requests, Is.EqualTo(1), "one prompt at a time");

            f.Permissions.Grant();
            f.Advance(TimeSpan.FromMilliseconds(300));
            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(1));
        }

        [Test]
        public void DeniedPermissionsBlockScanningUntilTheNextScanRequest()
        {
            var f = new Fixture();
            var denied = new List<IReadOnlyList<string>>();
            f.Client.PermissionsDenied += denied.Add;
            f.Permissions.NotGranted.Add(AndroidBlePermissionPlan.AccessFineLocation);
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(200));

            f.Permissions.Deny();
            f.Advance(TimeSpan.FromSeconds(5));
            Assert.Multiple(() =>
            {
                Assert.That(denied.Single(), Is.EqualTo(new[] { AndroidBlePermissionPlan.AccessFineLocation }));
                Assert.That(f.Client.IsBlockedByPermissions, Is.True);
                Assert.That(f.Permissions.Requests, Is.EqualTo(1), "no nagging");
                Assert.That(f.Plugin.ScanStarts, Is.Empty);
            });

            f.Client.Scanner.StartScan(Everything, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(200));
            Assert.That(f.Permissions.Requests, Is.EqualTo(2), "a new scan request asks again");
        }

        [Test]
        public void APromptThatNeverAnswersCountsAsDeniedAfterTheTimeout()
        {
            var f = new Fixture();
            f.Permissions.NotGranted.Add(AndroidBlePermissionPlan.BluetoothScan);
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(200));

            f.Advance(TimeSpan.FromMinutes(2.1));

            Assert.That(f.Client.IsBlockedByPermissions, Is.True);
            Assert.That(f.Client.Log.Snapshot().Any(entry => entry.Message.Contains("abandoned")), Is.True);
        }

        [Test]
        public void AGrantThatArrivesAfterThePromptTimedOutStillStartsTheWaitingScan()
        {
            var f = new Fixture();
            f.Permissions.NotGranted.Add(AndroidBlePermissionPlan.BluetoothScan);
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(200));
            f.Advance(TimeSpan.FromMinutes(2.1));
            Assert.That(f.Client.IsBlockedByPermissions, Is.True);

            f.Permissions.Grant();
            f.Advance(TimeSpan.FromMilliseconds(300));

            Assert.That(f.Client.IsBlockedByPermissions, Is.False);
            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(1));
            Assert.That(f.Permissions.Requests, Is.EqualTo(1));
        }

        [Test]
        public void RestartScanStopsTheRunningScanAndStartsItAgain()
        {
            var f = new Fixture();
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Client.Scanner.StartScan(Everything, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(300));
            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(1));
            int stops = f.Plugin.ScanStops;

            f.Client.RestartScan();
            Assert.That(f.Plugin.ScanStops, Is.EqualTo(stops + 1), "stopped at once");
            Assert.That(f.Client.IsScanning, Is.False);
            f.Advance(TimeSpan.FromMilliseconds(300));

            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(2), "started again with the same filter");
            Assert.That(f.Plugin.ScanStarts[1].ServiceUuids, Is.EqualTo(f.Plugin.ScanStarts[0].ServiceUuids));
            Assert.That(f.Client.Log.Snapshot().Any(entry => entry.Message.Contains("restarted by the rider")), Is.True);
        }

        [Test]
        public void RestartsBeyondFivePerWindowWaitAndTheActivitySaysHowLong()
        {
            var f = new Fixture();
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(300));
            for (int i = 0; i < 5; i++)
            {
                f.Client.RestartScan();
                f.Advance(TimeSpan.FromSeconds(1));
            }

            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(5));
            AndroidScanActivity waiting = f.Client.ScanActivity;
            Assert.That(waiting.ThrottleWait, Is.GreaterThan(TimeSpan.FromSeconds(20)).And.LessThanOrEqualTo(TimeSpan.FromSeconds(31)));
            Assert.That(waiting.OsScanRunning, Is.False);

            f.Advance(TimeSpan.FromSeconds(30));
            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(6));
            Assert.That(f.Client.ScanActivity.ThrottleWait, Is.EqualTo(TimeSpan.Zero));
            Assert.That(f.Client.ScanActivity.OsScanRunning, Is.True);
        }

        [Test]
        public void AScanFailureStaysInTheActivityUntilAStartSucceeds()
        {
            var f = new Fixture();
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(200));
            f.Plugin.Emit(AndroidBleEvent.FormatScanFailed(3));
            f.Pump();
            Assert.That(f.Client.ScanActivity.LastFailure, Does.Contain("SCAN_FAILED_INTERNAL_ERROR"));

            f.Advance(TimeSpan.FromSeconds(2.5));
            Assert.That(f.Client.ScanActivity.LastFailure, Is.Null, "the retry started");

            f.Plugin.NextResult = AndroidBlePluginCodes.AdapterOff;
            f.Client.RestartScan();
            f.Advance(TimeSpan.FromMilliseconds(300));
            Assert.That(f.Client.ScanActivity.LastFailure, Is.Not.Null, "a refused start is a failure too");
        }

        [Test]
        public void RestartScanAsksAgainForRefusedPermissionsAndTheActivityShowsThePrompt()
        {
            var f = new Fixture();
            f.Permissions.NotGranted.Add(AndroidBlePermissionPlan.BluetoothScan);
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(200));
            Assert.That(f.Client.ScanActivity.PermissionPromptUp, Is.True);
            f.Permissions.Deny();
            f.Advance(TimeSpan.FromMilliseconds(200));
            Assert.That(f.Client.ScanActivity.PermissionRefused, Is.True);
            Assert.That(f.Client.ScanActivity.PermissionPromptUp, Is.False);

            f.Client.RestartScan();
            f.Advance(TimeSpan.FromMilliseconds(300));
            Assert.That(f.Permissions.Requests, Is.EqualTo(2));
            f.Permissions.Grant();
            f.Advance(TimeSpan.FromMilliseconds(300));
            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(1));
            Assert.That(f.Client.ScanActivity.PermissionRefused, Is.False);
        }

        [Test]
        public void ConnectPassesTheNormalisedAddressAndTheRetryPolicy()
        {
            var f = new Fixture();
            Task<IGattClient> connect = f.Client.Connector.ConnectAsync("c8-10-2e-00-00-01", CancellationToken.None);

            AndroidConnectCall call = f.Plugin.Connects.Single();
            Assert.Multiple(() =>
            {
                Assert.That(call.Address, Is.EqualTo(Address));
                Assert.That(call.TimeoutMs, Is.EqualTo(10000));
                Assert.That(call.Retries, Is.EqualTo(1));
                Assert.That(call.RetryDelayMs, Is.EqualTo(300));
            });

            f.Plugin.EmitConnected(call.Connection, AndroidBleProtocol.BondBonded, attempts: 2);
            Assert.That(connect.IsCompleted, Is.False, "the event is handled through the dispatcher");
            f.Pump();

            var client = (AndroidGattClient)connect.Result;
            Assert.Multiple(() =>
            {
                Assert.That(client.PlatformId, Is.EqualTo(Address));
                Assert.That(client.IsBonded, Is.True);
                Assert.That(client.ConnectAttempts, Is.EqualTo(2));
                Assert.That(client.Mtu, Is.EqualTo(AndroidBleProtocol.DefaultAttMtu));
                Assert.That(f.Client.ConnectionCount, Is.EqualTo(1));
                Assert.That(f.Client.Log.Snapshot().Any(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("bonded")), Is.True);
            });
        }

        [Test]
        public void AGatt133ConnectFailureIsReportedWithItsStatus()
        {
            var f = new Fixture();
            Task<IGattClient> connect = f.Client.Connector.ConnectAsync(Address, CancellationToken.None);
            f.Plugin.EmitDisconnected(f.Plugin.Connects.Single().Connection, 133, wasConnected: false);
            f.Pump();

            AndroidBleException error = Error(connect);
            Assert.Multiple(() =>
            {
                Assert.That(error.Error, Is.EqualTo(AndroidBleError.ConnectFailed));
                Assert.That(error.IsGattError133, Is.True);
                Assert.That(error.Message, Does.Contain("GATT_ERROR (133)"));
                Assert.That(f.Client.ConnectionCount, Is.Zero);
            });
        }

        [Test]
        public void ThePluginsConnectTimeoutIsATimeoutError()
        {
            var f = new Fixture();
            Task<IGattClient> connect = f.Client.Connector.ConnectAsync(Address, CancellationToken.None);
            f.Plugin.EmitDisconnected(f.Plugin.Connects.Single().Connection, AndroidBlePluginCodes.Timeout, wasConnected: false);
            f.Pump();

            Assert.That(Error(connect).Error, Is.EqualTo(AndroidBleError.Timeout));
        }

        [Test]
        public void AConnectWithoutAnswerTimesOutAndALateConnectionIsClosedAgain()
        {
            var f = new Fixture();
            Task<IGattClient> connect = f.Client.Connector.ConnectAsync(Address, CancellationToken.None);
            int connection = f.Plugin.Connects.Single().Connection;

            f.Advance(TimeSpan.FromSeconds(14.9));
            Assert.That(connect.IsCompleted, Is.False);
            f.Advance(TimeSpan.FromSeconds(0.2));

            Assert.That(connect.Exception?.InnerException, Is.TypeOf<TimeoutException>());
            Assert.That(f.Plugin.Disconnects, Is.EqualTo(new[] { connection }));

            f.Plugin.EmitConnected(connection);
            f.Pump();
            Assert.That(f.Plugin.Disconnects, Is.EqualTo(new[] { connection, connection }));
            Assert.That(f.Client.ConnectionCount, Is.Zero);
        }

        [Test]
        public void CancellingAConnectAbandonsTheAttempt()
        {
            var f = new Fixture();
            using var cancellation = new CancellationTokenSource();
            Task<IGattClient> connect = f.Client.Connector.ConnectAsync(Address, cancellation.Token);
            int connection = f.Plugin.Connects.Single().Connection;

            cancellation.Cancel();
            f.Pump();

            Assert.That(connect.IsCanceled, Is.True);
            Assert.That(f.Plugin.Disconnects, Is.EqualTo(new[] { connection }));
            f.Plugin.EmitDisconnected(connection, 0, requested: true, wasConnected: false);
            f.Pump();
            Assert.That(f.Diagnostics.Any(note => note.Contains("malformed")), Is.False);
        }

        [Test]
        public void ConnectRejectsAMalformedAddress()
        {
            var f = new Fixture();

            Assert.That(() => f.Client.Connector.ConnectAsync("ZInfinity", CancellationToken.None).GetAwaiter().GetResult(), Throws.ArgumentException);
            Assert.That(f.Plugin.Connects, Is.Empty);
        }

        [Test]
        public void ConnectFailsAtOnceWhenBluetoothIsOff()
        {
            var f = new Fixture(plugin => plugin.AdapterState = (int)AndroidAdapterState.Off);

            Assert.That(Error(f.Client.Connector.ConnectAsync(Address, CancellationToken.None)).Error, Is.EqualTo(AndroidBleError.AdapterOff));
            Assert.That(f.Plugin.Connects, Is.Empty);
        }

        [Test]
        public void ConnectAsksForPermissionsAndFailsWhenTheyAreDenied()
        {
            var f = new Fixture();
            f.Permissions.NotGranted.Add(AndroidBlePermissionPlan.BluetoothConnect);
            Task<IGattClient> connect = f.Client.Connector.ConnectAsync(Address, CancellationToken.None);
            Assert.That(f.Permissions.IsPromptOpen, Is.True);

            f.Permissions.Deny();
            f.Pump();

            Assert.That(Error(connect).Error, Is.EqualTo(AndroidBleError.PermissionDenied));
            Assert.That(f.Plugin.Connects, Is.Empty);
        }

        [Test]
        public void ConnectContinuesOnceThePermissionsAreGranted()
        {
            var f = new Fixture();
            f.Permissions.NotGranted.Add(AndroidBlePermissionPlan.BluetoothConnect);
            Task<IGattClient> connect = f.Client.Connector.ConnectAsync(Address, CancellationToken.None);

            f.Permissions.Grant();
            f.Pump();
            f.Plugin.EmitConnected(f.Plugin.Connects.Single().Connection);
            f.Pump();

            Assert.That(connect.Status, Is.EqualTo(TaskStatus.RanToCompletion));
        }

        [Test]
        public void GattOperationsCarryTheirArgumentsAndResults()
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();

            Task<int> mtu = client.RequestMtuAsync(185, CancellationToken.None);
            AndroidOperationCall mtuCall = f.Plugin.LastOperation;
            f.Plugin.EmitDone(mtuCall, value: 185);
            f.Pump();

            Task<GattServiceCollection> discovery = client.DiscoverAsync(CancellationToken.None);
            AndroidOperationCall discoverCall = f.Plugin.LastOperation;
            f.Plugin.EmitDone(discoverCall, value: 3, text: AndroidBleProtocolTests.InfinityServices);
            f.Pump();
            GattCharacteristic range = discovery.Result.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsSupportedResistanceLevelRange)!;
            GattCharacteristic controlPoint = discovery.Result.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsControlPoint)!;

            Task<byte[]> read = client.ReadAsync(range, CancellationToken.None);
            AndroidOperationCall readCall = f.Plugin.LastOperation;
            f.Plugin.EmitDone(readCall, text: "000014000100");
            f.Pump();

            Task write = client.WriteAsync(controlPoint, new byte[] { 0x00 }, true, CancellationToken.None);
            AndroidOperationCall writeCall = f.Plugin.LastOperation;
            f.Plugin.EmitDone(writeCall);
            f.Pump();

            Task subscribe = client.SubscribeAsync(controlPoint, indicate: true, _ => { }, CancellationToken.None);
            AndroidOperationCall subscribeCall = f.Plugin.LastOperation;
            f.Plugin.EmitDone(subscribeCall);
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(mtuCall.Kind, Is.EqualTo("mtu"));
                Assert.That(mtuCall.Number, Is.EqualTo(185));
                Assert.That(mtu.Result, Is.EqualTo(185));
                Assert.That(client.Mtu, Is.EqualTo(185));
                Assert.That(discoverCall.Kind, Is.EqualTo("discover"));
                Assert.That(discoverCall.Flag, Is.False, "no cache refresh by default");
                Assert.That(discovery.Result.Count, Is.EqualTo(3));
                Assert.That(readCall.Service, Is.EqualTo(Ftms));
                Assert.That(readCall.Characteristic, Is.EqualTo("00002ad6-0000-1000-8000-00805f9b34fb"));
                Assert.That(read.Result, Is.EqualTo(new byte[] { 0x00, 0x00, 0x14, 0x00, 0x01, 0x00 }));
                Assert.That(writeCall.Characteristic, Is.EqualTo(ControlPoint));
                Assert.That(writeCall.Hex, Is.EqualTo("00"));
                Assert.That(writeCall.Flag, Is.True);
                Assert.That(write.Status, Is.EqualTo(TaskStatus.RanToCompletion));
                Assert.That(subscribeCall.Kind, Is.EqualTo("notify"));
                Assert.That(subscribeCall.Number, Is.EqualTo(AndroidBleProtocol.NotifyIndications));
                Assert.That(subscribe.Status, Is.EqualTo(TaskStatus.RanToCompletion));
                Assert.That(f.Plugin.Operations.Select(call => call.Operation), Is.Unique, "every operation has its own number");
                Assert.That(f.Client.PendingOperationCount, Is.Zero);
            });
        }

        [Test]
        public void NotificationsReachTheSubscriberAsFreshArraysThroughTheDispatcher()
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();
            GattCharacteristic bikeData = new GattCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData, GattCharacteristicProperties.Notify);
            var values = new List<byte[]>();
            Task subscribe = client.SubscribeAsync(bikeData, indicate: false, values.Add, CancellationToken.None);
            AndroidOperationCall call = f.Plugin.LastOperation;

            // A value can arrive before the CCCD callback: the subscriber is registered first.
            f.Plugin.Emit(AndroidBleEvent.FormatNotify(client.Connection, KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData, new byte[] { 0x74, 0x08 }));
            f.Plugin.EmitDone(call);
            f.Plugin.Emit(AndroidBleEvent.FormatNotify(client.Connection, KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData, new byte[] { 0x74, 0x08 }));
            Assert.That(values, Is.Empty, "nothing is delivered on the plugin thread");
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(call.Number, Is.EqualTo(AndroidBleProtocol.NotifyNotifications));
                Assert.That(subscribe.Status, Is.EqualTo(TaskStatus.RanToCompletion));
                Assert.That(values, Has.Count.EqualTo(2));
                Assert.That(values[0], Is.EqualTo(new byte[] { 0x74, 0x08 }));
                Assert.That(values[0], Is.Not.SameAs(values[1]));
            });
        }

        [Test]
        public void ANotificationWithoutServiceStillFindsItsSubscriber()
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();
            var values = new List<byte[]>();
            client.SubscribeAsync(new GattCharacteristic(KnownUuids.ZycleService, KnownUuids.ZycleInformation, GattCharacteristicProperties.Notify), false, values.Add, CancellationToken.None);
            f.Plugin.EmitDone(f.Plugin.LastOperation);
            f.Plugin.Emit("notify" + AndroidBleProtocol.FieldSeparator + client.Connection + AndroidBleProtocol.FieldSeparator + AndroidBleProtocol.FieldSeparator
                + "db6d0001-a18d-44ae-90f1-38d01dec8f51" + AndroidBleProtocol.FieldSeparator + "00fa");
            f.Pump();

            Assert.That(values.Single(), Is.EqualTo(new byte[] { 0x00, 0xFA }));
        }

        [Test]
        public void UnsubscribeWritesTheCccdBackAndStopsTheValues()
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();
            var characteristic = new GattCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData, GattCharacteristicProperties.Notify);
            var values = new List<byte[]>();
            client.SubscribeAsync(characteristic, false, values.Add, CancellationToken.None);
            f.Plugin.EmitDone(f.Plugin.LastOperation);
            f.Pump();

            Task unsubscribe = client.UnsubscribeAsync(characteristic, CancellationToken.None);
            AndroidOperationCall call = f.Plugin.LastOperation;
            f.Plugin.Emit(AndroidBleEvent.FormatNotify(client.Connection, KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData, new byte[] { 1 }));
            f.Plugin.EmitDone(call);
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(call.Number, Is.EqualTo(AndroidBleProtocol.NotifyOff));
                Assert.That(unsubscribe.Status, Is.EqualTo(TaskStatus.RanToCompletion));
                Assert.That(values, Is.Empty);
                Assert.That(client.UnsubscribeAsync(characteristic, CancellationToken.None).IsCompleted, Is.True, "not subscribed: completes at once");
            });
        }

        [Test]
        public void AGattErrorStatusFailsTheOperationWithThatStatus()
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();
            Task write = client.WriteAsync(new GattCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsControlPoint, GattCharacteristicProperties.Write), new byte[] { 0x04, 0x96 }, true, CancellationToken.None);
            f.Plugin.EmitDone(f.Plugin.LastOperation, status: 0x03);
            f.Pump();

            AndroidBleException error = Error(write);
            Assert.That(error.Error, Is.EqualTo(AndroidBleError.GattError));
            Assert.That(error.Status, Is.EqualTo(3));
            Assert.That(error.Message, Does.Contain("GATT_WRITE_NOT_PERMITTED"));
        }

        [Test]
        public void AFailedSubscriptionForgetsItsCallback()
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();
            var characteristic = new GattCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData, GattCharacteristicProperties.Notify);
            var values = new List<byte[]>();
            Task subscribe = client.SubscribeAsync(characteristic, false, values.Add, CancellationToken.None);
            f.Plugin.EmitDone(f.Plugin.LastOperation, status: AndroidBlePluginCodes.NotFound);
            f.Pump();
            f.Plugin.Emit(AndroidBleEvent.FormatNotify(client.Connection, KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData, new byte[] { 1 }));
            f.Pump();

            Assert.That(Error(subscribe).Error, Is.EqualTo(AndroidBleError.NotFound));
            Assert.That(values, Is.Empty);
        }

        [Test]
        public void AnOperationTheStackRefusesFailsAtOnce()
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();
            f.Plugin.NextResult = AndroidBlePluginCodes.Busy;

            Task write = client.WriteAsync(new GattCharacteristic(KnownUuids.ZycleService, KnownUuids.ZycleCommand, GattCharacteristicProperties.WriteWithoutResponse), new byte[] { 0x00, 0x01 }, false, CancellationToken.None);

            Assert.That(Error(write).Error, Is.EqualTo(AndroidBleError.Busy));
            Assert.That(f.Client.PendingOperationCount, Is.Zero);
        }

        [Test]
        public void AnOperationWithoutAnswerTimesOutAndItsLateAnswerIsIgnored()
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();
            Task<byte[]> read = client.ReadAsync(new GattCharacteristic(KnownUuids.DeviceInformationService, KnownUuids.SerialNumber, GattCharacteristicProperties.Read), CancellationToken.None);
            AndroidOperationCall call = f.Plugin.LastOperation;

            f.Advance(TimeSpan.FromSeconds(12.9));
            Assert.That(read.IsCompleted, Is.False);
            f.Advance(TimeSpan.FromSeconds(0.2));
            Assert.That(read.Exception?.InnerException, Is.TypeOf<TimeoutException>());

            f.Plugin.EmitDone(call, text: "00");
            f.Pump();
            Assert.That(f.Client.Log.Snapshot().Any(entry => entry.Message.Contains("late answer")), Is.True);
        }

        [Test]
        public void CancellingAnOperationLeavesItsLateAnswerHarmless()
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();
            using var cancellation = new CancellationTokenSource();
            Task<byte[]> read = client.ReadAsync(new GattCharacteristic(KnownUuids.DeviceInformationService, KnownUuids.ModelNumber, GattCharacteristicProperties.Read), cancellation.Token);
            AndroidOperationCall call = f.Plugin.LastOperation;

            cancellation.Cancel();
            f.Pump();
            f.Plugin.EmitDone(call, text: "5a");
            f.Pump();

            Assert.That(read.IsCanceled, Is.True);
            Assert.That(f.Client.PendingOperationCount, Is.Zero);
        }

        [Test]
        public void ALinkLossRaisesDisconnectedOnceAndFailsWhatIsPending()
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();
            var reasons = new List<BleDisconnectReason>();
            client.Disconnected += reasons.Add;
            Task<byte[]> read = client.ReadAsync(new GattCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsSupportedPowerRange, GattCharacteristicProperties.Read), CancellationToken.None);

            f.Plugin.EmitDisconnected(client.Connection, 0x08);
            f.Plugin.EmitDisconnected(client.Connection, 0x08);
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(reasons, Is.EqualTo(new[] { BleDisconnectReason.LinkLoss }));
                Assert.That(Error(read).Error, Is.EqualTo(AndroidBleError.Disconnected));
                Assert.That(client.IsConnected, Is.False);
                Assert.That(f.Client.ConnectionCount, Is.Zero);
                Assert.That(Error(client.ReadAsync(new GattCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsSupportedPowerRange, GattCharacteristicProperties.Read), CancellationToken.None)).Error, Is.EqualTo(AndroidBleError.NotConnected));
            });
        }

        [TestCase(19, BleDisconnectReason.RemoteRequest)]
        [TestCase(133, BleDisconnectReason.Error)]
        [TestCase(AndroidBlePluginCodes.AdapterOff, BleDisconnectReason.Error)]
        public void TheDisconnectionStatusGivesTheReason(int status, BleDisconnectReason expected)
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();
            var reasons = new List<BleDisconnectReason>();
            client.Disconnected += reasons.Add;

            f.Plugin.EmitDisconnected(client.Connection, status);
            f.Pump();

            Assert.That(reasons, Is.EqualTo(new[] { expected }));
        }

        [Test]
        public void DisconnectAsyncClosesTheLinkAndReportsALocalRequest()
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();
            var reasons = new List<BleDisconnectReason>();
            client.Disconnected += reasons.Add;

            Task disconnect = client.DisconnectAsync();
            Assert.That(f.Plugin.Disconnects, Is.EqualTo(new[] { client.Connection }));
            Assert.That(disconnect.IsCompleted, Is.False);
            f.Plugin.EmitDisconnected(client.Connection, 0, requested: true);
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(disconnect.Status, Is.EqualTo(TaskStatus.RanToCompletion));
                Assert.That(reasons, Is.EqualTo(new[] { BleDisconnectReason.LocalRequest }));
                Assert.That(f.Client.ConnectionCount, Is.Zero);
                Assert.That(client.DisconnectAsync().IsCompleted, Is.True, "idempotent");
            });
        }

        [Test]
        public void DisconnectAsyncCompletesEvenWhenThePluginNeverAnswers()
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();
            var reasons = new List<BleDisconnectReason>();
            client.Disconnected += reasons.Add;

            Task disconnect = client.DisconnectAsync();
            f.Advance(TimeSpan.FromSeconds(8.2));

            Assert.That(disconnect.Status, Is.EqualTo(TaskStatus.RanToCompletion));
            Assert.That(reasons, Is.EqualTo(new[] { BleDisconnectReason.LocalRequest }));
            Assert.That(f.Client.ConnectionCount, Is.Zero);
        }

        [Test]
        public void UnsolicitedMtuAndBondEventsUpdateTheConnection()
        {
            var f = new Fixture();
            AndroidGattClient client = f.Connect();

            f.Plugin.Emit(AndroidBleEvent.FormatMtu(client.Connection, 247));
            f.Plugin.Emit(AndroidBleEvent.FormatBond(Address, AndroidBleProtocol.BondBonding, AndroidBleProtocol.BondNone));
            f.Pump();

            Assert.That(client.Mtu, Is.EqualTo(247));
            Assert.That(client.BondState, Is.EqualTo(AndroidBleProtocol.BondBonding));
            Assert.That(f.Client.Log.Snapshot().Any(entry => entry.Message.Contains("not bonded -> bonding")), Is.True);
        }

        [Test]
        public void TheScanIsRestartedBeforeAndroidMakesItOpportunistic()
        {
            var f = new Fixture();
            f.Client.Scanner.StartScan(BikeFilter, _ => { });
            f.Advance(TimeSpan.FromMilliseconds(200));

            f.Clock.Advance(TimeSpan.FromMinutes(25));
            f.Pump();
            f.Advance(TimeSpan.FromMilliseconds(200));

            Assert.That(f.Plugin.ScanStarts, Has.Count.EqualTo(2));
        }

        [Test]
        public void DisposeClosesEverythingAndDeliversNothingAfterwards()
        {
            var f = new Fixture();
            var seen = new List<BleAdvertisement>();
            f.Client.Scanner.StartScan(Everything, seen.Add);
            f.Advance(TimeSpan.FromMilliseconds(200));
            AndroidGattClient client = f.Connect();
            var reasons = new List<BleDisconnectReason>();
            client.Disconnected += reasons.Add;
            Task<int> mtu = client.RequestMtuAsync(185, CancellationToken.None);
            Task<IGattClient> second = f.Client.Connector.ConnectAsync("E4:5F:01:AA:BB:CC", CancellationToken.None);

            f.Client.Dispose();
            f.Plugin.Emit(AndroidBleEvent.FormatScan(Address, -50, true, "ZInfinity", null, null));
            f.Pump();

            Assert.Multiple(() =>
            {
                Assert.That(f.Plugin.ScanStops, Is.EqualTo(1));
                Assert.That(f.Plugin.Disconnects, Is.EquivalentTo(new[] { client.Connection, f.Plugin.Connects.Last().Connection }));
                Assert.That(f.Plugin.IsShutdown, Is.True);
                Assert.That(reasons, Is.EqualTo(new[] { BleDisconnectReason.LocalRequest }));
                Assert.That(mtu.Exception?.InnerException, Is.TypeOf<ObjectDisposedException>());
                Assert.That(second.Exception?.InnerException, Is.TypeOf<ObjectDisposedException>());
                Assert.That(seen, Is.Empty);
                Assert.That(() => f.Client.Scanner.StartScan(Everything, _ => { }), Throws.TypeOf<ObjectDisposedException>());
            });
            f.Client.Dispose();
        }

        [Test]
        public void MalformedPluginLinesAreReportedAndIgnored()
        {
            var f = new Fixture();
            f.Plugin.Emit("scan" + AndroidBleProtocol.FieldSeparator + "garbage");
            f.Plugin.Emit("teleport" + AndroidBleProtocol.FieldSeparator + "1");
            f.Pump();

            Assert.That(f.Diagnostics.Count(note => note.StartsWith("malformed plugin event ignored", StringComparison.Ordinal)), Is.EqualTo(2));
            Assert.That(f.Diagnostics.Any(note => note.Contains("scan|garbage")), Is.True, "the separator is shown readably");
        }

        [Test]
        public void PluginLogLinesGoToTheLog()
        {
            var f = new Fixture();
            f.Plugin.Emit(AndroidBleEvent.FormatLog(2, "GATT 133 connecting to C8:10:2E:00:00:01: closed, retry in 300 ms"));
            f.Plugin.Emit(AndroidBleEvent.FormatLog(0, "connecting to C8:10:2E:00:00:01 (attempt 1)"));
            f.Pump();

            AndroidBleLogEntry[] plugin = f.Client.Log.Snapshot().Where(entry => entry.Source == AndroidBleLogSource.Plugin).ToArray();
            Assert.That(plugin.Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Warning, LogLevel.Debug }));
            Assert.That(f.Diagnostics.Count(note => note.StartsWith("plugin: ", StringComparison.Ordinal)), Is.EqualTo(1), "debug lines stay in the ring buffer");
        }

        [Test]
        public void QueryStateReportsWhatAScanNeeds()
        {
            var f = new Fixture(plugin =>
            {
                plugin.SdkInt = 30;
                plugin.LocationEnabled = false;
            });

            AndroidBluetoothState ready = f.Client.QueryState();
            f.Permissions.NotGranted.Add(AndroidBlePermissionPlan.AccessFineLocation);
            AndroidBluetoothState missing = f.Client.QueryState();

            Assert.Multiple(() =>
            {
                Assert.That(ready.ApiLevel, Is.EqualTo(30));
                Assert.That(ready.LocationServicesMissing, Is.True);
                Assert.That(ready.Describe(), Does.StartWith("Turn on Location"));
                Assert.That(missing.Describe(), Does.StartWith("Allow location"));
            });
        }

        private static AndroidBleException Error(Task task)
        {
            Assert.That(task.IsFaulted, Is.True, "expected a fault; status " + task.Status);
            Exception? inner = task.Exception?.InnerException;
            Assert.That(inner, Is.TypeOf<AndroidBleException>(), inner?.ToString());
            return (AndroidBleException)inner!;
        }

        private sealed class Fixture
        {
            public Fixture(Action<ScriptedAndroidPlugin>? setup = null, AndroidBleOptions? options = null)
            {
                Plugin = new ScriptedAndroidPlugin(Clock);
                setup?.Invoke(Plugin);
                Client = new AndroidBleClient(Plugin, Permissions, Dispatcher, Clock, options);
                Client.Diagnostic += Diagnostics.Add;
            }

            public ManualClock Clock { get; } = new ManualClock();

            public QueuedDispatcher Dispatcher { get; } = new QueuedDispatcher();

            public FakeAndroidPermissions Permissions { get; } = new FakeAndroidPermissions();

            public ScriptedAndroidPlugin Plugin { get; }

            public AndroidBleClient Client { get; }

            public List<string> Diagnostics { get; } = new List<string>();

            public void Pump()
            {
                while (Dispatcher.Pump() > 0)
                {
                }

                Client.Tick();
                while (Dispatcher.Pump() > 0)
                {
                }
            }

            public void Advance(TimeSpan duration)
            {
                TimeSpan end = Clock.Now + duration;
                TimeSpan step = TimeSpan.FromMilliseconds(10);
                while (Clock.Now < end)
                {
                    TimeSpan remaining = end - Clock.Now;
                    Clock.Advance(remaining < step ? remaining : step);
                    Pump();
                }
            }

            public AndroidGattClient Connect()
            {
                Task<IGattClient> connect = Client.Connector.ConnectAsync(Address, CancellationToken.None);
                Plugin.EmitConnected(Plugin.Connects.Last().Connection);
                Pump();
                Assert.That(connect.Status, Is.EqualTo(TaskStatus.RanToCompletion), connect.Exception?.ToString());
                return (AndroidGattClient)connect.Result;
            }
        }
    }
}
