#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Demo;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Generation;
using ZSim.Core.Session;
using ZSim.Core.Trainer;

namespace ZSim.Core.Ride
{
    /// <summary>One trainer command as the headless ride applied it to the demo bike.</summary>
    public readonly struct TrainerCommandRecord
    {
        public TrainerCommandRecord(long timeMs, TrainerCommand command, bool accepted)
        {
            TimeMs = timeMs;
            Command = command;
            Accepted = accepted;
        }

        /// <summary>Clock time the engine produced it, ms.</summary>
        public long TimeMs { get; }

        public TrainerCommand Command { get; }

        /// <summary>False when the bike refused it (a target outside its range).</summary>
        public bool Accepted { get; }

        public override string ToString()
        {
            return TimeMs.ToString(System.Globalization.CultureInfo.InvariantCulture) + " ms: " + Command + (Accepted ? string.Empty : " (refused)");
        }
    }

    /// <summary>Settings of a <see cref="HeadlessRide"/>.</summary>
    public sealed class HeadlessRideOptions
    {
        /// <summary>The virtual rider; null uses one with the setup's FTP and no power noise, so a steady profile is exact.</summary>
        public VirtualRiderOptions? Rider { get; set; }

        /// <summary>The demo bike (gear table, initial gear ...); its rider mass is set from the ride setup.</summary>
        public SimulatedBikeOptions? Bike { get; set; }

        /// <summary>Latency, jitter and loss of the bike's notification link (default: perfect).</summary>
        public NetworkConditions Link { get; set; }

        /// <summary>Clock time at the start, ms.</summary>
        public long StartClockMs { get; set; }

        /// <summary>Keep every trainer command in <see cref="HeadlessRide.CommandLog"/>.</summary>
        public bool KeepCommandLog { get; set; } = true;
    }

    /// <summary>
    /// A complete ride without a screen or a bike (the headless "text ride"): the demo
    /// <see cref="SimulatedBike"/> ridden by a <see cref="VirtualRider"/> is the player's telemetry
    /// source, the engine's trainer commands go back into the simulated bike, and a <see cref="ManualClock"/> moves 20 ms per
    /// <see cref="Step"/>, so a ride runs far faster than real time and always the same way.
    /// </summary>
    public sealed class HeadlessRide
    {
        private readonly List<TrainerCommandRecord> commandLog = new List<TrainerCommandRecord>();
        private readonly bool keepLog;

        public HeadlessRide(RideSetup setup, IVirtualRiderProfile profile, HeadlessRideOptions? options = null)
        {
            if (setup == null)
            {
                throw new ArgumentNullException(nameof(setup));
            }

            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            options ??= new HeadlessRideOptions();
            keepLog = options.KeepCommandLog;
            Clock = new ManualClock(options.StartClockMs);
            VirtualRiderOptions riderOptions = options.Rider ?? new VirtualRiderOptions { FtpW = setup.FtpW, PowerNoiseFraction = 0.0 };
            Rider = new VirtualRider(profile, XorShiftRandom.ForStream(setup.Seed, "headless-rider"), riderOptions);
            Bike = new SimulatedBike(Clock, XorShiftRandom.ForStream(setup.Seed, "headless-link"), Rider, options.Bike);
            Bike.LinkConditions = options.Link;
            Bike.SetRaceMode(setup.Bike.TelemetryPeriodS < 0.5);
            Bike.SetRiderMass(
                Math.Max(20.0, Math.Min(250.0, setup.Rider.RiderMassKg)),
                Math.Max(0.0, Math.Min(50.0, setup.Rider.BikeMassKg)));
            Telemetry = new PlayerTelemetryBuffer(Bike.Model.NotificationPeriodMs / 1000.0);
            Engine = new RideEngine(setup, Clock, Telemetry, Telemetry);
        }

        public ManualClock Clock { get; }

        public SimulatedBike Bike { get; }

        public VirtualRider Rider { get; }

        /// <summary>What the bike notified, as the engine reads it.</summary>
        public PlayerTelemetryBuffer Telemetry { get; }

        public RideEngine Engine { get; }

        /// <summary>The controls held from now on (brake, tuck, turn, lane).</summary>
        public RideControlInputs Controls { get; set; }

        /// <summary>The trainer commands applied to the bike, in order.</summary>
        public IReadOnlyList<TrainerCommandRecord> CommandLog
        {
            get { return commandLog; }
        }

        /// <summary>Clock time since the start, s.</summary>
        public double TimeS
        {
            get { return Clock.NowMs / 1000.0; }
        }

        /// <summary>
        /// A straight-ish flat road from <see cref="SyntheticPathGenerator"/> (grade 0 everywhere, asphalt, 2 lanes),
        /// <paramref name="lengthM"/> long, point to point.
        /// </summary>
        public static RouteTrack FlatRoute(double lengthM = 20000.0, string id = "synthetic_flat")
        {
            return SyntheticPathGenerator.Generate(
                ElevationProfile.FromGradeSteps(0.0, new[] { (lengthM, 0.0) }),
                new SyntheticPathOptions { Id = id, Name = "Synthetic flat road", Seed = 7 });
        }

        /// <summary>A constant climb from <see cref="SyntheticPathGenerator"/>; with <paramref name="komName"/> it is one KOM segment.</summary>
        public static RouteTrack ClimbRoute(double gradePercent, double lengthM, string id = "synthetic_climb", string? komName = null)
        {
            return SyntheticPathGenerator.Generate(
                ElevationProfile.FromGradeSteps(100.0, new[] { (lengthM, gradePercent) }),
                new SyntheticPathOptions { Id = id, Name = "Synthetic climb", Seed = 11, KomSegmentName = komName });
        }

        /// <summary>
        /// A flat circle about <paramref name="lengthM"/> long (chords of at most 5 m) that closes exactly, so it is a circuit
        /// whose lap line is at s = 0; optional segments.
        /// </summary>
        public static RouteTrack FlatLoop(double lengthM = 1000.0, string id = "synthetic_loop", IEnumerable<RouteSegment>? segments = null)
        {
            if (!(lengthM >= 100.0))
            {
                throw new ArgumentOutOfRangeException(nameof(lengthM), lengthM, "A loop needs at least 100 m.");
            }

            int count = (int)Math.Ceiling(lengthM / 4.9);
            double radius = lengthM / (2.0 * Math.PI);
            var samples = new RouteSample[count + 1];
            double s = 0.0;
            double previousX = 0.0;
            double previousZ = 0.0;
            for (int k = 0; k <= count; k++)
            {
                double theta = k == count ? 0.0 : 2.0 * Math.PI * k / count;
                double x = radius * (1.0 - Math.Cos(theta));
                double z = radius * Math.Sin(theta);
                if (k > 0)
                {
                    s += Math.Sqrt(((x - previousX) * (x - previousX)) + ((z - previousZ) * (z - previousZ)));
                }

                samples[k] = new RouteSample(s, x, 0.0, z, 0.0, RouteSurface.Asphalt, 6.0, 0.0, 2);
                previousX = x;
                previousZ = z;
            }

            return new RouteTrack(id, "Synthetic loop", "synthetic", 1, RouteDirection.Clockwise, samples, null, null, segments, null, new[] { 0.0 });
        }

        /// <summary>Advances 20 ms: the bike simulates, its notifications reach the engine, the engine ticks, its commands reach the bike.</summary>
        public RideStepResult Step()
        {
            Clock.Advance(RideEngine.StepMs);
            Bike.Update();
            while (Bike.TryReadTelemetry(out SimulatedBikeTelemetry sample))
            {
                Telemetry.PushBike(Clock.NowMs, sample.PowerW, sample.CadenceRpm, sample.GearIndex, sample.GearRatio);
            }

            while (Bike.TryReadHeartRate(out HeartRateSample heartRate))
            {
                Telemetry.PushHeartRate(Clock.NowMs, heartRate.Bpm);
            }

            RideStepResult result = Engine.Step(Controls);
            while (Engine.TryDequeueTrainerCommand(out TrainerCommand command))
            {
                bool accepted = Apply(command);
                if (keepLog)
                {
                    commandLog.Add(new TrainerCommandRecord(Clock.NowMs, command, accepted));
                }
            }

            return result;
        }

        /// <summary>Steps for <paramref name="seconds"/> of clock time, or until the ride finishes or <paramref name="until"/> says so; returns the steps run.</summary>
        public int Run(double seconds, Func<HeadlessRide, bool>? until = null)
        {
            int steps = (int)Math.Round(seconds * 1000.0 / RideEngine.StepMs);
            for (int i = 0; i < steps; i++)
            {
                Step();
                if (Engine.State == RideState.Finished || (until != null && until(this)))
                {
                    return i + 1;
                }
            }

            return steps;
        }

        /// <summary>Rides until the ride finishes (or <paramref name="maxSeconds"/> pass, then stops it) and returns the result.</summary>
        public RideResult RunToFinish(double maxSeconds)
        {
            Run(maxSeconds);
            if (Engine.State != RideState.Finished)
            {
                Engine.Stop();
                Step();
            }

            return Engine.BuildResult();
        }

        private bool Apply(in TrainerCommand command)
        {
            switch (command.Kind)
            {
                case TrainerCommandKind.Simulation:
                    Bike.SetSimulation(command.Simulation.ToParameters());
                    return true;
                case TrainerCommandKind.TargetPower:
                    return Bike.SetTargetPower(command.TargetPowerW);
                case TrainerCommandKind.ResistanceLevel:
                    return Bike.SetResistanceLevel(command.ResistanceLevel);
                default:
                    return false;
            }
        }
    }
}
