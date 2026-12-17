#nullable enable
namespace ZSim.Core.Session
{
    /// <summary>
    /// Body pose carried in a <see cref="RiderSnapshot"/> so presentation can animate any rider, local or remote,
    /// the same way (hoods by default, drops, tops, standing, coasting, supertuck, braking, celebration).
    /// Encoded as one octet; values not named here may appear from newer senders and must be tolerated.
    /// </summary>
    public enum RiderPose : byte
    {
        Hoods = 0,
        Drops = 1,
        Tops = 2,
        Standing = 3,
        Coasting = 4,
        Supertuck = 5,
        Braking = 6,
        Celebrating = 7,
    }
}
