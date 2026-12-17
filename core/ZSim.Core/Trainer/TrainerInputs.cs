#nullable enable
using System;
using ZSim.Core.Physics;

namespace ZSim.Core.Trainer
{
    /// <summary>
    /// What the trainer controller reads every tick, filled by the ride engine from the player's dynamics
    /// (<see cref="FromRider"/>), the route and the draft model. Plain values, so the trainer policy depends on no
    /// route, device, NPC or session type. Non-finite values count as 0; a missing air density counts as the
    /// sea-level fallback of <see cref="TrainerPolicyConfig"/>.
    /// </summary>
    public struct TrainerInputs
    {
        /// <summary>Route grade at the avatar position, %. Sent when the lookahead is 0 s or its grade is unknown.</summary>
        public double RouteGradePercent;

        /// <summary>
        /// Route grade at s + v x t_la, %: sample the route <see cref="TrainerController.LookaheadDistanceM"/> ahead of
        /// the avatar. Null (the default) or NaN when that point is unknown, for example past the end of the route:
        /// the avatar grade is sent instead.
        /// </summary>
        public double? LookaheadGradePercent;

        /// <summary>Avatar speed v, m/s (from the physics, never the bike's speed field).</summary>
        public double SpeedMps;

        /// <summary>Environmental wind along the road, m/s, positive for a head wind.</summary>
        public double EnvironmentWindMps;

        /// <summary>Combined draft saving s of the player (0-0.5, from the draft model).</summary>
        public double DraftSaving;

        /// <summary>Rolling resistance coefficient of the surface under the avatar (surface, tyres, wet).</summary>
        public double Crr;

        /// <summary>Rider CdA without draft, m2 (the draft reaches the bike as wind): RiderDynamics.CdaWithoutDraftM2.</summary>
        public double CdaM2;

        /// <summary>Air density at the avatar, kg/m3: RiderDynamics.AirDensityKgM3.</summary>
        public double AirDensityKgM3;

        /// <summary>Latest cadence, rpm (0 when there is no fresh data); feeds the ERG spiral-of-death guard.</summary>
        public double CadenceRpm;

        /// <summary>
        /// The inputs for the player after its physics step: speed, draft saving, Crr, CdA without draft (supertuck
        /// included) and air density come from <paramref name="rider"/>; the grades, the environmental wind and the
        /// cadence from the route, the weather and the bike.
        /// </summary>
        public static TrainerInputs FromRider(
            RiderDynamics rider,
            double routeGradePercent,
            double? lookaheadGradePercent,
            double environmentWindMps,
            double cadenceRpm)
        {
            if (rider == null)
            {
                throw new ArgumentNullException(nameof(rider));
            }

            return new TrainerInputs
            {
                RouteGradePercent = routeGradePercent,
                LookaheadGradePercent = lookaheadGradePercent,
                SpeedMps = rider.SpeedMps,
                EnvironmentWindMps = environmentWindMps,
                DraftSaving = rider.DraftSaving,
                Crr = rider.Crr,
                CdaM2 = rider.CdaWithoutDraftM2,
                AirDensityKgM3 = rider.AirDensityKgM3,
                CadenceRpm = cadenceRpm,
            };
        }
    }
}
