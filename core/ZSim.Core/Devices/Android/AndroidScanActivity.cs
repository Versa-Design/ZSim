#nullable enable
using System;

namespace ZSim.Core.Devices.Android
{
    /// <summary>
    /// The shared Android scan at one moment (<see cref="AndroidBleClient.ScanActivity"/>): what it waits for or why it
    /// failed. The Devices screen turns it into its chip and status line through <see cref="BluetoothScanStatus"/>.
    /// </summary>
    public readonly struct AndroidScanActivity
    {
        public AndroidScanActivity(int subscriptions, bool osScanRunning, bool permissionPromptUp, bool permissionRefused, string? lastFailure, TimeSpan throttleWait)
        {
            Subscriptions = subscriptions;
            OsScanRunning = osScanRunning;
            PermissionPromptUp = permissionPromptUp;
            PermissionRefused = permissionRefused;
            LastFailure = string.IsNullOrEmpty(lastFailure) ? null : lastFailure;
            ThrottleWait = throttleWait < TimeSpan.Zero ? TimeSpan.Zero : throttleWait;
        }

        /// <summary>Scan subscriptions open (bike, heart rate, the nearby count, the lobby).</summary>
        public int Subscriptions { get; }

        /// <summary>The plugin's OS scan is running.</summary>
        public bool OsScanRunning { get; }

        /// <summary>The system permission prompt is up (or has not been answered yet).</summary>
        public bool PermissionPromptUp { get; }

        /// <summary>The rider refused the permissions; scanning waits for the next request (RESCAN) to ask again.</summary>
        public bool PermissionRefused { get; }

        /// <summary>Why the last scan start failed (the stack's error name), until a start succeeds; null when none did.</summary>
        public string? LastFailure { get; }

        /// <summary>How long the throttle still holds the next scan start (Android allows five per 30 s); zero when it does not.</summary>
        public TimeSpan ThrottleWait { get; }
    }
}
