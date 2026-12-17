#nullable enable
namespace ZSim.Core.Physics
{
    /// <summary>
    /// Road surface of a route segment. With the tyre class and the wet flag it selects the rolling resistance
    /// coefficient. The route layer maps its own surface data onto this.
    /// </summary>
    public enum SurfaceType
    {
        Asphalt = 0,
        Cobbles = 1,
        WoodenTrack = 2,
        Gravel = 3,
        Dirt = 4,
    }
}
