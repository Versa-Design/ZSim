#nullable enable
namespace ZSim.Core.Protocol.Ftms
{
    /// <summary>
    /// 16-bit Bluetooth SIG UUIDs of the Fitness Machine Service and of the characteristics the ZBike exposes
    /// (Training Status 0x2AD3 is deliberately not exposed by the bike).
    /// </summary>
    public static class FtmsUuids
    {
        public const ushort Service = 0x1826;
        public const ushort FitnessMachineFeature = 0x2ACC;
        public const ushort IndoorBikeData = 0x2AD2;
        public const ushort SupportedResistanceLevelRange = 0x2AD6;
        public const ushort SupportedPowerRange = 0x2AD8;
        public const ushort FitnessMachineControlPoint = 0x2AD9;
        public const ushort FitnessMachineStatus = 0x2ADA;
    }
}
