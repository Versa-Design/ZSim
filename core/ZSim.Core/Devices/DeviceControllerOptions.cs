#nullable enable
using System;

namespace ZSim.Core.Devices
{
    /// <summary>Connection settings shared by the bike and heart-rate controllers.</summary>
    public class DeviceControllerOptions
    {
        /// <summary>ATT MTU requested right after connecting, before any CCCD write; 0 to skip the request.</summary>
        public int RequestedMtu { get; set; }

        /// <summary>Longest wait for the link to come up before the attempt counts as failed.</summary>
        public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(10);

        /// <summary>Longest wait for one GATT operation (MTU, discovery, read, CCCD write) before the attempt counts as failed.</summary>
        public TimeSpan GattOperationTimeout { get; set; } = TimeSpan.FromSeconds(10);
    }

    /// <summary>Thrown by a configuration step when the device is not something this controller can drive; ends in Disconnected, without retries.</summary>
    internal sealed class UnsupportedDeviceException : Exception
    {
        public UnsupportedDeviceException(string message)
            : base(message)
        {
        }
    }
}
