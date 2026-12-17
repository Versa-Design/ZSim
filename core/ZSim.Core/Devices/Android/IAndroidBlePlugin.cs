#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Devices.Android
{
    /// <summary>
    /// The Java plugin eu.zycle.zsim.ble.ZsimBle as the core sees it: in Unity, AndroidJniBlePlugin calls it through JNI;
    /// in tests a fake plays it. Every call returns at once. Calls that start work return
    /// <see cref="AndroidBlePluginCodes.Ok"/> or a negative code for argument and state errors only; their outcome
    /// arrives later as an event line (<see cref="AndroidBleEvent"/>) on the sink given to <see cref="Initialize"/>, on the
    /// plugin's own thread. The caller chooses the connection and operation numbers; the events carry them back.
    /// </summary>
    public interface IAndroidBlePlugin
    {
        /// <summary>
        /// Binds the plugin and starts a new session (links of an earlier one are closed silently). Null when Bluetooth LE
        /// can be used, else the reason. Timeouts are the plugin's own: the GATT queue fails an operation without a callback
        /// after <paramref name="operationTimeoutMs"/> (<paramref name="discoveryTimeoutMs"/> for a discovery) and moves on.
        /// </summary>
        string? Initialize(Action<string> onEvent, int operationTimeoutMs, int discoveryTimeoutMs, int disconnectTimeoutMs);

        /// <summary>Stops the scan and closes every link; no event follows. Idempotent.</summary>
        void Shutdown();

        /// <summary>An <see cref="AndroidAdapterState"/> code; needs no runtime permission.</summary>
        int GetAdapterState();

        /// <summary>Location services are on (Android 10 and 11 return no scan results without them).</summary>
        bool IsLocationEnabled();

        /// <summary>Build.VERSION.SDK_INT.</summary>
        int GetSdkInt();

        /// <summary>BluetoothDevice.BOND_* of the address, or a negative code.</summary>
        int GetBondState(string address);

        /// <summary>Replaces the running scan with one filtered on any of the service UUIDs or exact names (both empty: everything).</summary>
        int StartScan(string[] serviceUuids, string[] names, int scanMode);

        void StopScan();

        /// <summary>Direct connection (no auto-connect, no bonding) as number <paramref name="connection"/>; GATT 133 before the link is up is retried.</summary>
        int Connect(int connection, string address, int timeoutMs, int retries, int retryDelayMs);

        int RequestMtu(int connection, int operation, int mtu);

        int Discover(int connection, int operation, bool refreshCache);

        /// <summary>Writes the CCCD: <see cref="AndroidBleProtocol.NotifyOff"/>, NotifyNotifications or NotifyIndications.</summary>
        int SetNotification(int connection, int operation, string service, string characteristic, int mode);

        int Read(int connection, int operation, string service, string characteristic);

        int Write(int connection, int operation, string service, string characteristic, string hex, bool withResponse);

        /// <summary>Closes the link (or abandons the attempt); "disconnected" follows with requested set.</summary>
        void Disconnect(int connection);
    }

    /// <summary>
    /// The runtime permissions scanning and connecting need (<see cref="AndroidBlePermissionPlan"/>), checked and requested
    /// through the platform: UnityEngine.Android.Permission in Unity, a fake in tests.
    /// </summary>
    public interface IAndroidBlePermissions
    {
        /// <summary>The runtime permissions not granted yet, in request order; empty when everything is granted.</summary>
        IReadOnlyList<string> Missing { get; }

        /// <summary>
        /// Shows the system prompt for the missing permissions. <paramref name="onResult"/> receives those still missing
        /// afterwards (empty: all granted); it runs once, on any thread.
        /// </summary>
        void Request(Action<IReadOnlyList<string>> onResult);
    }
}
