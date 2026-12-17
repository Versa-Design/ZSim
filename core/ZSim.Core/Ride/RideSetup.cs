#nullable enable
using System;
using System.Globalization;
using ZSim.Core.Npc;
using ZSim.Core.Physics;
using ZSim.Core.Routes;
using ZSim.Core.Trainer;
using ZSim.Core.Workouts;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// Everything a ride is set up with ("Ride lifecycle": mode, route, bike, difficulty, NPC options):
    /// a plain options object, filled by the ride-setup screen or a test and read once by <see cref="RideEngine"/>.
    /// Call <see cref="Validate"/> after editing; the engine calls it too.
    /// </summary>
    public sealed class RideSetup
    {
        /// <summary>The default ride start used for FIT timestamps (a fixed instant: nothing reads the wall clock).</summary>
        public static readonly DateTime DefaultStartTimeUtc = new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc);

        public RideMode Mode { get; set; } = RideMode.FreeRide;

        /// <summary>The route ridden (required).</summary>
        public RouteTrack? Route { get; set; }

        /// <summary>Where the routes a junction branches to come from; without it every junction continues on the route.</summary>
        public IRouteResolver? Routes { get; set; }

        /// <summary>Route distance the player starts at, m; NaN (default) means the route's first spawn point, or its start.</summary>
        public double StartDistanceM { get; set; } = double.NaN;

        /// <summary>Laps of a loop to ride in the modes with a finish (Route, Race, Time trial, Ghost); at least 1.</summary>
        public int Laps { get; set; } = 1;

        /// <summary>The player's rider id in snapshots (a profile UUID in the app).</summary>
        public string PlayerId { get; set; } = "player";

        /// <summary>The rider and bike as the physics sees them (garage and profile); the default is the reference rider.</summary>
        public RiderSetup Rider { get; set; } = RiderSetup.Reference;

        /// <summary>The rider's FTP, W: workout targets, race field level, ride summary.</summary>
        public double FtpW { get; set; } = 250.0;

        /// <summary>The player's usual line: right of the centre line, as riders keep right, m.</summary>
        public const double DefaultPlayerLaneM = 1.0;

        /// <summary>The player's lateral offset from the road centre line, m (positive to the right).</summary>
        public double PlayerLaneM { get; set; } = DefaultPlayerLaneM;

        public RideBikeSetup Bike { get; set; } = new RideBikeSetup();

        /// <summary>Trainer difficulty, 0-100 % of the route grade sent in SIM mode.</summary>
        public double DifficultyPercent { get; set; } = 100.0;

        /// <summary>Grade lookahead t_la sent to the trainer, 0-1 s (feature flag GradeLookaheadSeconds).</summary>
        public double LookaheadS { get; set; } = 0.3;

        /// <summary>Feature flag DraftFeel: the draft reaches the bike as a tail wind.</summary>
        public bool DraftFeel { get; set; } = true;

        public RideNpcOptions Npc { get; set; } = new RideNpcOptions();

        /// <summary>Most guest riders in one ride: four people on one screen.</summary>
        public const int MaxGuests = 3;

        /// <summary>
        /// Further human riders on their own bikes (local split screen), Free ride and Route only. With guests the
        /// ride goes as soon as anybody pedals, never auto-pauses, and ends when every human has finished (or on Stop).
        /// Laps, segments, personal bests and the recording stay the player's.
        /// </summary>
        public System.Collections.Generic.List<RideGuestSetup> Guests { get; } = new System.Collections.Generic.List<RideGuestSetup>();

        /// <summary>
        /// A finish by distance or time on any route, Free ride and Route only; it replaces the
        /// finish of the mode (the laps of a Route ride) for the human riders.
        /// </summary>
        public RaceGoal RaceGoal { get; set; } = RaceGoal.None;

        /// <summary>When the time of a time race is up, the finish line is put this far ahead of the leading human, m.</summary>
        public double RaceRunInM { get; set; } = 500.0;

        /// <summary>With several humans and a race goal, the ride ends this long after the first one finishes, s.</summary>
        public double RaceCutOffS { get; set; } = 120.0;

        /// <summary>
        /// The boosts, Free ride, Route and Race (the NPCs of the field take part and use theirs at once); null (default) rides without them.
        /// </summary>
        public BoostConfig? Boosts { get; set; }

        /// <summary>
        /// The player's bike has no boost button: each boost starts in the step it is picked up, the Ballast wherever
        /// the rider is. Guests have their own <see cref="RideGuestSetup.AutoBoost"/>.
        /// </summary>
        public bool AutoBoost { get; set; }

        /// <summary>The ride seed: NPC fields, spawn positions and brains; the same seed and inputs replay the same ride.</summary>
        public ulong Seed { get; set; } = 1;

        /// <summary>UTC instant of "go", for the FIT timestamps (taken as a setting, never read from the machine).</summary>
        public DateTime StartTimeUtc { get; set; } = DefaultStartTimeUtc;

        /// <summary>The workout of the Workout mode (the test modes default to the library's test workouts).</summary>
        public Workout? Workout { get; set; }

        /// <summary>"ERG off": every workout block rides in SIM mode on a flat road with its target shown.</summary>
        public bool ErgOff { get; set; }

        /// <summary>
        /// Workouts and tests are ridden on a flat road: the grade of the physics and of the SIM blocks is 0 while the avatar
        /// follows the route. False rides the route's real grade.
        /// </summary>
        public bool WorkoutFlatRoad { get; set; } = true;

        /// <summary>The ERG target of the Watt Lock mode, W.</summary>
        public int WattLockTargetW { get; set; } = 200;

        /// <summary>The rider's profile id, written into summary.json so the history knows whose ride it is.</summary>
        public string? RiderId { get; set; }

        /// <summary>The rider's power zones for the summary's time in zones; null keeps Coggan's.</summary>
        public ZSim.Core.Profiles.ZoneScheme? Zones { get; set; }

        /// <summary>A recorded ride to race against (Ghost mode; optional in Route and Time trial).</summary>
        public GhostTrace? Ghost { get; set; }

        /// <summary>The personal bests to compare with and update (kept by the caller across rides); null starts an empty store.</summary>
        public PersonalBestStore? PersonalBests { get; set; }

        /// <summary>Auto-pause after <see cref="AutoPauseDelayS"/> without power.</summary>
        public bool AutoPause { get; set; } = true;

        public double AutoPauseDelayS { get; set; } = 5.0;

        /// <summary>The countdown starts once the cadence has been above 0 for this long, s.</summary>
        public double CadenceStartHoldS { get; set; } = 2.0;

        /// <summary>Length of the 3-2-1 countdown, s (0: go as soon as the rider pedals).</summary>
        public double CountdownS { get; set; } = 3.0;

        /// <summary>Physics constants.</summary>
        public RidePhysicsConfig Physics { get; set; } = RidePhysicsConfig.Default;

        /// <summary>Trainer send-policy constants.</summary>
        public TrainerPolicyConfig TrainerPolicy { get; set; } = TrainerPolicyConfig.Default;

        /// <summary>NPC brain tuning; null uses the defaults.</summary>
        public NpcBrainTuning? NpcTuning { get; set; }

        /// <summary>The player's W/kg (FTP over rider mass).</summary>
        public double FtpWkg
        {
            get { return FtpW / Rider.RiderMassKg; }
        }

        /// <summary>Throws <see cref="InvalidOperationException"/> naming the first setting the engine cannot use.</summary>
        public void Validate()
        {
            if (Route == null)
            {
                throw Invalid(nameof(Route), "is required");
            }

            if (!Enum.IsDefined(typeof(RideMode), Mode))
            {
                throw Invalid(nameof(Mode), "is not a ride mode");
            }

            if (!double.IsNaN(StartDistanceM) && (double.IsInfinity(StartDistanceM) || StartDistanceM < Route.FirstS || StartDistanceM > Route.LastS))
            {
                throw Invalid(nameof(StartDistanceM), "must lie on the route (" + Format(Route.FirstS) + " to " + Format(Route.LastS) + " m) or be NaN");
            }

            if (Laps < 1)
            {
                throw Invalid(nameof(Laps), "must be at least 1");
            }

            if (string.IsNullOrWhiteSpace(PlayerId))
            {
                throw Invalid(nameof(PlayerId), "must not be empty");
            }

            if (!(Rider.RiderMassKg > 0.0) || !(Rider.HeightM > 0.0) || !(Rider.BikeMassKg >= 0.0))
            {
                throw Invalid(nameof(Rider), "needs a positive rider mass and height and a bike mass of 0 or more");
            }

            if (!(FtpW > 0.0) || double.IsInfinity(FtpW))
            {
                throw Invalid(nameof(FtpW), "must be a positive number of watts");
            }

            if (double.IsNaN(PlayerLaneM) || Math.Abs(PlayerLaneM) > RouteTrack.MaxLateralOffsetM)
            {
                throw Invalid(nameof(PlayerLaneM), "must lie within +-" + Format(RouteTrack.MaxLateralOffsetM) + " m");
            }

            if (Bike == null)
            {
                throw Invalid(nameof(Bike), "is required");
            }

            Bike.Validate();
            if (!(DifficultyPercent >= 0.0 && DifficultyPercent <= 100.0))
            {
                throw Invalid(nameof(DifficultyPercent), "must lie in [0, 100]");
            }

            if (!(LookaheadS >= 0.0 && LookaheadS <= 1.0))
            {
                throw Invalid(nameof(LookaheadS), "must lie in [0, 1] s");
            }

            if (Npc == null)
            {
                throw Invalid(nameof(Npc), "is required");
            }

            Npc.Validate();
            ValidateGuests();
            if (WattLockTargetW < 0 || WattLockTargetW > 3000)
            {
                throw Invalid(nameof(WattLockTargetW), "must lie in [0, 3000] W");
            }

            if (Mode == RideMode.Workout && Workout == null)
            {
                throw Invalid(nameof(Workout), "is required in the Workout mode");
            }

            if (Mode == RideMode.Ghost && Ghost == null)
            {
                throw Invalid(nameof(Ghost), "is required in the Ghost mode");
            }

            if (!(AutoPauseDelayS > 0.0) || double.IsInfinity(AutoPauseDelayS))
            {
                throw Invalid(nameof(AutoPauseDelayS), "must be a positive number of seconds");
            }

            if (!(CadenceStartHoldS >= 0.0) || double.IsInfinity(CadenceStartHoldS))
            {
                throw Invalid(nameof(CadenceStartHoldS), "must be 0 s or more");
            }

            if (!(CountdownS >= 0.0) || double.IsInfinity(CountdownS))
            {
                throw Invalid(nameof(CountdownS), "must be 0 s or more");
            }

            if (Physics == null)
            {
                throw Invalid(nameof(Physics), "is required");
            }

            Physics.Validate();
            if (RaceGoal.Kind != RaceGoalKind.None && Mode != RideMode.FreeRide && Mode != RideMode.Route)
            {
                throw Invalid(nameof(RaceGoal), "is for the Free ride and Route modes only");
            }

            if (Boosts != null && Mode != RideMode.FreeRide && Mode != RideMode.Route && Mode != RideMode.Race)
            {
                throw Invalid(nameof(Boosts), "is for the Free ride, Route and Race modes only");
            }

            if (!(RaceRunInM > 0.0) || double.IsInfinity(RaceRunInM))
            {
                throw Invalid(nameof(RaceRunInM), "must be a positive number of metres");
            }

            if (!(RaceCutOffS > 0.0) || double.IsInfinity(RaceCutOffS))
            {
                throw Invalid(nameof(RaceCutOffS), "must be a positive number of seconds");
            }

            Boosts?.Validate();
            if (TrainerPolicy == null)
            {
                throw Invalid(nameof(TrainerPolicy), "is required");
            }

            TrainerPolicy.Validate();
            if (StartTimeUtc.Kind == DateTimeKind.Local)
            {
                throw Invalid(nameof(StartTimeUtc), "must be UTC");
            }
        }

        private void ValidateGuests()
        {
            if (Guests.Count == 0)
            {
                return;
            }

            if (Guests.Count > MaxGuests)
            {
                throw Invalid(nameof(Guests), "holds at most " + MaxGuests + " riders");
            }

            if (Mode != RideMode.FreeRide && Mode != RideMode.Route)
            {
                throw Invalid(nameof(Guests), "ride only in the Free ride and Route modes");
            }

            for (int i = 0; i < Guests.Count; i++)
            {
                RideGuestSetup guest = Guests[i];
                string name = nameof(Guests) + "[" + i.ToString(CultureInfo.InvariantCulture) + "]";
                if (guest == null)
                {
                    throw Invalid(name, "is required");
                }

                if (string.IsNullOrWhiteSpace(guest.Id) || guest.Id == PlayerId)
                {
                    throw Invalid(name + ".Id", "must not be empty or the player's");
                }

                for (int j = 0; j < i; j++)
                {
                    if (Guests[j].Id == guest.Id)
                    {
                        throw Invalid(name + ".Id", "must be unique");
                    }
                }

                if (guest.Telemetry == null)
                {
                    throw Invalid(name + ".Telemetry", "is required");
                }

                if (!(guest.Rider.RiderMassKg > 0.0) || !(guest.Rider.HeightM > 0.0) || !(guest.Rider.BikeMassKg >= 0.0))
                {
                    throw Invalid(name + ".Rider", "needs a positive rider mass and height and a bike mass of 0 or more");
                }

                if (double.IsNaN(guest.LaneM) || Math.Abs(guest.LaneM) > RouteTrack.MaxLateralOffsetM)
                {
                    throw Invalid(name + ".LaneM", "must lie within +-" + Format(RouteTrack.MaxLateralOffsetM) + " m");
                }

                if (guest.Bike == null)
                {
                    throw Invalid(name + ".Bike", "is required");
                }

                guest.Bike.Validate();
            }
        }

        internal static InvalidOperationException Invalid(string name, string rule)
        {
            return new InvalidOperationException("RideSetup." + name + " " + rule + ".");
        }

        private static string Format(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>The bike as the ride engine sees it: what the trainer commands are for and how its telemetry arrives.</summary>
    public sealed class RideBikeSetup
    {
        /// <summary>Decides the Cw byte of the SIM commands (the ZBike 2.0 omits the 1/2 of the drag equation).</summary>
        public BikeGeneration Generation { get; set; } = BikeGeneration.Infinity;

        /// <summary>Nominal telemetry period, s: 0.2 on the Infinity in race mode, 1 on the ZBike 2.0 (sample-and-hold).</summary>
        public double TelemetryPeriodS { get; set; } = 0.2;

        /// <summary>The demo bike: snapshots carry the DEMO flag and nothing counts for personal bests.</summary>
        public bool IsDemo { get; set; }

        /// <summary>The ERG spiral-of-death guard; always off in the ramp test.</summary>
        public bool ErgGuard { get; set; } = true;

        public void Validate()
        {
            if (Generation != BikeGeneration.Infinity && Generation != BikeGeneration.ZBike20)
            {
                throw RideSetup.Invalid("Bike.Generation", "is not a bike generation");
            }

            if (!(TelemetryPeriodS > 0.0 && TelemetryPeriodS <= 5.0))
            {
                throw RideSetup.Invalid("Bike.TelemetryPeriodS", "must lie in (0, 5] s");
            }
        }
    }

    /// <summary>The NPC options of a ride.</summary>
    public sealed class RideNpcOptions
    {
        /// <summary>Traffic riders around the player in Free ride, Route, Watt Lock and Ghost rides (0: none; 10-40 is the intended density).</summary>
        public int TrafficCount { get; set; }

        /// <summary>Traffic streams in and out of a window of +- this distance around the player, m.</summary>
        public double TrafficWindowM { get; set; } = 500.0;

        /// <summary>The pace partner's target W/kg: the catalogue pacer closest to it rides.</summary>
        public double PacerTargetWkg { get; set; } = 2.5;

        /// <summary>A pacer to ride with instead of the catalogue's (role Pacer).</summary>
        public NpcPersonality? Pacer { get; set; }

        /// <summary>The rubber band of the pacer: null keeps the pacer's own, true or false forces it on or off.</summary>
        public bool? RubberBand { get; set; }

        /// <summary>Overrides the pacer's rubber-band gap, m (with <see cref="RubberBand"/> on).</summary>
        public double? RubberBandMaxGapM { get; set; }

        /// <summary>Companions riding with the pacer (6-15).</summary>
        public int CompanionCount { get; set; } = 6;

        /// <summary>Race field category relative to the player's FTP.</summary>
        public RaceCategory RaceCategory { get; set; } = RaceCategory.C;

        /// <summary>Race field size, 20-60.</summary>
        public int RaceFieldSize { get; set; } = 20;

        /// <summary>Draft between riders; false is the "race of truth" (the time trial never drafts).</summary>
        public bool DraftEnabled { get; set; } = true;

        /// <summary>The last metres before a race finish count as the finish sprint for the NPC brains.</summary>
        public double FinishRunInM { get; set; } = 400.0;

        /// <summary>How fast riders move sideways to a new lane, m/s.</summary>
        public double LateralSpeedMps { get; set; } = 1.0;

        public void Validate()
        {
            if (TrafficCount < 0 || TrafficCount > 200)
            {
                throw RideSetup.Invalid("Npc.TrafficCount", "must lie in [0, 200]");
            }

            if (!(TrafficWindowM >= 50.0) || double.IsInfinity(TrafficWindowM))
            {
                throw RideSetup.Invalid("Npc.TrafficWindowM", "must be at least 50 m");
            }

            if (!(PacerTargetWkg > 0.0 && PacerTargetWkg <= 8.0))
            {
                throw RideSetup.Invalid("Npc.PacerTargetWkg", "must lie in (0, 8]");
            }

            if (Pacer != null && Pacer.Role != NpcRole.Pacer)
            {
                throw RideSetup.Invalid("Npc.Pacer", "must have the Pacer role");
            }

            if (RubberBandMaxGapM.HasValue && !(RubberBandMaxGapM.Value > 0.0 && RubberBandMaxGapM.Value <= 1000.0))
            {
                throw RideSetup.Invalid("Npc.RubberBandMaxGapM", "must lie in (0, 1000] m");
            }

            if (CompanionCount < 0 || CompanionCount > RaceFieldGenerator.MaxRiders)
            {
                throw RideSetup.Invalid("Npc.CompanionCount", "must lie in [0, " + RaceFieldGenerator.MaxRiders + "]");
            }

            if (RaceFieldSize < RaceFieldGenerator.MinRiders || RaceFieldSize > RaceFieldGenerator.MaxRiders)
            {
                throw RideSetup.Invalid("Npc.RaceFieldSize", "must lie in [" + RaceFieldGenerator.MinRiders + ", " + RaceFieldGenerator.MaxRiders + "]");
            }

            if (!(FinishRunInM >= 0.0) || double.IsInfinity(FinishRunInM))
            {
                throw RideSetup.Invalid("Npc.FinishRunInM", "must be 0 m or more");
            }

            if (!(LateralSpeedMps > 0.0) || double.IsInfinity(LateralSpeedMps))
            {
                throw RideSetup.Invalid("Npc.LateralSpeedMps", "must be positive");
            }
        }
    }
}
