#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Garage
{
    /// <summary>The ten jersey patterns of the kit shader, in the shader's order.</summary>
    public enum KitPattern
    {
        Plain = 0,
        Hoops = 1,
        Sash = 2,
        Chevron = 3,
        Panels = 4,
        Fade = 5,
        Pinstripe = 6,
        Block = 7,
        Yoke = 8,
        Collar = 9,
    }

    /// <summary>What a rider has on its hands (the garage has no fingerless gloves).</summary>
    public enum GloveKind
    {
        None = 0,
        Full = 2,
    }

    /// <summary>
    /// What a rider wears, resolved from an <see cref="AvatarConfig"/> and the catalogue for the kit shader: the jersey's pattern,
    /// cut and three colours (main, pattern, trim at the collar and cuffs); the bib's colour (the
    /// kit bib takes the jersey's darker colour); the socks' length, colour and stripe (kit socks take the jersey's main
    /// colour, striped socks are white with two bands of it); the shoes' colour; the gloves and theirs; the skin tone.
    /// Colours are 0xRRGGBB in sRGB. Unknown ids fall back to the first item of their category.
    /// </summary>
    public sealed class KitLook
    {
        /// <summary>Where the sleeve ends, as a fraction of the arm from the shoulder joint (0) to the wrist (1).</summary>
        public const double ShortSleeveEnd = 0.22;

        public const double AeroSleeveEnd = 0.36;

        public const double LongSleeveEnd = 0.97;

        /// <summary>A gilet over a long-sleeved under-jersey in the second colour.</summary>
        public const double GiletSleeveEnd = 0.97;

        /// <summary>Where the sock ends, as a fraction of the shin from the knee (0) to the ankle (1).</summary>
        public const double LowSockTop = 0.78;

        public const double MidSockTop = 0.6;

        public const double HighSockTop = 0.42;

        private KitLook()
        {
            JerseyId = string.Empty;
        }

        public string JerseyId { get; private set; }

        public JerseyCut Cut { get; private set; }

        public KitPattern Pattern { get; private set; }

        /// <summary>A printed jersey's kit sheet (<see cref="CatalogItem.Print"/>), or null for a patterned one.</summary>
        public string? Print { get; private set; }

        public uint Main { get; private set; }

        public uint Second { get; private set; }

        public uint Trim { get; private set; }

        public double SleeveEnd { get; private set; }

        public uint Bib { get; private set; }

        public uint Sock { get; private set; }

        /// <summary>The colour of the sock's two bands; equal to <see cref="Sock"/> on plain socks.</summary>
        public uint SockStripe { get; private set; }

        public double SockTop { get; private set; }

        public uint Shoe { get; private set; }

        public GloveKind Gloves { get; private set; }

        public uint Glove { get; private set; }

        public uint Skin { get; private set; }

        public static KitLook For(AvatarConfig config, ItemCatalog catalog)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            CatalogItem jersey = Item(catalog, config.Jersey, ItemCategory.Jersey);
            var look = new KitLook
            {
                JerseyId = jersey.Id,
                Cut = jersey.Cut ?? JerseyCut.ShortSleeve,
                Pattern = PatternOf(jersey.Pattern),
                Print = jersey.Print,
                Main = Colour(jersey, 0, 0xC8102E),
            };
            look.Second = Colour(jersey, 1, look.Main);
            look.Trim = Colour(jersey, 2, look.Main);
            look.SleeveEnd = look.Cut switch
            {
                JerseyCut.LongSleeve => LongSleeveEnd,
                JerseyCut.Aero => AeroSleeveEnd,
                JerseyCut.Gilet => GiletSleeveEnd,
                _ => ShortSleeveEnd,
            };

            CatalogItem bib = Item(catalog, config.Bib, ItemCategory.Bib);
            look.Bib = bib.Variant == "kit" ? Darker(look.Main, look.Second) : Colour(bib, 0, 0x111216);

            CatalogItem socks = Item(catalog, config.Socks, ItemCategory.Socks);
            look.SockTop = socks.Variant switch
            {
                "low" => LowSockTop,
                "high" => HighSockTop,
                _ => MidSockTop,
            };
            uint white = Colour(socks, 0, 0xF3F4F6);
            look.Sock = socks.Pattern == "kit" ? look.Main : white;
            look.SockStripe = socks.Pattern == "stripe" ? look.Main : look.Sock;

            look.Shoe = Colour(Item(catalog, config.Shoes, ItemCategory.Shoes), 0, 0xF3F4F6);
            CatalogItem gloves = Item(catalog, config.Gloves, ItemCategory.Gloves);
            look.Gloves = gloves.IsNone ? GloveKind.None : GloveKind.Full;
            look.Glove = Colour(gloves, 0, 0x111216);

            int tone = catalog.SkinTones.Count == 0 ? -1 : Math.Max(0, Math.Min(catalog.SkinTones.Count - 1, config.SkinTone));
            look.Skin = tone < 0 ? 0xC8956Eu : Parse(catalog.SkinTones[tone], 0xC8956E);
            return look;
        }

        public static KitPattern PatternOf(string? pattern)
        {
            switch (pattern)
            {
                case "hoops": return KitPattern.Hoops;
                case "sash": return KitPattern.Sash;
                case "chevron": return KitPattern.Chevron;
                case "panels": return KitPattern.Panels;
                case "fade": return KitPattern.Fade;
                case "pinstripe": return KitPattern.Pinstripe;
                case "block": return KitPattern.Block;
                case "yoke": return KitPattern.Yoke;
                case "collar": return KitPattern.Collar;
                default: return KitPattern.Plain;
            }
        }

        /// <summary>"#RRGGBB" (or "RRGGBB") to 0xRRGGBB; anything else gives the fallback.</summary>
        public static uint Parse(string? hex, uint fallback)
        {
            if (hex == null)
            {
                return fallback;
            }

            string digits = hex.StartsWith("#", StringComparison.Ordinal) ? hex.Substring(1) : hex;
            return digits.Length == 6 && uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint value) ? value : fallback;
        }

        /// <summary>Rec. 601 luma of an sRGB colour, 0 to 1.</summary>
        public static double Luma(uint colour)
        {
            double r = ((colour >> 16) & 0xFF) / 255.0;
            double g = ((colour >> 8) & 0xFF) / 255.0;
            double b = (colour & 0xFF) / 255.0;
            return (0.299 * r) + (0.587 * g) + (0.114 * b);
        }

        private static uint Darker(uint a, uint b)
        {
            return Luma(b) < Luma(a) ? b : a;
        }

        private static CatalogItem Item(ItemCatalog catalog, string? id, ItemCategory category)
        {
            return catalog.Find(id, category) ?? catalog.First(category);
        }

        private static uint Colour(CatalogItem item, int index, uint fallback)
        {
            return index < item.Colours.Count ? Parse(item.Colours[index], fallback) : fallback;
        }
    }
}
