#nullable enable
using System;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Devices.ZBike
{
    /// <summary>
    /// Outcome of one Zycle command sent by <see cref="ZBikeDeviceController"/> (Infinity only): the result and, on
    /// success, the answer decoded by <see cref="ZycleCommandCodec"/>.
    /// </summary>
    /// <remarks>
    /// <see cref="ControlResult.NotSupported"/> covers a bike without the Zycle service, an ATT MTU too small for the
    /// 28-octet answer, and the firmware's <c>CA</c> answer to a command it does not know (<see cref="IsInvalidCommand"/>,
    /// for instance race mode on firmware before 1.41). <see cref="ControlResult.Timeout"/>: no answer within
    /// <see cref="ZBikeControllerOptions.ZycleCommandTimeout"/>. <see cref="ControlResult.OperationFailed"/>: the write
    /// failed or the answer is too short to decode. <see cref="ControlResult.InvalidParameter"/>: refused before writing.
    /// <see cref="ControlResult.Disconnected"/>: not Ready, or the link ended meanwhile.
    /// </remarks>
    public readonly struct ZycleCommandResult
    {
        internal ZycleCommandResult(ControlResult result, ZycleCommandResponse response, byte[]? frame)
        {
            Result = result;
            Response = response;
            RawFrame = frame;
        }

        public ControlResult Result { get; }

        /// <summary>The decoded answer: meaningful on success, and on NotSupported when <see cref="IsInvalidCommand"/>.</summary>
        public ZycleCommandResponse Response { get; }

        /// <summary>The notification taken as the answer (28 octets, zero-padded); empty when none arrived.</summary>
        public ReadOnlyMemory<byte> Frame
        {
            get { return RawFrame == null ? ReadOnlyMemory<byte>.Empty : new ReadOnlyMemory<byte>(RawFrame); }
        }

        public bool IsSuccess
        {
            get { return Result == ControlResult.Success; }
        }

        /// <summary>The bike answered <c>CA</c>: its firmware does not know the command.</summary>
        public bool IsInvalidCommand
        {
            get { return Response.IsInvalidCommand; }
        }

        internal byte[]? RawFrame { get; }

        public override string ToString()
        {
            return IsSuccess ? Response.Command + ": " + Result : Result.ToString();
        }

        internal static ZycleCommandResult Refused(ControlResult result)
        {
            return new ZycleCommandResult(result, default, null);
        }
    }
}
