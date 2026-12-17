#nullable enable
namespace ZSim.Core.Trainer
{
    /// <summary>What the trainer controller drives the bike with.</summary>
    public enum TrainerMode
    {
        /// <summary>SIM: Set Indoor Bike Simulation (grade, wind, Crr, Cw) from the road under the avatar.</summary>
        Simulation = 0,

        /// <summary>ERG: Set Target Power from the workout interval, with +-1 W edits and the optional spiral-of-death guard.</summary>
        Erg = 1,

        /// <summary>Manual resistance level (0-20 on the Infinity 1.40+, 0-200 on the 2.0, from 0x2AD6).</summary>
        Resistance = 2,

        /// <summary>Watt Lock: an ERG target held on the bike while the avatar keeps moving by the physics model.</summary>
        WattLock = 3,
    }
}
