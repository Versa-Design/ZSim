#nullable enable
using System;

namespace ZSim.Core.Devices.Android
{
    /// <summary>What went wrong in an <see cref="AndroidBleException"/>.</summary>
    public enum AndroidBleError
    {
        Unknown = 0,

        /// <summary>The plugin did not start (no Android context, no adapter); see AndroidBleClient.InitializationError.</summary>
        NotInitialized = 1,

        /// <summary>This device has no Bluetooth LE.</summary>
        Unsupported = 2,

        /// <summary>Bluetooth is switched off.</summary>
        AdapterOff = 3,

        /// <summary>The rider denied the Bluetooth (Android 12+) or location (Android 10 and 11) permission.</summary>
        PermissionDenied = 4,

        BadArgument = 5,

        /// <summary>The link is closed (or was never open).</summary>
        NotConnected = 6,

        /// <summary>The service, characteristic or CCCD is not in the discovered database.</summary>
        NotFound = 7,

        /// <summary>The characteristic lacks the property the operation needs.</summary>
        NotPermitted = 8,

        /// <summary>The Android stack refused to start the operation.</summary>
        Busy = 9,

        /// <summary>The plugin's own timeout: no callback from the stack in time.</summary>
        Timeout = 10,

        /// <summary>The link went down while the operation was pending.</summary>
        Disconnected = 11,

        /// <summary>The peripheral or the stack answered with a GATT error status (<see cref="AndroidBleException.Status"/>).</summary>
        GattError = 12,

        /// <summary>The connection attempt ended with a GATT or HCI status (133, 62, 147, ...), after the plugin's retries.</summary>
        ConnectFailed = 13,

        Internal = 14,

        /// <summary>The plugin or the client was shut down.</summary>
        Closed = 15,
    }

    /// <summary>
    /// A failed Android Bluetooth operation, with the status the stack or the plugin reported. C#-side timeouts are
    /// <see cref="TimeoutException"/>, cancellations <see cref="OperationCanceledException"/>, use after dispose
    /// <see cref="ObjectDisposedException"/>, as for the Windows bridge.
    /// </summary>
    public sealed class AndroidBleException : Exception
    {
        public AndroidBleException(AndroidBleError error, string message, int status = 0)
            : base(message)
        {
            Error = error;
            Status = status;
        }

        public AndroidBleError Error { get; }

        /// <summary>The GATT or HCI status from the stack (0 or more), or a plugin code (<see cref="AndroidBlePluginCodes"/>, negative); 0 when none.</summary>
        public int Status { get; }

        /// <summary>The Android catch-all GATT_ERROR (133): on connect usually a stale client slot or a busy controller.</summary>
        public bool IsGattError133
        {
            get { return Status == AndroidBleProtocol.GattError; }
        }

        /// <summary>An operation that ended with <paramref name="status"/> ("write 2ad9 failed: GATT_WRITE_NOT_PERMITTED (3)").</summary>
        public static AndroidBleException ForOperation(int status, string operation)
        {
            return new AndroidBleException(
                AndroidBleProtocol.ToError(status, AndroidBleError.GattError),
                operation + " failed: " + AndroidBleProtocol.DescribeStatus(status) + ".",
                status);
        }

        /// <summary>A connection attempt to <paramref name="address"/> that ended with <paramref name="status"/>.</summary>
        public static AndroidBleException ForConnect(int status, string address)
        {
            return new AndroidBleException(
                AndroidBleProtocol.ToError(status, AndroidBleError.ConnectFailed),
                "Connection to " + address + " failed: " + AndroidBleProtocol.DescribeStatus(status) + ".",
                status);
        }
    }
}
