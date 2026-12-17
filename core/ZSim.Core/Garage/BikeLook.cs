#nullable enable
using System;
using ZSim.Core.Physics;

namespace ZSim.Core.Garage
{
    /// <summary>The tread a tyre shows.</summary>
    public enum TyreTread
    {
        Slick = 0,
        SemiSlick = 1,
        Gravel = 2,
        Knobby = 3,
    }

    /// <summary>The crankset a frame comes with (rings and finish).</summary>
    public enum CrankKind
    {
        /// <summary>Two rings, 50 and 34 teeth.</summary>
        Compact = 0,

        /// <summary>Two rings, 52 and 36, deep arms.</summary>
        Race = 1,

        /// <summary>Two rings, 54 and 44.</summary>
        TimeTrial = 2,

        /// <summary>One 42-tooth ring.</summary>
        Gravel = 3,

        /// <summary>One 32-tooth ring.</summary>
        Mountain = 4,

        /// <summary>Two rings, 52 and 42, polished silver.</summary>
        Classic = 5,
    }

    /// <summary>The saddle a frame comes with.</summary>
    public enum SaddleKind
    {
        Road = 0,
        TimeTrial = 1,
        Mountain = 2,
        Classic = 3,
    }

    /// <summary>
    /// What a rider's bike is, resolved from its <see cref="AvatarConfig"/>, the catalogue and the rider's
    /// height: the frame's family and size and its geometry, the frame colour and an accent that stands out on it, the
    /// wheel set (rim depths front and back; a disc goes at the back with an 80 mm front), the tyre's width and tread, the
    /// wheels' outer diameter, the crankset and its length, the saddle and the bottles. Colours are 0xRRGGBB in sRGB.
    /// </summary>
    public sealed class BikeLook
    {
        private BikeLook(FrameGeometry geometry)
        {
            Geometry = geometry;
        }

        /// <summary>The catalogue ids and figures the look was made from (a copy of the rider makes it again from them).</summary>
        public string FrameId { get; private set; } = string.Empty;

        public int FrameColourIndex { get; private set; }

        public string WheelsId { get; private set; } = string.Empty;

        public string TyresId { get; private set; } = string.Empty;

        public double HeightM { get; private set; }

        public FrameFamily Family => Geometry.Family;

        public FrameSize Size => Geometry.Size;

        public FrameGeometry Geometry { get; }

        public uint FrameColour { get; private set; }

        /// <summary>The decals' colour: light on a dark frame, dark on a light one, red on a black one.</summary>
        public uint Accent { get; private set; }

        public WheelSet Wheels { get; private set; }

        /// <summary>Rim depth of the front wheel, m.</summary>
        public double FrontRimM { get; private set; }

        /// <summary>Rim depth of the rear wheel, m (ignored with a disc).</summary>
        public double RearRimM { get; private set; }

        public bool RearDisc { get; private set; }

        public double TyreWidthM { get; private set; }

        public TyreTread Tread { get; private set; }

        /// <summary>Outer diameter of the wheels with their tyres, m (they roll at this size).</summary>
        public double WheelDiameterM { get; private set; }

        public CrankKind Crank { get; private set; }

        public double CrankLengthM { get; private set; }

        public SaddleKind Saddle { get; private set; }

        /// <summary>Bottles in the frame's cages, 0 to the frame's cages.</summary>
        public int Bottles { get; private set; }

        /// <summary>The crank length for a rider's height: 165 mm under 1.65 m, 170 under 1.75, 172.5 under 1.85, 175 above.</summary>
        public static double CrankLengthFor(double heightM)
        {
            if (heightM < 1.65)
            {
                return 0.165;
            }

            if (heightM < 1.75)
            {
                return 0.170;
            }

            return heightM < 1.85 ? 0.1725 : 0.175;
        }

        /// <summary>A tyre's height over the rim's bead seat for its width (about 92 % of the width), m.</summary>
        public static double TyreHeightM(double widthM) => widthM * 0.92;

        public static BikeLook For(AvatarConfig config, ItemCatalog catalog, double heightM)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            AvatarConfig c = config.Normalised(catalog);
            CatalogItem frame = catalog.Find(c.Frame, ItemCategory.Frame) ?? catalog.Of(ItemCategory.Frame)[0];
            FrameFamily family = frame.Family ?? FrameFamily.Endurance;
            var look = new BikeLook(FrameGeometry.For(family, FrameGeometry.SizeFor(heightM)))
            {
                FrameColour = KitLook.Parse(catalog.FrameColours[Math.Max(0, Math.Min(catalog.FrameColours.Count - 1, c.FrameColour))], 0xC8102E),
                CrankLengthM = CrankLengthFor(heightM),
                FrameId = frame.Id,
                FrameColourIndex = c.FrameColour,
                WheelsId = c.Wheels,
                TyresId = c.Tyres,
                HeightM = heightM,
            };
            look.Accent = AccentFor(look.FrameColour);

            CatalogItem wheels = catalog.Find(c.Wheels, ItemCategory.Wheels) ?? catalog.Of(ItemCategory.Wheels)[0];
            look.Wheels = wheels.Wheels ?? WheelSet.Standard;
            switch (look.Wheels)
            {
                case WheelSet.Aero50mm:
                    look.FrontRimM = 0.05;
                    look.RearRimM = 0.05;
                    break;
                case WheelSet.Aero80mm:
                    look.FrontRimM = 0.08;
                    look.RearRimM = 0.08;
                    break;
                case WheelSet.Disc:
                    look.FrontRimM = 0.08;
                    look.RearRimM = 0.08;
                    look.RearDisc = true;
                    break;
                default:
                    look.FrontRimM = 0.025;
                    look.RearRimM = 0.025;
                    break;
            }

            CatalogItem tyre = catalog.Find(c.Tyres, ItemCategory.Tyres) ?? catalog.Of(ItemCategory.Tyres)[0];
            look.TyreWidthM = Math.Max(0.02, tyre.WidthMm / 1000.0);
            look.Tread = tyre.Variant switch
            {
                "semi_slick" => TyreTread.SemiSlick,
                "gravel" => TyreTread.Gravel,
                "knobby" => TyreTread.Knobby,
                _ => TyreTread.Slick,
            };
            look.WheelDiameterM = 2.0 * (FrameGeometry.RimBeadRadiusM + TyreHeightM(look.TyreWidthM));

            look.Crank = CrankFor(family);
            look.Saddle = SaddleFor(family);
            look.Bottles = Math.Max(0, Math.Min(look.Geometry.Cages, c.Bottles));
            return look;
        }

        /// <summary>The crankset a family comes with.</summary>
        public static CrankKind CrankFor(FrameFamily family) => family switch
        {
            FrameFamily.Aero => CrankKind.Race,
            FrameFamily.TimeTrial => CrankKind.TimeTrial,
            FrameFamily.Gravel => CrankKind.Gravel,
            FrameFamily.Mountain => CrankKind.Mountain,
            FrameFamily.Classic => CrankKind.Classic,
            _ => CrankKind.Compact,
        };

        /// <summary>The saddle a family comes with.</summary>
        public static SaddleKind SaddleFor(FrameFamily family) => family switch
        {
            FrameFamily.TimeTrial => SaddleKind.TimeTrial,
            FrameFamily.Mountain => SaddleKind.Mountain,
            FrameFamily.Classic => SaddleKind.Classic,
            _ => SaddleKind.Road,
        };

        /// <summary>The bike of the reference rider (the DEMO ride): the reference preset at the reference height.</summary>
        public static BikeLook Reference(ItemCatalog catalog) => For(AvatarConfig.Reference(), catalog, BodyMeasures.ReferenceHeightM);

        private static uint AccentFor(uint frame)
        {
            double r = ((frame >> 16) & 0xFF) / 255.0;
            double g = ((frame >> 8) & 0xFF) / 255.0;
            double b = (frame & 0xFF) / 255.0;
            double light = (0.2126 * r) + (0.7152 * g) + (0.0722 * b);
            if (light < 0.1)
            {
                return 0xC8102E;
            }

            return light > 0.5 ? 0x15161Au : 0xF3F4F6u;
        }
    }
}
