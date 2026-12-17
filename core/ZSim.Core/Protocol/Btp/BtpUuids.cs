#nullable enable
namespace ZSim.Core.Protocol.Btp
{
    /// <summary>
    /// 128-bit UUIDs of the legacy Bkool trainer service ("BTP") that both ZBike models still expose.
    /// Base F03Exxxx-4910-473C-BE46-960948C2F59C with the 16-bit alias in the xxxx position. The published
    /// Integration Guide reserves the service ("other vendor, ignore"), so using it is a firmware fact, not a
    /// supported API: ZSim uses it behind a feature flag for the rider mass and for app-driven shifting until Zycle
    /// ships proper commands.
    /// </summary>
    public static class BtpUuids
    {
        public const string Service = "f03eee01-4910-473c-be46-960948c2f59c";

        /// <summary>Command characteristic: Write Without Response (8 octets) and Notify (8 octets, the bike's gear and mode events).</summary>
        public const string Command = "f03ee002-4910-473c-be46-960948c2f59c";
    }
}
