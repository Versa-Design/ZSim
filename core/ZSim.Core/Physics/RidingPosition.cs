#nullable enable
namespace ZSim.Core.Physics
{
    /// <summary>
    /// Riding position and bike type that select the base CdA (values for the reference 75 kg / 1.80 m rider): road bike on the
    /// hoods or in the drops, aero road bike, time-trial bike, gravel bike,
    /// mountain bike. A rider on a time-trial bike gets no draft.
    /// </summary>
    public enum RidingPosition
    {
        RoadHoods = 0,
        RoadDrops = 1,
        AeroRoad = 2,
        TimeTrial = 3,
        Gravel = 4,
        Mountain = 5,
    }
}
