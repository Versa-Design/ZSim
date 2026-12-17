#nullable enable
using System;
using ZSim.Core.Npc;
using ZSim.Core.Profiles;

namespace ZSim.Core.Garage
{
    /// <summary>
    /// What an NPC wears and rides, drawn from its personality: the jersey is its kit, the frame follows its
    /// bike type, and everything else comes from a hash of its id, so a rider looks the same in every ride with the same field.
    /// The frame, wheels and helmet chosen here are also its physics (<see cref="GarageSetup.ForNpc"/>).
    /// </summary>
    public static class NpcAvatars
    {
        /// <summary>The look of one NPC: its garage config and its body (the part the player keeps in the profile).</summary>
        public static NpcAvatar For(NpcPersonality personality, ItemCatalog catalog)
        {
            if (personality == null)
            {
                throw new ArgumentNullException(nameof(personality));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            uint h = Hash(personality.Id);
            double heightM = personality.HeightCm / 100.0;
            double bmi = personality.WeightKg / (heightM * heightM);
            var config = new AvatarConfig
            {
                Build = bmi < 21.0 ? BodyBuild.Slim : bmi < 25.0 ? BodyBuild.Athletic : BodyBuild.Heavy,
                SkinTone = (int)((h >> 5) % (uint)catalog.SkinTones.Count),
                Hair = Pick(catalog, ItemCategory.Hair, h >> 8),
                HairColour = (int)((h >> 11) % (uint)catalog.HairColours.Count),
                Face = Pick(catalog, ItemCategory.Face, h >> 14),
                Helmet = HelmetId(personality.BikeType, h),
                Glasses = ((h >> 17) & 7u) == 0u ? "glasses_none" : Pick(catalog, ItemCategory.Glasses, h >> 20, skipNone: true),
                Cap = CapId(personality.BikeType, h, catalog),
                Jersey = catalog.Find(personality.Kit, ItemCategory.Jersey)?.Id ?? Pick(catalog, ItemCategory.Jersey, h >> 3),
                Bib = ((h >> 23) % 3u) == 0u ? "bib_kit" : "bib_black",
                Socks = Pick(catalog, ItemCategory.Socks, h >> 25),
                Shoes = Pick(catalog, ItemCategory.Shoes, h >> 27),
                Gloves = ((h >> 29) & 3u) == 0u ? "gloves_none" : "gloves_full",
                Frame = FrameId(personality.BikeType),
                FrameColour = (int)((h >> 1) % (uint)catalog.FrameColours.Count),
                Wheels = WheelsId(personality.BikeType, h),
                Tyres = string.Empty,
                Bottles = 1 + (int)((h >> 30) & 1u),
                NumberPlates = true,
            };
            Sex sex = ((h >> 4) & 1u) == 0u ? Sex.Male : Sex.Female;
            return new NpcAvatar(config.Normalised(catalog), sex, personality.HeightCm, personality.WeightKg);
        }

        /// <summary>The frame of a bike type.</summary>
        public static string FrameId(NpcBikeType bike)
        {
            switch (bike)
            {
                case NpcBikeType.Aero: return "frame_aero";
                case NpcBikeType.TimeTrial: return "frame_tt";
                case NpcBikeType.Gravel: return "frame_gravel";
                case NpcBikeType.Mtb: return "frame_mtb";
                case NpcBikeType.Classic: return "frame_classic";
                default: return "frame_endurance";
            }
        }

        /// <summary>The wheels of an NPC: deep or disc on TT and aero bikes, now and then 50 mm on a road bike, shallow otherwise.</summary>
        public static string WheelsId(NpcBikeType bike, uint hash)
        {
            switch (bike)
            {
                case NpcBikeType.TimeTrial: return (hash & 1u) == 0u ? "wheels_disc" : "wheels_80";
                case NpcBikeType.Aero: return (hash % 3u) == 1u ? "wheels_80" : "wheels_50";
                case NpcBikeType.Road: return (hash % 3u) == 0u ? "wheels_50" : "wheels_shallow";
                default: return "wheels_shallow";
            }
        }

        /// <summary>The helmet of an NPC: a TT helmet on a TT bike, often an aero road helmet on an aero bike, a trail or gravel helmet off-road.</summary>
        public static string HelmetId(NpcBikeType bike, uint hash)
        {
            uint pick = (hash >> 2) % 4u;
            switch (bike)
            {
                case NpcBikeType.TimeTrial: return (pick & 1u) == 0u ? "helmet_tt_long" : "helmet_tt_short";
                case NpcBikeType.Aero: return pick < 2u ? "helmet_aero" : "helmet_road";
                case NpcBikeType.Gravel: return "helmet_gravel";
                case NpcBikeType.Mtb: return "helmet_trail";
                case NpcBikeType.Classic: return pick == 0u ? "helmet_hairnet" : "helmet_road";
                default: return pick == 3u ? "helmet_climber" : "helmet_road";
            }
        }

        /// <summary>A cotton cap under the helmet: half the riders of classic bikes, one in ten of the rest.</summary>
        public static string CapId(NpcBikeType bike, uint hash, ItemCatalog catalog)
        {
            bool cap = bike == NpcBikeType.Classic ? ((hash >> 12) & 1u) == 0u : ((hash >> 12) % 10u) == 0u;
            return cap ? Pick(catalog, ItemCategory.Cap, hash >> 16, skipNone: true) : "cap_none";
        }

        /// <summary>FNV-1a 32 of the characters: stable across runs and platforms (string.GetHashCode is not), allocation-free.</summary>
        public static uint Hash(string text)
        {
            uint hash = 2166136261u;
            for (int i = 0; i < text.Length; i++)
            {
                hash = (hash ^ text[i]) * 16777619u;
            }

            return hash;
        }

        private static string Pick(ItemCatalog catalog, ItemCategory category, uint bits, bool skipNone = false)
        {
            var items = catalog.Of(category);
            int count = items.Count;
            int start = (int)(bits % (uint)count);
            for (int k = 0; k < count; k++)
            {
                CatalogItem item = items[(start + k) % count];
                if (!skipNone || !item.IsNone)
                {
                    return item.Id;
                }
            }

            return items[0].Id;
        }
    }

    /// <summary>An NPC's look: its garage config and its body.</summary>
    public sealed class NpcAvatar
    {
        public NpcAvatar(AvatarConfig config, Sex sex, double heightCm, double weightKg)
        {
            Config = config;
            Sex = sex;
            HeightCm = heightCm;
            WeightKg = weightKg;
        }

        public AvatarConfig Config { get; }

        public Sex Sex { get; }

        public double HeightCm { get; }

        public double WeightKg { get; }
    }
}
