#nullable enable
using System;
using System.Globalization;
using ZSim.Core.Profiles;

namespace ZSim.Core.Garage
{
    /// <summary>The ten hairstyles of the catalogue, in its order.</summary>
    public enum HairStyle
    {
        Crop = 0,
        Buzz = 1,
        Curly = 2,
        SidePart = 3,
        Quiff = 4,
        Bald = 5,
        Bun = 6,
        Ponytail = 7,
        Braid = 8,
        Long = 9,
    }

    /// <summary>Hair on the face (drawn in the hair colour; none on a female rider).</summary>
    public enum FacialHair
    {
        None = 0,
        Stubble = 1,
        Beard = 2,
        Goatee = 3,
        Moustache = 4,
    }

    public enum GlassesShape
    {
        None = 0,
        Wrap = 1,
        Shield = 2,
        HalfRim = 3,
        Round = 4,
    }

    /// <summary>
    /// What a rider's head shows, resolved from an <see cref="AvatarConfig"/>, the rider's sex and the
    /// catalogue: the hairstyle and its colour; the face preset as shape figures (each about -1 to 1, 0 the even face) and
    /// its facial hair; the glasses' shape, frame and lens colours (none under a TT helmet's visor); the cap and its colour
    /// (the kit cap in the jersey's main colour); whether a helmet is worn. <see cref="ShapeKey"/> tells apart the looks
    /// that need a different head mesh; colours do not. Colours are 0xRRGGBB in sRGB.
    /// </summary>
    public sealed class HeadLook
    {
        public const int FaceCount = 6;

        private const uint SmokeLens = 0x1A1D22;

        private HeadLook()
        {
            HelmetId = string.Empty;
        }

        public HairStyle Hair { get; private set; }

        public uint HairColour { get; private set; }

        /// <summary>The face preset, 0 to 5 ("face_1" to "face_6").</summary>
        public int Face { get; private set; }

        public Sex Sex { get; private set; }

        /// <summary>Width of the jaw.</summary>
        public double Jaw { get; private set; }

        /// <summary>Fullness of the cheeks.</summary>
        public double Cheeks { get; private set; }

        public double NoseLength { get; private set; }

        public double NoseWidth { get; private set; }

        /// <summary>How far the chin comes forward and down.</summary>
        public double Chin { get; private set; }

        /// <summary>The brow ridge.</summary>
        public double Brow { get; private set; }

        /// <summary>Fullness of the lips.</summary>
        public double Lips { get; private set; }

        public FacialHair FacialHair { get; private set; }

        /// <summary>How heavy the eyebrows are drawn, 0 to 1.</summary>
        public double BrowWeight { get; private set; }

        public GlassesShape Glasses { get; private set; }

        public uint GlassesFrame { get; private set; }

        public uint GlassesLens { get; private set; }

        /// <summary>A mirrored lens (bright reflections in the lens colour).</summary>
        public bool MirrorLens { get; private set; }

        public bool Cap { get; private set; }

        public uint CapColour { get; private set; }

        /// <summary>The helmet's catalogue id, "helmet_none" for none.</summary>
        public string HelmetId { get; private set; }

        public bool Helmet { get; private set; }

        /// <summary>
        /// The head mesh this look needs: sex, face, hairstyle, helmet or not, cap or not, and the glasses' shape. Equal keys
        /// share a mesh.
        /// </summary>
        public int ShapeKey =>
            (int)Sex
            | (Face << 1)
            | ((int)Hair << 4)
            | ((Helmet ? 1 : 0) << 8)
            | ((Cap ? 1 : 0) << 9)
            | ((int)Glasses << 10);

        public static HeadLook For(AvatarConfig config, Sex sex, ItemCatalog catalog)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            var look = new HeadLook { Sex = sex };
            CatalogItem hair = Item(catalog, config.Hair, ItemCategory.Hair);
            look.Hair = StyleOf(hair.Variant);
            int colour = catalog.HairColours.Count == 0 ? -1 : Math.Max(0, Math.Min(catalog.HairColours.Count - 1, config.HairColour));
            look.HairColour = colour < 0 ? 0x3B2417u : KitLook.Parse(catalog.HairColours[colour], 0x3B2417);

            CatalogItem face = Item(catalog, config.Face, ItemCategory.Face);
            look.Face = int.TryParse(face.Variant, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
                ? Math.Max(0, Math.Min(FaceCount - 1, number - 1))
                : 0;
            look.ShapeFace(sex);

            CatalogItem helmet = Item(catalog, config.Helmet, ItemCategory.Helmet);
            look.HelmetId = helmet.Id;
            look.Helmet = !helmet.IsNone;
            bool visor = helmet.Variant == "tt_long" || helmet.Variant == "tt_short";

            CatalogItem glasses = Item(catalog, config.Glasses, ItemCategory.Glasses);
            look.Glasses = visor || glasses.IsNone ? GlassesShape.None : GlassesOf(glasses.Variant);
            uint glassesColour = Colour(glasses, 0x111216);
            look.GlassesFrame = glassesColour;
            look.GlassesLens = SmokeLens;
            if (glasses.Id.EndsWith("_mirror", StringComparison.Ordinal))
            {
                // The mirror lens takes the item's colour in a black frame.
                look.GlassesFrame = 0x111216;
                look.GlassesLens = glassesColour;
                look.MirrorLens = true;
            }
            else if (glasses.Id.EndsWith("_clear", StringComparison.Ordinal))
            {
                look.GlassesLens = 0xB8C2CC;
            }
            else if (look.Glasses == GlassesShape.Round)
            {
                look.GlassesLens = 0x2E3A30;
            }

            CatalogItem cap = Item(catalog, config.Cap, ItemCategory.Cap);
            look.Cap = !cap.IsNone;
            look.CapColour = cap.Variant == "kit" ? KitLook.For(config, catalog).Main : Colour(cap, 0xC8102E);
            return look;
        }

        public static HairStyle StyleOf(string? variant)
        {
            switch (variant)
            {
                case "buzz": return HairStyle.Buzz;
                case "curly": return HairStyle.Curly;
                case "side_part": return HairStyle.SidePart;
                case "quiff": return HairStyle.Quiff;
                case "bald": return HairStyle.Bald;
                case "bun": return HairStyle.Bun;
                case "ponytail": return HairStyle.Ponytail;
                case "braid": return HairStyle.Braid;
                case "long": return HairStyle.Long;
                default: return HairStyle.Crop;
            }
        }

        public static GlassesShape GlassesOf(string? variant)
        {
            switch (variant)
            {
                case "wrap": return GlassesShape.Wrap;
                case "shield": return GlassesShape.Shield;
                case "half": return GlassesShape.HalfRim;
                case "round": return GlassesShape.Round;
                default: return GlassesShape.None;
            }
        }

        /// <summary>
        /// The six faces: even (the reference), broad, round, angular, long and soft, each with its facial hair. A female face
        /// has a narrower jaw and chin, a lighter brow ridge and brows, a smaller nose and fuller lips, and no facial hair.
        /// </summary>
        private void ShapeFace(Sex sex)
        {
            switch (Face)
            {
                case 1:
                    Set(jaw: 1.0, cheeks: 0.2, noseLength: 0.2, noseWidth: 0.6, chin: 0.4, brow: 0.5, lips: 0.0, FacialHair.Stubble);
                    break;
                case 2:
                    Set(jaw: -0.2, cheeks: 1.0, noseLength: -0.5, noseWidth: 0.1, chin: -0.5, brow: -0.3, lips: 0.4, FacialHair.None);
                    break;
                case 3:
                    Set(jaw: 0.6, cheeks: -0.6, noseLength: 0.4, noseWidth: -0.2, chin: 1.0, brow: 1.0, lips: -0.4, FacialHair.Beard);
                    break;
                case 4:
                    Set(jaw: -0.6, cheeks: -0.3, noseLength: 1.0, noseWidth: -0.4, chin: 0.8, brow: 0.2, lips: -0.2, FacialHair.Goatee);
                    break;
                case 5:
                    Set(jaw: -0.3, cheeks: 0.5, noseLength: -0.3, noseWidth: 0.2, chin: -0.2, brow: -0.6, lips: 1.0, FacialHair.Moustache);
                    break;
                default:
                    Set(jaw: 0.0, cheeks: 0.0, noseLength: 0.0, noseWidth: 0.0, chin: 0.0, brow: 0.0, lips: 0.0, FacialHair.None);
                    break;
            }

            BrowWeight = 1.0;
            if (sex == Sex.Female)
            {
                Jaw = Math.Max(-1.0, Jaw - 0.6);
                Chin = Math.Max(-1.0, Chin - 0.4);
                Brow = Math.Max(-1.0, Brow - 0.7);
                NoseLength = Math.Max(-1.0, NoseLength - 0.3);
                NoseWidth = Math.Max(-1.0, NoseWidth - 0.4);
                Lips = Math.Min(1.0, Lips + 0.4);
                FacialHair = FacialHair.None;
                BrowWeight = 0.6;
            }
        }

        private void Set(double jaw, double cheeks, double noseLength, double noseWidth, double chin, double brow, double lips, FacialHair facialHair)
        {
            Jaw = jaw;
            Cheeks = cheeks;
            NoseLength = noseLength;
            NoseWidth = noseWidth;
            Chin = chin;
            Brow = brow;
            Lips = lips;
            FacialHair = facialHair;
        }

        private static CatalogItem Item(ItemCatalog catalog, string? id, ItemCategory category)
        {
            return catalog.Find(id, category) ?? catalog.First(category);
        }

        private static uint Colour(CatalogItem item, uint fallback)
        {
            return item.Colours.Count > 0 ? KitLook.Parse(item.Colours[0], fallback) : fallback;
        }
    }
}
