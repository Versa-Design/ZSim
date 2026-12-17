#nullable enable
using System;
using System.Buffers.Binary;

namespace ZSim.Core.Protocol.Ftms
{
    /// <summary>
    /// The three-octet indication the machine sends in answer to every control point write:
    /// 0x80, the op code of the request, the result (FTMS v1.0 section 4.16.2.22).
    /// </summary>
    public readonly struct FtmsControlPointResponse
    {
        public FtmsControlPointResponse(FtmsOpCode requestOpCode, FtmsResultCode result)
        {
            RequestOpCode = requestOpCode;
            Result = result;
        }

        public FtmsOpCode RequestOpCode { get; }

        public FtmsResultCode Result { get; }

        public bool IsSuccess
        {
            get { return Result == FtmsResultCode.Success; }
        }

        public override string ToString()
        {
            return RequestOpCode + " -> " + Result;
        }
    }

    /// <summary>
    /// Codec for the Fitness Machine Control Point (0x2AD9) as the app uses it: encodes the requests it
    /// writes and decodes the indications it receives.
    /// Operands are little-endian. The encoders validate only what the field can carry; whether the bike
    /// accepts the value is decided by the bike (ranges from 0x2AD6 / 0x2AD8; result 0x03 Invalid Parameter
    /// on firmware 1.40+, clamping on 1.39 and on the ZBike 2.0).
    /// </summary>
    public static class FtmsControlPointCodec
    {
        public const ushort CharacteristicUuid = FtmsUuids.FitnessMachineControlPoint;

        public const int ResponseLength = 3;

        /// <summary>Request Control (0x00). Always answered with Success by the ZBike; arbitration happens per command.</summary>
        public static byte[] EncodeRequestControl()
        {
            return EncodeOpCodeOnly(FtmsOpCode.RequestControl);
        }

        /// <summary>A procedure that carries no operand (Request Control, Reset, Start or Resume, ...).</summary>
        public static byte[] EncodeOpCodeOnly(FtmsOpCode opCode)
        {
            return new[] { (byte)opCode };
        }

        /// <summary>
        /// Set Target Resistance Level (0x04): one UINT8 operand, a plain integer on the scale of the Supported
        /// Resistance Level Range (0x2AD6): 0-20 on Infinity firmware 1.40+ (outside it: 0x03 Invalid Parameter, nothing applied),
        /// 0-200 on firmware 1.39 and on the ZBike 2.0 (clamped).
        /// Puts the bike in basic resistance mode.
        /// </summary>
        public static byte[] EncodeSetTargetResistanceLevel(int level)
        {
            if (level < byte.MinValue || level > byte.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(level), level, "The resistance level operand is one octet (0-255).");
            }

            return new[] { (byte)FtmsOpCode.SetTargetResistanceLevel, (byte)level };
        }

        /// <summary>
        /// Set Target Power (0x05): one SINT16 operand in watts. Range from 0x2AD8: 0-2000 W on Infinity
        /// firmware 1.40+ (outside it: 0x03 Invalid Parameter), 0-4000 W before and on the
        /// ZBike 2.0 (negative values clamped to 0). Puts the bike in power (ERG) mode.
        /// </summary>
        public static byte[] EncodeSetTargetPower(int watts)
        {
            if (watts < short.MinValue || watts > short.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(watts), watts, "The target power operand is a signed 16-bit value.");
            }

            byte[] frame = new byte[3];
            frame[0] = (byte)FtmsOpCode.SetTargetPower;
            BinaryPrimitives.WriteInt16LittleEndian(frame.AsSpan(1), (short)watts);
            return frame;
        }

        /// <summary>
        /// Set Indoor Bike Simulation Parameters (0x11): wind, grade, Crr and Cw (see
        /// <see cref="IndoorBikeSimulationParameters"/>). All four are applied together; the bike does not merge
        /// partial updates. Puts the bike in simulation mode.
        /// </summary>
        public static byte[] EncodeSetIndoorBikeSimulation(IndoorBikeSimulationParameters parameters)
        {
            byte[] frame = new byte[1 + IndoorBikeSimulationParameters.WireLength];
            frame[0] = (byte)FtmsOpCode.SetIndoorBikeSimulationParameters;
            parameters.WriteTo(frame.AsSpan(1));
            return frame;
        }

        /// <summary>Decodes an indication or throws <see cref="ProtocolFormatException"/>.</summary>
        public static FtmsControlPointResponse DecodeResponse(ReadOnlySpan<byte> data)
        {
            if (!TryDecodeResponse(data, out FtmsControlPointResponse response))
            {
                throw new ProtocolFormatException("Control Point: expected a 3-octet indication starting with 0x80 (Response Code), got " + data.Length + " octets.");
            }

            return response;
        }

        /// <summary>
        /// Decodes an indication; false unless it has at least three octets and starts with 0x80. Result codes the
        /// enum does not name are preserved by the cast, so callers can still log them.
        /// </summary>
        public static bool TryDecodeResponse(ReadOnlySpan<byte> data, out FtmsControlPointResponse response)
        {
            if (data.Length < ResponseLength || data[0] != (byte)FtmsOpCode.ResponseCode)
            {
                response = default;
                return false;
            }

            response = new FtmsControlPointResponse((FtmsOpCode)data[1], (FtmsResultCode)data[2]);
            return true;
        }
    }
}
