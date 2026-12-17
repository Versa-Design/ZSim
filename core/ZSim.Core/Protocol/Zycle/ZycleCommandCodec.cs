#nullable enable
using System;
using System.Buffers.Binary;

namespace ZSim.Core.Protocol.Zycle
{
    /// <summary>
    /// Codec for the Zycle Command characteristic (db6d0005-..., Write Without Response + Notify), big-endian.
    /// A request is a two-octet command value followed by its parameters. The answer is a 28-octet notification
    /// with <b>no command echo</b>: the bike writes the payload from the first octet and zero-pads (a Version
    /// answer is <c>01 27 00 ...</c>, not <c>00 01 01 27 ...</c>), and an unknown command is answered <c>CA 00 ...</c>.
    /// </summary>
    /// <remarks>
    /// Because the answer does not say what it answers, the caller states the request it expects:
    /// <see cref="TryDecode"/> takes the command that was written. The bike keeps the last command it received
    /// and <b>re-sends its answer on every periodic tick</b> (1 s, 200 ms in race mode) while notifications are
    /// enabled. A notification already queued when a new command is written therefore still carries the previous
    /// answer, and the device layer must not take the first notification after a write as the answer without a
    /// safeguard (one command at a time, and a second consistent notification before it is believed).
    /// </remarks>
    public static class ZycleCommandCodec
    {
        public const string CharacteristicUuid = ZycleUuids.Command;

        /// <summary>Length of every answer in octets.</summary>
        public const int ResponseLength = 28;

        /// <summary>First octet of the answer to a command the bike does not know.</summary>
        public const byte InvalidCommandMarker = 0xCA;

        /// <summary>Tooth counts in the cogs payload: chainring 1, chainring 2, sprockets 1 to 24.</summary>
        public const int CogsLength = 26;

        /// <summary>Set masses field that keeps that mass as it is.</summary>
        public const ushort KeepMass = 0xFFFF;

        /// <summary>Rider mass range the bike applies, in 0.01 kg: 40.00 to 120.00 kg.</summary>
        public const ushort RiderMassMinCentiKg = 4000;

        public const ushort RiderMassMaxCentiKg = 12000;

        /// <summary>Bike mass range the bike applies, in 0.01 kg: 3.00 to 50.00 kg.</summary>
        public const ushort BikeMassMinCentiKg = 300;

        public const ushort BikeMassMaxCentiKg = 5000;

        /// <summary>The masses every bike starts with after power-up, kg.</summary>
        public const double DefaultRiderMassKg = 75.0;

        public const double DefaultBikeMassKg = 10.0;

        private const int CommandLength = 2;

        // ------------------------------------------------------------------ requests

        /// <summary>Version (0x0001): <c>00 01</c>. Answered with the firmware major and minor octets.</summary>
        public static byte[] EncodeVersion()
        {
            return EncodeRequest(ZycleCommand.Version);
        }

        /// <summary>Get cogs (0x1100): <c>11 00</c>. Answered with the 26 tooth counts.</summary>
        public static byte[] EncodeGetCogs()
        {
            return EncodeRequest(ZycleCommand.GetCogs);
        }

        /// <summary>Get race mode (0x3007): <c>30 07</c>.</summary>
        public static byte[] EncodeGetRaceMode()
        {
            return EncodeRequest(ZycleCommand.GetRaceMode);
        }

        /// <summary>Get masses (0x3009): <c>30 09</c>. Answered with the rider and bike masses in use.</summary>
        public static byte[] EncodeGetMasses()
        {
            return EncodeRequest(ZycleCommand.GetMasses);
        }

        /// <summary>
        /// Set masses (0x3008): rider then bike, big-endian u16 in 0.01 kg; <see cref="KeepMass"/> leaves a field as it is.
        /// A field outside its range (<see cref="RiderMassMinCentiKg"/> to <see cref="RiderMassMaxCentiKg"/>,
        /// <see cref="BikeMassMinCentiKg"/> to <see cref="BikeMassMaxCentiKg"/>) is not applied and the other one still is;
        /// the answer carries the masses in use. Not persisted.
        /// </summary>
        public static byte[] EncodeSetMasses(ushort riderCentiKg, ushort bikeCentiKg)
        {
            byte[] frame = NewFrame(ZycleCommand.SetMasses, 4);
            BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(CommandLength), riderCentiKg);
            BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(CommandLength + 2), bikeCentiKg);
            return frame;
        }

        /// <summary>A mass in kg as the 0.01 kg units of Set masses, rounded (no range check here: see <see cref="EncodeSetMasses"/>).</summary>
        public static ushort ToCentiKg(double kg)
        {
            double units = Math.Round(kg * 100.0, MidpointRounding.AwayFromZero);
            return units <= 0.0 ? (ushort)0 : units >= KeepMass ? (ushort)(KeepMass - 1) : (ushort)units;
        }

        /// <summary>
        /// A request that carries no parameter: Version or any Get command. The commands that take parameters have
        /// their own encoders.
        /// </summary>
        /// <exception cref="ArgumentException"><paramref name="command"/> takes parameters or is not a command of this codec.</exception>
        public static byte[] EncodeRequest(ZycleCommand command)
        {
            if (!IsParameterless(command))
            {
                throw new ArgumentException(command + " takes parameters or is not a command of this codec.", nameof(command));
            }

            return NewFrame(command, 0);
        }

        // ------------------------------------------------------------------ responses

        /// <summary>
        /// The command whose layout the answer to <paramref name="request"/> has: the matching Get for a Set
        /// (Set masses is answered like Get masses), the command itself otherwise.
        /// </summary>
        public static ZycleCommand ResponseTo(ZycleCommand request)
        {
            switch (request)
            {
                case ZycleCommand.SetMasses:
                    return ZycleCommand.GetMasses;
                default:
                    return request;
            }
        }

        /// <summary>Decodes the answer to <paramref name="request"/> or throws <see cref="ProtocolFormatException"/>.</summary>
        public static ZycleCommandResponse Decode(ZycleCommand request, ReadOnlySpan<byte> data)
        {
            if (!TryDecode(request, data, out ZycleCommandResponse response))
            {
                throw new ProtocolFormatException("Zycle Command: a notification of " + data.Length + " octets is empty or too short for the answer to " + request + ".");
            }

            return response;
        }

        /// <summary>
        /// Decodes the answer to <paramref name="request"/>; false when the frame is empty, or shorter than the payload
        /// of the answer (version 2, cogs 26, race mode 1, masses 4 octets), or <paramref name="request"/> is
        /// not a command of this codec. A frame that is
        /// 0xCA followed only by zeros decodes as <see cref="ZycleCommandResponse.IsInvalidCommand"/>. Trailing octets
        /// are ignored (the answer is 28 octets, zero-padded).
        /// </summary>
        public static bool TryDecode(ZycleCommand request, ReadOnlySpan<byte> data, out ZycleCommandResponse response)
        {
            response = default;
            ZycleCommand command = ResponseTo(request);
            int payloadLength = PayloadLength(command);
            if (payloadLength == 0 || data.Length < 1)
            {
                return false;
            }

            if (IsInvalidCommandFrame(data))
            {
                response = new ZycleCommandResponse(command, true, data);
                return true;
            }

            if (data.Length < payloadLength)
            {
                return false;
            }

            response = new ZycleCommandResponse(command, false, data);
            return true;
        }

        /// <summary>Number of payload octets in the answer to <paramref name="command"/> (a Get command); 0 for anything else.</summary>
        public static int PayloadLength(ZycleCommand command)
        {
            switch (command)
            {
                case ZycleCommand.Version:
                    return 2;
                case ZycleCommand.GetCogs:
                    return CogsLength;
                case ZycleCommand.GetRaceMode:
                    return 1;
                case ZycleCommand.GetMasses:
                    return 4;
                default:
                    return 0;
            }
        }

        private static bool IsInvalidCommandFrame(ReadOnlySpan<byte> data)
        {
            if (data[0] != InvalidCommandMarker)
            {
                return false;
            }

            for (int i = 1; i < data.Length; i++)
            {
                if (data[i] != 0)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsParameterless(ZycleCommand command)
        {
            switch (command)
            {
                case ZycleCommand.Version:
                case ZycleCommand.GetCogs:
                case ZycleCommand.GetRaceMode:
                case ZycleCommand.GetMasses:
                    return true;
                default:
                    return false;
            }
        }

        private static byte[] NewFrame(ZycleCommand command, int parameterLength)
        {
            byte[] frame = new byte[CommandLength + parameterLength];
            BinaryPrimitives.WriteUInt16BigEndian(frame, (ushort)command);
            return frame;
        }
    }
}
