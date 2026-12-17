#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Npc
{
    /// <summary>
    /// The built-in NPC content that does not depend on the player: the six pace partners, at
    /// 1.5 / 2.0 / 2.5 / 3.0 / 3.5 / 4.0 W/kg, each with a fictional name, a nationality and a kit (the Robopacer idea,
    /// fully offline). Each pacer's target is 75-80 % of its FTP, so it can hold
    /// it for hours and still push when its rubber band asks. The same riders are in testdata/npc/personalities.csv.
    /// </summary>
    public static class NpcCatalog
    {
        private static readonly NpcPersonality[] PacerList =
        {
            new NpcPersonality(
                "pacer_marta", "Marta R.", "ES", "zycle_white", NpcBikeType.Road,
                ftpWkg: 2.0, weightKg: 61.0, heightCm: 164.0, wPrimeKj: 13.0,
                new NpcTraits(steadiness: 0.95, aggression: 0.1, draftSeeking: 0.3, climber: 0.5, sprinter: 0.2, sociability: 0.9, fatigueResistance: 0.7),
                NpcRole.Pacer, targetWkg: 1.5, NpcRubberBand.WithMaxGap(30.0)),
            new NpcPersonality(
                "pacer_lukas", "Lukas B.", "DE", "alta_blue", NpcBikeType.Road,
                ftpWkg: 2.6, weightKg: 74.0, heightCm: 180.0, wPrimeKj: 15.0,
                new NpcTraits(steadiness: 0.92, aggression: 0.15, draftSeeking: 0.4, climber: 0.4, sprinter: 0.3, sociability: 0.7, fatigueResistance: 0.65),
                NpcRole.Pacer, targetWkg: 2.0, NpcRubberBand.WithMaxGap(35.0)),
            new NpcPersonality(
                "pacer_carmen", "Carmen V.", "ES", "zycle_red", NpcBikeType.Road,
                ftpWkg: 3.2, weightKg: 58.0, heightCm: 165.0, wPrimeKj: 18.0,
                new NpcTraits(steadiness: 0.9, aggression: 0.2, draftSeeking: 0.7, climber: 0.8, sprinter: 0.2, sociability: 0.8, fatigueResistance: 0.6),
                NpcRole.Pacer, targetWkg: 2.5, NpcRubberBand.WithMaxGap(40.0)),
            new NpcPersonality(
                "pacer_giulia", "Giulia M.", "IT", "azahar_orange", NpcBikeType.Road,
                ftpWkg: 3.8, weightKg: 57.0, heightCm: 167.0, wPrimeKj: 17.0,
                new NpcTraits(steadiness: 0.9, aggression: 0.25, draftSeeking: 0.5, climber: 0.7, sprinter: 0.3, sociability: 0.75, fatigueResistance: 0.7),
                NpcRole.Pacer, targetWkg: 3.0, NpcRubberBand.WithMaxGap(40.0)),
            new NpcPersonality(
                "pacer_noah", "Noah K.", "NL", "polder_teal", NpcBikeType.Aero,
                ftpWkg: 4.4, weightKg: 75.0, heightCm: 184.0, wPrimeKj: 21.0,
                new NpcTraits(steadiness: 0.9, aggression: 0.3, draftSeeking: 0.5, climber: 0.4, sprinter: 0.5, sociability: 0.6, fatigueResistance: 0.75),
                NpcRole.Pacer, targetWkg: 3.5, NpcRubberBand.WithMaxGap(45.0)),
            new NpcPersonality(
                "pacer_ines", "Ines F.", "PT", "atlantico_green", NpcBikeType.Aero,
                ftpWkg: 5.0, weightKg: 62.0, heightCm: 170.0, wPrimeKj: 20.0,
                new NpcTraits(steadiness: 0.92, aggression: 0.3, draftSeeking: 0.4, climber: 0.75, sprinter: 0.35, sociability: 0.6, fatigueResistance: 0.85),
                NpcRole.Pacer, targetWkg: 4.0, NpcRubberBand.WithMaxGap(50.0)),
        };

        /// <summary>The six pacers, by ascending target W/kg.</summary>
        public static IReadOnlyList<NpcPersonality> Pacers
        {
            get { return PacerList; }
        }

        /// <summary>The pacer whose target is closest to <paramref name="targetWkg"/>.</summary>
        public static NpcPersonality PacerFor(double targetWkg)
        {
            NpcPersonality best = PacerList[0];
            for (int i = 1; i < PacerList.Length; i++)
            {
                if (Math.Abs(PacerList[i].TargetWkg - targetWkg) < Math.Abs(best.TargetWkg - targetWkg))
                {
                    best = PacerList[i];
                }
            }

            return best;
        }
    }
}
