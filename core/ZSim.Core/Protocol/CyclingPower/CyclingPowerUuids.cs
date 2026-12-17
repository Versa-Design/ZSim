#nullable enable
namespace ZSim.Core.Protocol.CyclingPower
{
    /// <summary>
    /// 16-bit Bluetooth SIG UUIDs of the Cycling Power Service and of the two characteristics the ZSim codecs read.
    /// The bike also exposes Sensor Location (0x2A5D, always 0
    /// "Other") and, on the ZBike 2.0, the Cycling Speed and Cadence service; neither is decoded here.
    /// </summary>
    public static class CyclingPowerUuids
    {
        public const ushort Service = 0x1818;
        public const ushort Measurement = 0x2A63;
        public const ushort Feature = 0x2A65;
    }
}
