#nullable enable
using ZSim.Core.Physics;
using ZSim.Core.Trainer;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// A further human rider of a local split-screen ride: somebody on a second, third or fourth bike next
    /// to the player's, riding the same road in the same world. Add up to <see cref="RideSetup.MaxGuests"/> of them to
    /// <see cref="RideSetup.Guests"/>.
    /// </summary>
    public sealed class RideGuestSetup
    {
        /// <summary>The rider id in snapshots; unique in the ride.</summary>
        public string Id { get; set; } = "guest";

        public string Name { get; set; } = "Guest";

        /// <summary>The rider and bike as the physics sees them.</summary>
        public RiderSetup Rider { get; set; } = RiderSetup.Reference;

        /// <summary>The rider's own line: lateral offset from the road centre line, m (positive to the right).</summary>
        public double LaneM { get; set; }

        /// <summary>The guest's bike: what its trainer commands are for and how its telemetry arrives.</summary>
        public RideBikeSetup Bike { get; set; } = new RideBikeSetup();

        /// <summary>The guest's bike telemetry (required), time stamped on the ride clock like the player's.</summary>
        public IPlayerTelemetrySource? Telemetry { get; set; }

        /// <summary>The guest's bike has no boost button: each boost starts in the step it is picked up (<see cref="RideSetup.AutoBoost"/>).</summary>
        public bool AutoBoost { get; set; }
    }

    /// <summary>The engine's state of one guest: its body in the world, its telemetry hold and its own trainer policy and command queue.</summary>
    internal sealed class RideGuestRider
    {
        public RideGuestRider(RideBody body, RiderSetup setup, IPlayerTelemetrySource telemetry, SampleHold powerHold, SampleHold cadenceHold, TrainerController trainer)
        {
            Body = body;
            Setup = setup;
            Telemetry = telemetry;
            PowerHold = powerHold;
            CadenceHold = cadenceHold;
            Trainer = trainer;
        }

        public RideBody Body { get; }

        public RiderSetup Setup { get; }

        public IPlayerTelemetrySource Telemetry { get; }

        public SampleHold PowerHold { get; }

        public SampleHold CadenceHold { get; }

        public TrainerController Trainer { get; }

        public TrainerCommandQueue Commands { get; } = new TrainerCommandQueue();

        public long LastSequence = -1;

        public double PowerW;

        public double CadenceRpm;

        public bool NoData = true;

        public TelemetryGapStats Gaps { get; } = new TelemetryGapStats();

        public int GearIndex = -1;

        public double GearRatio;

        public bool ReleaseQueued;
    }

    /// <summary>A read-only view of one guest rider of the ride, with the commands for its bike.</summary>
    public sealed class RideGuest
    {
        private readonly RideEngine engine;
        private readonly RideGuestRider rider;

        internal RideGuest(RideEngine engine, RideGuestRider rider)
        {
            this.engine = engine;
            this.rider = rider;
        }

        public string Id
        {
            get { return rider.Body.Id; }
        }

        public string Name
        {
            get { return rider.Body.Name; }
        }

        /// <summary>The guest's state after the last tick (the same value type as the player's; no heart rate).</summary>
        public RidePlayerState State
        {
            get { return engine.StateOf(rider); }
        }

        /// <summary>The guest's telemetry gaps and no-data episodes as the ride sees them.</summary>
        public TelemetryGapStats TelemetryGaps
        {
            get { return rider.Gaps; }
        }

        /// <summary>The trainer policy of the guest's bike (always the route simulation).</summary>
        public TrainerController Trainer
        {
            get { return rider.Trainer; }
        }

        /// <summary>The commands for the guest's bike, for the device layer to drain.</summary>
        public TrainerCommandQueue TrainerCommands
        {
            get { return rider.Commands; }
        }

        /// <summary>Crossed the finish line of the route (a point-to-point road's end, the last lap of a Route ride).</summary>
        public bool HasFinished
        {
            get { return rider.Body.Finished; }
        }

        /// <summary>Ride time at the finish line, s; NaN until finished.</summary>
        public double FinishTimeS
        {
            get { return rider.Body.FinishTimeS; }
        }

        /// <summary>Takes the oldest trainer command for the guest's bike.</summary>
        public bool TryDequeueTrainerCommand(out TrainerCommand command)
        {
            return rider.Commands.TryDequeue(out command);
        }

        public override string ToString()
        {
            return rider.Body.Id + " @ " + rider.Body.PositionS.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m";
        }
    }
}
