#nullable enable
using System.Collections.Generic;
using ZSim.Core.Physics;

namespace ZSim.Core.Garage
{
    /// <summary>
    /// The built-in garage: the official Zycle
    /// jersey (a printed kit) and 20 jerseys from ten pattern masks (the 14 NPC kit ids are 14 of them), 6
    /// bibs, socks in 3 lengths × 3 patterns, 6 shoes, full-finger gloves or none, 8
    /// helmets and none, 6 glasses and none, caps, 10 hairstyles, 6 faces, 6 frames, 4 wheel sets, 5 tyres, and the skin,
    /// hair and frame palettes. Names are fictional (no real brands). The first item of each category is what
    /// an unknown id falls back to.
    /// </summary>
    internal static class GarageContent
    {
        private static readonly string[] AllWheels = { "wheels_shallow", "wheels_50", "wheels_80", "wheels_disc" };
        private static readonly string[] RoadTyres = { "tyre_slick25", "tyre_slick28", "tyre_semi32" };

        public static ItemCatalog Create()
        {
            var items = new List<CatalogItem>();
            Jerseys(items);
            Clothing(items);
            Head(items);
            Bike(items);
            return new ItemCatalog(
                items,
                new[] { "#F5D6C6", "#EDC1A4", "#E0AC88", "#C98E66", "#A8714D", "#8A5A3C", "#6A422B", "#4A2E1F" },
                new[] { "#1C1410", "#3B2417", "#6A4127", "#9A6A3E", "#D8B26E", "#A8432A", "#8C8C8C", "#E5E2DA" },
                new[] { "#C8102E", "#15161A", "#F3F4F6", "#3B82F6", "#22C55E", "#EAB308" });
        }

        private static void Jerseys(List<CatalogItem> items)
        {
            // The official Zycle jersey: its print is the kit sheet KitZycleOfficial (tools/kit-sheet.py), drawn
            // over the main colour; red trim for the collar inside. No ZYCLE letters over it: the print has its own.
            items.Add(new CatalogItem("zycle_official", ItemCategory.Jersey)
            {
                Cut = JerseyCut.ShortSleeve,
                Print = "KitZycleOfficial",
                Colours = new[] { "#F7F7F7", "#C8102E", "#C8102E" },
            });
            Jersey(items, "zycle_red", JerseyCut.ShortSleeve, "plain", "#C8102E", "#0B0B0D", "#FFFFFF");
            Jersey(items, "zycle_white", JerseyCut.ShortSleeve, "collar", "#F3F4F6", "#C8102E", "#0B0B0D");
            Jersey(items, "zycle_black", JerseyCut.LongSleeve, "sash", "#15161A", "#C8102E", "#F3F4F6");
            Jersey(items, "zycle_aero", JerseyCut.Aero, "yoke", "#C8102E", "#0B0B0D", "#F3F4F6");
            Jersey(items, "azahar_orange", JerseyCut.ShortSleeve, "hoops", "#F97316", "#FFFFFF", "#F97316");
            Jersey(items, "albufera_teal", JerseyCut.ShortSleeve, "fade", "#0E9AA7", "#0B3C49", "#FFFFFF");
            Jersey(items, "calderona_green", JerseyCut.ShortSleeve, "chevron", "#1F7A3A", "#E8E3C8", "#1F7A3A");
            Jersey(items, "alta_blue", JerseyCut.LongSleeve, "block", "#1E5BCC", "#0B1B3A", "#FFFFFF");
            Jersey(items, "pirineo_white", JerseyCut.LongSleeve, "panels", "#DCE6F5", "#5B7BA8", "#FFFFFF");
            Jersey(items, "costa_yellow", JerseyCut.ShortSleeve, "sash", "#FACC15", "#0B0B0D", "#FACC15");
            Jersey(items, "velodromo_black", JerseyCut.Aero, "pinstripe", "#111216", "#6B7280", "#111216");
            Jersey(items, "levante_purple", JerseyCut.ShortSleeve, "chevron", "#7E3AA8", "#F5D0FE", "#7E3AA8");
            Jersey(items, "meseta_ochre", JerseyCut.ShortSleeve, "block", "#C9952F", "#5A3A12", "#F3E3B5");
            Jersey(items, "polder_teal", JerseyCut.ShortSleeve, "hoops", "#14707E", "#E2E8F0", "#14707E");
            Jersey(items, "atlantico_green", JerseyCut.Aero, "panels", "#2FB872", "#0B3B2A", "#E8FFF2");
            Jersey(items, "sierra_grey", JerseyCut.LongSleeve, "yoke", "#6B7280", "#1F2937", "#E5E7EB");
            Jersey(items, "soto_red", JerseyCut.ShortSleeve, "collar", "#9F1D20", "#E8DCC4", "#3F5A2A");
            Jersey(items, "riu_blue", JerseyCut.LongSleeve, "fade", "#2B5D8A", "#9CC7E8", "#FFFFFF");
            Jersey(items, "brisa_gilet", JerseyCut.Gilet, "panels", "#E5E7EB", "#94A3B8", "#E5E7EB");
            Jersey(items, "escarcha_navy", JerseyCut.LongSleeve, "pinstripe", "#0F172A", "#60A5FA", "#0F172A");
        }

        private static void Clothing(List<CatalogItem> items)
        {
            Plain(items, "bib_black", ItemCategory.Bib, "#111216");
            Plain(items, "bib_navy", ItemCategory.Bib, "#1B2A4A");
            Plain(items, "bib_charcoal", ItemCategory.Bib, "#3A3D44");
            Plain(items, "bib_white", ItemCategory.Bib, "#F3F4F6");
            Plain(items, "bib_red", ItemCategory.Bib, "#C8102E");
            items.Add(new CatalogItem("bib_kit", ItemCategory.Bib) { Variant = "kit" });

            foreach (string length in new[] { "mid", "low", "high" })
            {
                items.Add(new CatalogItem("socks_" + length + "_plain", ItemCategory.Socks) { Variant = length, Pattern = "plain", Colours = new[] { "#F3F4F6" } });
                items.Add(new CatalogItem("socks_" + length + "_stripe", ItemCategory.Socks) { Variant = length, Pattern = "stripe", Colours = new[] { "#F3F4F6" } });
                items.Add(new CatalogItem("socks_" + length + "_kit", ItemCategory.Socks) { Variant = length, Pattern = "kit" });
            }

            Plain(items, "shoes_white", ItemCategory.Shoes, "#F3F4F6");
            Plain(items, "shoes_black", ItemCategory.Shoes, "#111216");
            Plain(items, "shoes_red", ItemCategory.Shoes, "#C8102E");
            Plain(items, "shoes_grey", ItemCategory.Shoes, "#9CA3AF");
            Plain(items, "shoes_fluo", ItemCategory.Shoes, "#D9F99D");
            Plain(items, "shoes_blue", ItemCategory.Shoes, "#1E5BCC");

            items.Add(new CatalogItem("gloves_full", ItemCategory.Gloves) { Variant = "full", Colours = new[] { "#111216" } });
            items.Add(new CatalogItem("gloves_none", ItemCategory.Gloves) { Variant = "none", IsNone = true });
        }

        private static void Head(List<CatalogItem> items)
        {
            // The shell takes the kit's colours; the aero road and both TT helmets cut drag by 2 %.
            Helmet(items, "helmet_road", "road", false);
            Helmet(items, "helmet_climber", "climber", false);
            Helmet(items, "helmet_aero", "aero_road", true);
            Helmet(items, "helmet_tt_long", "tt_long", true);
            Helmet(items, "helmet_tt_short", "tt_short", true);
            Helmet(items, "helmet_trail", "trail", false);
            Helmet(items, "helmet_gravel", "gravel", false);
            Helmet(items, "helmet_hairnet", "hairnet", false);
            items.Add(new CatalogItem("helmet_none", ItemCategory.Helmet) { Variant = "none", IsNone = true });

            Plain(items, "glasses_wrap_black", ItemCategory.Glasses, "#111216", "wrap");
            Plain(items, "glasses_wrap_mirror", ItemCategory.Glasses, "#7DD3FC", "wrap");
            Plain(items, "glasses_shield_red", ItemCategory.Glasses, "#C8102E", "shield");
            Plain(items, "glasses_shield_clear", ItemCategory.Glasses, "#E5E7EB", "shield");
            Plain(items, "glasses_half_white", ItemCategory.Glasses, "#F3F4F6", "half");
            Plain(items, "glasses_round", ItemCategory.Glasses, "#5A3A12", "round");
            items.Add(new CatalogItem("glasses_none", ItemCategory.Glasses) { Variant = "none", IsNone = true });

            items.Add(new CatalogItem("cap_none", ItemCategory.Cap) { Variant = "none", IsNone = true });
            Plain(items, "cap_zycle", ItemCategory.Cap, "#C8102E", "cotton");
            Plain(items, "cap_white", ItemCategory.Cap, "#F3F4F6", "cotton");
            items.Add(new CatalogItem("cap_kit", ItemCategory.Cap) { Variant = "kit" });

            foreach (string style in new[] { "crop", "buzz", "curly", "side_part", "quiff", "bald", "bun", "ponytail", "braid", "long" })
            {
                items.Add(new CatalogItem("hair_" + style, ItemCategory.Hair) { Variant = style });
            }

            for (int face = 1; face <= 6; face++)
            {
                items.Add(new CatalogItem("face_" + face, ItemCategory.Face) { Variant = face.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            }
        }

        private static void Bike(List<CatalogItem> items)
        {
            // Frame masses, and the wheels and tyres each frame allows.
            Frame(items, "frame_endurance", FrameFamily.Endurance, RidingPosition.RoadHoods, 8.0, new[] { "tyre_slick28", "tyre_slick25", "tyre_semi32" }, AllWheels);
            Frame(items, "frame_aero", FrameFamily.Aero, RidingPosition.AeroRoad, 7.8, new[] { "tyre_slick25", "tyre_slick28", "tyre_semi32" }, AllWheels);
            Frame(items, "frame_tt", FrameFamily.TimeTrial, RidingPosition.TimeTrial, 8.8, RoadTyres, AllWheels);
            Frame(items, "frame_gravel", FrameFamily.Gravel, RidingPosition.Gravel, 9.4, new[] { "tyre_gravel40", "tyre_semi32" }, new[] { "wheels_shallow", "wheels_50" });
            Frame(items, "frame_mtb", FrameFamily.Mountain, RidingPosition.Mountain, 12.0, new[] { "tyre_knobby", "tyre_gravel40" }, new[] { "wheels_shallow" });
            Frame(items, "frame_classic", FrameFamily.Classic, RidingPosition.RoadHoods, 10.2, RoadTyres, new[] { "wheels_shallow" });

            items.Add(new CatalogItem("wheels_shallow", ItemCategory.Wheels) { Wheels = WheelSet.Standard, MassKg = 0.0, Variant = "25" });
            items.Add(new CatalogItem("wheels_50", ItemCategory.Wheels) { Wheels = WheelSet.Aero50mm, MassKg = 0.2, Variant = "50" });
            items.Add(new CatalogItem("wheels_80", ItemCategory.Wheels) { Wheels = WheelSet.Aero80mm, MassKg = 0.2, Variant = "80" });
            items.Add(new CatalogItem("wheels_disc", ItemCategory.Wheels) { Wheels = WheelSet.Disc, MassKg = 0.4, Variant = "disc" });

            items.Add(new CatalogItem("tyre_slick25", ItemCategory.Tyres) { Tyre = TyreClass.Road, WidthMm = 25, Variant = "slick" });
            items.Add(new CatalogItem("tyre_slick28", ItemCategory.Tyres) { Tyre = TyreClass.Road, WidthMm = 28, Variant = "slick" });
            items.Add(new CatalogItem("tyre_semi32", ItemCategory.Tyres) { Tyre = TyreClass.Road, WidthMm = 32, Variant = "semi_slick" });
            items.Add(new CatalogItem("tyre_gravel40", ItemCategory.Tyres) { Tyre = TyreClass.Gravel, WidthMm = 40, Variant = "gravel" });
            items.Add(new CatalogItem("tyre_knobby", ItemCategory.Tyres) { Tyre = TyreClass.Gravel, WidthMm = 56, Variant = "knobby" });
        }

        private static void Jersey(List<CatalogItem> items, string id, JerseyCut cut, string pattern, string baseColour, string second, string third)
        {
            items.Add(new CatalogItem(id, ItemCategory.Jersey) { Cut = cut, Pattern = pattern, Colours = new[] { baseColour, second, third } });
        }

        private static void Plain(List<CatalogItem> items, string id, ItemCategory category, string colour, string? variant = null)
        {
            items.Add(new CatalogItem(id, category) { Colours = new[] { colour }, Variant = variant });
        }

        private static void Helmet(List<CatalogItem> items, string id, string style, bool aero)
        {
            items.Add(new CatalogItem(id, ItemCategory.Helmet) { Variant = style, AeroHelmet = aero });
        }

        private static void Frame(List<CatalogItem> items, string id, FrameFamily family, RidingPosition position, double massKg, string[] tyres, string[] wheels)
        {
            items.Add(new CatalogItem(id, ItemCategory.Frame) { Family = family, Position = position, MassKg = massKg, AllowedTyres = tyres, AllowedWheels = wheels });
        }
    }
}
