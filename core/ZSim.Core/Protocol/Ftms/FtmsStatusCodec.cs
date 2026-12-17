#nullable enable
using System;
using System.Buffers.Binary;

namespace ZSim.Core.Protocol.Ftms
{
    /// <summary>
    /// Fitness Machine Status op codes (FTMS v1.0, table 4.26). The ZBike Infinity sends three of them:
    /// Target Resistance Level Changed, Target Power Changed and Indoor Bike Simulation Parameters Changed.
    /// The ZBike 2.0 declares the characteristic but never notifies it.
    /// </summary>
    public enum FtmsStatusOpCode : byte
    {
        Reset = 0x01,
        StoppedOrPausedByUser = 0x02,
        StoppedBySafetyKey = 0x03,
        StartedOrResumedByUser = 0x04,
        TargetSpeedChanged = 0x05,
        TargetInclineChanged = 0x06,
        TargetResistanceLevelChanged = 0x07,
        TargetPowerChanged = 0x08,
        TargetHeartRateChanged = 0x09,
        TargetedExpendedEnergyChanged = 0x0A,
        TargetedNumberOfStepsChanged = 0x0B,
        TargetedNumberOfStridesChanged = 0x0C,
        TargetedDistanceChanged = 0x0D,
        TargetedTrainingTimeChanged = 0x0E,
        TargetedTimeInTwoHeartRateZonesChanged = 0x0F,
        TargetedTimeInThreeHeartRateZonesChanged = 0x10,
        TargetedTimeInFiveHeartRateZonesChanged = 0x11,
        IndoorBikeSimulationParametersChanged = 0x12,
        WheelCircumferenceChanged = 0x13,
        SpinDownStatus = 0x14,
        TargetedCadenceChanged = 0x15,
        ControlPermissionLost = 0xFF,
    }

    /// <summary>
    /// One decoded Fitness Machine Status notification. Only the parameters of the three frames the ZBike
    /// sends are decoded; for any other op code the struct carries the op code alone.
    /// </summary>
    public readonly struct FtmsStatus
    {
        internal FtmsStatus(FtmsStatusOpCode opCode, int? targetResistanceLevel, int? targetPowerW, IndoorBikeSimulationParameters? simulation)
        {
            OpCode = opCode;
            TargetResistanceLevel = targetResistanceLevel;
            TargetPowerW = targetPowerW;
            Simulation = simulation;
        }

        public FtmsStatusOpCode OpCode { get; }

        /// <summary>
        /// Target Resistance Level Changed (0x07): one UINT8 octet, the level now in force on the scale of
        /// 0x2AD6 (0-20 on Infinity 1.40+, 0-200 before). Some client libraries misread this parameter as
        /// SINT16; the specification and the firmware use one octet.
        /// </summary>
        public int? TargetResistanceLevel { get; }

        /// <summary>Target Power Changed (0x08): SINT16 little-endian, the target the machine applied.</summary>
        public int? TargetPowerW { get; }

        /// <summary>Indoor Bike Simulation Parameters Changed (0x12): the six operand octets of the accepted procedure.</summary>
        public IndoorBikeSimulationParameters? Simulation { get; }
    }

    /// <summary>
    /// Decoder for the Fitness Machine Status characteristic (0x2ADA): one op code octet followed by its
    /// parameter, little-endian, no flags, no length prefix.
    /// </summary>
    public static class FtmsStatusCodec
    {
        public const ushort CharacteristicUuid = FtmsUuids.FitnessMachineStatus;

        /// <summary>Decodes a frame or throws <see cref="ProtocolFormatException"/>.</summary>
        public static FtmsStatus Decode(ReadOnlySpan<byte> data)
        {
            if (!TryDecode(data, out FtmsStatus status))
            {
                throw new ProtocolFormatException("Fitness Machine Status: a frame of " + data.Length + " octets is empty or too short for its op code.");
            }

            return status;
        }

        /// <summary>Decodes a frame; false when it is empty or too short for the parameter its op code requires.</summary>
        public static bool TryDecode(ReadOnlySpan<byte> data, out FtmsStatus status)
        {
            status = default;
            if (data.Length < 1)
            {
                return false;
            }

            var opCode = (FtmsStatusOpCode)data[0];
            ReadOnlySpan<byte> parameter = data.Slice(1);
            switch (opCode)
            {
                case FtmsStatusOpCode.TargetResistanceLevelChanged:
                    if (parameter.Length < 1)
                    {
                        return false;
                    }

                    status = new FtmsStatus(opCode, parameter[0], null, null);
                    return true;

                case FtmsStatusOpCode.TargetPowerChanged:
                    if (parameter.Length < 2)
                    {
                        return false;
                    }

                    status = new FtmsStatus(opCode, null, BinaryPrimitives.ReadInt16LittleEndian(parameter), null);
                    return true;

                case FtmsStatusOpCode.IndoorBikeSimulationParametersChanged:
                    if (!IndoorBikeSimulationParameters.TryReadFrom(parameter, out IndoorBikeSimulationParameters simulation))
                    {
                        return false;
                    }

                    status = new FtmsStatus(opCode, null, null, simulation);
                    return true;

                default:
                    status = new FtmsStatus(opCode, null, null, null);
                    return true;
            }
        }
    }
}
