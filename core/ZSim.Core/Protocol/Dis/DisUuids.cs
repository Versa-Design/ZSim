#nullable enable
namespace ZSim.Core.Protocol.Dis
{
    /// <summary>
    /// 16-bit Bluetooth SIG UUIDs of the Device Information Service (0x180A). The ZBikes expose five read-only
    /// strings: manufacturer, model, hardware, firmware and serial (public guide section 6). The service is not advertised:
    /// discover it after connecting.
    /// </summary>
    public static class DisUuids
    {
        public const ushort Service = 0x180A;
        public const ushort SystemId = 0x2A23;
        public const ushort ModelNumber = 0x2A24;
        public const ushort SerialNumber = 0x2A25;
        public const ushort FirmwareRevision = 0x2A26;
        public const ushort HardwareRevision = 0x2A27;
        public const ushort SoftwareRevision = 0x2A28;
        public const ushort ManufacturerName = 0x2A29;
    }
}
