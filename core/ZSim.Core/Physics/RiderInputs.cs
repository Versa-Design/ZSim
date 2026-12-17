#nullable enable
namespace ZSim.Core.Physics
{
    /// <summary>
    /// What one rider's dynamics need for a step, filled by the ride engine from the bike (player) or the NPC brain,
    /// the route at the rider's position, the weather and the draft model. Plain values, so the physics does not
    /// depend on the route, device, NPC or session types; the default value is a rider at rest on dry, flat
    /// asphalt at sea level, without wind, draft or brake.
    /// </summary>
    public struct RiderInputs
    {
        /// <summary>Pedal power in W (measured power for the player, already through <see cref="SampleHold"/>). Negative values count as 0.</summary>
        public double PedalPowerW;

        /// <summary>True when the power channel has no fresh data: the step uses 0 W and reports the no-data flag.</summary>
        public bool NoPowerData;

        /// <summary>Road grade at the rider's position, % (positive uphill). The real grade: trainer difficulty never applies here.</summary>
        public double GradePercent;

        /// <summary>Surface of the segment under the rider.</summary>
        public SurfaceType Surface;

        /// <summary>Wet road: rolling resistance x 1.10.</summary>
        public bool Wet;

        /// <summary>Wind component along the road, m/s, positive for a head wind.</summary>
        public double HeadwindMps;

        /// <summary>Altitude of the rider, m (air density rho0 x exp(-h / 8500)).</summary>
        public double AltitudeM;

        /// <summary>Combined draft saving s from <see cref="DraftModel"/>, 0 to the bunch cap: CdA_eff = CdA x (1 - s).</summary>
        public double DraftSaving;

        /// <summary>Brake held (key, touch or gamepad): F = 0.4 m g.</summary>
        public bool Braking;
    }
}
