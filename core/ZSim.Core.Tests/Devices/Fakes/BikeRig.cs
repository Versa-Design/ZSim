#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.ZBike;

namespace ZSim.Core.Tests.Devices.Fakes
{
    /// <summary>
    /// A ZBike controller wired to an emulated bike, a manual clock and a dispatcher. Time moves in 10 ms steps; each
    /// step runs the bike's due sweeps, pumps the dispatcher (when queued) and ticks the controller, as Unity's frame loop will.
    /// </summary>
    public sealed class BikeRig
    {
        public const string PlatformId = "C8:10:2E:00:00:01";

        public static readonly TimeSpan Step = TimeSpan.FromMilliseconds(10);

        public BikeRig(BikeProfile profile, ZBikeControllerOptions? options = null, bool queued = false, ReconnectPolicy? policy = null)
        {
            Clock = new ManualClock();
            Bike = new FakeBike(profile, Clock);
            Queued = queued ? new QueuedDispatcher() : null;
            Dispatcher = (IDispatcher?)Queued ?? ImmediateDispatcher.Instance;
            Connector = new FakeBleConnector(Clock, id => Bike.Connect(id));
            Scanner = new FakeBleScanner();
            Controller = new ZBikeDeviceController(Connector, Scanner, Dispatcher, Clock, options, policy);
            Controller.StateChanged += state => States.Add(state);
            Controller.Diagnostic += message => Diagnostics.Add(message);
            Controller.TelemetryReceived += sample => Telemetry.Add(sample);
            Controller.GearChanged += gear => Gears.Add(gear);
            Controller.RoseReceived += frame => Roses.Add(frame);
            Controller.ButtonPressed += press => Buttons.Add(press);
        }

        public List<ZSim.Core.Protocol.Zycle.ZycleButtonEvent> Buttons { get; } = new List<ZSim.Core.Protocol.Zycle.ZycleButtonEvent>();

        public ManualClock Clock { get; }

        public FakeBike Bike { get; }

        public QueuedDispatcher? Queued { get; }

        public IDispatcher Dispatcher { get; }

        public FakeBleConnector Connector { get; }

        public FakeBleScanner Scanner { get; }

        public ZBikeDeviceController Controller { get; }

        public List<ConnectionState> States { get; } = new List<ConnectionState>();

        public List<string> Diagnostics { get; } = new List<string>();

        public List<BikeTelemetry> Telemetry { get; } = new List<BikeTelemetry>();

        public List<GearEvent> Gears { get; } = new List<GearEvent>();

        public List<RoseFrame> Roses { get; } = new List<RoseFrame>();

        /// <summary>The bike's current connection.</summary>
        public FakeGattClient Link
        {
            get { return Bike.Current ?? throw new InvalidOperationException("The bike has no connection."); }
        }

        /// <summary>Pumps the dispatcher (when queued) and ticks the controller, without moving time.</summary>
        public void Pump()
        {
            Queued?.Pump();
            Controller.Tick();
        }

        public void Advance(TimeSpan duration)
        {
            TimeSpan end = Clock.Now + duration;
            while (Clock.Now < end)
            {
                TimeSpan remaining = end - Clock.Now;
                Clock.Advance(remaining < Step ? remaining : Step);
                Bike.Advance(Clock.Now);
                Pump();
            }
        }

        public bool RunUntil(Func<bool> condition, TimeSpan timeout)
        {
            Pump();
            TimeSpan end = Clock.Now + timeout;
            while (!condition())
            {
                if (Clock.Now >= end)
                {
                    return false;
                }

                Advance(Step);
            }

            return true;
        }

        /// <summary>Connects and runs until Ready (fails the test otherwise).</summary>
        public void ConnectReady()
        {
            Controller.Connect(PlatformId, Bike.Profile.AdvertisedName);
            WaitReady();
        }

        public void WaitReady()
        {
            bool ready = RunUntil(() => Controller.State == ConnectionState.Ready, TimeSpan.FromSeconds(15));
            Assert.That(ready, Is.True, "not Ready after 15 s; state " + Controller.State + ", last error: " + Controller.LastError + "; diagnostics: " + string.Join(" | ", Diagnostics));
        }
    }
}
