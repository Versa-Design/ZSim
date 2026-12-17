#nullable enable
using System;

namespace ZSim.Core.Devices.ZBike
{
    /// <summary>Settings and feature flags of <see cref="ZBikeDeviceController"/>.</summary>
    public sealed class ZBikeControllerOptions : DeviceControllerOptions
    {
        /// <summary>Gear and rider-mass writes go out at most this often (10 Hz).</summary>
        public static readonly TimeSpan DefaultGearWriteInterval = TimeSpan.FromMilliseconds(100);

        public ZBikeControllerOptions()
        {
            RequestedMtu = 185;
        }

        /// <summary>Flag UseBtpInstantGearEvents: subscribe to the BTP command notifications for instant gear events (the only gear readout of a ZBike 2.0).</summary>
        public bool UseBtpInstantGearEvents { get; set; }

        /// <summary>
        /// Flag UseBtpGearWrite: app-driven shifting and the rider masses through the legacy BTP page 0x37, which is firmware fact
        /// but not a published API. Off: <see cref="ZBikeDeviceController.ShiftToAsync"/> and
        /// <see cref="ZBikeDeviceController.SetRiderAsync"/> answer NotSupported. On a bike without the Zycle service (the
        /// ZBike 2.0) it also subscribes to the BTP notifications, the only place that bike shows its gear.
        /// </summary>
        public bool UseBtpGearWrite { get; set; }

        /// <summary>
        /// Debounce of the BTP gear writes: a request waits this long, so that a burst of requests sends only the final
        /// target, and two writes are never closer than this (default 100 ms: at most 10 Hz).
        /// </summary>
        public TimeSpan GearWriteInterval { get; set; } = DefaultGearWriteInterval;

        /// <summary>Control point indication timeout (2 s).</summary>
        public TimeSpan ControlTimeout { get; set; } = ControlWriteQueue.DefaultTimeout;

        /// <summary>
        /// Wait for a Zycle Command response. Responses go out on the next periodic tick (1 s, 200 ms in race mode), and a
        /// stale repeat can cost one more tick.
        /// </summary>
        public TimeSpan ZycleCommandTimeout { get; set; } = TimeSpan.FromSeconds(3);

        /// <summary>Telemetry is stale after this many nominal periods (2.5).</summary>
        public double StalenessFactor { get; set; } = 2.5;
    }
}
