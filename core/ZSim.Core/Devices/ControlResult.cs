#nullable enable
using ZSim.Core.Protocol.Ftms;

namespace ZSim.Core.Devices
{
    /// <summary>Outcome of a control write.</summary>
    public enum ControlResult
    {
        /// <summary>Indication 0x01: accepted and applied.</summary>
        Success = 0,

        /// <summary>Indication 0x02: the machine does not implement the op code.</summary>
        NotSupported = 1,

        /// <summary>Indication 0x03 (Infinity 1.40+: out-of-range operand or short write), or refused before writing because the operand is outside the range the bike reported.</summary>
        InvalidParameter = 2,

        /// <summary>Indication 0x04, a result code the specification does not define, or the write itself failed.</summary>
        OperationFailed = 3,

        /// <summary>Indication 0x05: another app or another controller of the bike holds control. Telemetry keeps flowing; retry later.</summary>
        ControlNotPermitted = 4,

        /// <summary>No matching indication within the timeout (2 s).</summary>
        Timeout = 5,

        /// <summary>Not connected (or not Ready), or the link dropped before the indication arrived.</summary>
        Disconnected = 6,
    }

    public static class ControlResults
    {
        /// <summary>Maps a Fitness Machine Control Point result code; codes the specification does not define map to <see cref="ControlResult.OperationFailed"/>.</summary>
        public static ControlResult FromFtms(FtmsResultCode result)
        {
            switch (result)
            {
                case FtmsResultCode.Success:
                    return ControlResult.Success;
                case FtmsResultCode.OpCodeNotSupported:
                    return ControlResult.NotSupported;
                case FtmsResultCode.InvalidParameter:
                    return ControlResult.InvalidParameter;
                case FtmsResultCode.ControlNotPermitted:
                    return ControlResult.ControlNotPermitted;
                default:
                    return ControlResult.OperationFailed;
            }
        }
    }
}
