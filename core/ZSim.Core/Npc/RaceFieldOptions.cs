#nullable enable
namespace ZSim.Core.Npc
{
    /// <summary>Input of <see cref="RaceFieldGenerator.Generate"/>.</summary>
    public sealed class RaceFieldOptions
    {
        public RaceCategory Category { get; set; } = RaceCategory.C;

        /// <summary>The FTP the field is scaled to, in W/kg (normally the player's), from 1.0 to 6.0.</summary>
        public double ReferenceFtpWkg { get; set; } = 3.0;

        /// <summary>Riders in the field, 20 to 60.</summary>
        public int RiderCount { get; set; } = 40;

        /// <summary>Race seed: the same seed and options give the same field.</summary>
        public ulong Seed { get; set; } = 1;

        /// <summary>Prefix of the generated ids ("racer" gives racer_01, racer_02, ...).</summary>
        public string IdPrefix { get; set; } = "racer";

        /// <summary>
        /// The category is a fixed W/kg band (<see cref="RaceFieldGenerator.WkgBandFor"/>) instead of a band around
        /// <see cref="ReferenceFtpWkg"/>: races. Traffic and companions stay relative.
        /// </summary>
        public bool FixedBands { get; set; }
    }
}
