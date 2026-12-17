#nullable enable
using System.Globalization;

namespace ZSim.Core.Npc
{
    /// <summary>What an NPC brain decided for one tick.</summary>
    public readonly struct NpcDecision
    {
        public NpcDecision(double targetPowerW, NpcLaneIntent lane, RacerTactic tactic, double desiredPowerW)
        {
            TargetPowerW = targetPowerW;
            Lane = lane;
            Tactic = tactic;
            DesiredPowerW = desiredPowerW;
        }

        /// <summary>
        /// Power to ride this tick, in watts: the desired power after the rider's response lag and the physiology bounds
        /// (peak power, W' balance). This is what the physics applies and what feeds the W' model.
        /// </summary>
        public double TargetPowerW { get; }

        public NpcLaneIntent Lane { get; }

        public RacerTactic Tactic { get; }

        /// <summary>What the behaviour asked for before the response lag and the physiology bounds (NPC lab diagnostics).</summary>
        public double DesiredPowerW { get; }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0:0} W (wanted {1:0} W), {2}, {3}", TargetPowerW, DesiredPowerW, Tactic, Lane);
        }
    }
}
