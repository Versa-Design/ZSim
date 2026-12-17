#nullable enable
namespace ZSim.Core.Demo
{
    /// <summary>What the virtual rider wants to push over time (steady, intervals, sprinter, follow a target, mirror).</summary>
    public interface IVirtualRiderProfile
    {
        /// <summary>
        /// True when the power must be reproduced exactly (mirroring another rider): the virtual rider then adds no
        /// human variability of its own.
        /// </summary>
        bool IsExact { get; }

        /// <summary>
        /// Desired power at <paramref name="timeS"/> seconds into the ride, in watts. Called once per rider update, in
        /// time order, with the update's length <paramref name="dtS"/>.
        /// </summary>
        double PowerAt(double timeS, double dtS);
    }
}
