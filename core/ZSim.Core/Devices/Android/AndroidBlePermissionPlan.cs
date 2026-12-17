#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ZSim.Core.Devices.Android
{
    /// <summary>
    /// Which runtime permissions Bluetooth LE needs on an Android API level (public guide 9.2):
    /// <list type="table">
    /// <item><term>31 and later (Android 12+)</term><description>BLUETOOTH_SCAN (declared neverForLocation) and BLUETOOTH_CONNECT, the "Nearby devices" group; no location</description></item>
    /// <item><term>23 to 30 (Android 6 to 11)</term><description>ACCESS_FINE_LOCATION, and location services switched on or scans return nothing; BLUETOOTH and BLUETOOTH_ADMIN are install-time</description></item>
    /// <item><term>below 23</term><description>nothing at run time</description></item>
    /// </list>
    /// ZSim's minimum is API 29, so only the first two rows ship. The manifest (Assets/Plugins/Android/AndroidManifest.xml)
    /// declares all of them with the matching maxSdkVersion.
    /// </summary>
    public sealed class AndroidBlePermissionPlan
    {
        public const string BluetoothScan = "android.permission.BLUETOOTH_SCAN";
        public const string BluetoothConnect = "android.permission.BLUETOOTH_CONNECT";
        public const string AccessFineLocation = "android.permission.ACCESS_FINE_LOCATION";

        /// <summary>Android 12: the Nearby devices permissions replace location for Bluetooth.</summary>
        public const int NearbyDevicesApiLevel = 31;

        /// <summary>Android 6: dangerous permissions are granted at run time.</summary>
        public const int RuntimePermissionsApiLevel = 23;

        private AndroidBlePermissionPlan(int apiLevel, string[] runtimePermissions, bool needsLocationServices)
        {
            ApiLevel = apiLevel;
            RuntimePermissions = runtimePermissions;
            NeedsLocationServices = needsLocationServices;
        }

        public int ApiLevel { get; }

        /// <summary>What to request at run time, in this order; empty when nothing is needed.</summary>
        public IReadOnlyList<string> RuntimePermissions { get; }

        /// <summary>Scans return nothing while location services are off (Android 6 to 11).</summary>
        public bool NeedsLocationServices { get; }

        /// <summary>The Nearby devices permissions (Android 12 and later).</summary>
        public bool UsesNearbyDevices
        {
            get { return ApiLevel >= NearbyDevicesApiLevel; }
        }

        public static AndroidBlePermissionPlan For(int apiLevel)
        {
            if (apiLevel >= NearbyDevicesApiLevel)
            {
                return new AndroidBlePermissionPlan(apiLevel, new[] { BluetoothScan, BluetoothConnect }, false);
            }

            if (apiLevel >= RuntimePermissionsApiLevel)
            {
                return new AndroidBlePermissionPlan(apiLevel, new[] { AccessFineLocation }, true);
            }

            return new AndroidBlePermissionPlan(apiLevel, Array.Empty<string>(), false);
        }

        /// <summary>The runtime permissions <paramref name="isGranted"/> says are not granted, in request order.</summary>
        public IReadOnlyList<string> Missing(Func<string, bool> isGranted)
        {
            if (isGranted == null)
            {
                throw new ArgumentNullException(nameof(isGranted));
            }

            return RuntimePermissions.Where(permission => !isGranted(permission)).ToArray();
        }

        /// <summary>"android.permission.BLUETOOTH_SCAN" becomes "BLUETOOTH_SCAN".</summary>
        public static string ShortName(string permission)
        {
            if (permission == null)
            {
                throw new ArgumentNullException(nameof(permission));
            }

            int dot = permission.LastIndexOf('.');
            return dot >= 0 ? permission.Substring(dot + 1) : permission;
        }

        public override string ToString()
        {
            return "API " + ApiLevel + ": " + (RuntimePermissions.Count == 0 ? "no runtime permission" : string.Join(", ", RuntimePermissions.Select(ShortName)))
                + (NeedsLocationServices ? ", location services on" : string.Empty);
        }
    }

    /// <summary>
    /// One system permission prompt: Unity reports every permission separately (granted, denied or dismissed); this
    /// gathers the answers and says when the prompt is over and what is still denied. Not thread-safe.
    /// </summary>
    public sealed class AndroidPermissionRequest
    {
        private readonly string[] requested;
        private readonly Dictionary<string, bool> answers = new Dictionary<string, bool>(StringComparer.Ordinal);

        public AndroidPermissionRequest(IEnumerable<string> permissions)
        {
            if (permissions == null)
            {
                throw new ArgumentNullException(nameof(permissions));
            }

            requested = permissions.Distinct(StringComparer.Ordinal).ToArray();
        }

        public IReadOnlyList<string> Requested
        {
            get { return requested; }
        }

        /// <summary>Every requested permission has an answer (an empty request is complete at once).</summary>
        public bool IsComplete
        {
            get { return answers.Count == requested.Length; }
        }

        /// <summary>The requested permissions answered with anything but a grant, in request order.</summary>
        public IReadOnlyList<string> Denied
        {
            get { return requested.Where(permission => answers.TryGetValue(permission, out bool granted) && !granted).ToArray(); }
        }

        /// <summary>
        /// Records the answer for <paramref name="permission"/> (a dismissed prompt counts as not granted). Returns true when
        /// this answer completed the request; permissions not requested and second answers are ignored.
        /// </summary>
        public bool Record(string permission, bool granted)
        {
            if (permission == null || IsComplete || Array.IndexOf(requested, permission) < 0 || answers.ContainsKey(permission))
            {
                return false;
            }

            answers[permission] = granted;
            return IsComplete;
        }
    }
}
