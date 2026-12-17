#nullable enable
namespace ZSim.Core.Physics
{
    /// <summary>
    /// Tyre class of the bike: road (slick) or gravel (knobby, also used for mountain-bike tyres). The model
    /// distinguishes the two on gravel and dirt only; asphalt, cobbles and the wooden track have one value.
    /// </summary>
    public enum TyreClass
    {
        Road = 0,
        Gravel = 1,
    }
}
