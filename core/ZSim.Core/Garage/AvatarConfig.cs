#nullable enable
using System;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace ZSim.Core.Garage
{
    /// <summary>
    /// One garage preset: what the rider wears and rides (<c>avatar_config.json</c>). Sex,
    /// height and weight are not here: they belong to the rider's profile and are the same in every
    /// preset. Items are referred to by catalogue id; <see cref="Normalised"/> turns any config into one the catalogue
    /// can build (unknown ids to the category's first item, tyres and wheels the frame cannot take to the frame's default).
    /// </summary>
    public sealed class AvatarConfig
    {
        public const int MaxNameLength = 20;
        public const int MaxBottles = 2;

        /// <summary>The preset's own name, or null for the slot's default name (a localisation key, <see cref="RiderGarage.DefaultNameKey"/>).</summary>
        public string? Name { get; set; }

        public BodyBuild Build { get; set; } = BodyBuild.Athletic;

        /// <summary>Index into <see cref="ItemCatalog.SkinTones"/>.</summary>
        public int SkinTone { get; set; } = 2;

        public string Hair { get; set; } = "hair_crop";

        /// <summary>Index into <see cref="ItemCatalog.HairColours"/>.</summary>
        public int HairColour { get; set; } = 1;

        public string Face { get; set; } = "face_1";

        public string Helmet { get; set; } = "helmet_road";

        public string Glasses { get; set; } = "glasses_wrap_black";

        public string Cap { get; set; } = "cap_none";

        public string Jersey { get; set; } = "zycle_official";

        public string Bib { get; set; } = "bib_black";

        public string Socks { get; set; } = "socks_mid_plain";

        public string Shoes { get; set; } = "shoes_white";

        public string Gloves { get; set; } = "gloves_full";

        public string Frame { get; set; } = "frame_endurance";

        /// <summary>Index into <see cref="ItemCatalog.FrameColours"/>.</summary>
        public int FrameColour { get; set; }

        public string Wheels { get; set; } = "wheels_shallow";

        public string Tyres { get; set; } = "tyre_slick28";

        /// <summary>Bottles on the bike, 0 to 2.</summary>
        public int Bottles { get; set; } = 2;

        /// <summary>A bar computer showing the rider's live power.</summary>
        public bool BarComputer { get; set; }

        /// <summary>Number plates in races.</summary>
        public bool NumberPlates { get; set; } = true;

        /// <summary>
        /// The reference bike of the ride physics: endurance frame on the hoods, shallow wheels, road
        /// helmet, slick 28; with the profile's body it gives <see cref="Physics.RiderSetup.Reference"/>'s CdA and mass.
        /// </summary>
        public static AvatarConfig Reference()
        {
            return new AvatarConfig();
        }

        public AvatarConfig Copy()
        {
            return (AvatarConfig)MemberwiseClone();
        }

        /// <summary>A copy that the catalogue can build: every id resolves in its category, every index is in its palette.</summary>
        public AvatarConfig Normalised(ItemCatalog catalog)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            AvatarConfig c = Copy();
            c.Name = CleanName(Name);
            c.Build = Enum.IsDefined(typeof(BodyBuild), Build) ? Build : BodyBuild.Athletic;
            c.SkinTone = Clamp(SkinTone, catalog.SkinTones.Count);
            c.HairColour = Clamp(HairColour, catalog.HairColours.Count);
            c.FrameColour = Clamp(FrameColour, catalog.FrameColours.Count);
            c.Hair = Resolve(catalog, Hair, ItemCategory.Hair);
            c.Face = Resolve(catalog, Face, ItemCategory.Face);
            c.Helmet = Resolve(catalog, Helmet, ItemCategory.Helmet);
            c.Glasses = Resolve(catalog, Glasses, ItemCategory.Glasses);
            c.Cap = Resolve(catalog, Cap, ItemCategory.Cap);
            c.Jersey = Resolve(catalog, Jersey, ItemCategory.Jersey);
            c.Bib = Resolve(catalog, Bib, ItemCategory.Bib);
            c.Socks = Resolve(catalog, Socks, ItemCategory.Socks);
            c.Shoes = Resolve(catalog, Shoes, ItemCategory.Shoes);
            c.Gloves = Resolve(catalog, Gloves, ItemCategory.Gloves);
            c.Frame = Resolve(catalog, Frame, ItemCategory.Frame);
            CatalogItem frame = catalog.Find(c.Frame)!;
            c.Tyres = frame.AllowedTyres.Contains(Tyres) ? Tyres : frame.AllowedTyres[0];
            c.Wheels = frame.AllowedWheels.Contains(Wheels) ? Wheels : frame.AllowedWheels[0];
            c.Bottles = Math.Max(0, Math.Min(MaxBottles, Bottles));
            return c;
        }

        /// <summary>The config as a JSON object (the garage file's preset entry).</summary>
        public JObject ToJObject()
        {
            var o = new JObject();
            if (Name != null)
            {
                o["name"] = Name;
            }

            o["build"] = ItemCatalogJson.Name(Build);
            o["skin"] = SkinTone;
            o["hair"] = Hair;
            o["hairColour"] = HairColour;
            o["face"] = Face;
            o["helmet"] = Helmet;
            o["glasses"] = Glasses;
            o["cap"] = Cap;
            o["jersey"] = Jersey;
            o["bib"] = Bib;
            o["socks"] = Socks;
            o["shoes"] = Shoes;
            o["gloves"] = Gloves;
            o["frame"] = Frame;
            o["frameColour"] = FrameColour;
            o["wheels"] = Wheels;
            o["tyres"] = Tyres;
            o["bottles"] = Bottles;
            o["barComputer"] = BarComputer;
            o["numberPlates"] = NumberPlates;
            return o;
        }

        /// <summary>Reads a preset entry over the defaults; fields that are missing or of the wrong type keep the default. Never throws.</summary>
        public static AvatarConfig FromJObject(JObject? o)
        {
            var c = new AvatarConfig();
            if (o == null)
            {
                return c;
            }

            c.Name = Text(o["name"]);
            if (Text(o["build"]) is string build && Enum.TryParse(build, true, out BodyBuild parsed) && !char.IsDigit(build[0]))
            {
                c.Build = parsed;
            }

            c.SkinTone = Int(o["skin"]) ?? c.SkinTone;
            c.Hair = Text(o["hair"]) ?? c.Hair;
            c.HairColour = Int(o["hairColour"]) ?? c.HairColour;
            c.Face = Text(o["face"]) ?? c.Face;
            c.Helmet = Text(o["helmet"]) ?? c.Helmet;
            c.Glasses = Text(o["glasses"]) ?? c.Glasses;
            c.Cap = Text(o["cap"]) ?? c.Cap;
            c.Jersey = Text(o["jersey"]) ?? c.Jersey;
            c.Bib = Text(o["bib"]) ?? c.Bib;
            c.Socks = Text(o["socks"]) ?? c.Socks;
            c.Shoes = Text(o["shoes"]) ?? c.Shoes;
            c.Gloves = Text(o["gloves"]) ?? c.Gloves;
            c.Frame = Text(o["frame"]) ?? c.Frame;
            c.FrameColour = Int(o["frameColour"]) ?? c.FrameColour;
            c.Wheels = Text(o["wheels"]) ?? c.Wheels;
            c.Tyres = Text(o["tyres"]) ?? c.Tyres;
            c.Bottles = Int(o["bottles"]) ?? c.Bottles;
            c.BarComputer = Bool(o["barComputer"]) ?? c.BarComputer;
            c.NumberPlates = Bool(o["numberPlates"]) ?? c.NumberPlates;
            return c;
        }

        /// <summary>True when both configs choose the same things (names included).</summary>
        public bool SameAs(AvatarConfig other)
        {
            return other != null && JToken.DeepEquals(ToJObject(), other.ToJObject());
        }

        private static string? CleanName(string? name)
        {
            string trimmed = (name ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return null;
            }

            return trimmed.Length > MaxNameLength ? trimmed.Substring(0, MaxNameLength) : trimmed;
        }

        private static int Clamp(int index, int count)
        {
            return index < 0 || index >= count ? 0 : index;
        }

        private static string Resolve(ItemCatalog catalog, string? id, ItemCategory category)
        {
            return catalog.Find(id, category)?.Id ?? catalog.First(category).Id;
        }

        private static string? Text(JToken? token)
        {
            return token != null && token.Type == JTokenType.String ? (string?)token : null;
        }

        private static int? Int(JToken? token)
        {
            return token != null && token.Type == JTokenType.Integer ? (int?)(long)token : null;
        }

        private static bool? Bool(JToken? token)
        {
            return token != null && token.Type == JTokenType.Boolean ? (bool?)token : null;
        }
    }
}
