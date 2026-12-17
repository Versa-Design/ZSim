#nullable enable
namespace ZSim.Core.Physics
{
    /// <summary>Wheel set. Deep-section and disc wheels reduce the CdA by 1 %, 2 % and 3 %.</summary>
    public enum WheelSet
    {
        Standard = 0,
        Aero50mm = 1,
        Aero80mm = 2,
        Disc = 3,
    }
}
