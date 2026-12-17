#nullable enable
using UnityEngine;
using ZSim.Core.Garage;
using ZSim.Core.Npc;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// What an NPC rider looks like beyond its <see cref="NpcAvatars.For"/> kit and body (the jersey and skin tables went with the
    /// kit shader): the helmet colourway drawn from its id, so a rider keeps its look for
    /// the whole ride and in every ride with the same field, and its cadence (the riding position comes from its
    /// bike).
    /// </summary>
    public static class NpcLooks
    {
        /// <summary>The helmet colourway of <see cref="ZSim.Unity.Avatars.HelmetPaints"/>, drawn from the id.</summary>
        public static int HelmetColourway(string id)
        {
            return (int)((Hash(id) >> 3) % (uint)ZSim.Unity.Avatars.HelmetPaints.Count);
        }

        /// <summary>The helmet an NPC wears: <see cref="NpcAvatars.HelmetId"/>, from its bike type and id, as the garage gives it.</summary>
        public static ZSim.Unity.Avatars.HelmetStyle HelmetStyle(NpcPersonality personality)
        {
            return ZSim.Unity.Avatars.HelmetBuilder.StyleFor(NpcAvatars.HelmetId(personality.BikeType, NpcAvatars.Hash(personality.Id)));
        }

        /// <summary>The rider's own preferred cadence offset, rpm (-6 to +6).</summary>
        public static float CadenceOffsetRpm(string id)
        {
            return ((Hash(id) >> 11) % 13u) - 6f;
        }

        /// <summary>FNV-1a 32 of the characters: stable across runs and platforms (string.GetHashCode is not).</summary>
        public static uint Hash(string text)
        {
            uint hash = 2166136261u;
            for (int i = 0; i < text.Length; i++)
            {
                hash = (hash ^ text[i]) * 16777619u;
            }

            return hash;
        }
    }
}
