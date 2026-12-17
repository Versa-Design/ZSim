#nullable enable
using System;
using ZSim.Core.Session;

namespace ZSim.Core.Npc
{
    /// <summary>
    /// One NPC as the ride engine drives it: its personality, its brain and its W' balance, kept consistent.
    /// <see cref="Tick"/> fills the context's W' balance from the model, asks the brain, and charges the model with
    /// the power decided, which is the power the NPC rides (NPC power is not measured, so nothing else can differ).
    /// </summary>
    public sealed class NpcRider
    {
        public NpcRider(NpcPersonality personality, IRandomSource random, NpcBrainTuning? tuning = null)
        {
            Personality = personality ?? throw new ArgumentNullException(nameof(personality));
            Brain = new NpcBrain(personality, random, tuning);
            Fatigue = WPrimeBalance.For(personality);
        }

        public NpcPersonality Personality { get; }

        public NpcBrain Brain { get; }

        public WPrimeBalance Fatigue { get; }

        public NpcDecision LastDecision { get; private set; }

        /// <summary>A rider whose random stream is derived from the session seed and its personality id.</summary>
        public static NpcRider Create(NpcPersonality personality, ulong sessionSeed, NpcBrainTuning? tuning = null)
        {
            if (personality is null)
            {
                throw new ArgumentNullException(nameof(personality));
            }

            return new NpcRider(personality, XorShiftRandom.ForStream(sessionSeed, personality.Id), tuning);
        }

        /// <summary>One tick: decide, then account the decided power in the W' balance.</summary>
        public NpcDecision Tick(NpcContext context)
        {
            double dt = context.DeltaTimeS > 0.0 ? context.DeltaTimeS : NpcBrainTuning.DefaultTickS;
            context.WPrimeBalanceJ = Fatigue.BalanceJ;
            context.DeltaTimeS = dt;
            NpcDecision decision = Brain.Tick(context);
            Fatigue.Update(decision.TargetPowerW, dt);
            LastDecision = decision;
            return decision;
        }
    }
}
