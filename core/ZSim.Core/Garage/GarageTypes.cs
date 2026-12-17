#nullable enable
namespace ZSim.Core.Garage
{
    /// <summary>The kinds of item in the garage.</summary>
    public enum ItemCategory
    {
        Jersey = 0,
        Bib = 1,
        Socks = 2,
        Shoes = 3,
        Gloves = 4,
        Helmet = 5,
        Glasses = 6,
        Cap = 7,
        Hair = 8,
        Face = 9,
        Frame = 10,
        Wheels = 11,
        Tyres = 12,
    }

    /// <summary>The cut of a jersey (short and long sleeve, aero, gilet).</summary>
    public enum JerseyCut
    {
        ShortSleeve = 0,
        LongSleeve = 1,
        Aero = 2,
        Gilet = 3,
    }

    /// <summary>The six frame families; each sets a riding position, a mass and the tyres and wheels it takes.</summary>
    public enum FrameFamily
    {
        Endurance = 0,
        Aero = 1,
        TimeTrial = 2,
        Gravel = 3,
        Mountain = 4,
        Classic = 5,
    }

    /// <summary>The body shape of the avatar (slim, athletic, heavy). Cosmetic: the physics reads weight and height.</summary>
    public enum BodyBuild
    {
        Slim = 0,
        Athletic = 1,
        Heavy = 2,
    }
}
