#nullable enable
using System;
using Unity.Cinemachine;
using UnityEngine;
using ZSim.Core.Demo;
using ZSim.Core.Physics;
using ZSim.Core.Ride;
using ZSim.Core.RideSummary;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;
using ZSim.Core.Session;
using ZSim.Core.Trainer;
using ZSim.Core.Workouts;
using ZSim.Unity.App;
using ZSim.Unity.Devices;
using ZSim.Unity.Split;
using ZSim.Unity.World;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// The demo ride on the core <see cref="RideEngine"/> in demo mode, wired like the core's HeadlessRide: a
    /// <see cref="SimulatedBike"/> ridden by a <see cref="VirtualRider"/> is the player's telemetry source
    /// (<see cref="PlayerTelemetryBuffer"/>), the engine steps 20 ms per FixedUpdate from the injected clock and
    /// integrates the avatar from measured power through the physics model, and the engine's trainer commands
    /// (route grade, Crr, wind) go back into the simulated bike. The world is generated from the route fixture.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class DemoRideController : MonoBehaviour, IDemoRideControls
    {
        [Header("Route and world")]
        [SerializeField] private TextAsset? routeJson;
        [SerializeField] private Transform? worldRoot;
        [SerializeField] private Material? roadMaterial;
        [SerializeField] private Material? markingMaterial;
        [SerializeField] private Material? groundMaterial;
        [SerializeField] private Material? seaMaterial;
        [SerializeField] private Vector2 seaDirection = new Vector2(0.62f, 0.79f);
        [SerializeField] private DemoVegetation? vegetation;
        [SerializeField] private DemoVillage? village;
        [SerializeField] private DemoHeroProps? heroProps;
        // The player's usual line, right of the centre as riders keep right (core RideSetup.DefaultPlayerLaneM).
        [SerializeField] private float lateralOffsetM = (float)RideSetup.DefaultPlayerLaneM;
        [SerializeField] private float startDistanceM;

        [Header("Rider")]
        [SerializeField] private Transform? riderRoot;
        [SerializeField] private DemoRiderAvatar? avatar;
        [SerializeField] private int seed = 20261016;
        [SerializeField] private float ftpW = 220f;
        [SerializeField] private float riderKg = 75f;

        [Header("Cameras (presets 1, 5, 7)")]
        [SerializeField] private CinemachineCamera? cameraRearHigh;
        [SerializeField] private CinemachineCamera? cameraDrone;
        [SerializeField] private CinemachineOrbitalFollow? droneOrbit;
        [SerializeField] private CinemachineCamera? cameraHandlebar;
        [SerializeField] private float droneOrbitDegPerS = 6f;

        private readonly ManualClock clock = new ManualClock();
        private IBikeDevice? bike;
        private PlayerTelemetryBuffer? telemetry;
        private RideEngine? engine;
        private RideControlInputs controls;
        private bool hasAltitude;
        private readonly RollingNormalizedPower normalizedPower = new RollingNormalizedPower();
        private double secondPowerSum;
        private int secondSteps;
        private float lapStartS;
        private Workout? workout;
        private DateTime startLocal;
        private bool saved;
        private bool closing;
        private float leanDeg;
        private readonly System.Collections.Generic.List<SplitRider> splitRiders = new System.Collections.Generic.List<SplitRider>(LocalRide.MaxSeats);
        private readonly bool[] gapNoData = new bool[LocalRide.MaxSeats];
        private readonly long[] gapLoggedTotalMs = new long[LocalRide.MaxSeats];
        private bool gapsLogged;
        private WorldContext? worldContext;
        private WorldLife? worldLife;

        /// <summary>True while a road-network world builds in steps behind the loading screen; the ride waits (point 9).</summary>
        private bool worldPending;

        /// <summary>False while the world still builds behind the loading screen (tests).</summary>
        public bool WorldReady => !worldPending;
        private BoostAura? playerAura;

        /// <summary>How long the rider's heading takes to turn round a fork after the route changed, s.</summary>
        private const float TurnEaseS = 0.9f;

        /// <summary>A track change that turns the heading less than this needs no ease (the turn-ins).</summary>
        private const float TurnEaseMinDeg = 5f;
        private Vector3 turnFrom;
        private float turnBlend = 1f;

        // A route's turn at a place cuts inside the corner a branch starts from, so taking the branch moves
        // the rider's line by up to 6 m. The drawn rider keeps where it was and glides onto the new line: the carry is the
        // difference, released over about CarryEaseS and never more than CarryMaxStepM in one frame.
        private const float CarryEaseS = 0.35f;
        private const float CarryMaxStepM = 0.8f;
        private const float CarryMaxM = 12f;
        private Vector3 carry;
        private Vector3 carryFrom;
        private bool carryPending;
        private float lastStepFixedTime = float.NaN;
        private StepPosition playerSteps;
        private readonly StepPosition[] splitSteps = new StepPosition[LocalRide.MaxSeats];
        private readonly bool[] boostRequested = new bool[LocalRide.MaxSeats];
        private System.Random? boostTiming;

        /// <summary>How close the leader must be before the finish arch of a distance race is raised, m.</summary>
        private const double FinishArchLeadM = 1500.0;

        /// <summary>
        /// The riders of a split-screen ride in pane order, the first being this controller's own rider; empty
        /// in a single-rider ride.
        /// </summary>
        public System.Collections.Generic.IReadOnlyList<SplitRider> SplitRiders => splitRiders;

        /// <summary>Boost gates standing in the world (0 in a ride without boosts).</summary>
        public int BoostGateCount => worldLife != null ? worldLife.GateCount : 0;

        /// <summary>True once the FINISH arch of a race was raised during the ride.</summary>
        public bool HasRaisedFinishArch => worldLife != null && worldLife.HasFinishArch;

        /// <summary>True in a split-screen ride: two to four riders, one pane each, nothing recorded.</summary>
        public bool IsSplit => splitRiders.Count > 1;

        /// <summary>The riders the generated world watches (spectators, animals): every split-screen rider once it is built.</summary>
        public int WorldViewerCount => worldContext != null ? worldContext.Viewers.Count : 0;

        /// <summary>The ride runs on the demo bike (its times never become personal bests).</summary>
        public bool IsDemoBike => bike != null && bike.IsSimulated;

        public RouteTrack? Track { get; private set; }

        /// <summary>How the world is dressed for this route (coast, mountain, city).</summary>
        public RouteWorldTheme Theme { get; private set; }

        public RideEngine? Engine => engine;

        /// <summary>Position along the route, m (wraps on a loop).</summary>
        public double DistanceM { get; private set; }

        public double TotalDistanceM { get; private set; }

        public double SpeedMps { get; private set; }

        public double GradePercent { get; private set; }

        public int PowerW { get; private set; }

        public int CadenceRpm { get; private set; }

        public int HeartRateBpm { get; private set; }

        /// <summary>Ring and sprocket as the bike reports them (1-based).</summary>
        public int RingIndex { get; private set; }

        public int SprocketIndex { get; private set; }

        public int GearIndex { get; private set; }

        public double GearRatio { get; private set; }

        public int Lap { get; private set; }

        public float ElapsedS { get; private set; }

        public RideState State => engine?.State ?? RideState.WaitingForRider;

        public int CameraPreset { get; private set; } = 1;

        /// <summary>True while the pause menu holds the ride: the engine is paused and its clock does not advance.</summary>
        public bool IsPaused => engine != null && engine.State == RideState.Paused;

        /// <summary>True once the ride has finished (the summary or the results are up): the engine moves nobody any more.</summary>
        public bool IsFinished => engine != null && engine.State == RideState.Finished;

        /// <summary>True while every rider on screen stands still, legs and wheels: paused or finished.</summary>
        public bool IsStill => IsPaused || IsFinished;

        /// <summary>Time.time of the last shift, for the HUD highlight.</summary>
        public float LastShiftAt { get; private set; } = -100f;

        public float FtpW => ftpW;

        public float RiderKg => riderKg;

        public double AltitudeM { get; private set; }

        /// <summary>Metres climbed so far (positive altitude changes).</summary>
        public double AscentM { get; private set; }

        /// <summary>Mechanical work so far, kJ.</summary>
        public double EnergyKj { get; private set; }

        public double AveragePowerW => ElapsedS > 0.5f ? EnergyKj * 1000.0 / ElapsedS : 0.0;

        /// <summary>Normalised power so far (30 s rolling mean, fourth-power mean, fourth root), fed one second at a time.</summary>
        public double NormalizedPowerW => normalizedPower.NormalizedPowerW;

        /// <summary>Intensity factor so far: normalised power over the rider's FTP.</summary>
        public double IntensityFactor => normalizedPower.IntensityFactor(ftpW);

        /// <summary>Seconds since the current lap began.</summary>
        public float LapElapsedS => ElapsedS - lapStartS;

        public int GearCount => bike?.GearCount ?? 0;

        public int ChainringCount => bike?.ChainringCount ?? 1;

        /// <summary>The bike reports its gear and takes shifts (see <see cref="IBikeDevice.HasGears"/>); no bike yet counts as true.</summary>
        public bool HasGears => bike?.HasGears ?? true;

        /// <summary>
        /// The bike holds a target power right now (a workout's ERG interval, or Watt Lock): the rider's gear does not
        /// change the effort, so the HUD hides the gear controls.
        /// </summary>
        public bool HoldsTargetPower => engine != null && (engine.Trainer.Mode == TrainerMode.Erg || engine.Trainer.Mode == TrainerMode.WattLock);

        /// <summary>
        /// A workout's ERG interval is running: the workout sets the power, so the road's slope and elevation mean
        /// nothing to the rider and the HUD hides them. A free-ride or SIM interval shows them.
        /// </summary>
        public bool InErgInterval => engine != null && engine.Trainer.Mode == TrainerMode.Erg;

        /// <summary>The workout this ride runs (RideSession.SelectedWorkout at load); null on a free ride.</summary>
        public Workout? ActiveWorkout => workout;

        /// <summary>Workout intensity in percent of the rider's FTP (100 = as written); the targets follow at once.</summary>
        public int WorkoutIntensityPercent { get; private set; } = 100;

        /// <summary>The ride's result once it has finished (workout complete, test ended) or been closed; null before.</summary>
        public RideResult? Result { get; private set; }

        /// <summary>The FIT file written for this ride; null before the end, or when nothing was kept (too short, no samples).</summary>
        public string? SavedPath { get; private set; }

        /// <summary>Raised once, on the main thread, when the ride has finished and its files are written.</summary>
        public event Action? Finished;

        /// <summary>Raised after a junction moved the rider onto another route (<see cref="Track"/> is the new one).</summary>
        public event Action? RouteChanged;

        /// <summary>The route the ride started on (the listed one); <see cref="Track"/> follows the rider's turns.</summary>
        public RouteTrack? StartTrack { get; private set; }

        /// <summary>
        /// Raised in the fixed update right after every engine step, so the scene can keep each rider's last two positions and
        /// draw it between them (<see cref="StepPosition"/>, <see cref="StepAlpha"/>).
        /// </summary>
        public event Action? Stepped;

        /// <summary>
        /// How far the frame being drawn lies between the last two engine steps, 0 to 1 (render interpolation): the engine moves
        /// every 20 ms, the picture every frame. 1 when no step ran in the last fixed update (paused, finished, not started).
        /// </summary>
        public float StepAlpha
        {
            get
            {
                if (lastStepFixedTime != Time.fixedTime || Time.fixedDeltaTime <= 0f)
                {
                    return 1f;
                }

                return Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
            }
        }

        /// <summary>
        /// A rider's place on its route after the last two engine steps: the picture
        /// is drawn between them, so riders glide instead of moving in 20 ms jumps. A change of route, a step backwards (a
        /// loop's line) or a jump of more than <see cref="SnapM"/> (a rider moved by the traffic window) starts afresh there.
        /// A mutable struct: keep it in a field and call its methods on the field.
        /// </summary>
        public struct StepPosition
        {
            /// <summary>Further than this in one 20 ms step (150 m/s) is a move, not riding, m.</summary>
            public const double SnapM = 3.0;

            private double previousS;
            private double currentS;
            private double previousLaneM;
            private double currentLaneM;

            /// <summary>The route of the last step; null before the first.</summary>
            public RouteTrack? Track { get; private set; }

            public void Push(RouteTrack track, double positionS, double laneM)
            {
                double moved = positionS - currentS;
                bool snap = !ReferenceEquals(track, Track) || moved < 0.0 || moved > SnapM;
                previousS = snap ? positionS : currentS;
                previousLaneM = snap ? laneM : currentLaneM;
                currentS = positionS;
                currentLaneM = laneM;
                Track = track;
            }

            /// <summary>Forgets the positions (the rider left the road); the next push starts afresh.</summary>
            public void Clear()
            {
                Track = null;
            }

            public double PositionS(float alpha)
            {
                return previousS + ((currentS - previousS) * alpha);
            }

            public double LaneM(float alpha)
            {
                return previousLaneM + ((currentLaneM - previousLaneM) * alpha);
            }
        }

        /// <summary>
        /// True when the rider may choose at junctions: free ride and Watt Lock. A route ride, a workout, a test
        /// and split screen follow their route.
        /// </summary>
        public bool TurnsAllowed => engine != null && !IsSplit && (engine.Mode == RideMode.FreeRide || engine.Mode == RideMode.WattLock);

        /// <summary>The track of a route id the ride knows (an NPC's route after it turned, or the ride's own).</summary>
        public RouteTrack? TrackFor(string routeId)
        {
            if (Track != null && Track.Id == routeId)
            {
                return Track;
            }

            return AppRoutes.Catalog.TryGetRoute(routeId, out RouteTrack? track) ? track : Track;
        }

        /// <summary>Changes the workout intensity by <paramref name="deltaPercent"/> (50–150 %), like the bias buttons of other simulators.</summary>
        public void AdjustWorkoutIntensity(int deltaPercent)
        {
            if (engine?.Workout == null)
            {
                return;
            }

            WorkoutIntensityPercent = Math.Clamp(WorkoutIntensityPercent + deltaPercent, 50, 150);
            engine.Workout.FtpW = ftpW * WorkoutIntensityPercent / 100.0;
            ZSimRuntime.Log.Info("Workout", "intensity " + WorkoutIntensityPercent + " %");
        }

        private void Awake()
        {
            if (routeJson == null)
            {
                throw new InvalidOperationException("DemoRideController: no route asset assigned");
            }

            Time.fixedDeltaTime = RideEngine.StepMs / 1000f;
            ftpW = Riders.FtpW;
            riderKg = (float)Riders.WeightKg;
            workout = RideSession.SelectedWorkout;
            startLocal = DateTime.Now;
            RouteDescriptor? chosen = RideSession.SelectedRoute;
            // Scripted captures: -zsimRoute <id> rides a catalog route, -zsimStartM <m> starts at that distance.
            string? routeArgument = ArgumentAfter("-zsimRoute");
            if (routeArgument != null && AppRoutes.Catalog.TryGetDescriptor(routeArgument, out RouteDescriptor? requested))
            {
                chosen = requested;
            }

            // Scripted captures and frame-rate runs: -zsimSplit <n> seats n demo riders.
            string? splitArgument = ArgumentAfter("-zsimSplit");
            if (splitArgument != null && int.TryParse(splitArgument, out int demoSeats) && demoSeats >= 2)
            {
                LocalRide.SeatDemoRiders(demoSeats);
            }

            bool split = LocalRide.IsActive;
            if (split)
            {
                // Split screen is a free ride: no workout, no recording.
                workout = null;

                // Scripted runs: -zsimRaceKm <km> or -zsimRaceMin <minutes> set the race, -zsimBoosts switches the gates on.
                var invariant = System.Globalization.CultureInfo.InvariantCulture;
                if (float.TryParse(ArgumentAfter("-zsimRaceKm"), System.Globalization.NumberStyles.Float, invariant, out float raceKm) && raceKm > 0f)
                {
                    LocalRide.Race = RaceGoal.Distance(raceKm * 1000.0);
                }
                else if (float.TryParse(ArgumentAfter("-zsimRaceMin"), System.Globalization.NumberStyles.Float, invariant, out float raceMin) && raceMin > 0f)
                {
                    LocalRide.Race = RaceGoal.Time(raceMin * 60.0);
                }

                if (Array.IndexOf(ZSim.Unity.App.AppFlow.Args, "-zsimBoosts") >= 0)
                {
                    LocalRide.Boosts = true;
                }

                // -zsimAutoBoost: every rider as on a bike without a boost button (boosts start at the gate).
                if (Array.IndexOf(ZSim.Unity.App.AppFlow.Args, "-zsimAutoBoost") >= 0)
                {
                    for (int i = 0; i < LocalRide.Seats.Count; i++)
                    {
                        LocalRide.Seats[i].AutoBoost = true;
                    }
                }
            }

            // Frame-rate runs: -zsimNpcs <n> traffic riders, -zsimNpcWindow <m> keeps
            // them within that distance of the rider (a crowd in view), -zsimRace <n> a race against a field of n (20-60).
            // Single-rider rides outside workouts only.
            int raceField = 0;
            int trafficRiders = -1;
            float trafficWindowM = 500f;
            if (!split && workout == null)
            {
                raceField = ScriptedRaceField > 0 ? Math.Clamp(ScriptedRaceField, ZSim.Core.Npc.RaceFieldGenerator.MinRiders, ZSim.Core.Npc.RaceFieldGenerator.MaxRiders) : 0;
                if (int.TryParse(ArgumentAfter("-zsimNpcs"), out int npcs))
                {
                    trafficRiders = Math.Clamp(npcs, 0, 200);
                }

                if (float.TryParse(ArgumentAfter("-zsimNpcWindow"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float window))
                {
                    trafficWindowM = Math.Max(50f, window);
                }

                if (int.TryParse(ArgumentAfter("-zsimRace"), out int field))
                {
                    raceField = Math.Clamp(field, ZSim.Core.Npc.RaceFieldGenerator.MinRiders, ZSim.Core.Npc.RaceFieldGenerator.MaxRiders);
                }
            }

            string? startArgument = ArgumentAfter("-zsimStartM");
            if (startArgument != null && float.TryParse(startArgument, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float startM))
            {
                startDistanceM = startM;
            }

            RouteTrack? chosenTrack = chosen != null ? AppRoutes.Load(chosen) : null;
            if (chosen != null && chosenTrack == null)
            {
                ZSimRuntime.Log.Warning("Demo", "route " + chosen.Id + " is not in the catalog; riding the demo Coast Loop");
            }

            Track = chosenTrack ?? RouteJson.Parse(routeJson.text);
            StartTrack = Track;
            Theme = chosenTrack != null ? chosen!.WorldTheme : RouteWorldTheme.Coast;
            startDistanceM = StartOnRoute(Track, startDistanceM);
            DressRiders();
            // Behind the loading screen a road-network world builds in steps, a frame between them, so the screen moves (the
            // split screen too); scripted runs build it at once as before.
            ZSim.Unity.App.LoadingScreen? loading = ZSim.Unity.App.LoadingScreen.Current;
            if (loading != null && NetworkWorld.IsNetworkRoute(Track))
            {
                loading.Claim();
                worldPending = true;
            }
            else
            {
                BuildWorld(Track);
            }

            // The bike comes from the device layer: the real bike when one is ready, else the demo bike (the core
            // SimulatedBike with a steady virtual rider and manual gears, so the HUD shows the shifts the buttons make).
            DeviceManager devices = DeviceManager.Instance;
            devices.StopScans();
            if (split)
            {
                bike = LocalRide.Seats[0].Bike;
            }
            else
            {
                if (devices.ActiveBike == null)
                {
                    devices.UseDemoBike();
                }

                bike = devices.ActiveBike!;
                devices.RideOwnsDemoBike = bike.IsSimulated;
            }

            telemetry = new PlayerTelemetryBuffer(bike.NotificationPeriodS);

            var setup = new RideSetup
            {
                Mode = raceField > 0 ? RideMode.Race : workout != null || split ? ModeFor(workout) : ModeFor(RideSession.Style),
                Laps = raceField == 0 && !split && workout == null && (RideSession.Style == RideStyle.Route || RideSession.Style == RideStyle.Race || RideSession.Style == RideStyle.TimeTrial) && Track.TryGetLapSpan(out _, out _) ? Math.Clamp(RideSession.Laps, 1, RideSession.MaxLaps) : 1,
                WattLockTargetW = RideSession.WattLockOrDefaultW,
                // The rider's bests to beat; a demo-bike ride compares with them but never changes them (the engine's rule).
                PersonalBests = split ? null : PersonalBests.StoreFor(Riders.Active.Id),
                RiderId = split ? null : Riders.Active.Id,
                Zones = split ? null : Riders.Zones,
                Workout = workout,
                StartTimeUtc = new DateTime(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc),
                Route = Track,
                // Every junction resolves through the catalog: W1's routes and single roads.
                Routes = AppRoutes.Catalog,
                StartDistanceM = startDistanceM,
                FtpW = ftpW,
                // The active profile's weight and height on the garage's active preset (the TT bike's no-draft rule and the tyres'
                // Crr follow from core); Home's DEMO ride keeps the reference bike; split seats set their own below.
                Rider = Garages.PlayerSetup(RideSession.DemoRide),
                PlayerLaneM = lateralOffsetM,
                // The engine's power and cadence hold must match the bike's real notification period: a ZBike sends
                // at 1 Hz (5 Hz only in race mode, firmware 1.41+); a fixed 0.2 s dropped the power to 0 half of every second.
                Bike = new RideBikeSetup { Generation = bike.Generation, IsDemo = bike.IsSimulated, TelemetryPeriodS = bike.NotificationPeriodS },
                Seed = (ulong)seed,
                // A race starts from the pen with 3-2-1; every other ride rolls as soon as the rider pedals.
                CountdownS = !split && workout == null && raceField == 0 && RideSession.Style == RideStyle.Race ? 3.0 : 0.0,
                CadenceStartHoldS = 0.5,
                // A workout pauses its clock 5 s after the rider stops pedalling; a free ride keeps rolling.
                AutoPause = workout != null,
                // The draft reaches the bike as a tail wind.
                DraftFeel = true,
                Npc = new RideNpcOptions
                {
                    CompanionCount = RideSession.PacerCompanions,
                    PacerTargetWkg = RideSession.PacerWkg,
                    RubberBand = RideSession.RubberBand,
                    RubberBandMaxGapM = RideSession.RubberBandGapM,
                    RaceCategory = RideSession.RaceCategory,
                    DraftEnabled = !(RideSession.Style == RideStyle.Race && RideSession.RaceOfTruth),
                    TrafficCount = trafficRiders >= 0 ? trafficRiders : TrafficFor(Track),
                    TrafficWindowM = trafficWindowM,
                    RaceFieldSize = raceField > 0 ? raceField : ZSim.Core.Npc.RaceFieldGenerator.MinRiders,
                },
            };
            // A time trial or route ride against the ghost of the rider's best, when the rider has one.
            if (!split && workout == null && raceField == 0 && RideSession.AgainstBest
                && (RideSession.Style == RideStyle.TimeTrial || RideSession.Style == RideStyle.Route))
            {
                setup.Ghost = Ghosts.Load(Riders.Active.Id, Track.Id, setup.Laps)?.Trace;
            }

            if (!split && workout == null && raceField == 0 && RideSession.Style == RideStyle.Race)
            {
                setup.Npc.RaceFieldSize = Math.Clamp(RideSession.RaceField, RideSession.MinRaceField, RideSession.MaxRaceField);
                if (RideSession.RaceBoosts)
                {
                    // A bike without the boost button starts each boost at the gate; with it, the button (or F1) does.
                    setup.Boosts = new BoostConfig();
                    setup.AutoBoost = !bike.HasBoostButton;
                }
            }

            // The test tools: boosts in every ride the engine allows them in, gates included.
            if (!split && TestTools.On && setup.Boosts == null
                && (setup.Mode == RideMode.FreeRide || setup.Mode == RideMode.Route || setup.Mode == RideMode.Race))
            {
                setup.Boosts = new BoostConfig();
                setup.AutoBoost = !bike.HasBoostButton;
            }

            if (split)
            {
                SeatSplitRiders(setup);
                setup.RaceGoal = LocalRide.Race;
                setup.Boosts = LocalRide.Boosts ? new BoostConfig() : null;
                boostTiming = new System.Random(seed + 4201);
            }

            if (!split)
            {
                // The bike's road model rides at the player's weight on the active bike; split seats set theirs.
                bike.SetMasses(setup.Rider.RiderMassKg, setup.Rider.BikeMassKg);
            }

            engine = new RideEngine(setup, clock, telemetry, telemetry);
            if (engine.BoostsEnabled)
            {
                // With the world still to build, BuildWorldInSteps lays the gates when it is done.
                worldLife?.BuildGates(engine.BoostGates);
                if (!split && riderRoot != null)
                {
                    playerAura = BoostAura.Attach(riderRoot);
                }
            }

            DistanceM = Math.Clamp(startDistanceM, Track.FirstS, Track.LastS);
            PlaceRider();
            SetCameraPreset(1);
            if (split)
            {
                PlaceSplitRiders();
                gameObject.AddComponent<SplitHud>();
            }
            if (split)
            {
                ZSimRuntime.Log.Info("Split", "race " + engine.RaceGoal + ", boosts " + (engine.BoostsEnabled ? "on, " + engine.BoostGates.Count + " gates" : "off"));
            }

            ZSimRuntime.Log.Info("Demo", "demo ride on " + Track.Name + " (" + Track.LengthM.ToString("F0") + " m, " + Track.SampleCount
                + " samples): RideEngine " + engine.Mode + (engine.Mode == RideMode.Route ? " x" + RideSession.Laps : engine.Mode == RideMode.WattLock ? " at " + RideSession.WattLockOrDefaultW + " W" : string.Empty) + " on " + bike.DisplayName + ", "
                + engine.Npcs.Count + " NPC riders, telemetry every " + bike.NotificationPeriodS.ToString("0.0#") + " s"
                + (workout != null ? ", workout " + workout.Id + " at FTP " + ftpW.ToString("0") + " W" : string.Empty));
            if (!split)
            {
                gameObject.AddComponent<MinimapPanel>();
            }

            if (workout != null)
            {
                gameObject.AddComponent<WorkoutHud>();
            }
            else if (!split)
            {
                gameObject.AddComponent<RideBanners>();
                gameObject.AddComponent<NearbyPanel>();
                if (engine.Mode == RideMode.Race)
                {
                    gameObject.AddComponent<RaceHud>();
                }

                if (engine.TakesSplits)
                {
                    gameObject.AddComponent<TimeTrialHud>();
                }

                if (engine.HasGhost)
                {
                    gameObject.AddComponent<GhostRider>();
                }
                if (TurnsAllowed)
                {
                    gameObject.AddComponent<JunctionPrompt>();
                }
            }
        }

        /// <summary>
        /// The riders of a split-screen ride: seat 0 is this controller's rider on the scene's avatar, every further
        /// seat is a guest of the engine with its own bike, telemetry buffer and a copy of the avatar in the seat's
        /// colour. Lanes sit 0.7 m apart (inside each other's draft cone) around the ride's usual line.
        /// </summary>
        private void SeatSplitRiders(RideSetup setup)
        {
            System.Collections.Generic.IReadOnlyList<LocalSeat> seats = LocalRide.Seats;
            const float laneSpacingM = 0.7f;
            float firstLane = lateralOffsetM - laneSpacingM * (seats.Count - 1) * 0.5f;
            for (int i = 0; i < seats.Count; i++)
            {
                LocalSeat seat = seats[i];
                float lane = Mathf.Clamp(firstLane + laneSpacingM * i, -(float)RouteTrack.MaxLateralOffsetM, (float)RouteTrack.MaxLateralOffsetM);
                Transform root = riderRoot!;
                DemoRiderAvatar? riderAvatar = avatar;
                PlayerTelemetryBuffer buffer = telemetry!;
                // The rider's weight from the lobby drives the avatar's physics and, with an 8 kg bike, the bike's road model
                // (Set Masses; a firmware without it keeps its own 75 + 10 kg).
                var riderSetup = new RiderSetup(seat.WeightKg, RiderSetup.Reference.HeightM, RiderSetup.Reference.BikeMassKg);
                seat.Bike.SetMasses(riderSetup.RiderMassKg, riderSetup.BikeMassKg);
                while (seat.Bike.TryReadBoostButton())
                {
                    // Presses made in the lobby do not count in the ride.
                }

                if (i == 0)
                {
                    setup.PlayerLaneM = lane;
                    setup.Rider = riderSetup;
                    setup.AutoBoost = seat.AutoBoost;
                }
                else
                {
                    GameObject copy = Instantiate(riderRoot!.gameObject, riderRoot.parent);
                    copy.name = "Rider " + seat.Name;
                    root = copy.transform;
                    riderAvatar = copy.GetComponentInChildren<DemoRiderAvatar>();
                    buffer = new PlayerTelemetryBuffer(seat.Bike.NotificationPeriodS);
                    setup.Guests.Add(new RideGuestSetup
                    {
                        Id = "local-" + (i + 1),
                        Name = seat.Name,
                        Rider = riderSetup,
                        LaneM = lane,
                        AutoBoost = seat.AutoBoost,
                        Bike = new RideBikeSetup { Generation = seat.Bike.Generation, IsDemo = seat.Bike.IsSimulated, TelemetryPeriodS = seat.Bike.NotificationPeriodS },
                        Telemetry = buffer,
                    });
                }

                RiderDresser.Recolour(root, i == 0 ? (Color?)null : seat.Colour, seat.Name);
                splitRiders.Add(new SplitRider(seat, root, riderAvatar, buffer));
                if (i > 0)
                {
                    worldContext?.AddViewer(root);
                }
            }

            if (LocalRide.Boosts)
            {
                // After the copies are made, so that no copy inherits the first rider's aura.
                for (int i = 0; i < splitRiders.Count; i++)
                {
                    splitRiders[i].Aura = BoostAura.Attach(splitRiders[i].Root);
                }
            }

            var weights = new System.Text.StringBuilder();
            for (int i = 0; i < seats.Count; i++)
            {
                weights.Append(i > 0 ? ", " : string.Empty).Append(seats[i].Name).Append(' ').Append(seats[i].WeightKg.ToString("0", System.Globalization.CultureInfo.InvariantCulture)).Append(" kg")
                    .Append(seats[i].Bike.HasBoostButton ? " (boost button)" : seats[i].AutoBoost ? " (boosts by themselves)" : string.Empty);
            }

            ZSimRuntime.Log.Info("Split", "split-screen ride: " + seats.Count + " riders: " + weights);
        }

        private void Start()
        {
            if (worldPending && Track != null)
            {
                StartCoroutine(BuildWorldInSteps(Track));
            }

            if (!IsSplit || Camera.main == null)
            {
                return;
            }

            var roots = new System.Collections.Generic.List<Transform>(splitRiders.Count);
            foreach (SplitRider rider in splitRiders)
            {
                roots.Add(rider.Root);
            }

            SplitScreenRig.Build(Camera.main, roots);
            // The scene-load pass saw only the main camera; the pane cameras get the tier's culling (and the split trims)
            // now that they exist.
            RideCulling.ApplyAll(QualityTierController.Applied ?? QualityTierController.EffectiveTier());
            DemoHud? hud = FindFirstObjectByType<DemoHud>();
            if (hud != null)
            {
                hud.SetSplitMode();
            }
        }

        private static string? ArgumentAfter(string flag)
        {
            string[] args = ZSim.Unity.App.AppFlow.Args;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }

        /// <summary>Shaped bodies for the player's rider and the template the NPC riders are cloned from (RiderDresser).</summary>
        private void DressRiders()
        {
            try
            {
                if (riderRoot != null)
                {
                    // The active preset's helmet, kit, head, build and bike on the profile's sex and height; the DEMO ride keeps
                    // the reference rider.
                    ZSim.Core.Garage.AvatarConfig preset = RideSession.DemoRide ? ZSim.Core.Garage.AvatarConfig.Reference() : Garages.Active.Active;
                    ZSim.Core.Garage.BodyMeasures body = RideSession.DemoRide
                        ? ZSim.Core.Garage.BodyMeasures.Reference
                        : ZSim.Core.Garage.BodyMeasures.For(Riders.Active, preset);
                    ZSim.Core.Garage.KitLook kit = ZSim.Core.Garage.KitLook.For(preset, ZSim.Core.Garage.ItemCatalog.BuiltIn);
                    ZSim.Core.Garage.HeadLook head = ZSim.Core.Garage.HeadLook.For(preset, body.Sex, ZSim.Core.Garage.ItemCatalog.BuiltIn);
                    ZSim.Core.Garage.BikeLook bike = ZSim.Core.Garage.BikeLook.For(preset, ZSim.Core.Garage.ItemCatalog.BuiltIn, body.HeightM);
                    RiderDresser.Dress(riderRoot, "ZYCLE", preset.Helmet, body, kit, head, bike);
                }

                foreach (GameObject sceneRoot in gameObject.scene.GetRootGameObjects())
                {
                    if (sceneRoot.name == "NpcTemplate")
                    {
                        RiderDresser.Dress(sceneRoot.transform, null);
                    }
                }
            }
            catch (Exception e)
            {
                ZSimRuntime.Log.Error("World", "riders keep their primitive bodies", e);
            }
        }

        /// <summary>
        /// A race against a field of this many NPCs (20-60) instead of the chosen mode, for play-mode tests and the
        /// <c>-zsimRace</c> flag; 0 rides the chosen mode. Single-rider rides outside workouts only.
        /// </summary>
        public static int ScriptedRaceField { get; set; }

        /// <summary>
        /// Traffic riders streaming around the rider (10 to 40): half the quality tier's visible crowd within
        /// those bounds (Ultra 30, High 20, Medium and Low 10), and on a loop no more than 8 per km of lap; halved again in a
        /// split-screen ride of 3 or 4 panes on Low.
        /// </summary>
        public static int TrafficFor(RouteTrack track)
        {
            int count = Math.Clamp(DemoNpcRiders.TierCrowd() / 2, 10, 40);
            if (track.TryGetLapSpan(out double lapStart, out double lapEnd))
            {
                count = Math.Min(count, Math.Max(10, (int)Math.Round((lapEnd - lapStart) / 1000.0 * 8.0)));
            }

            return RideCulling.Trim(DemoNpcRiders.LevelTier()).Crowd(count);
        }

        private static RideMode ModeFor(RideStyle style)
        {
            switch (style)
            {
                case RideStyle.Route: return RideMode.Route;
                case RideStyle.WattLock: return RideMode.WattLock;
                case RideStyle.PacePartner: return RideMode.PacePartner;
                case RideStyle.Race: return RideMode.Race;
                case RideStyle.TimeTrial: return RideMode.TimeTrial;
                default: return RideMode.FreeRide;
            }
        }

        private static RideMode ModeFor(Workout? chosen)
        {
            if (chosen == null)
            {
                return RideMode.FreeRide;
            }

            switch (chosen.TestProtocol)
            {
                case FtpTestKind.TwentyMinute: return RideMode.FtpTest;
                case FtpTestKind.Ramp: return RideMode.RampTest;
                default: return RideMode.Workout;
            }
        }

        /// <summary>
        /// Ends the ride once: builds the engine's result, writes the FIT file and summary.json (RideFiles), releases the
        /// bike's brake (the firmware keeps the last target after the ride) and raises <see cref="Finished"/>.
        /// Called when the engine finishes (workout complete, test ended) and when the scene closes (exit to menu, quit).
        /// </summary>
        public void FinishAndSave()
        {
            if (saved || engine == null)
            {
                return;
            }

            saved = true;
            bool test = engine.IsTestRide;
            // A benchmark run (-zsimBench) is no ride of the rider's: nothing goes to History, the week or the bests.
            bool bench = Array.IndexOf(ZSim.Unity.App.AppFlow.Args, "-zsimBench") >= 0;
            if (!test && !bench)
            {
                SaveBests();
            }

            try
            {
                Result = engine.BuildResult();
                if (test)
                {
                    // A ride where a test tool was used is shown but never kept: no history, FIT, bests or ghost.
                    ZSimRuntime.Log.Info("Rides", "test ride: not saved");
                }
                else if (bench)
                {
                    ZSimRuntime.Log.Info("Rides", "benchmark run: not saved");
                }
                else if (!IsSplit)
                {
                    string what = workout?.Name ?? (Track?.Name ?? "free ride");
                    SavedPath = RideFiles.Save(Result, what, startLocal);
                    SaveGhost();
                }
            }
            catch (Exception e)
            {
                ZSimRuntime.Log.Error("Rides", "could not finish the ride", e);
            }

            if (bike != null && !bike.IsSimulated)
            {
                bike.SetResistanceLevel(0);
            }

            for (int i = 1; i < splitRiders.Count; i++)
            {
                if (!splitRiders[i].Bike.IsSimulated)
                {
                    splitRiders[i].Bike.SetResistanceLevel(0);
                }
            }

            if (!closing)
            {
                Finished?.Invoke();
            }
        }

        /// <summary>
        /// A new route best (never on the demo bike) keeps its ride as the route's ghost for the rider: the next
        /// time trial or route ride over the same laps races it.
        /// </summary>
        private void SaveGhost()
        {
            if (Result == null || !Result.RoutePersonalBest || !(Result.RouteTimeS is double time) || Result.Recording == null || engine == null)
            {
                return;
            }

            try
            {
                Ghosts.Save(Riders.Active.Id, GhostFile.FromRecording(engine.CurrentRoute.Id, engine.Laps, time, Result.Recording));
            }
            catch (ArgumentException e)
            {
                ZSimRuntime.Log.Warning("Ghosts", "the ride gave no ghost: " + e.Message);
            }
        }

        /// <summary>Hands the ride's personal bests back to the rider's file (not on the demo bike, not in split screen).</summary>
        public void SaveBests()
        {
            if (engine != null && bike != null && !bike.IsSimulated && !IsSplit)
            {
                PersonalBests.Save(Riders.Active.Id, engine.PersonalBests);
            }
        }

        /// <summary>Edits the Watt Lock target by <paramref name="deltaW"/> (kept for the next ride too).</summary>
        public void AdjustWattLock(int deltaW)
        {
            if (engine == null || engine.Trainer.Mode != TrainerMode.WattLock)
            {
                return;
            }

            int target = Math.Clamp(engine.Trainer.ErgTargetW + deltaW, 50, 1000);
            engine.Trainer.SetErgTarget(target);
            RideSession.WattLockTargetW = target;
        }

        private void FixedUpdate()
        {
            if (Track == null || bike == null || telemetry == null || engine == null || worldPending)
            {
                return;
            }

            if (IsPaused)
            {
                return;
            }

            // One engine step per fixed step: the bike simulates, its notifications reach the engine, the engine
            // ticks, its commands reach the bike (HeadlessRide.Step).
            clock.Advance(RideEngine.StepMs);
            bike.Advance(RideEngine.StepMs);
            // Samples keep their arrival time and the bike's period; a real bike that is not Ready reads no data at once.
            telemetry.LinkDown = !bike.IsSimulated && !bike.IsReady;
            while (bike.TryReadTelemetry(out BikeSample sample))
            {
                telemetry.PushBike(clock.NowMs - sample.AgeMs, sample.PowerW, sample.CadenceRpm, sample.GearIndex, sample.GearRatio, sample.PeriodS);
                RingIndex = sample.RingIndex;
                SprocketIndex = sample.SprocketIndex;
            }

            while (bike.TryReadHeartRate(out int bpm))
            {
                telemetry.PushHeartRate(clock.NowMs, bpm);
            }

            // The other bikes of a split-screen ride, the same way.
            for (int i = 1; i < splitRiders.Count; i++)
            {
                SplitRider rider = splitRiders[i];
                rider.Bike.Advance(RideEngine.StepMs);
                rider.Telemetry.LinkDown = !rider.Bike.IsSimulated && !rider.Bike.IsReady;
                while (rider.Bike.TryReadTelemetry(out BikeSample sample))
                {
                    rider.Telemetry.PushBike(clock.NowMs - sample.AgeMs, sample.PowerW, sample.CadenceRpm, sample.GearIndex, sample.GearRatio, sample.PeriodS);
                }
            }

            if (IsSplit && engine.BoostsEnabled)
            {
                UseBoosts();
            }
            else if (engine.BoostsEnabled)
            {
                UseOwnBoost();
            }

            engine.Step(in controls);
            WatchTelemetryGaps();
            if (engine.State == RideState.Finished && !saved)
            {
                UpdateSplitRiders();
                FinishAndSave();
                return;
            }

            while (engine.TryDequeueTrainerCommand(out TrainerCommand command))
            {
                Apply(bike, command);
            }

            for (int i = 1; i < splitRiders.Count; i++)
            {
                while (engine.TryDequeueTrainerCommand(i, out TrainerCommand command))
                {
                    Apply(splitRiders[i].Bike, command);
                }
            }

            if (!ReferenceEquals(engine.CurrentRoute, Track))
            {
                // A junction moved the rider onto another route of the same world: nothing is rebuilt, the rider is now
                // placed on the new track (both tracks share the road at the fork), and the heading eases round the turn.
                // A world fork hands over through a turn-in on the same line and heading, so the ease
                // only runs where the heading really jumps (authored routes still switch at a corner).
                turnFrom = riderRoot != null ? Flat(riderRoot.forward) : Vector3.zero;
                Vector3 ahead = Flat(RouteSmoothing.PoseAt(engine.CurrentRoute, engine.Player.PositionS, lateralOffsetM).Forward);
                turnBlend = turnFrom.sqrMagnitude > 0.5f && Vector3.Angle(turnFrom, ahead) > TurnEaseMinDeg ? 0f : 1f;
                carryPending = riderRoot != null;
                carryFrom = riderRoot != null ? riderRoot.position : Vector3.zero;
                Track = engine.CurrentRoute;
                ZSimRuntime.Log.Info("Demo", "now on " + Track.Name + " (" + Track.Id + ")");
                RouteChanged?.Invoke();
            }

            RidePlayerState player = engine.Player;
            DistanceM = player.PositionS;
            TotalDistanceM = player.DistanceM;
            SpeedMps = player.SpeedMps;
            GradePercent = player.GradePercent;
            PowerW = (int)Math.Round(player.PowerW);
            CadenceRpm = (int)Math.Round(player.CadenceRpm);
            HeartRateBpm = player.HeartRateBpm;
            GearIndex = player.GearIndex;
            GearRatio = player.GearRatio;
            ElapsedS = (float)engine.ElapsedS;
            if (player.LapIndex != Lap)
            {
                Lap = player.LapIndex;
                lapStartS = ElapsedS;
            }

            if (hasAltitude && player.AltitudeM > AltitudeM)
            {
                AscentM += player.AltitudeM - AltitudeM;
            }

            AltitudeM = player.AltitudeM;
            hasAltitude = true;
            EnergyKj += player.PowerW * RideEngine.StepMs / 1_000_000.0;
            secondPowerSum += player.PowerW;
            secondSteps++;
            if (secondSteps * RideEngine.StepMs >= 1000)
            {
                normalizedPower.Add((int)Math.Round(secondPowerSum / secondSteps));
                secondPowerSum = 0;
                secondSteps = 0;
            }

            // The riders are placed every frame in Update, between this step and the one before.
            playerSteps.Push(Track, DistanceM, lateralOffsetM);
            lastStepFixedTime = Time.fixedTime;
            if (IsSplit)
            {
                UpdateSplitRiders();
                for (int i = 0; i < splitRiders.Count; i++)
                {
                    RidePlayerState state = splitRiders[i].State;
                    splitSteps[i].Push(Track, state.PositionS, state.LaneM);
                }
            }
            else if (engine.Mode == RideMode.Race)
            {
                UpdateFinishArch();
                playerAura?.Show(BoostIcons.Primary(engine.HumanBoost(0)));
            }

            Stepped?.Invoke();
        }

        /// <summary>A single rider's boost in a race: the bike's boost button or F1 (a bike without the button is automatic).</summary>
        private void UseOwnBoost()
        {
            bool pressed = boostRequested[0];
            boostRequested[0] = false;
            while (bike.TryReadBoostButton())
            {
                pressed = true;
            }

            if (pressed)
            {
                engine!.ActivateBoost(0);
            }
        }

#if ZSIM_TEST_TOOLS
        /// <summary>
        /// The test tools' jump: the engine moves the player (and a pace group) to <paramref name="positionS"/>
        /// on its road, and the rider, the climb counter and the cameras follow at once, paused or not. False when the
        /// engine refused (before the start, after the finish, split screen).
        /// </summary>
        public bool JumpTo(double positionS)
        {
            if (engine == null || Track == null || IsSplit || !engine.MovePlayer(positionS))
            {
                return false;
            }

            RouteTrack track = Track;
            RidePlayerState player = engine.Player;
            DistanceM = player.PositionS;
            GradePercent = player.GradePercent;
            SpeedMps = player.SpeedMps;
            AltitudeM = player.AltitudeM;
            hasAltitude = false;
            playerSteps.Push(track, DistanceM, lateralOffsetM);
            playerSteps.Push(track, DistanceM, lateralOffsetM);
            carry = Vector3.zero;
            carryPending = false;
            FindFirstObjectByType<RiderCameraProxy>()?.Snap();
            foreach (CinemachineCamera? camera in new[] { cameraRearHigh, cameraDrone, cameraHandlebar })
            {
                if (camera != null)
                {
                    camera.PreviousStateIsValid = false;
                }
            }

            ZSimRuntime.Log.Info("Test", "jumped to " + positionS.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " m on " + track.Id);
            return true;
        }

        /// <summary>The test tools' boost on demand: <paramref name="kind"/> goes in the rider's slot, and the ride becomes a test ride.</summary>
        public bool GiveBoost(BoostKind kind)
        {
            if (engine == null || IsSplit || !engine.BoostsEnabled || !engine.GrantBoost(0, kind))
            {
                return false;
            }

            engine.MarkTestRide();
            ZSimRuntime.Log.Info("Test", "boost given: " + kind);
            return true;
        }
#endif

        /// <summary>
        /// Asks for the boost of seat <paramref name="seat"/> (0-based) to be used at the next step: the keyboard's
        /// F1 to F4 and scripted rides. A bike with a boost button does not need it.
        /// </summary>
        public void RequestBoost(int seat)
        {
            if (seat >= 0 && seat < boostRequested.Length)
            {
                boostRequested[seat] = true;
            }
        }

        /// <summary>
        /// Before each engine step: every rider's boost button (the bike's, or the keyboard's request) uses the boost
        /// it holds; a demo rider uses its own a few seconds after picking it up. A seat with
        /// <see cref="LocalSeat.AutoBoost"/> holds nothing: the engine starts its boosts at the gate.
        /// </summary>
        private void UseBoosts()
        {
            if (engine == null)
            {
                return;
            }

            for (int i = 0; i < splitRiders.Count; i++)
            {
                SplitRider rider = splitRiders[i];
                bool pressed = boostRequested[i];
                boostRequested[i] = false;
                while (rider.Bike.TryReadBoostButton())
                {
                    pressed = true;
                }

                BoostKind held = engine.HumanBoost(i).Held;
                if (held == BoostKind.None)
                {
                    rider.AutoUseAtS = -1.0;
                }
                else if (rider.Bike.IsSimulated && !rider.Seat.AutoBoost)
                {
                    if (rider.AutoUseAtS < 0.0)
                    {
                        rider.AutoUseAtS = engine.ElapsedS + 2.0 + (4.0 * (boostTiming?.NextDouble() ?? 0.5));
                    }
                    else if (engine.ElapsedS >= rider.AutoUseAtS)
                    {
                        // Tried again every second while it is refused (a Ballast waiting for its descent).
                        rider.AutoUseAtS = engine.ElapsedS + 1.0;
                        if (engine.ActivateBoost(i) == BoostUse.Used)
                        {
                            rider.AutoUseAtS = -1.0;
                        }
                    }
                }

                if (pressed && engine.ActivateBoost(i) == BoostUse.Refused && held != BoostKind.None)
                {
                    rider.RefusedUntil = Time.unscaledTime + 2f;
                }
            }
        }

        /// <summary>
        /// The FINISH arch of a race with a goal: raised when the line is known and the leader is near (a distance
        /// race), or as soon as the time of a time race is up. A point-to-point road has its own arch at its end.
        /// </summary>
        private void UpdateFinishArch()
        {
            if (engine == null || worldLife == null || worldLife.HasFinishArch || (engine.RaceGoal.Kind == RaceGoalKind.None && engine.Mode != RideMode.Race) || Track == null)
            {
                return;
            }

            double nearest = double.MaxValue;
            for (int i = 0; i < Math.Max(1, splitRiders.Count); i++)
            {
                double left = engine.HumanDistanceToFinishM(i);
                if (!double.IsNaN(left) && !engine.HumanFinished(i))
                {
                    nearest = Math.Min(nearest, left);
                }
            }

            if (nearest > FinishArchLeadM || !engine.TryGetFinishLine(0, out RouteTrack route, out double lineS) || !ReferenceEquals(route, Track))
            {
                return;
            }

            if (!Track.IsClosedLoop && lineS > Track.LastS - 40.0)
            {
                // The road ends here: its own FINISH arch already stands.
                return;
            }

            worldLife.RaiseFinishArch(lineS);
        }

        /// <summary>Each split-screen rider's state, place and gap from the engine, for the avatars and the pane HUDs.</summary>
        private void UpdateSplitRiders()
        {
            if (engine == null)
            {
                return;
            }

            UpdateFinishArch();

            for (int i = 0; i < splitRiders.Count; i++)
            {
                SplitRider rider = splitRiders[i];
                rider.State = engine.HumanState(i);
                rider.Rank = engine.HumanRank(i);
                rider.GapToLeaderM = engine.HumanGapToLeaderM(i);
                rider.HasFinished = engine.HumanFinished(i);
                rider.FinishTimeS = engine.HumanFinishTimeS(i);
                rider.Boost = engine.HumanBoost(i);
                rider.ToFinishM = engine.HumanDistanceToFinishM(i);
                rider.Aura?.Show(BoostIcons.Primary(rider.Boost));
            }
        }

        private void PlaceSplitRiders()
        {
            if (Track == null || engine == null)
            {
                return;
            }

            float alpha = StepAlpha;
            for (int i = 0; i < splitRiders.Count; i++)
            {
                SplitRider rider = splitRiders[i];
                RidePlayerState state = engine.HumanState(i);
                if (splitSteps[i].Track == null)
                {
                    splitSteps[i].Push(Track, state.PositionS, state.LaneM);
                }

                double s = splitSteps[i].PositionS(alpha);
                double lane = splitSteps[i].LaneM(alpha);
                float speed = IsStill ? 0f : (float)state.SpeedMps;
                SmoothPose pose = RouteSmoothing.PoseAt(Track, s, lane);
                float pitchDeg = -Mathf.Atan(pose.GradePercent / 100f) * Mathf.Rad2Deg;
                rider.LeanDeg = LeanTowards(rider.LeanDeg, Track, s, lane, speed, Time.deltaTime);
                rider.Root.SetPositionAndRotation(pose.Position, Quaternion.LookRotation(pose.Forward) * Quaternion.Euler(pitchDeg, 0f, -rider.LeanDeg));
            }
        }

        /// <summary>The telemetry gaps of rider <paramref name="index"/> (0: the player), or null when there is no such rider.</summary>
        private TelemetryGapStats? GapsOf(int index)
        {
            if (engine == null)
            {
                return null;
            }

            return index == 0 ? engine.PlayerTelemetryGaps : index - 1 < engine.Guests.Count ? engine.Guests[index - 1].TelemetryGaps : null;
        }

        private string GapRiderName(int index)
        {
            if (index < splitRiders.Count)
            {
                return "seat " + (index + 1) + " (" + splitRiders[index].Bike.DisplayName + ")";
            }

            return "player (" + (bike != null ? bike.DisplayName : "?") + ")";
        }

        /// <summary>
        /// Logs every no-data episode of a real bike as it starts and ends (the split-screen blips), with the
        /// silence since the bike's last sample. Allocates only when it logs.
        /// </summary>
        private void WatchTelemetryGaps()
        {
            if (engine == null)
            {
                return;
            }

            int riders = 1 + engine.Guests.Count;
            for (int i = 0; i < riders && i < gapNoData.Length; i++)
            {
                TelemetryGapStats? gaps = GapsOf(i);
                IBikeDevice? device = i < splitRiders.Count ? splitRiders[i].Bike : bike;
                if (gaps == null || gaps.NoData == gapNoData[i] || device == null || device.IsSimulated)
                {
                    continue;
                }

                gapNoData[i] = gaps.NoData;
                long silence = gaps.LastArrivalMs >= 0 ? clock.NowMs - gaps.LastArrivalMs : -1;
                if (gaps.NoData)
                {
                    ZSimRuntime.Log.Warning("Telemetry", GapRiderName(i) + ": past its hold at ride time " + clock.NowMs + " ms, " + silence + " ms after its last sample (\"no bike data\" from 3 s)");
                }
                else
                {
                    ZSimRuntime.Log.Info("Telemetry", GapRiderName(i) + ": data back at ride time " + clock.NowMs + " ms (past its hold for " + (gaps.NoDataTotalMs - gapLoggedTotalMs[i]) + " ms)");
                    gapLoggedTotalMs[i] = gaps.NoDataTotalMs;
                }
            }
        }

        /// <summary>One summary line per real bike at the end of the ride: samples, the gap histogram and the no-data episodes.</summary>
        private void LogTelemetryGaps()
        {
            if (engine == null || gapsLogged)
            {
                return;
            }

            gapsLogged = true;
            int riders = 1 + engine.Guests.Count;
            for (int i = 0; i < riders; i++)
            {
                TelemetryGapStats? gaps = GapsOf(i);
                IBikeDevice? device = i < splitRiders.Count ? splitRiders[i].Bike : bike;
                if (gaps != null && device != null && !device.IsSimulated && gaps.Samples > 0)
                {
                    ZSimRuntime.Log.Info("Telemetry", GapRiderName(i) + " at " + device.NotificationPeriodS.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture) + " s: " + gaps.Describe());
                }
            }
        }

        private void OnDestroy()
        {
            closing = true;
            LogTelemetryGaps();
            FinishAndSave();
            if (DeviceManager.Exists)
            {
                DeviceManager.Instance.RideOwnsDemoBike = false;
                if (IsSplit)
                {
                    // The extra bikes of the split-screen ride let go; slot 0 stays as the single-rider bike.
                    for (int slot = 1; slot < DeviceManager.MaxBikes; slot++)
                    {
                        DeviceManager.Instance.DisconnectPoolBike(slot);
                    }
                }
            }

            if (IsSplit)
            {
                LocalRide.Clear();
            }
        }

        private void Update()
        {
            if (worldPending)
            {
                return;
            }

            // Before every LateUpdate, so the camera proxy follows the rider where it is drawn this frame.
            if (engine != null)
            {
                PlaceRider();
                if (IsSplit)
                {
                    PlaceSplitRiders();
                }
            }

            if (avatar != null)
            {
                avatar.SetMotion(IsStill ? 0f : (float)SpeedMps, IsStill ? 0f : CadenceRpm, Time.deltaTime);
            }

            for (int i = 1; i < splitRiders.Count; i++)
            {
                SplitRider rider = splitRiders[i];
                if (rider.Avatar != null)
                {
                    rider.Avatar.SetMotion(IsStill ? 0f : (float)rider.State.SpeedMps, IsStill ? 0f : (float)rider.State.CadenceRpm, Time.deltaTime);
                }
            }

            if (CameraPreset == 5 && droneOrbit != null)
            {
                droneOrbit.HorizontalAxis.Value = Mathf.Repeat(droneOrbit.HorizontalAxis.Value + droneOrbitDegPerS * Time.deltaTime + 180f, 360f) - 180f;
            }
        }

        /// <summary>Opens the pause: the engine stops (workouts included) and nothing advances until <see cref="Resume"/>.</summary>
        public bool Pause()
        {
            if (engine == null || !engine.Pause())
            {
                return false;
            }

            ZSimRuntime.Log.Info("Demo", "paused at " + TotalDistanceM.ToString("F0") + " m, " + ElapsedS.ToString("F0") + " s");
            return true;
        }

        public bool Resume()
        {
            if (engine == null || !engine.Resume())
            {
                return false;
            }

            ZSimRuntime.Log.Info("Demo", "resumed");
            return true;
        }

        /// <summary>Next of the three presets (rear high, drone, handlebar), the C key and the CAM button.</summary>
        public void CycleCamera()
        {
            SetCameraPreset(CameraPreset == 1 ? 5 : CameraPreset == 5 ? 7 : 1);
        }

        /// <summary>Keys 1–9: 1–4 rear high, 5–6 drone, 7–9 handlebar (preset numbers; the others round to the nearest).</summary>
        public void SetCameraKey(int digit)
        {
            SetCameraPreset(digit <= 4 ? 1 : digit <= 6 ? 5 : 7);
        }

        public void ShiftUp()
        {
            Shift(+1);
        }

        public void ShiftDown()
        {
            Shift(-1);
        }

        public void SetCameraPreset(int preset)
        {
            CameraPreset = preset;
            Prioritise(cameraRearHigh, preset != 5 && preset != 7);
            Prioritise(cameraDrone, preset == 5);
            Prioritise(cameraHandlebar, preset == 7);
        }

        private void Shift(int steps)
        {
            if (bike == null || !bike.HasGears)
            {
                return;
            }

            int gear = bike.Shift(steps);
            LastShiftAt = Time.time;
            ZSimRuntime.Log.Info("Demo", "shift " + (steps > 0 ? "up" : "down") + " to gear " + gear);
        }

        private static bool Apply(IBikeDevice? target, in TrainerCommand command)
        {
            if (target == null)
            {
                return false;
            }

            switch (command.Kind)
            {
                case TrainerCommandKind.Simulation:
                    target.SetSimulation(command.Simulation.ToParameters());
                    return true;
                case TrainerCommandKind.TargetPower:
                    return target.SetTargetPower(command.TargetPowerW);
                case TrainerCommandKind.ResistanceLevel:
                    return target.SetResistanceLevel(command.ResistanceLevel);
                default:
                    return false;
            }
        }

        private static void Prioritise(CinemachineCamera? camera, bool active)
        {
            if (camera == null)
            {
                return;
            }

            PrioritySettings priority = camera.Priority;
            priority.Enabled = true;
            priority.Value = active ? 20 : 0;
            camera.Priority = priority;
        }

        private void PlaceRider()
        {
            if (Track == null || riderRoot == null)
            {
                return;
            }

            // Catmull-Rom over the samples: position and heading stay continuous across the 5 m samples.
            if (IsSplit)
            {
                // PlaceSplitRiders places every rider of a split-screen ride on its own, moving line.
                return;
            }

            // Drawn every frame between the last two engine steps; nothing moves while paused.
            if (playerSteps.Track == null)
            {
                playerSteps.Push(Track, DistanceM, lateralOffsetM);
            }

            float alpha = StepAlpha;
            double s = playerSteps.PositionS(alpha);
            double lane = playerSteps.LaneM(alpha);
            RouteTrack track = playerSteps.Track ?? Track;
            float dt = IsStill ? 0f : Time.deltaTime;
            SmoothPose pose = RouteSmoothing.PoseAt(track, s, lane);
            float pitchDeg = -Mathf.Atan(pose.GradePercent / 100f) * Mathf.Rad2Deg;
            leanDeg = LeanTowards(leanDeg, track, s, lane, IsStill ? 0f : (float)SpeedMps, dt);
            Vector3 forward = pose.Forward;
            if (turnBlend < 1f && turnFrom.sqrMagnitude > 0.5f)
            {
                // A fork is a corner on the point where the roads meet: the heading turns over TurnEaseS instead of at once.
                turnBlend = Mathf.Min(1f, turnBlend + dt / TurnEaseS);
                Vector3 target = Flat(pose.Forward);
                forward = Vector3.Slerp(turnFrom, target, Mathf.SmoothStep(0f, 1f, turnBlend));
                forward.y = pose.Forward.y;
            }

            riderRoot.SetPositionAndRotation(pose.Position + Carry(pose.Position, dt), Quaternion.LookRotation(forward) * Quaternion.Euler(pitchDeg, 0f, -leanDeg));
        }

        /// <summary>The offset still carried from the line before a junction (see <see cref="CarryEaseS"/>), released by <paramref name="dt"/>.</summary>
        private Vector3 Carry(Vector3 onLine, float dt)
        {
            if (carryPending)
            {
                carryPending = false;
                carry = carryFrom - onLine;
                if (carry.magnitude > CarryMaxM)
                {
                    carry = Vector3.zero;
                }

                return carry;
            }

            float left = carry.magnitude;
            if (left < 0.01f)
            {
                carry = Vector3.zero;
                return carry;
            }

            float release = Mathf.Min(left * (1f - Mathf.Exp(-dt / CarryEaseS)), CarryMaxStepM);
            carry -= carry * (release / left);
            return carry;
        }

        /// <summary>Where the player's rider is drawn (for the PlayMode tests).</summary>
        public Vector3 DrawnRiderPosition => riderRoot != null ? riderRoot.position : Vector3.zero;

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward;
        }

        /// <summary>
        /// The lean of a rider in a bend: atan(v² / (r g)) from the road's curvature over the next 8 m,
        /// capped at 25 degrees and eased over a third of a second. Positive leans to the right. Presentation only.
        /// </summary>
        public static float LeanTowards(float currentDeg, RouteTrack track, double s, double laneM, float speedMps, float deltaTime)
        {
            const float lookM = 8f;
            SmoothPose here = RouteSmoothing.PoseAt(track, s, laneM);
            SmoothPose ahead = RouteSmoothing.PoseAt(track, s + lookM, laneM);
            float curvature = Vector3.SignedAngle(here.Forward, ahead.Forward, Vector3.up) * Mathf.Deg2Rad / lookM;
            float target = Mathf.Clamp(Mathf.Atan(speedMps * speedMps * curvature / 9.81f) * Mathf.Rad2Deg, -25f, 25f);
            return Mathf.Lerp(currentDeg, target, 1f - Mathf.Exp(-deltaTime / 0.35f));
        }

        /// <summary>
        /// Builds the road-network world a step a frame behind the loading screen (point 9), reporting each step's
        /// share, then lays what the ride's set-up would have laid on it (the boost gates, the occluder fade) and lets the ride
        /// start. A failed step is logged and the ride goes on with what was built.
        /// </summary>
        private System.Collections.IEnumerator BuildWorldInSteps(RouteTrack track)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var built = new NetworkWorld.Result();
            System.Collections.IEnumerator steps = NetworkWorld.BuildSteps(WorldInputs(track), built);
            // The longest frame of the build, and the share it ended at (the bar moves every 2 s or sooner).
            long longestMs = 0;
            float longestAt = 0f;
            float lastShare = 0f;
            int overOneSecond = 0;
            int frames = 0;
            while (true)
            {
                bool more;
                long stepFrom = clock.ElapsedMilliseconds;
                float lastShareBefore = lastShare;
                try
                {
                    more = steps.MoveNext();
                }
                catch (Exception e)
                {
                    ZSimRuntime.Log.Error("World", "world build failed: " + e);
                    break;
                }

                if (!more)
                {
                    break;
                }

                if (steps.Current is float share)
                {
                    ZSim.Unity.App.LoadingScreen.Current?.Report(share);
                    lastShare = share;
                }

                long stepMs = clock.ElapsedMilliseconds - stepFrom;
                if (stepMs > 1000)
                {
                    overOneSecond++;
                    ZSimRuntime.Log.Info("World", "build step of " + stepMs + " ms from " + (lastShareBefore * 100f).ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                        + " to " + (lastShare * 100f).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " %");
                }

                if (stepMs > longestMs)
                {
                    longestMs = stepMs;
                    longestAt = lastShare;
                }

                frames++;
                yield return null;
            }

            worldContext = built.Context;
            worldLife = built.Life;
            // The other riders of a split-screen ride watch the world too (they were seated before it was built).
            for (int i = 1; i < splitRiders.Count; i++)
            {
                worldContext?.AddViewer(splitRiders[i].Root);
            }

            if (built.Context != null && riderRoot != null)
            {
                OccluderFade.Install(riderRoot);
            }

            if (engine != null && engine.BoostsEnabled)
            {
                worldLife?.BuildGates(engine.BoostGates);
            }

            worldPending = false;
            ZSimRuntime.Log.Info("World", "built in steps behind the loading screen in " + clock.ElapsedMilliseconds + " ms, " + frames + " steps, the longest "
                + longestMs + " ms (ending at " + (longestAt * 100f).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " %), " + overOneSecond + " over 1 s" + (IsSplit ? ", " + splitRiders.Count + " riders" : string.Empty));
            ZSim.Unity.App.LoadingScreen.Current?.Finish();
        }

        private NetworkWorld.Inputs WorldInputs(RouteTrack track)
        {
            return new NetworkWorld.Inputs
            {
                Root = worldRoot != null ? worldRoot : transform,
                Rider = riderRoot,
                Road = roadMaterial,
                Marking = markingMaterial,
                Ground = groundMaterial,
                Sea = seaMaterial,
                Seed = seed,
                Route = track,
            };
        }

        private void BuildWorld(RouteTrack track)
        {
            Transform root = worldRoot != null ? worldRoot : transform;
            if (NetworkWorld.IsNetworkRoute(track))
            {
                // A route of W1: the whole road network is built once and holds every route.
                NetworkWorld.Result built = NetworkWorld.Build(WorldInputs(track));
                worldContext = built.Context;
                worldLife = built.Life;

                if (built.Context != null && riderRoot != null)
                {
                    OccluderFade.Install(riderRoot);
                }

                return;
            }

            System.Collections.Generic.IReadOnlyList<RouteSample> samples = track.Samples;
            Bounds bounds = RoadRibbonBuilder.BoundsOf(samples);
            bool coast = Theme == RouteWorldTheme.Coast;
            float seaLevel = coast ? bounds.min.y - 6f : bounds.min.y - 600f;
            var shape = new RoadRibbonBuilder.GroundShape(samples, bounds, seaDirection, seaLevel, seed, Theme);

            var grounds = new System.Collections.Generic.List<MeshRenderer>();
            AddMesh(root, "Road", RoadRibbonBuilder.BuildRoad(track), roadMaterial, UnityEngine.Rendering.ShadowCastingMode.Off);
            AddMesh(root, "EdgeLines", RoadRibbonBuilder.BuildEdgeLines(track), markingMaterial, UnityEngine.Rendering.ShadowCastingMode.Off);
            AddMesh(root, "CentreDashes", RoadRibbonBuilder.BuildCentreDashes(track), markingMaterial, UnityEngine.Rendering.ShadowCastingMode.Off);
            if (shape.IsLongRoute || riderRoot != null)
            {
                // A fine strip along the road and a coarse far grid lowered beneath it. Short loops use it too since the
                // strip rows of a leg sink where another leg is nearer: a plain grid cannot follow the road edge to the centimetre.
                grounds.Add(AddMesh(root, "GroundFar", RoadRibbonBuilder.BuildGround(samples, shape, 220, true), groundMaterial, UnityEngine.Rendering.ShadowCastingMode.On));
                grounds.Add(AddMesh(root, "Ground", RoadRibbonBuilder.BuildGroundStrip(samples, shape), groundMaterial, UnityEngine.Rendering.ShadowCastingMode.On));
            }
            else
            {
                grounds.Add(AddMesh(root, "Ground", RoadRibbonBuilder.BuildGround(samples, shape), groundMaterial, UnityEngine.Rendering.ShadowCastingMode.On));
            }
            if (coast)
            {
                AddMesh(root, "Sea", RoadRibbonBuilder.BuildSea(bounds.center, (shape.HalfSizeM + 1600f) * 2f, seaLevel, 200), seaMaterial, UnityEngine.Rendering.ShadowCastingMode.Off);
            }
            else
            {
                RenderSettings.fogStartDistance = Theme == RouteWorldTheme.Mountain ? 120f : 200f;
                RenderSettings.fogEndDistance = Theme == RouteWorldTheme.Mountain ? 1600f : 2200f;
            }

            bool hasVillage = village != null && village.HasHouses && Theme != RouteWorldTheme.Mountain;
            Func<float, float, float> groundHeight = (x, z) => RoadRibbonBuilder.GroundHeight(samples, x, z, shape);

            // The generated world: vegetation in the world shader and the living layer.
            WorldContext? context = null;
            if (riderRoot != null)
            {
                bool villageStretch = hasVillage && Theme != RouteWorldTheme.City;
                context = new WorldContext(track, Theme, groundHeight, root, riderRoot, seed)
                {
                    Probe = (float x, float z, out float distance) => RoadRibbonBuilder.GroundHeight(samples, x, z, shape, out distance),
                    Centre = shape.Centre,
                    RouteRadiusM = shape.RouteRadiusM,
                    SeaDirection = shape.SeaDirection,
                    SeaLevelY = seaLevel,
                    SeaReachM = shape.SeaReachM,
                    ShoreY = seaLevel + 2.5f,
                    FarHillsStartM = shape.MountainStartM,
                    RouteMinY = bounds.min.y,
                    RouteMaxY = bounds.max.y,
                    VillageCentreS = villageStretch ? village!.CentreS : float.NaN,
                    VillageLengthM = villageStretch ? village!.LengthM : 0f,
                    Density = Application.isMobilePlatform ? 0.6f : 1f,
                };
                if (!context.CreateMaterials())
                {
                    ZSimRuntime.Log.Warning("World", "world shader " + WorldContext.ShaderResource + " not in the build; the Kenney vegetation stays and nothing else is generated");
                    context = null;
                }
            }

            if (context != null)
            {
                if (!WorldSky.Apply(Theme))
                {
                    ZSimRuntime.Log.Warning("World", "sky shader " + WorldSky.ShaderResource + " not in the build; the scene sky stays");
                }

                // Terrain: colour by slope, height and shore over the scene ground material's texture, and gravel shoulders.
                Material? worldGround = WorldGround.MakeMaterial(groundMaterial != null ? groundMaterial.mainTexture : null);
                if (worldGround != null)
                {
                    foreach (MeshRenderer ground in grounds)
                    {
                        WorldGround.Paint(ground.GetComponent<MeshFilter>().sharedMesh, context);
                        ground.sharedMaterial = worldGround;
                    }
                }

                context.AddMesh(root, "Shoulders", WorldGround.BuildShoulders(track, seed), context.Solid, context.FarLayer, false);

                // A City route gets the generated town (taller buildings, a street grid, sidewalks) instead of the suburban kit
                // houses. It comes first: it marks its ground on the footprint map
                // and plants its own trees, and the vegetation keeps out of the rest.
                if (Theme == RouteWorldTheme.City)
                {
                    var cityRoot = new GameObject("GeneratedCity");
                    cityRoot.transform.SetParent(root, false);
                    int buildings = CityBlocks.Build(context, cityRoot.transform);
                    ZSimRuntime.Log.Info("World", "city: " + buildings + " buildings, " + (context.Footprints?.Plantings.Count ?? 0) + " planted trees, " + (context.Footprints?.TileCount ?? 0) + " map tiles");
                }

                var generated = new WorldVegetation(context);
                if (hasVillage && Theme != RouteWorldTheme.City)
                {
                    // The village keeps its gardens clear.
                    generated.ClearStretch(village!.CentreS, village.LengthM, 0f, 34f);
                }

                var vegetationRoot = new GameObject("GeneratedVegetation");
                vegetationRoot.transform.SetParent(root, false);
                generated.Build(vegetationRoot.transform);
                ZSimRuntime.Log.Info("World", "vegetation: " + generated.TreeCount + " trees and bushes, " + generated.CoverCount + " verge plants, " + generated.FarCount + " far crowns, theme " + Theme);
            }

            if (vegetation != null)
            {
                vegetation.PostsOnly = context != null;
                if (hasVillage)
                {
                    vegetation.ClearStretch(village!.CentreS, Theme == RouteWorldTheme.City ? (float)track.LengthM * 2f : village.LengthM);
                }

                vegetation.Build(track, groundHeight, seaLevel + 2.5f, Theme);
                ZSimRuntime.Log.Info("Demo", "vegetation: " + vegetation.TreeCount + " trees, " + vegetation.ModelCount + " models, theme " + Theme);
            }

            // The photo-textured trees and rocks stay out of the generated world (one stylisation level, no photo props); they
            // only dress the fallback world.
            if (context == null && heroProps != null && heroProps.HasModels)
            {
                if (hasVillage && Theme != RouteWorldTheme.City)
                {
                    heroProps.ClearStretch(village!.CentreS, village.LengthM);
                }

                heroProps.Build(track, groundHeight, seaLevel + 2.5f, seaDirection, Theme);
            }

            bool generatedCity = context != null && Theme == RouteWorldTheme.City;
            if (hasVillage && !generatedCity)
            {
                village!.Build(track, groundHeight, Theme);
                int repainted = context != null ? VillageDresser.Apply(village.transform) : 0;
                ZSimRuntime.Log.Info("Demo", "village: " + village.HouseCount + " houses, " + repainted + " renderers repainted");
            }

            if (context != null)
            {
                worldLife = WorldLife.Build(context);
            }

            if (context != null && riderRoot != null)
            {
                // Tree crowns and buildings between a camera and its rider dissolve.
                OccluderFade.Install(riderRoot);
            }

            worldContext = context;
        }

        /// <summary>
        /// A start distance the route can take (-zsimStartM or the scene value): wrapped round a loop, clamped 50 m short
        /// of the finish on a point-to-point route. The ride setup refuses one off the route, which left an empty scene.
        /// </summary>
        private static float StartOnRoute(RouteTrack track, float startM)
        {
            double first = track.FirstS;
            double last = track.LastS;
            if (startM >= first && startM < last)
            {
                return startM;
            }

            double length = last - first;
            double fixedM = track.IsClosedLoop && length > 0.0
                ? first + (((startM - first) % length) + length) % length
                : Math.Clamp(startM, first, Math.Max(first, last - 50.0));
            ZSimRuntime.Log.Warning("Demo", "start " + startM.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " m is off " + track.Name + " (" + first.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " to " + last.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " m); starting at " + fixedM.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " m" + (track.IsClosedLoop ? " (wrapped round the loop)" : string.Empty));
            return (float)fixedM;
        }

        private static MeshRenderer AddMesh(Transform parent, string name, Mesh mesh, Material? material, UnityEngine.Rendering.ShadowCastingMode shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows;
            renderer.receiveShadows = true;
            return renderer;
        }
    }
}
