#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices.Ble;
using ZSim.Unity.Devices.Android;

namespace ZSim.Unity.Tests.Editor
{
    /// <summary>
    /// The Android Bluetooth transport in the editor (UNITY_EDITOR, whatever the build target): a stub that says why there
    /// is no Bluetooth, permissions that need nothing, and the event log the Devices screen reads. The device path is
    /// compiled by the Android player build and tested in core (AndroidBleClientTests, AndroidEndToEndTests).
    /// </summary>
    public class AndroidBleEditModeTests
    {
        [Test]
        public void TheEditorGetsAStubThatSaysWhy()
        {
            Assert.That(AndroidBle.UnavailableReason, Is.EqualTo(AndroidBle.EditorUnavailableReason));
            Assert.That(AndroidBle.IsAvailable, Is.False);
            Assert.That(AndroidBle.Client, Is.Null);
            Assert.That(AndroidBle.Status, Is.EqualTo("Bluetooth unavailable: " + AndroidBle.EditorUnavailableReason));
        }

        [Test]
        public void TheStubScansNothingAndRefusesConnectionsWithTheReason()
        {
            IBleScanner scanner = AndroidBle.CreateScanner();
            IBleConnector connector = AndroidBle.CreateConnector();
            long before = AndroidBle.Log.Version;
            int seen = 0;
            IDisposable scan = scanner.StartScan(new BleScanFilter(null, null), _ => seen++);
            scan.Dispose();
            Task<IGattClient> connect = connector.ConnectAsync("C8:10:2E:00:00:01", CancellationToken.None);

            Assert.That(seen, Is.Zero);
            Assert.That(AndroidBle.Log.Version, Is.GreaterThan(before), "the scan request is logged");
            Assert.That(connect.IsFaulted, Is.True);
            Assert.That(connect.Exception!.InnerException, Is.TypeOf<NotSupportedException>());
            Assert.That(connect.Exception.InnerException!.Message, Is.EqualTo(AndroidBle.EditorUnavailableReason));
        }

        [Test]
        public void PermissionsNeedNothingInTheEditor()
        {
            bool granted = false;
            AndroidBlePermissions.Request(() => granted = true, _ => Assert.Fail("denied in the editor"));

            Assert.That(granted, Is.True);
            Assert.That(AndroidBlePermissions.Missing(), Is.Empty);
            Assert.That(AndroidBlePermissions.AreGranted, Is.True);
            Assert.That(AndroidBlePermissions.IsRequestPending, Is.False);
            Assert.That(AndroidBlePermissions.ApiLevel, Is.Zero);
        }
    }
}
