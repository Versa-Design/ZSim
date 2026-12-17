#nullable enable
namespace ZSim.Core.Protocol.Zycle
{
    /// <summary>
    /// Command values of the Zycle Command characteristic (db6d0005-..., Write Without Response + Notify): a
    /// two-octet big-endian value, optionally followed by parameters. Only the commands ZSim sends are named: it reads
    /// the bike's configuration and gives it the rider's masses, and never changes a stored setting. Zycle's
    /// integration guide describes the commands open to third parties; every other value is reserved by Zycle ("do
    /// not send") and is deliberately absent, so the codec cannot produce it.
    /// </summary>
    public enum ZycleCommand : ushort
    {
        /// <summary>Firmware version; answered with the major and minor octets.</summary>
        Version = 0x0001,

        /// <summary>Get the chainrings and sprockets: 26 octets of tooth counts.</summary>
        GetCogs = 0x1100,

        /// <summary>Get race mode (one octet, 0 or 1): whether the bike notifies five times per second instead of once.</summary>
        GetRaceMode = 0x3007,

        /// <summary>
        /// Set masses: rider and bike mass, two big-endian u16 in 0.01 kg (0xFFFF keeps a field). Not stored by the bike,
        /// which starts at 75 + 10 kg on every power-up. Answered like <see cref="GetMasses"/> with the masses in use.
        /// </summary>
        SetMasses = 0x3008,

        /// <summary>Get masses: the rider and bike masses in use, two big-endian u16 in 0.01 kg.</summary>
        GetMasses = 0x3009,
    }
}
