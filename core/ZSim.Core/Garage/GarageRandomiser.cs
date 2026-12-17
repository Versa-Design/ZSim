#nullable enable
using System;
using ZSim.Core.Npc;

namespace ZSim.Core.Garage
{
    /// <summary>
    /// The Garage's RANDOMISE: a coherent look from a seed. A bike type picks the frame, wheels and helmet
    /// the way <see cref="NpcAvatars"/> does (a TT helmet on a TT bike, a trail helmet on the MTB), then the kit, the head and
    /// the colours are drawn; the tyres are the frame's first. The rider's own body (build and skin tone) and the preset's
    /// name are kept. Always valid for the catalogue; the same seed gives the same look.
    /// </summary>
    public static class GarageRandomiser
    {
        public static AvatarConfig Coherent(uint seed, AvatarConfig current, ItemCatalog catalog)
        {
            if (current == null)
            {
                throw new ArgumentNullException(nameof(current));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            ulong state = seed;
            var bike = (NpcBikeType)(int)(Next(ref state) % 6u);
            uint bikeBits = Next(ref state);
            var config = new AvatarConfig
            {
                Name = current.Name,
                Build = current.Build,
                SkinTone = current.SkinTone,
                Hair = Pick(catalog, ItemCategory.Hair, Next(ref state), false),
                HairColour = (int)(Next(ref state) % (uint)catalog.HairColours.Count),
                Face = Pick(catalog, ItemCategory.Face, Next(ref state), false),
                Helmet = NpcAvatars.HelmetId(bike, bikeBits),
                Glasses = Next(ref state) % 5u == 0u ? "glasses_none" : Pick(catalog, ItemCategory.Glasses, Next(ref state), true),
                Cap = NpcAvatars.CapId(bike, Next(ref state), catalog),
                Jersey = Pick(catalog, ItemCategory.Jersey, Next(ref state), false),
                Bib = Pick(catalog, ItemCategory.Bib, Next(ref state), false),
                Socks = Pick(catalog, ItemCategory.Socks, Next(ref state), false),
                Shoes = Pick(catalog, ItemCategory.Shoes, Next(ref state), false),
                Gloves = Pick(catalog, ItemCategory.Gloves, Next(ref state), false),
                Frame = NpcAvatars.FrameId(bike),
                FrameColour = (int)(Next(ref state) % (uint)catalog.FrameColours.Count),
                Wheels = NpcAvatars.WheelsId(bike, bikeBits),
                Tyres = string.Empty,
                Bottles = (int)(Next(ref state) % (uint)(AvatarConfig.MaxBottles + 1)),
                BarComputer = current.BarComputer,
                NumberPlates = current.NumberPlates,
            };
            return config.Normalised(catalog);
        }

        /// <summary>SplitMix64, the top 32 bits: well mixed even for consecutive seeds.</summary>
        private static uint Next(ref ulong state)
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return (uint)((z ^ (z >> 31)) >> 32);
        }

        private static string Pick(ItemCatalog catalog, ItemCategory category, uint bits, bool skipNone)
        {
            var items = catalog.Of(category);
            int start = (int)(bits % (uint)items.Count);
            for (int k = 0; k < items.Count; k++)
            {
                CatalogItem item = items[(start + k) % items.Count];
                if (!skipNone || !item.IsNone)
                {
                    return item.Id;
                }
            }

            return items[0].Id;
        }
    }
}
