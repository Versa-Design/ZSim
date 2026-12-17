#nullable enable
namespace ZSim.Core.Npc
{
    /// <summary>
    /// The constants of <see cref="NpcBrain"/>, gathered so the NPC lab can tune them. The defaults are
    /// the values the tests are written against. Power figures are fractions or multiples of the rider's FTP.
    /// </summary>
    public sealed class NpcBrainTuning
    {
        /// <summary>Default tick length: the ride engine's fixed step (20 ms).</summary>
        public const double DefaultTickS = 0.02;

        /// <summary>Power noise amplitude, as a fraction of the baseline, for a rider of steadiness 0 (scaled by 1 - steadiness).</summary>
        public double NoiseAmplitude { get; set; } = 0.12;

        /// <summary>Lattice period of the slow noise octave (70 % of the noise), in seconds.</summary>
        public double NoiseSlowPeriodS { get; set; } = 6.0;

        /// <summary>Lattice period of the fast noise octave (30 % of the noise), in seconds.</summary>
        public double NoiseFastPeriodS { get; set; } = 1.7;

        /// <summary>Time constant with which the ridden power follows the desired power, in seconds.</summary>
        public double PowerResponseS { get; set; } = 1.2;

        /// <summary>The same during attacks, chases, lead-outs and sprints (a launch).</summary>
        public double LaunchResponseS { get; set; } = 0.35;

        /// <summary>A companion's base pace.</summary>
        public double CompanionPaceFraction { get; set; } = 0.62;

        /// <summary>Lower bound of a traffic rider's cruise pace (drawn once per rider).</summary>
        public double TrafficPaceMinFraction { get; set; } = 0.50;

        /// <summary>Upper bound of a traffic rider's cruise pace.</summary>
        public double TrafficPaceMaxFraction { get; set; } = 0.72;

        /// <summary>A racer's sit-in pace, plus 0.12 x aggression.</summary>
        public double RacerSitInFraction { get; set; } = 0.70;

        /// <summary>Extra effort at a 10 % climb for a climber scalar of 0 (scaled with the grade up to 10 %).</summary>
        public double ClimbBoostBase { get; set; } = 0.05;

        /// <summary>Further extra effort at a 10 % climb per unit of the climber scalar.</summary>
        public double ClimbBoostClimber { get; set; } = 0.20;

        /// <summary>Lowest fraction of the baseline kept on a steep descent (riders ease from -1 % to -8 %).</summary>
        public double DescentMinFactor { get; set; } = 0.15;

        /// <summary>A wheel further ahead than this is not tucked behind (within 10 m).</summary>
        public double DraftRangeM { get; set; } = 10.0;

        /// <summary>Gap a draft-seeker holds behind its wheel, in metres.</summary>
        public double DraftGapM { get; set; } = 1.0;

        /// <summary>
        /// Wheel following: far from the wheel the closing speed allowed at a gap error x is sqrt(2 a x), with a this
        /// deceleration in m/s^2, so a follower can always shed its closing speed in the draft without brakes.
        /// </summary>
        public double FollowApproachDecelerationMps2 { get; set; } = 0.05;

        /// <summary>
        /// Wheel following: near the wheel the allowed closing speed is this gain (1/s) times the gap error, a linear
        /// region that keeps the loop from hunting around the set gap.
        /// </summary>
        public double FollowGapGainPerS { get; set; } = 0.15;

        /// <summary>Wheel following, integral gain: FTP multiples of watts per (m/s of speed error) per second.</summary>
        public double FollowIntegralGain { get; set; } = 0.3;

        /// <summary>Wheel following, proportional gain: FTP multiples of watts per m/s of speed error.</summary>
        public double FollowProportionalGain { get; set; } = 1.5;

        /// <summary>A follower never asks for more than this multiple of its role baseline to hold a wheel.</summary>
        public double FollowCeilingFactor { get; set; } = 1.6;

        /// <summary>Gap a rider who does not want the draft keeps to the rider in front before it overtakes, in metres.</summary>
        public double FollowGapM { get; set; } = 2.5;

        /// <summary>How often a rider re-decides, with probability = draft-seeking scalar, whether it wants a wheel.</summary>
        public double DraftDecisionPeriodS { get; set; } = 5.0;

        /// <summary>A companion's gap band to its group's centre, in metres, scaled by 1.5 - sociability.</summary>
        public double CohesionBandM { get; set; } = 8.0;

        /// <summary>Lateral offset used to pass a slower rider, in metres.</summary>
        public double OvertakeOffsetM { get; set; } = 1.1;

        /// <summary>Centre of the preferred lanes, m right of the centre line: riders keep right; pacers ride on it.</summary>
        public double HomeLaneMeanM { get; set; } = 0.8;

        /// <summary>Half range of the preferred lane drawn per rider around <see cref="HomeLaneMeanM"/>, m.</summary>
        public double HomeLaneSpreadM { get; set; } = 0.8;

        /// <summary>Half range of a traffic rider's preferred lane around the centre line, m (traffic stays spread over the road).</summary>
        public double TrafficHomeLaneSpreadM { get; set; } = 1.5;

        /// <summary>Fraction of the rubber band's gap inside which a pacer just holds its target.</summary>
        public double RubberBandComfortFraction { get; set; } = 0.5;

        /// <summary>Power factor of a pacer whose player is at the band's edge behind it.</summary>
        public double RubberBandMinFactor { get; set; } = 0.1;

        /// <summary>Power factor of a pacer whose player is at the band's edge ahead of it.</summary>
        public double RubberBandMaxFactor { get; set; } = 1.5;

        /// <summary>Attack rate on a 6 % climb for aggression 1 and climber 0.5, per second.</summary>
        public double AttackHazardClimbPerS { get; set; } = 0.004;

        /// <summary>Attack rate on the flat for aggression 1, per second.</summary>
        public double AttackHazardFlatPerS { get; set; } = 0.0002;

        /// <summary>Minimum time between the end of an attack and the next, in seconds.</summary>
        public double AttackCooldownS { get; set; } = 60.0;

        /// <summary>Gap to the rider ahead beyond which a racer may chase, in metres.</summary>
        public double ChaseTriggerGapM { get; set; } = 12.0;

        /// <summary>Chase rate once the gap is open, per second, scaled by 0.3 + aggression.</summary>
        public double ChaseHazardPerS { get; set; } = 0.15;

        /// <summary>Distance before a sprint at which a planned lead-out starts, in metres.</summary>
        public double LeadOutStartM { get; set; } = 800.0;

        /// <summary>Sprint launch distance before the end of the segment for aggression 0, in metres.</summary>
        public double SprintLaunchBaseM { get; set; } = 150.0;

        /// <summary>Extra launch distance per unit of aggression, in metres.</summary>
        public double SprintLaunchPerAggressionM { get; set; } = 250.0;

        /// <summary>W' fraction above which the whole range up to peak power is available.</summary>
        public double WPrimeFullAccessFraction { get; set; } = 0.32;

        /// <summary>W' fraction at which the power ceiling has come down to critical power.</summary>
        public double WPrimeReserveFraction { get; set; } = 0.02;
    }
}
