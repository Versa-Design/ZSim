#nullable enable
using System;

namespace ZSim.Core.Gears
{
    /// <summary>
    /// The pedal-equivalent road speed a gear gives at a cadence: the virtual wheel turns <c>ratio</c> times per crank
    /// revolution and rolls one wheel circumference per turn, so v = ratio x cadence x circumference / 60. This is the
    /// "pedal speed" v_p the bike's simulation uses to turn grade into power. It is not the avatar's speed, which comes from the measured power
    /// through the physics model.
    /// </summary>
    public static class GearSpeed
    {
        /// <summary>The virtual wheel diameter of both bikes, 0.70 m.</summary>
        public const double DefaultWheelDiameterM = 0.70;

        /// <summary>The virtual wheel circumference, 0.70 m x pi = 2.199 m.</summary>
        public const double DefaultWheelCircumferenceM = DefaultWheelDiameterM * Math.PI;

        /// <summary>Pedal-equivalent speed in m/s on the default 0.70 m wheel.</summary>
        public static double PedalSpeedMps(double ratio, double cadenceRpm)
        {
            return PedalSpeedMps(ratio, cadenceRpm, DefaultWheelCircumferenceM);
        }

        /// <summary>Pedal-equivalent speed in m/s on a wheel of the given circumference.</summary>
        public static double PedalSpeedMps(double ratio, double cadenceRpm, double wheelCircumferenceM)
        {
            return ratio * cadenceRpm * wheelCircumferenceM / 60.0;
        }

        /// <summary>Pedal-equivalent speed in km/h on the default 0.70 m wheel: 8.0 km/h at ratio 0.61 and 100 rpm, 76.3 km/h at ratio 5.78.</summary>
        public static double PedalSpeedKmh(double ratio, double cadenceRpm)
        {
            return PedalSpeedMps(ratio, cadenceRpm) * 3.6;
        }
    }
}
