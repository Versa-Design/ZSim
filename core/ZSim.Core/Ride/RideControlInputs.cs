#nullable enable
namespace ZSim.Core.Ride
{
    /// <summary>
    /// The rider's controls besides the pedals, read by <see cref="RideEngine.Step"/> (keyboard, touch, gamepad, the bike's spare
    /// levers). The default value is no control touched.
    /// </summary>
    public struct RideControlInputs
    {
        /// <summary>Brake held: F = 0.4 m g.</summary>
        public bool Braking { get; set; }

        /// <summary>
        /// Tuck held: a road bike on the hoods rides in the drops (CdA 0.290 instead of 0.320) and the avatar
        /// shows the drops pose. The supertuck itself stays automatic (the physics enters it on a fast descent without pedalling).
        /// </summary>
        public bool Tuck { get; set; }

        /// <summary>
        /// A turn for the next junction: <see cref="Routes.RouteJunction.ContinueId"/> or a branch's route id. Null keeps the
        /// choice already made; a junction passed without a choice applies its default.
        /// </summary>
        public string? TurnChoice { get; set; }
    }
}
