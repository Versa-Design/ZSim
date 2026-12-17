#nullable enable
using System;

namespace ZSim.Core.Protocol.Zycle
{
    /// <summary>
    /// One decoded notification of the Zycle Command characteristic: the payload of the command it answers, typed.
    /// Properties that do not belong to <see cref="Command"/> are null. The frame has no command echo and no
    /// length field; it is the payload from the first octet, zero-padded to 28 (see <see cref="ZycleCommandCodec"/>).
    /// </summary>
    /// <remarks>
    /// The 28 octets are kept inline (four 64-bit words) so that <see cref="ZycleCommandCodec.TryDecode"/> never
    /// allocates, as the device-layer rules require; the cogs are read with
    /// <see cref="CopyCogsTo"/>.
    /// </remarks>
    public readonly struct ZycleCommandResponse
    {
        private readonly ulong _word0;
        private readonly ulong _word1;
        private readonly ulong _word2;
        private readonly ulong _word3;

        internal ZycleCommandResponse(ZycleCommand command, bool isInvalidCommand, ReadOnlySpan<byte> frame)
        {
            Command = command;
            IsInvalidCommand = isInvalidCommand;
            _word0 = Pack(frame, 0);
            _word1 = Pack(frame, 8);
            _word2 = Pack(frame, 16);
            _word3 = Pack(frame, 24);
        }

        /// <summary>The command whose payload this is: the Get form, also when the request was a Set (the bike answers a Set like the matching Get).</summary>
        public ZycleCommand Command { get; }

        /// <summary>
        /// True when the bike did not recognise the command and answered 0xCA followed by zeros. None of the payloads
        /// of this codec can take that value in practice.
        /// </summary>
        public bool IsInvalidCommand { get; }

        /// <summary>Firmware major version (octet 0) for <see cref="ZycleCommand.Version"/>.</summary>
        public int? FirmwareMajor
        {
            get { return Is(ZycleCommand.Version) ? (int?)Octet(0) : null; }
        }

        /// <summary>Firmware minor version (octet 1) for <see cref="ZycleCommand.Version"/>, a plain integer: <c>01 27</c> is 1.39, <c>01 29</c> is 1.41.</summary>
        public int? FirmwareMinor
        {
            get { return Is(ZycleCommand.Version) ? (int?)Octet(1) : null; }
        }

        /// <summary>Race mode for <see cref="ZycleCommand.GetRaceMode"/>: true when the bike notifies at 5 Hz.</summary>
        public bool? RaceMode
        {
            get { return Is(ZycleCommand.GetRaceMode) ? (bool?)(Octet(0) != 0) : null; }
        }

        /// <summary>Rider mass in use, kg, for <see cref="ZycleCommand.GetMasses"/> (also the answer to Set masses).</summary>
        public double? RiderMassKg
        {
            get { return Is(ZycleCommand.GetMasses) ? (double?)(ReadUInt16(0) / 100.0) : null; }
        }

        /// <summary>Bike mass in use, kg, for <see cref="ZycleCommand.GetMasses"/> (also the answer to Set masses).</summary>
        public double? BikeMassKg
        {
            get { return Is(ZycleCommand.GetMasses) ? (double?)(ReadUInt16(2) / 100.0) : null; }
        }

        /// <summary>
        /// Copies the 26 tooth counts of <see cref="ZycleCommand.GetCogs"/> (chainring 1, chainring 2, sprocket 1 to 24;
        /// 0 ends a list) into <paramref name="destination"/>, which must hold at least 26 octets.
        /// </summary>
        /// <exception cref="InvalidOperationException">The response does not carry the cogs.</exception>
        public void CopyCogsTo(Span<byte> destination)
        {
            if (!Is(ZycleCommand.GetCogs))
            {
                throw new InvalidOperationException("The response is not a Get cogs payload.");
            }

            CopyOctetsTo(destination, ZycleCommandCodec.CogsLength);
        }

        private bool Is(ZycleCommand command)
        {
            return !IsInvalidCommand && Command == command;
        }

        private int ReadUInt16(int start)
        {
            return (Octet(start) << 8) | Octet(start + 1);
        }

        private void CopyOctetsTo(Span<byte> destination, int count)
        {
            if (destination.Length < count)
            {
                throw new ArgumentException("The destination must hold at least " + count + " octets.", nameof(destination));
            }

            for (int i = 0; i < count; i++)
            {
                destination[i] = Octet(i);
            }
        }

        private byte Octet(int index)
        {
            ulong word;
            switch (index >> 3)
            {
                case 0:
                    word = _word0;
                    break;
                case 1:
                    word = _word1;
                    break;
                case 2:
                    word = _word2;
                    break;
                default:
                    word = _word3;
                    break;
            }

            return (byte)(word >> ((index & 7) * 8));
        }

        private static ulong Pack(ReadOnlySpan<byte> frame, int start)
        {
            ulong word = 0;
            for (int i = 0; i < 8 && start + i < frame.Length; i++)
            {
                word |= (ulong)frame[start + i] << (8 * i);
            }

            return word;
        }
    }
}
