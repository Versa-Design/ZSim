#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using ZSim.Core.Npc;
using ZSim.Core.Physics;
using ZSim.Core.RideSummary;
using ZSim.Core.Routes;
using ZSim.Core.Session;
using ZSim.Core.Trainer;
using ZSim.Core.Workouts;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// The ride orchestrator: every fixed 20 ms tick it reads the player's bike telemetry through a
    /// sample-and-hold, moves the player along the route with the physics (grade, surface and altitude from the route, draft
    /// from the riders ahead), runs every NPC (brain, W' balance, the same physics, lanes), times laps and segments, takes
    /// junctions, runs the ride state machine and the workout, feeds the 1 Hz recorder, and decides the trainer commands the
    /// device layer drains from <see cref="TrainerCommands"/>. The <see cref="Session"/> host publishes the player's and the
    /// NPCs' snapshots at 10 Hz.
    /// </summary>
    /// <remarks>
    /// <para><b>Time.</b> The engine runs on an injected <see cref="IClock"/> (the same clock that stamps the telemetry).
    /// <see cref="Step"/> runs every whole 20 ms tick between the last tick and the clock's time (at most
    /// <see cref="MaxTicksPerStep"/>; a longer hitch is skipped, not replayed), then lets the session host publish. Call it
    /// every fixed update (Unity) or after every 20 ms advance of a <see cref="ManualClock"/> (tests, <see cref="HeadlessRide"/>).</para>
    /// <para><b>States.</b> WaitingForRider until the cadence has been above 0 for 2 s, Countdown (3 s; nobody moves: the
    /// start pen of a race), Riding, AutoPaused after 5 s without power (moving time, recorder and workout stop; the world
    /// keeps moving) and back on the next pedal stroke, Paused (the pause menu: everything stops), Finished (end of the
    /// route or finish line, workout end, ramp-test failure, or <see cref="Stop"/>).</para>
    /// <para><b>Determinism.</b> No wall clock, no unseeded randomness: the same setup, seed and inputs give the same ride.
    /// After the first ticks (rider registration in the session host, list growth) a tick allocates nothing; events that
    /// create results (segments, laps) store value types in pre-sized lists.</para>
    /// <para>Single-threaded: call everything from the main thread.</para>
    /// </remarks>
    public sealed partial class RideEngine
    {
        /// <summary>The fixed tick, ms (50 Hz).</summary>
        public const int StepMs = 20;

        /// <summary>The fixed tick, s.</summary>
        public const double StepS = StepMs / 1000.0;

        /// <summary>Most ticks one <see cref="Step"/> runs to catch up with the clock (1 s); the rest of a longer hitch is skipped.</summary>
        public const int MaxTicksPerStep = 50;

        /// <summary>Power above this counts as pedalling (auto-pause, resume), W.</summary>
        public const double PedallingPowerW = 1.0;

        /// <summary>Cadence above this counts as pedalling (the countdown trigger), rpm.</summary>
        public const double PedallingCadenceRpm = 1.0;

        /// <summary>The ramp test ends when the power stays below this share of the step target ...</summary>
        public const double RampTestFailurePowerFraction = 0.5;

        /// <summary>... for this long, s.</summary>
        public const double RampTestFailureHoldS = 5.0;

        /// <summary>Distance between the rows of a race's start pen, m.</summary>
        public const double PenRowSpacingM = 2.0;

        public const int PenRidersPerRow = 4;

        /// <summary>How far ahead of the player a pace partner starts, m.</summary>
        public const double PacerLeadM = 3.0;

        private const double TimeEpsilonS = 1e-9;
        private const int MaxNeighboursAhead = 8;
        private const int MaxNeighboursBehind = 4;
        private const double NeighbourAheadM = 60.0;
        private const double NeighbourBehindM = 40.0;
        private const double NeighbourLookAheadM = 250.0;
        private const double NpcPedallingCadenceRpm = 88.0;
        private const double NpcSprintCadenceRpm = 105.0;
        private const double WheelPassM = 2.0;
        private const double WheelNearM = 3.0;
        private const double WheelFarM = 10.0;
        private const double WheelLostM = 12.0;

        /// <summary>The four lanes of a start-pen row, 1 m apart and right of the centre line (riders keep right).</summary>
        private static readonly double[] PenLanesM = { -0.7, 0.3, 1.3, 2.3 };

        private static readonly NpcBrainTuning DefaultNpcTuning = new NpcBrainTuning();

        private readonly RideMode mode;
        private readonly IClock clock;
        private readonly IPlayerTelemetrySource telemetry;
        private readonly IHeartRateSource? heartRate;
        private readonly IRouteResolver? routes;
        private readonly RidePhysicsConfig physics;
        private readonly DraftModel draftModel;
        private readonly TrainerController trainer;
        private readonly TrainerCommandQueue commands = new TrainerCommandQueue();
        private readonly SessionHost session;
        private readonly SnapshotListSource playerSource;
        private readonly SnapshotListSource npcSource;
        private readonly SnapshotListSource? ghostSource;
        private readonly GhostTrace? ghostTrace;
        private readonly RideRecorder recorder;
        private readonly WorkoutSession? workout;
        private readonly string[] intervalNames;
        private readonly FtpTestKind testKind;
        private readonly PersonalBestStore bests;
        private readonly SampleHold powerHold;
        private readonly SampleHold cadenceHold;
        private readonly Dictionary<RouteTrack, RouteContext> routeContexts = new Dictionary<RouteTrack, RouteContext>();
        private readonly RideBody player;
        private readonly RideBody[] bodies;
        private readonly RideBody[] order;
        private readonly ReadOnlyCollection<RideNpc> npcViews;

        // bodies: the player at 0, the NPCs in [1, npcEnd), the guests of a split-screen ride from npcEnd on.
        private readonly int npcEnd;
        private readonly RideGuestRider[] guests;
        private readonly RideBody[] humans;
        private readonly ReadOnlyCollection<RideGuest> guestViews;
        private readonly SnapshotListSource? guestSource;
        private readonly List<NpcNeighbour> neighbours = new List<NpcNeighbour>(MaxNeighboursAhead + MaxNeighboursBehind + 1);
        private readonly List<SegmentResult> segmentResults = new List<SegmentResult>(64);
        private readonly List<LapResult> lapResults = new List<LapResult>(64);
        private readonly List<double> powerHistory = new List<double>(4096);
        private readonly List<RaceStanding> standings = new List<RaceStanding>();
        private readonly string[] lapNames;
        private readonly int laps;
        private readonly double ftpW;
        private readonly bool wrapRoad;
        private readonly bool draftEnabled;
        private readonly bool flatRoad;
        private readonly bool ergOff;
        private readonly bool autoPauseEnabled;
        private readonly double autoPauseDelayS;
        private readonly double cadenceStartHoldS;
        private readonly double countdownS;
        private readonly int wattLockTargetW;
        private readonly double lateralSpeedMps;
        private readonly double trafficWindowM;
        private readonly double finishRunInM;
        private readonly bool hasTraffic;

        /// <summary>The start line of a race's pen (unwrapped route distance), NaN outside races.</summary>
        private double raceStartLineM = double.NaN;
        private readonly bool isDemo;

        /// <summary>A test tool was used (<see cref="MovePlayer"/>, <see cref="MarkTestRide"/>): no best is offered from here on.</summary>
        private bool testRide;
        private readonly string? riderId;
        private readonly string routeName;
        private readonly string routeId;
        private readonly DateTime startTimeUtc;
        private readonly RiderSetup playerSetup;
        private readonly RiderSetup playerTuckSetup;
        private readonly double ghostStartRouteDistanceM;
        private readonly RouteContext ghostRoute;
        private readonly double ghostLaneM;

        private RideState state;
        private RideFinishReason finishReason;
        private RideEvents events;
        private long simTimeMs;
        private long rideStartMs;
        private long countdownEndMs;
        private RideState pausedFrom = RideState.Riding;
        private long skippedMs;
        private bool started;
        private double cadenceHoldTimerS;
        private double noPowerS;
        private double movingTimeS;
        private double finishTimeS = double.NaN;

        private long lastSequence = -1;
        private double playerPowerW;
        private double playerCadenceRpm;
        private bool playerNoData = true;

        /// <summary>The player's telemetry gaps and no-data episodes as the ride sees them.</summary>
        public TelemetryGapStats PlayerTelemetryGaps { get; } = new TelemetryGapStats();

        private int playerHeartRateBpm;
        private int gearIndex = -1;
        private double gearRatio;

        private bool braking;
        private bool tuck;
        private bool tuckApplied;
        private double playerTargetLaneM;
        private string? pendingChoice;
        private JunctionResolution lastResolution;
        private bool hasResolution;
        private bool junctionTargetMissing;
        private RouteJunction? upcomingJunction;
        private double upcomingJunctionDistanceM;
        private RouteJunction? promptedJunction;

        private bool[] segmentActive = Array.Empty<bool>();
        private double[] segmentStartTimeS = Array.Empty<double>();
        private double[] segmentEnergyJ = Array.Empty<double>();
        private int[] segmentLap = Array.Empty<int>();
        private int recorderSegment = -1;

        private int lapsCompleted;
        private double lapLineTimeS;
        private double lapLineDistanceM;
        private bool lapIsFull;
        private double lapEnergyJ;

        private bool sampleOpen;
        private long sampleStartMs;
        private double sampleDistanceM;
        private double sampleAltitudeM;
        private double sampleGradePercent;
        private int sampleGearIndex;
        private double sampleGearRatio;
        private double sampleAccumS;
        private double sampleEnergyJ;
        private double sampleCadenceSum;
        private double sampleSpeedSum;
        private long lastSampleSecond = -1;

        private int intervalIndex = -1;
        private bool workoutEnded;
        private bool workoutCompleted;
        private bool rampFailed;
        private double rampFailS;
        private TimelineTextCue? lastCue;

        private bool releaseQueued;
        private RideResult? result;
        private double? routeTimeS;
        private bool routePersonalBest;
        private double? previousRouteBestS;

        /// <summary>
        /// Sets a ride up: route, player, NPCs of the mode, trainer, recorder, session host. The ride starts in
        /// <see cref="RideState.WaitingForRider"/>; nothing moves until the rider pedals.
        /// </summary>
        /// <param name="setup">The ride; validated here.</param>
        /// <param name="clock">The ride clock (shared with the telemetry time stamps and the session host).</param>
        /// <param name="telemetry">The player's bike.</param>
        /// <param name="heartRate">An optional heart-rate strap.</param>
        public RideEngine(RideSetup setup, IClock clock, IPlayerTelemetrySource telemetry, IHeartRateSource? heartRate = null)
        {
            if (setup == null)
            {
                throw new ArgumentNullException(nameof(setup));
            }

            setup.Validate();
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.telemetry = telemetry ?? throw new ArgumentNullException(nameof(telemetry));
            this.heartRate = heartRate;
            routes = setup.Routes;
            mode = setup.Mode;
            physics = setup.Physics.Clone();
            draftModel = new DraftModel(physics);
            laps = setup.Laps;
            ftpW = setup.FtpW;
            wrapRoad = mode == RideMode.Workout || mode == RideMode.FtpTest || mode == RideMode.RampTest;
            flatRoad = wrapRoad && setup.WorkoutFlatRoad;
            ergOff = setup.ErgOff;
            draftEnabled = setup.Npc.DraftEnabled && mode != RideMode.TimeTrial;
            autoPauseEnabled = setup.AutoPause && setup.Guests.Count == 0;
            autoPauseDelayS = setup.AutoPauseDelayS;
            cadenceStartHoldS = setup.CadenceStartHoldS;
            countdownS = setup.CountdownS;
            wattLockTargetW = setup.WattLockTargetW;
            lateralSpeedMps = setup.Npc.LateralSpeedMps;
            trafficWindowM = setup.Npc.TrafficWindowM;
            finishRunInM = setup.Npc.FinishRunInM;
            isDemo = setup.Bike.IsDemo;
            startTimeUtc = setup.StartTimeUtc.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(setup.StartTimeUtc, DateTimeKind.Utc)
                : setup.StartTimeUtc;
            bests = setup.PersonalBests ?? new PersonalBestStore();

            trainer = new TrainerController(setup.TrainerPolicy.Clone(), setup.Bike.Generation)
            {
                DifficultyPercent = setup.DifficultyPercent,
                LookaheadSeconds = setup.LookaheadS,
                DraftFeel = setup.DraftFeel,
                ErgGuardEnabled = setup.Bike.ErgGuard && mode != RideMode.RampTest,
            };

            session = new SessionHost(clock);
            powerHold = SampleHold.Create(physics, setup.Bike.TelemetryPeriodS);
            cadenceHold = SampleHold.Create(physics, setup.Bike.TelemetryPeriodS);
            recorder = new RideRecorder(new RideRecorderOptions
            {
                FtpW = (int)Math.Round(setup.FtpW, MidpointRounding.AwayFromZero),
                RecordGear = true,
                Zones = setup.Zones,
            });
            riderId = setup.RiderId;
            routeName = setup.Route?.Name ?? string.Empty;
            routeId = setup.Route?.Id ?? string.Empty;

            Workout? plan = WorkoutFor(setup);
            intervalNames = Array.Empty<string>();
            if (plan != null)
            {
                workout = new WorkoutSession(plan, setup.FtpW);
                workout.EventRaised += OnWorkoutEvent;
                IReadOnlyList<TimelineInterval> intervals = workout.Timeline.Intervals;
                intervalNames = new string[intervals.Count];
                for (int i = 0; i < intervals.Count; i++)
                {
                    intervalNames[i] = IntervalName(intervals[i]);
                }

                testKind = mode == RideMode.FtpTest ? FtpTestKind.TwentyMinute : (mode == RideMode.RampTest ? FtpTestKind.Ramp : plan.TestProtocol);
            }

            lapNames = new string[32];
            for (int i = 0; i < lapNames.Length; i++)
            {
                lapNames[i] = "Lap " + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            // The player.
            playerSetup = setup.Rider;
            playerTuckSetup = setup.Rider.Position == RidingPosition.RoadHoods ? setup.Rider.WithPosition(RidingPosition.RoadDrops) : setup.Rider;
            player = new RideBody(0, setup.PlayerId, "Player", true, new RiderDynamics(physics, playerSetup), null, false);
            RouteContext startRoute = ContextFor(setup.Route!);
            double spawn = StartPosition(setup);

            // The NPCs of the mode, placed around the start.
            var npcs = new List<RideBody>();
            double playerStart = CreateNpcs(setup, startRoute, spawn, npcs);
            hasTraffic = setup.Npc.TrafficCount > 0 && TrafficModes(mode);

            npcEnd = npcs.Count + 1;
            bodies = new RideBody[npcEnd + setup.Guests.Count];
            bodies[0] = player;
            var views = new RideNpc[npcs.Count];
            for (int i = 0; i < npcs.Count; i++)
            {
                bodies[i + 1] = npcs[i];
                views[i] = npcs[i].View!;
            }

            npcViews = Array.AsReadOnly(views);

            Place(player, startRoute, playerStart, setup.PlayerLaneM, 0.0);
            playerTargetLaneM = player.LaneM;
            player.HomeLaneM = player.LaneM;

            // In a race the player starts inside the pen, behind the start line it shares with the field.
            double playerLine = double.IsNaN(raceStartLineM) ? playerStart : raceStartLineM;
            player.FinishRouteDistanceM = FinishDistanceFor(startRoute, playerLine);
            player.StartLineRouteDistanceM = playerLine;
            ResetSegmentState(startRoute);

            // The guests of a split-screen ride start on the player's line, each on its own lane.
            guests = new RideGuestRider[setup.Guests.Count];
            humans = new RideBody[guests.Length + 1];
            humans[0] = player;
            var guestList = new RideGuest[guests.Length];
            for (int i = 0; i < guests.Length; i++)
            {
                RideGuestSetup guest = setup.Guests[i];
                var body = new RideBody(npcEnd + i, guest.Id, guest.Name, false, new RiderDynamics(physics, guest.Rider), null, false) { IsGuest = true };
                var guestTrainer = new TrainerController(setup.TrainerPolicy.Clone(), guest.Bike.Generation)
                {
                    DifficultyPercent = setup.DifficultyPercent,
                    LookaheadSeconds = setup.LookaheadS,
                    DraftFeel = setup.DraftFeel,
                    ErgGuardEnabled = false,
                };
                guests[i] = new RideGuestRider(
                    body,
                    guest.Rider,
                    guest.Telemetry!,
                    SampleHold.Create(physics, guest.Bike.TelemetryPeriodS),
                    SampleHold.Create(physics, guest.Bike.TelemetryPeriodS),
                    guestTrainer);
                Place(body, startRoute, playerStart, guest.LaneM, 0.0);
                body.HomeLaneM = body.LaneM;
                body.FinishRouteDistanceM = FinishDistanceFor(startRoute, playerStart);
                body.StartLineRouteDistanceM = playerStart;
                bodies[npcEnd + i] = body;
                humans[i + 1] = body;
                guestList[i] = new RideGuest(this, guests[i]);
            }

            guestViews = Array.AsReadOnly(guestList);
            order = (RideBody[])bodies.Clone();
            SetUpRaceAndBoosts(setup, startRoute, playerStart);
            SetUpRace(setup);
            turnRandom = XorShiftRandom.ForStream(setup.Seed, "npc-turns");

            // The ghost rides from the player's start on the start route, beside the player's line.
            ghostTrace = setup.Ghost;
            ghostRoute = startRoute;
            ghostStartRouteDistanceM = playerStart;
            ghostLaneM = Math.Max(-RouteTrack.MaxLateralOffsetM, Math.Min(RouteTrack.MaxLateralOffsetM, player.LaneM >= 0.0 ? player.LaneM - 1.0 : player.LaneM + 1.0));

            playerSource = new SnapshotListSource(1);
            npcSource = new SnapshotListSource(Math.Max(1, npcs.Count));
            session.SetPlayerSource(playerSource);
            if (npcs.Count > 0)
            {
                session.AddNpcSource(npcSource);
            }

            if (ghostTrace != null)
            {
                ghostSource = new SnapshotListSource(1);
                session.AddNpcSource(ghostSource);
            }

            if (guests.Length > 0)
            {
                guestSource = new SnapshotListSource(guests.Length);
                session.AddNpcSource(guestSource);
            }

            simTimeMs = clock.NowMs;
            state = RideState.WaitingForRider;
            Setup = setup;
        }

        /// <summary>The setup the ride was created with (read once at construction; later edits have no effect).</summary>
        public RideSetup Setup { get; }

        public RideMode Mode
        {
            get { return mode; }
        }

        public RideState State
        {
            get { return state; }
        }

        /// <summary>
        /// True once a test tool was used in this ride (a jump, or a boost given on demand): its times are not
        /// offered as bests from then on, and the app does not save it.
        /// </summary>
        public bool IsTestRide
        {
            get { return testRide; }
        }

        /// <summary>Marks the ride as a test ride (<see cref="IsTestRide"/>), for a test tool outside the engine.</summary>
        public void MarkTestRide()
        {
            testRide = true;
        }

        public RideFinishReason FinishReason
        {
            get { return finishReason; }
        }

        /// <summary>Clock time the simulation has reached, ms.</summary>
        public long TimeMs
        {
            get { return simTimeMs; }
        }

        /// <summary>Clock time dropped because a step came later than <see cref="MaxTicksPerStep"/> ticks, ms.</summary>
        public long SkippedMs
        {
            get { return skippedMs; }
        }

        /// <summary>Ride time since go, pauses included, s (0 before go; frozen at the finish).</summary>
        public double ElapsedS
        {
            get
            {
                if (!started)
                {
                    return 0.0;
                }

                return state == RideState.Finished ? finishTimeS : RideTimeS(simTimeMs);
            }
        }

        /// <summary>Time spent riding (Riding state only), s.</summary>
        public double MovingTimeS
        {
            get { return movingTimeS; }
        }

        /// <summary>Seconds left in the countdown (0 outside it).</summary>
        public double CountdownRemainingS
        {
            get { return state == RideState.Countdown ? Math.Max(0.0, (countdownEndMs - simTimeMs) / 1000.0) : 0.0; }
        }

        /// <summary>The player's state after the last tick.</summary>
        public RidePlayerState Player
        {
            get
            {
                RouteContext r = player.Route;
                return new RidePlayerState(
                    r.Id,
                    player.PositionS,
                    player.RouteDistanceM,
                    player.Dynamics.DistanceM,
                    player.LaneM,
                    player.Dynamics.SpeedMps,
                    playerPowerW,
                    playerCadenceRpm,
                    playerHeartRateBpm,
                    playerNoData,
                    PhysicsGrade(player),
                    r.Track.ElevationAt(player.PositionS),
                    player.DraftSaving,
                    player.Dynamics.InSupertuck,
                    player.LapIndex,
                    gearIndex,
                    gearRatio,
                    PlayerPose());
            }
        }

        /// <summary>The guest riders of a split-screen ride, in setup order (empty in a single-rider ride).</summary>
        public IReadOnlyList<RideGuest> Guests
        {
            get { return guestViews; }
        }

        /// <summary>The human riders: the player (index 0) and the guests (1 to <see cref="Guests"/>.Count).</summary>
        public int HumanCount
        {
            get { return humans.Length; }
        }

        /// <summary>The state of human rider <paramref name="index"/>: 0 is the player, 1 the first guest.</summary>
        public RidePlayerState HumanState(int index)
        {
            return index == 0 ? Player : guestViews[index - 1].State;
        }

        /// <summary>Whether human rider <paramref name="index"/> has crossed the finish line (see <see cref="HumanFinishTimeS"/>).</summary>
        public bool HumanFinished(int index)
        {
            return humans[index].Finished;
        }

        /// <summary>Ride time at the finish line of human rider <paramref name="index"/>, s; NaN until finished.</summary>
        public double HumanFinishTimeS(int index)
        {
            return humans[index].FinishTimeS;
        }

        /// <summary>
        /// The place of human rider <paramref name="index"/> among the human riders, 1 for the leader: finishers by time, then
        /// by distance ridden from the start line (ties: the lower index). Allocation-free.
        /// </summary>
        public int HumanRank(int index)
        {
            RideBody body = humans[index];
            int rank = 1;
            for (int i = 0; i < humans.Length; i++)
            {
                if (i != index && RanksBefore(humans[i], body))
                {
                    rank++;
                }
            }

            return rank;
        }

        /// <summary>How far human rider <paramref name="index"/> is behind the leading human, m along the route (0 for the leader).</summary>
        public double HumanGapToLeaderM(int index)
        {
            double mine = humans[index].RouteDistanceM - humans[index].StartLineRouteDistanceM;
            double best = mine;
            for (int i = 0; i < humans.Length; i++)
            {
                best = Math.Max(best, humans[i].RouteDistanceM - humans[i].StartLineRouteDistanceM);
            }

            return best - mine;
        }

        /// <summary>Takes the oldest trainer command for the bike of human rider <paramref name="index"/> (0: the player's).</summary>
        public bool TryDequeueTrainerCommand(int index, out TrainerCommand command)
        {
            return index == 0 ? commands.TryDequeue(out command) : guests[index - 1].Commands.TryDequeue(out command);
        }

        internal RidePlayerState StateOf(RideGuestRider guest)
        {
            RideBody body = guest.Body;
            RouteContext r = body.Route;
            return new RidePlayerState(
                r.Id,
                body.PositionS,
                body.RouteDistanceM,
                body.Dynamics.DistanceM,
                body.LaneM,
                body.Dynamics.SpeedMps,
                guest.PowerW,
                guest.CadenceRpm,
                0,
                guest.NoData,
                PhysicsGrade(body),
                r.Track.ElevationAt(body.PositionS),
                body.DraftSaving,
                body.Dynamics.InSupertuck,
                body.LapIndex,
                guest.GearIndex,
                guest.GearRatio,
                HumanPose(body, guest.PowerW, false));
        }

        /// <summary>The player's dynamics (physics inspector: forces, CdA, Crr, air density).</summary>
        public RiderDynamics PlayerDynamics
        {
            get { return player.Dynamics; }
        }

        /// <summary>The route the player is on (changes at a junction).</summary>
        public RouteTrack CurrentRoute
        {
            get { return player.Route.Track; }
        }

        /// <summary>The NPCs of the ride, in creation order.</summary>
        public IReadOnlyList<RideNpc> Npcs
        {
            get { return npcViews; }
        }

        /// <summary>The ghost replayed in this ride, if any (its snapshots go through the session host).</summary>
        public GhostTrace? Ghost
        {
            get { return ghostTrace; }
        }

        /// <summary>The session host: the 10 Hz snapshots of the player, the NPCs and the ghost, and their interpolation.</summary>
        public SessionHost Session
        {
            get { return session; }
        }

        /// <summary>The trainer policy (its mode, ERG target and edits, the bike's ranges).</summary>
        public TrainerController Trainer
        {
            get { return trainer; }
        }

        /// <summary>The commands for the device layer to drain (see <see cref="TryDequeueTrainerCommand"/>).</summary>
        public TrainerCommandQueue TrainerCommands
        {
            get { return commands; }
        }

        /// <summary>The workout of the Workout and test modes (null otherwise).</summary>
        public WorkoutSession? Workout
        {
            get { return workout; }
        }

        /// <summary>The current workout target, W (shown in SIM blocks and with ERG off); null without one.</summary>
        public double? WorkoutTargetPowerW
        {
            get { return workout?.TargetPowerW; }
        }

        /// <summary>The last workout text message that came due.</summary>
        public TimelineTextCue? LastWorkoutCue
        {
            get { return lastCue; }
        }

        /// <summary>The FTP test protocol this ride runs (None outside the tests).</summary>
        public FtpTestKind TestKind
        {
            get { return testKind; }
        }

        /// <summary>Segments completed so far, in order.</summary>
        public IReadOnlyList<SegmentResult> SegmentResults
        {
            get { return segmentResults; }
        }

        /// <summary>Lap lines crossed so far, in order.</summary>
        public IReadOnlyList<LapResult> LapResults
        {
            get { return lapResults; }
        }

        /// <summary>Laps completed (lap lines crossed) on the current route.</summary>
        public int LapsCompleted
        {
            get { return lapsCompleted; }
        }

        /// <summary>The personal bests the ride compares with and updates.</summary>
        public PersonalBestStore PersonalBests
        {
            get { return bests; }
        }

        /// <summary>The next junction when it is within the prompt distance (150 m) ahead of the player; null otherwise.</summary>
        public RouteJunction? UpcomingJunction
        {
            get { return upcomingJunction; }
        }

        /// <summary>Distance to <see cref="UpcomingJunction"/>, m.</summary>
        public double UpcomingJunctionDistanceM
        {
            get { return upcomingJunction == null ? 0.0 : upcomingJunctionDistanceM; }
        }

        /// <summary>
        /// The timed segment the player is riding now (of overlapping segments, the one entered last: a sprint inside a
        /// climb shows the sprint), with its elapsed time, the metres left and the stored best. False outside every segment.
        /// Reads state only, allocates nothing (the HUD calls it every frame).
        /// </summary>
        public bool TryGetActiveSegment(out ActiveSegment active)
        {
            active = default;
            RouteContext route = player.Route;
            int chosen = -1;
            for (int i = 0; i < segmentActive.Length && i < route.TimedSegments.Length; i++)
            {
                if (segmentActive[i] && (chosen < 0 || segmentStartTimeS[i] >= segmentStartTimeS[chosen]))
                {
                    chosen = i;
                }
            }

            if (chosen < 0)
            {
                return false;
            }

            RouteSegment segment = route.TimedSegments[chosen];
            double remaining = segment.EndS - player.PositionS;
            remaining = remaining < 0.0 ? 0.0 : remaining > segment.LengthM ? segment.LengthM : remaining;
            double elapsed = ElapsedS - segmentStartTimeS[chosen];
            double? best = bests.TryGetSegmentBest(route.Id, segment.Id, out double stored) ? stored : (double?)null;
            active = new ActiveSegment(route.Id, segment, elapsed < 0.0 ? 0.0 : elapsed, remaining, best);
            return true;
        }

        /// <summary>The finish time of a Route (or Race, Time trial, Ghost) ride, s; null until the player finishes.</summary>
        public double? RouteTimeS
        {
            get { return routeTimeS; }
        }

        /// <summary>The finish beat the stored route best (never on the demo bike).</summary>
        public bool RouteIsPersonalBest
        {
            get { return routePersonalBest; }
        }

        /// <summary>The route best before this ride, s; null when there was none.</summary>
        public double? PreviousRouteBestS
        {
            get { return previousRouteBestS; }
        }

        /// <summary>The choice that will be applied at the next junction (null: its default).</summary>
        public string? PendingJunctionChoice
        {
            get { return pendingChoice; }
        }

        /// <summary>How the last junction the player passed was resolved (valid once <see cref="HasPassedJunction"/>).</summary>
        public JunctionResolution LastJunctionResolution
        {
            get { return lastResolution; }
        }

        public bool HasPassedJunction
        {
            get { return hasResolution; }
        }

        /// <summary>The last junction led to a route the resolver does not know: the player stayed on the route.</summary>
        public bool JunctionTargetMissing
        {
            get { return junctionTargetMissing; }
        }

        /// <summary>1 Hz samples taken by the recorder so far.</summary>
        public int RecordedSampleCount
        {
            get { return powerHistory.Count; }
        }

        /// <summary>The power of every recorded second, W (the FTP test input).</summary>
        public IReadOnlyList<double> RecordedPowerW
        {
            get { return powerHistory; }
        }

        /// <summary>The race standings as of now (results order at the finish; riders still racing by distance).</summary>
        public IReadOnlyList<RaceStanding> RaceStandings
        {
            get
            {
                if (mode == RideMode.Race && state != RideState.Finished)
                {
                    BuildStandings();
                }

                return standings;
            }
        }

        /// <summary>Takes the oldest trainer command for the device layer.</summary>
        public bool TryDequeueTrainerCommand(out TrainerCommand command)
        {
            return commands.TryDequeue(out command);
        }

        /// <summary>
        /// Chooses the turn at the next junction: <see cref="RouteJunction.ContinueId"/> or a branch's route id (an unknown id
        /// falls back to the junction's default). Null clears the choice.
        /// </summary>
        public void ChooseJunction(string? choice)
        {
            pendingChoice = choice;
        }

        /// <summary>
        /// Runs every 20 ms tick due at the clock's time with <paramref name="controls"/> held, then lets the session host
        /// publish. Returns what happened since the previous call (including <see cref="Stop"/>, <see cref="Pause"/> ...).
        /// </summary>
        public RideStepResult Step(in RideControlInputs controls)
        {
            ApplyControls(controls);
            long now = clock.NowMs;
            int ticks = 0;
            while (simTimeMs + StepMs <= now && ticks < MaxTicksPerStep)
            {
                Tick();
                ticks++;
            }

            if (simTimeMs + StepMs <= now)
            {
                long behind = now - simTimeMs;
                long skipped = behind - (behind % StepMs);
                skippedMs += skipped;
                simTimeMs += skipped;
            }

            Publish(now);
            var stepResult = new RideStepResult(ticks, events, state, simTimeMs);
            events = RideEvents.None;
            return stepResult;
        }

        /// <summary>
        /// Opens the pause menu: everything stops. Also before the start (waiting for the rider, or the countdown), so the
        /// pause button always answers; <see cref="Resume"/> then goes back to that state. False once finished or paused.
        /// </summary>
        public bool Pause()
        {
            if (state != RideState.Riding && state != RideState.AutoPaused && state != RideState.WaitingForRider && state != RideState.Countdown)
            {
                return false;
            }

            pausedFrom = state;
            workout?.Pause();
            SetState(RideState.Paused);
            return true;
        }

        /// <summary>
        /// Leaves the pause menu. False unless paused. A ride paused before its start waits for the rider again (the pedal
        /// hold starts over), and a countdown starts over in full.
        /// </summary>
        public bool Resume()
        {
            if (state != RideState.Paused)
            {
                return false;
            }

            noPowerS = 0.0;
            workout?.Resume();
            if (pausedFrom == RideState.WaitingForRider || pausedFrom == RideState.Countdown)
            {
                cadenceHoldTimerS = 0.0;
                countdownEndMs = simTimeMs + (long)Math.Round(countdownS * 1000.0, MidpointRounding.AwayFromZero);
                SetState(pausedFrom);
            }
            else
            {
                SetState(RideState.Riding);
            }

            events |= RideEvents.Resumed;
            return true;
        }

        /// <summary>Ends the ride (pause menu "end"). False when it has already finished.</summary>
        public bool Stop()
        {
            if (state == RideState.Finished)
            {
                return false;
            }

            FinishRide(RideFinishReason.UserStop, started ? RideTimeS(simTimeMs) : 0.0);
            return true;
        }

        private static bool TrafficModes(RideMode mode)
        {
            return mode == RideMode.FreeRide || mode == RideMode.Route || mode == RideMode.WattLock || mode == RideMode.Ghost;
        }

        private static Workout? WorkoutFor(RideSetup setup)
        {
            switch (setup.Mode)
            {
                case RideMode.Workout:
                    return setup.Workout;
                case RideMode.FtpTest:
                    return setup.Workout != null && setup.Workout.TestProtocol == FtpTestKind.TwentyMinute ? setup.Workout : WorkoutLibrary.Get("ftp-test-20min");
                case RideMode.RampTest:
                    return setup.Workout != null && setup.Workout.TestProtocol == FtpTestKind.Ramp ? setup.Workout : WorkoutLibrary.Get("ramp-test");
                default:
                    return null;
            }
        }

        private static string IntervalName(TimelineInterval interval)
        {
            string name = interval.BlockType.ToString();
            if (interval.Phase == IntervalPhase.Work)
            {
                name += " " + (interval.RepeatIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " on";
            }
            else if (interval.Phase == IntervalPhase.Rest)
            {
                name += " " + (interval.RepeatIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + " off";
            }

            return name;
        }

        private static double StartPosition(RideSetup setup)
        {
            RouteTrack route = setup.Route!;
            double start = !double.IsNaN(setup.StartDistanceM)
                ? setup.StartDistanceM
                : (route.Spawns.Count > 0 ? route.Spawns[0] : route.FirstS);
            return Math.Max(route.FirstS, Math.Min(route.LastS, start));
        }

        private double RideTimeS(long timeMs)
        {
            return (timeMs - rideStartMs) / 1000.0;
        }

        private void ApplyControls(in RideControlInputs controls)
        {
            braking = controls.Braking;
            tuck = controls.Tuck;
            if (controls.TurnChoice != null)
            {
                pendingChoice = controls.TurnChoice;
            }

            if (tuck != tuckApplied)
            {
                player.Dynamics.Configure(tuck ? playerTuckSetup : playerSetup);
                tuckApplied = tuck;
            }
        }

        private void Tick()
        {
            long tickMs = simTimeMs + StepMs;
            simTimeMs = tickMs;
            ReadTelemetry(tickMs);
            switch (state)
            {
                case RideState.WaitingForRider:
                    UpdateWaiting(tickMs);
                    break;
                case RideState.Countdown:
                    // Go in the tick that starts at the end of the countdown (that tick already moves the world).
                    if (tickMs - StepMs >= countdownEndMs)
                    {
                        BeginRiding(tickMs);
                    }

                    break;
            }

            if (state == RideState.Riding || state == RideState.AutoPaused)
            {
                RunWorld(tickMs);
                if (state == RideState.Riding)
                {
                    movingTimeS += StepS;
                    AccumulateSample(tickMs);
                    AdvanceWorkout(tickMs);
                }

                if (state == RideState.Riding || state == RideState.AutoPaused)
                {
                    UpdateAutoPause();
                }
            }

            UpdateTrainer(tickMs);
        }

        private void ReadTelemetry(long tickMs)
        {
            double nowS = tickMs / 1000.0;
            bool sourceStale = true;
            if (telemetry.TryGetLatest(tickMs, out PlayerTelemetry sample))
            {
                if (sample.Sequence != lastSequence)
                {
                    lastSequence = sample.Sequence;
                    double arrivalS = sample.ArrivalTimeMs / 1000.0;
                    FollowPeriod(powerHold, cadenceHold, sample.PeriodS);
                    powerHold.Push(sample.PowerW, arrivalS);
                    cadenceHold.Push(sample.CadenceRpm, arrivalS);
                    PlayerTelemetryGaps.OnSample(sample.ArrivalTimeMs);
                }

                sourceStale = sample.IsStale;
                gearIndex = sample.GearIndex >= 0 ? sample.GearIndex : -1;
                gearRatio = sample.GearRatio > 0.0 && !double.IsInfinity(sample.GearRatio) ? sample.GearRatio : 0.0;
            }

            double power = powerHold.Read(nowS, out bool powerStale, out bool powerExpired);
            double cadence = cadenceHold.Read(nowS, out bool cadenceStale);
            playerNoData = powerStale || sourceStale;
            PlayerTelemetryGaps.OnStep(tickMs, powerExpired || sourceStale, out _);
            playerPowerW = playerNoData || !(power > 0.0) ? 0.0 : power;
            playerCadenceRpm = cadenceStale || sourceStale || !(cadence > 0.0) ? 0.0 : cadence;
            if (heartRate != null && heartRate.TryGetHeartRate(tickMs, out int bpm) && bpm > 0 && bpm < 255)
            {
                playerHeartRateBpm = bpm;
            }
            else
            {
                playerHeartRateBpm = 0;
            }

            for (int i = 0; i < guests.Length; i++)
            {
                ReadGuestTelemetry(guests[i], tickMs, nowS);
            }
        }

        /// <summary>A guest's bike through its own sample-and-hold, exactly as the player's.</summary>
        private static void ReadGuestTelemetry(RideGuestRider guest, long tickMs, double nowS)
        {
            bool sourceStale = true;
            if (guest.Telemetry.TryGetLatest(tickMs, out PlayerTelemetry sample))
            {
                if (sample.Sequence != guest.LastSequence)
                {
                    guest.LastSequence = sample.Sequence;
                    double arrivalS = sample.ArrivalTimeMs / 1000.0;
                    FollowPeriod(guest.PowerHold, guest.CadenceHold, sample.PeriodS);
                    guest.PowerHold.Push(sample.PowerW, arrivalS);
                    guest.CadenceHold.Push(sample.CadenceRpm, arrivalS);
                    guest.Gaps.OnSample(sample.ArrivalTimeMs);
                }

                sourceStale = sample.IsStale;
                guest.GearIndex = sample.GearIndex >= 0 ? sample.GearIndex : -1;
                guest.GearRatio = sample.GearRatio > 0.0 && !double.IsInfinity(sample.GearRatio) ? sample.GearRatio : 0.0;
            }

            double power = guest.PowerHold.Read(nowS, out bool powerStale, out bool powerExpired);
            double cadence = guest.CadenceHold.Read(nowS, out bool cadenceStale);
            guest.NoData = powerStale || sourceStale;
            guest.Gaps.OnStep(tickMs, powerExpired || sourceStale, out _);
            guest.PowerW = guest.NoData || !(power > 0.0) ? 0.0 : power;
            guest.CadenceRpm = cadenceStale || sourceStale || !(cadence > 0.0) ? 0.0 : cadence;
        }

        // The holds follow the bike's period as it changes (race mode on or off after a reconnect).
        private static void FollowPeriod(SampleHold power, SampleHold cadence, double periodS)
        {
            if (periodS > 0.0 && !double.IsInfinity(periodS) && periodS != power.NominalPeriodS)
            {
                power.NominalPeriodS = periodS;
                cadence.NominalPeriodS = periodS;
            }
        }

        /// <summary>The ride goes when the player pedals; in a split-screen ride, when anybody does.</summary>
        private bool SomebodyPedals()
        {
            if (playerCadenceRpm > PedallingCadenceRpm)
            {
                return true;
            }

            for (int i = 0; i < guests.Length; i++)
            {
                if (guests[i].CadenceRpm > PedallingCadenceRpm)
                {
                    return true;
                }
            }

            return false;
        }

        private void UpdateWaiting(long tickMs)
        {
            if (SomebodyPedals())
            {
                cadenceHoldTimerS += StepS;
                if (cadenceHoldTimerS >= cadenceStartHoldS - TimeEpsilonS)
                {
                    SetState(RideState.Countdown);
                    events |= RideEvents.CountdownStarted;
                    countdownEndMs = tickMs + (long)Math.Round(countdownS * 1000.0, MidpointRounding.AwayFromZero);
                    if (countdownS <= 0.0)
                    {
                        BeginRiding(tickMs);
                    }
                }
            }
            else
            {
                cadenceHoldTimerS = 0.0;
            }
        }

        /// <summary>Go, at the start of the tick that ends at <paramref name="tickMs"/>: that tick already moves the world.</summary>
        private void BeginRiding(long tickMs)
        {
            rideStartMs = tickMs - StepMs;
            started = true;
            SetState(RideState.Riding);
            events |= RideEvents.Started;
            noPowerS = 0.0;
            recorder.Start();
            OpenSample(rideStartMs);
            lapLineTimeS = 0.0;
            lapLineDistanceM = player.RouteDistanceM;
            lapIsFull = player.Route.HasLaps && player.LapIndex >= 0 && Math.Abs(player.PositionS - player.Route.LapStartS) < 1e-6;
            lapEnergyJ = 0.0;
            EnterSegmentsAtStart();
            if (mode == RideMode.WattLock)
            {
                trainer.SelectWattLock(wattLockTargetW);
            }

            workout?.Start();
        }

        private void UpdateAutoPause()
        {
            bool pedalling = !playerNoData && playerPowerW > PedallingPowerW;
            noPowerS = pedalling ? 0.0 : noPowerS + StepS;
            bool enabled = autoPauseEnabled && !(mode == RideMode.RampTest && intervalIndex >= 1);
            if (state == RideState.Riding && enabled && noPowerS >= autoPauseDelayS - TimeEpsilonS)
            {
                workout?.Pause();
                SetState(RideState.AutoPaused);
                events |= RideEvents.AutoPaused;
            }
            else if (state == RideState.AutoPaused && pedalling)
            {
                workout?.Resume();
                SetState(RideState.Riding);
                events |= RideEvents.Resumed;
            }
        }

        private void SetState(RideState next)
        {
            if (next != state)
            {
                state = next;
                events |= RideEvents.StateChanged;
            }
        }

        private void FinishRide(RideFinishReason reason, double timeS)
        {
            if (state == RideState.Finished)
            {
                return;
            }

            if (started)
            {
                FlushSample();
            }

            finishReason = reason;
            finishTimeS = started ? timeS : 0.0;
            SetState(RideState.Finished);
            events |= RideEvents.Finished;
            if (workout != null && (workout.State == WorkoutSessionState.Running || workout.State == WorkoutSessionState.Paused))
            {
                workout.Stop();
            }

            if (reason == RideFinishReason.RouteEnd && started)
            {
                OfferRouteBest(timeS);
            }

            if (mode == RideMode.Race)
            {
                BuildStandings();
            }

            QueueRelease();
        }
    }
}
