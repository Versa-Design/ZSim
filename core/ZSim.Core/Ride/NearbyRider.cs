#nullable enable
namespace ZSim.Core.Ride
{
    /// <summary>
    /// One row of the riders-nearby panel, filled by <see cref="RideEngine.FillNearbyRiders"/>.
    /// Texts are references to the riders' own strings; nothing is formatted here.
    /// </summary>
    public readonly struct NearbyRider
    {
        /// <summary>A rider is drawn with the drafting icon above this draft saving.</summary>
        public const double DraftingThreshold = 0.005;

        public NearbyRider(string id, string name, string country, bool isPlayer, bool isPacer, double gapM, double gapS, double wkg, double draftSaving)
        {
            Id = id;
            Name = name;
            Country = country;
            IsPlayer = isPlayer;
            IsPacer = isPacer;
            GapM = gapM;
            GapS = gapS;
            Wkg = wkg;
            DraftSaving = draftSaving;
        }

        public string Id { get; }

        /// <summary>The NPC's name; the player's row has the engine's player name (the panel writes "You").</summary>
        public string Name { get; }

        /// <summary>ISO 3166 alpha-2 country of an NPC; empty for the player.</summary>
        public string Country { get; }

        public bool IsPlayer { get; }

        /// <summary>The pace partner (role Pacer): the blue P.</summary>
        public bool IsPacer { get; }

        /// <summary>Distance ahead of the player along the route, m (positive ahead, negative behind; 0 for the player).</summary>
        public double GapM { get; }

        /// <summary>The gap in time at the player's speed (at least 1 m/s), s, signed like <see cref="GapM"/>.</summary>
        public double GapS { get; }

        /// <summary>Mean power of the last 3 s over the rider's mass, W/kg.</summary>
        public double Wkg { get; }

        /// <summary>Aerodynamic saving of the draft in the last tick (0 to 1).</summary>
        public double DraftSaving { get; }

        /// <summary>The rider is in another rider's draft.</summary>
        public bool IsDrafting
        {
            get { return DraftSaving > DraftingThreshold; }
        }
    }
}
