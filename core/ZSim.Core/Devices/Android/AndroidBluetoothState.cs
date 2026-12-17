#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ZSim.Core.Devices.Android
{
    /// <summary>
    /// What stands between the rider and a Bluetooth scan on this phone, at one moment: the plugin, the adapter, the
    /// runtime permissions of the API level and, on Android 10 and 11, location services. <see cref="Describe"/> is the
    /// line the Bluetooth chip of the Devices screen shows.
    /// </summary>
    public sealed class AndroidBluetoothState
    {
        public AndroidBluetoothState(AndroidAdapterState adapter, int apiLevel, IReadOnlyList<string>? missingPermissions, bool locationServicesEnabled, string? unavailableReason = null)
        {
            Adapter = adapter;
            ApiLevel = apiLevel;
            Plan = AndroidBlePermissionPlan.For(apiLevel);
            MissingPermissions = missingPermissions?.ToArray() ?? Array.Empty<string>();
            LocationServicesEnabled = locationServicesEnabled;
            UnavailableReason = string.IsNullOrEmpty(unavailableReason) ? null : unavailableReason;
        }

        public AndroidAdapterState Adapter { get; }

        public int ApiLevel { get; }

        public AndroidBlePermissionPlan Plan { get; }

        public IReadOnlyList<string> MissingPermissions { get; }

        public bool LocationServicesEnabled { get; }

        /// <summary>Why the plugin cannot be used at all (no Bluetooth LE, plugin failed to load); null when it runs.</summary>
        public string? UnavailableReason { get; }

        /// <summary>The phone has a Bluetooth LE adapter and the plugin runs.</summary>
        public bool IsAdapterPresent
        {
            get { return UnavailableReason == null && Adapter != AndroidAdapterState.Unsupported; }
        }

        public bool IsEnabled
        {
            get { return IsAdapterPresent && Adapter == AndroidAdapterState.On; }
        }

        public bool PermissionsGranted
        {
            get { return MissingPermissions.Count == 0; }
        }

        /// <summary>Location services are needed (Android 10 and 11) and switched off.</summary>
        public bool LocationServicesMissing
        {
            get { return Plan.NeedsLocationServices && !LocationServicesEnabled; }
        }

        /// <summary>A scan started now would find devices.</summary>
        public bool CanScan
        {
            get { return IsEnabled && PermissionsGranted && !LocationServicesMissing; }
        }

        /// <summary>One line for the Bluetooth chip: the first thing to fix, or "Bluetooth on".</summary>
        public string Describe()
        {
            if (UnavailableReason != null)
            {
                return "Bluetooth unavailable: " + UnavailableReason;
            }

            switch (Adapter)
            {
                case AndroidAdapterState.Unsupported:
                    return "This phone has no Bluetooth LE";
                case AndroidAdapterState.Off:
                case AndroidAdapterState.TurningOff:
                    return "Bluetooth is off · turn it on to find your bike";
                case AndroidAdapterState.TurningOn:
                    return "Bluetooth is turning on…";
            }

            if (!PermissionsGranted)
            {
                return Plan.UsesNearbyDevices
                    ? "Allow Nearby devices to find your bike"
                    : "Allow location to find your bike (Android 10 and 11 need it for Bluetooth)";
            }

            if (LocationServicesMissing)
            {
                return "Turn on Location to find your bike (Android 10 and 11 need it for Bluetooth)";
            }

            return "Bluetooth on";
        }

        public override string ToString()
        {
            return Describe();
        }
    }
}
