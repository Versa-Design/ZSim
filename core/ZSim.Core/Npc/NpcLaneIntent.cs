#nullable enable
using System.Globalization;

namespace ZSim.Core.Npc
{
    /// <summary>Why an NPC wants to be in a lane.</summary>
    public enum NpcLaneIntentKind
    {
        /// <summary>Its own preferred lane (nothing to react to).</summary>
        Hold = 0,

        /// <summary>Tucked in behind the nearest wheel ahead.</summary>
        Draft = 1,

        /// <summary>Beside another rider (sociable companions and traffic).</summary>
        Alongside = 2,

        /// <summary>Moving out to pass a slower rider in its lane.</summary>
        Overtake = 3,
    }

    /// <summary>The lateral position an NPC is steering to; the ride engine moves it there at a realistic lateral speed.</summary>
    public readonly struct NpcLaneIntent
    {
        public NpcLaneIntent(double targetLaneM, NpcLaneIntentKind kind)
        {
            TargetLaneM = targetLaneM;
            Kind = kind;
        }

        /// <summary>Target lateral offset from the road centre line, in metres, within the road's half width.</summary>
        public double TargetLaneM { get; }

        public NpcLaneIntentKind Kind { get; }

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} {1:0.00} m", Kind, TargetLaneM);
        }
    }
}
