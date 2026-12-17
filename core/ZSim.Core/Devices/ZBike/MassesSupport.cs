#nullable enable
namespace ZSim.Core.Devices.ZBike
{
    /// <summary>Whether a bike takes the Zycle Set Masses command (0x3008).</summary>
    public enum MassesSupport
    {
        /// <summary>Not asked yet on this connection.</summary>
        Unknown,

        /// <summary>The bike answered with the masses in use.</summary>
        Supported,

        /// <summary>The bike answered CA: its firmware does not know the command. It rides at 75 + 10 kg.</summary>
        NotSupported,
    }
}
