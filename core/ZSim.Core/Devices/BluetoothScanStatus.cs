#nullable enable
using System;
using ZSim.Core.Devices.Android;

namespace ZSim.Core.Devices
{
    /// <summary>What the Devices screen's Bluetooth chip and the cards' status lines say, first problem first.</summary>
    public enum BluetoothScanState
    {
        /// <summary>This build or phone has no usable Bluetooth stack (<see cref="BluetoothScanStatus.Detail"/> says why).</summary>
        Unavailable,

        /// <summary>The phone has no Bluetooth LE adapter.</summary>
        NoBluetoothLe,

        /// <summary>The radio is off (or turning off): nothing can be found until it is on.</summary>
        Off,

        TurningOn,

        /// <summary>The permissions are missing and the system prompt is up, or about to be.</summary>
        PermissionPending,

        /// <summary>The rider refused the permissions; RESCAN or RETRY asks again.</summary>
        PermissionRefused,

        /// <summary>Android 10 and 11 need Location on to scan, and it is off.</summary>
        LocationNeeded,

        /// <summary>The stack failed the last scan start (<see cref="BluetoothScanStatus.Detail"/>); it is retried.</summary>
        ScanFailed,

        /// <summary>Android allows five scan starts per 30 s: the next one waits <see cref="BluetoothScanStatus.Seconds"/>.</summary>
        WaitingToStart,

        /// <summary>
        /// Android 12+ with Location off and nothing heard after <see cref="BluetoothScanStatus.SilentAfter"/>: some phones
        /// (HyperOS) still want Location for Bluetooth scans despite neverForLocation.
        /// </summary>
        LocationSuggested,

        /// <summary>The rider pressed RESCAN in the last <see cref="BluetoothScanStatus.RestartShownFor"/>: the scan started over.</summary>
        Restarted,

        Scanning,

        /// <summary>Bluetooth is ready and no scan runs (a device is connected, or the screen does not scan).</summary>
        Idle,
    }

    /// <summary>
    /// The state of Bluetooth scanning as the rider should see it, from what the stack, the Android adapter, the permissions,
    /// the shared scan and the scan's own progress say (<see cref="Evaluate"/>). Pure: the Unity side gathers the inputs
    /// (a few JNI calls, at most twice a second) and maps the state to its texts.
    /// </summary>
    public readonly struct BluetoothScanStatus
    {
        /// <summary>A scan with nothing heard for this long, Location off, on Android 12+: <see cref="BluetoothScanState.LocationSuggested"/>.</summary>
        public static readonly TimeSpan SilentAfter = TimeSpan.FromSeconds(10);

        /// <summary>How long the card says the scan started over after RESCAN.</summary>
        public static readonly TimeSpan RestartShownFor = TimeSpan.FromSeconds(3);

        public BluetoothScanStatus(BluetoothScanState state, int seconds = 0, int nearby = 0, string? detail = null)
        {
            State = state;
            Seconds = seconds;
            Nearby = nearby;
            Detail = detail;
        }

        public BluetoothScanState State { get; }

        /// <summary>For <see cref="BluetoothScanState.WaitingToStart"/>: whole seconds until the next start (0 when unknown).</summary>
        public int Seconds { get; }

        /// <summary>Distinct advertisers heard since the scan started.</summary>
        public int Nearby { get; }

        /// <summary>The unavailable reason or the stack's scan error (English, for the log and diagnostics).</summary>
        public string? Detail { get; }

        /// <summary>Something stops the scan from finding devices: the chip and the cards say so instead of "Scanning".</summary>
        public bool IsProblem
        {
            get { return State <= BluetoothScanState.LocationSuggested; }
        }

        /// <summary>
        /// The first thing the rider should know. <paramref name="android"/> and <paramref name="activity"/> are null off
        /// Android. <paramref name="scanAge"/> is how long the current scan (or the last RESCAN) has run;
        /// <paramref name="sinceRescan"/> how long ago RESCAN was pressed (null if never on this screen).
        /// </summary>
        public static BluetoothScanStatus Evaluate(
            bool stackAvailable,
            string? unavailableReason,
            AndroidBluetoothState? android,
            AndroidScanActivity? activity,
            bool scanning,
            int nearby,
            TimeSpan scanAge,
            TimeSpan? sinceRescan)
        {
            if (!stackAvailable)
            {
                return new BluetoothScanStatus(BluetoothScanState.Unavailable, detail: unavailableReason);
            }

            if (android != null)
            {
                if (android.UnavailableReason != null)
                {
                    return new BluetoothScanStatus(BluetoothScanState.Unavailable, detail: android.UnavailableReason);
                }

                switch (android.Adapter)
                {
                    case AndroidAdapterState.Unsupported:
                        return new BluetoothScanStatus(BluetoothScanState.NoBluetoothLe);
                    case AndroidAdapterState.Off:
                    case AndroidAdapterState.TurningOff:
                        return new BluetoothScanStatus(BluetoothScanState.Off);
                    case AndroidAdapterState.TurningOn:
                        return new BluetoothScanStatus(BluetoothScanState.TurningOn);
                }

                if (!android.PermissionsGranted)
                {
                    bool refused = activity.HasValue && activity.Value.PermissionRefused && !activity.Value.PermissionPromptUp;
                    return new BluetoothScanStatus(refused ? BluetoothScanState.PermissionRefused : BluetoothScanState.PermissionPending);
                }

                if (android.LocationServicesMissing)
                {
                    return new BluetoothScanStatus(BluetoothScanState.LocationNeeded);
                }
            }

            if (activity.HasValue && scanning)
            {
                AndroidScanActivity a = activity.Value;
                if (a.ThrottleWait > TimeSpan.Zero)
                {
                    return new BluetoothScanStatus(BluetoothScanState.WaitingToStart, (int)Math.Ceiling(a.ThrottleWait.TotalSeconds), nearby);
                }

                if (a.LastFailure != null)
                {
                    // Android's own throttle (a start too soon after five) is a wait, not a fault.
                    return a.LastFailure.IndexOf("TOO_FREQUENTLY", StringComparison.Ordinal) >= 0
                        ? new BluetoothScanStatus(BluetoothScanState.WaitingToStart, 0, nearby, a.LastFailure)
                        : new BluetoothScanStatus(BluetoothScanState.ScanFailed, 0, nearby, a.LastFailure);
                }
            }

            if (scanning && nearby == 0 && scanAge >= SilentAfter && android != null && !android.Plan.NeedsLocationServices && !android.LocationServicesEnabled)
            {
                return new BluetoothScanStatus(BluetoothScanState.LocationSuggested, nearby: nearby);
            }

            if (scanning && sinceRescan.HasValue && sinceRescan.Value >= TimeSpan.Zero && sinceRescan.Value < RestartShownFor)
            {
                return new BluetoothScanStatus(BluetoothScanState.Restarted, nearby: nearby);
            }

            return new BluetoothScanStatus(scanning ? BluetoothScanState.Scanning : BluetoothScanState.Idle, nearby: nearby);
        }

        public override string ToString()
        {
            return State + (Seconds > 0 ? " " + Seconds + " s" : string.Empty) + " · " + Nearby + " nearby" + (Detail != null ? " (" + Detail + ")" : string.Empty);
        }
    }
}
