#nullable enable
using System;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Devices.ZBike
{
    /// <summary>
    /// The Zycle Command notifications collected during configuration (Infinity only), raw and decoded. A response is
    /// the payload of the command, zero-padded to 28 octets, with no command echo; an
    /// unknown command answers <c>CA</c>. The raw octets are kept as received; the typed answers come from
    /// <see cref="ZycleCommandCodec"/>. Empty (null) when no response arrived.
    /// </summary>
    public sealed class ZycleCommandResponses
    {
        /// <summary>Teeth octets in a Get Cogs response: ring 1, ring 2, sprockets 1-24 (0 ends the list).</summary>
        public const int CogOctets = ZycleCommandCodec.CogsLength;

        public static readonly ZycleCommandResponses None = new ZycleCommandResponses(null, null, null);

        public ZycleCommandResponses(byte[]? version, byte[]? cogs, byte[]? raceMode)
        {
            Version = Copy(version);
            Cogs = Copy(cogs);
            RaceMode = Copy(raceMode);
            VersionResponse = Decode(ZycleCommand.Version, version);
            CogsResponse = Decode(ZycleCommand.GetCogs, cogs);
            RaceModeResponse = Decode(ZycleCommand.GetRaceMode, raceMode);
        }

        /// <summary>Response to 0x0001 Version: firmware major, minor (<c>01 29</c> is 1.41).</summary>
        public ReadOnlyMemory<byte> Version { get; }

        /// <summary>Response to 0x1100 Get Cogs.</summary>
        public ReadOnlyMemory<byte> Cogs { get; }

        /// <summary>Response to 0x3007 Get Race Mode: one octet, 0 or 1.</summary>
        public ReadOnlyMemory<byte> RaceMode { get; }

        /// <summary>The 26 raw teeth octets of the Get Cogs response; empty when it did not arrive.</summary>
        public ReadOnlyMemory<byte> RawCogTeeth
        {
            get { return Prefix(Cogs, CogOctets); }
        }

        /// <summary>The Version answer, decoded; null when it did not arrive or is too short.</summary>
        public ZycleCommandResponse? VersionResponse { get; }

        /// <summary>The Get Cogs answer, decoded; null when it did not arrive or is too short.</summary>
        public ZycleCommandResponse? CogsResponse { get; }

        /// <summary>The Get Race Mode answer, decoded; <c>IsInvalidCommand</c> on a bike without race mode.</summary>
        public ZycleCommandResponse? RaceModeResponse { get; }

        /// <summary>The firmware version the Version command reported (no build text); null without a valid answer.</summary>
        public FirmwareRevision? FirmwareVersion
        {
            get
            {
                ZycleCommandResponse? response = VersionResponse;
                return response.HasValue && response.Value.FirmwareMajor.HasValue && response.Value.FirmwareMinor.HasValue
                    ? new FirmwareRevision(response.Value.FirmwareMajor.Value, response.Value.FirmwareMinor.Value, string.Empty)
                    : (FirmwareRevision?)null;
            }
        }

        /// <summary>Race mode as the bike answered it; null when it answered <c>CA</c> (no race mode) or not at all.</summary>
        public bool? RaceModeEnabled
        {
            get { return RaceModeResponse?.RaceMode; }
        }

        /// <summary>True when the bike answered the race mode command with <c>CA</c>: its firmware has no race mode.</summary>
        public bool RaceModeUnsupported
        {
            get { return RaceModeResponse.HasValue && RaceModeResponse.Value.IsInvalidCommand; }
        }

        private static ZycleCommandResponse? Decode(ZycleCommand request, byte[]? frame)
        {
            return frame != null && ZycleCommandCodec.TryDecode(request, frame, out ZycleCommandResponse response)
                ? response
                : (ZycleCommandResponse?)null;
        }

        private static ReadOnlyMemory<byte> Copy(byte[]? frame)
        {
            return frame == null ? ReadOnlyMemory<byte>.Empty : new ReadOnlyMemory<byte>((byte[])frame.Clone());
        }

        private static ReadOnlyMemory<byte> Prefix(ReadOnlyMemory<byte> frame, int length)
        {
            return frame.Length < length ? frame : frame.Slice(0, length);
        }
    }
}
