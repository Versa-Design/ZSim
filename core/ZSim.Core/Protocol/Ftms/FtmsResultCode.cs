#nullable enable
namespace ZSim.Core.Protocol.Ftms
{
    /// <summary>
    /// Result codes of a Fitness Machine Control Point indication (FTMS v1.0, table 4.24). Firmware 1.39 only ever sent 0x01, 0x02
    /// and 0x05; firmware 1.40
    /// added 0x03 for short writes and out-of-range operands.
    /// </summary>
    public enum FtmsResultCode : byte
    {
        Success = 0x01,
        OpCodeNotSupported = 0x02,
        InvalidParameter = 0x03,
        OperationFailed = 0x04,
        ControlNotPermitted = 0x05,
    }
}
