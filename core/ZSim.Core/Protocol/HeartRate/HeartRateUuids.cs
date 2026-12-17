#nullable enable
namespace ZSim.Core.Protocol.HeartRate
{
    /// <summary>
    /// 16-bit Bluetooth SIG UUIDs of the Heart Rate Service. The ZBikes do not relay heart rate:
    /// the app pairs a chest strap, armband or watch directly.
    /// </summary>
    public static class HeartRateUuids
    {
        public const ushort Service = 0x180D;
        public const ushort HeartRateMeasurement = 0x2A37;
        public const ushort BodySensorLocation = 0x2A38;
        public const ushort HeartRateControlPoint = 0x2A39;
    }

    /// <summary>16-bit Bluetooth SIG UUIDs of the Battery Service, shown on the heart-rate card when the sensor has it.</summary>
    public static class BatteryUuids
    {
        public const ushort Service = 0x180F;
        public const ushort BatteryLevel = 0x2A19;
    }
}
