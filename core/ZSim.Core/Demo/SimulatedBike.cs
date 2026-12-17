#nullable enable
using System;
using System.Collections.Generic;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Session;

namespace ZSim.Core.Demo
{
    /// <summary>
    /// The demo bike as the device layer sees it: a <see cref="SimulatedBikeModel"/> ridden by an optional
    /// <see cref="VirtualRider"/>, driven by an injected clock, whose notifications travel over a simulated link that
    /// can add latency, jitter, loss and dropouts for tests. Commands take effect immediately. The device adapter that
    /// implements <c>IBikeDevice</c> on top of this class belongs to the device layer.
    /// </summary>
    /// <remarks>
    /// <see cref="Update"/> simulates up to the clock's time in steps of at most 20 ms (the rider acts, then the bike
    /// advances); notifications are sent at their generation time, as clock time, and come out of
    /// <see cref="TryReadTelemetry"/> once delivered. A notification generated inside a dropout window is lost. The
    /// rider's heart rate is sampled once per second on its own perfect link.
    /// </remarks>
    public sealed class SimulatedBike
    {
        /// <summary>Longest simulation step, in milliseconds (the ride engine's 50 Hz).</summary>
        public const int StepMs = 20;

        /// <summary>Heart-rate sample period, in milliseconds.</summary>
        public const int HeartRatePeriodMs = 1000;

        private readonly IClock _clock;
        private readonly DelayLine<SimulatedBikeTelemetry> _link;
        private readonly List<DropoutWindow> _dropouts = new List<DropoutWindow>();
        private readonly Queue<HeartRateSample> _heartRates = new Queue<HeartRateSample>();
        private readonly long _originMs;
        private long _simulatedToMs;
        private long _nextHeartRateMs;

        public SimulatedBike(IClock clock, IRandomSource random, VirtualRider? rider = null, SimulatedBikeOptions? options = null)
        {
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            if (random is null)
            {
                throw new ArgumentNullException(nameof(random));
            }

            Model = new SimulatedBikeModel(options);
            Rider = rider;
            _link = new DelayLine<SimulatedBikeTelemetry>(random);
            _originMs = clock.NowMs;
            _simulatedToMs = _originMs;
            _nextHeartRateMs = _originMs + HeartRatePeriodMs;
        }

        public SimulatedBikeModel Model { get; }

        public VirtualRider? Rider { get; }

        /// <summary>Latency, jitter and loss of the notification link.</summary>
        public NetworkConditions LinkConditions
        {
            get { return _link.Conditions; }
            set { _link.Conditions = value; }
        }

        /// <summary>Clock time the simulation has reached.</summary>
        public long SimulatedToMs
        {
            get { return _simulatedToMs; }
        }

        public long GeneratedTelemetryCount { get; private set; }

        /// <summary>Notifications lost in a dropout window.</summary>
        public long DropoutLostCount { get; private set; }

        /// <summary>Notifications lost to the link's loss probability.</summary>
        public long LinkLostCount
        {
            get { return _link.DroppedCount; }
        }

        /// <summary>Notifications in flight on the link.</summary>
        public int InFlightCount
        {
            get { return _link.Count; }
        }

        /// <summary>Takes the link down for <paramref name="durationMs"/> from clock time <paramref name="startMs"/>.</summary>
        public void AddDropout(long startMs, long durationMs)
        {
            _dropouts.Add(new DropoutWindow(startMs, durationMs));
        }

        public void ClearDropouts()
        {
            _dropouts.Clear();
        }

        /// <summary>True when clock time <paramref name="timeMs"/> is inside a dropout window.</summary>
        public bool IsInDropout(long timeMs)
        {
            for (int i = 0; i < _dropouts.Count; i++)
            {
                if (_dropouts[i].Contains(timeMs))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Simulates up to the clock's current time.</summary>
        public void Update()
        {
            long now = _clock.NowMs;
            while (_simulatedToMs < now)
            {
                long step = Math.Min(StepMs, now - _simulatedToMs);
                if (Rider != null)
                {
                    VirtualRiderOutput output = Rider.Update(step / 1000.0, VirtualRiderObservation.From(Model));
                    if (output.ShiftSteps != 0)
                    {
                        Model.Shift(output.ShiftSteps);
                    }

                    Model.SetPedalInput(output.CadenceRpm, output.PowerW);
                }

                Model.Advance(step);
                _simulatedToMs += step;
                while (Model.TryDequeueTelemetry(out SimulatedBikeTelemetry telemetry))
                {
                    GeneratedTelemetryCount++;
                    long sentAt = _originMs + telemetry.TimeMs;
                    if (IsInDropout(sentAt))
                    {
                        DropoutLostCount++;
                    }
                    else
                    {
                        _link.Enqueue(telemetry, sentAt);
                    }
                }

                if (Rider != null)
                {
                    while (_simulatedToMs >= _nextHeartRateMs)
                    {
                        _heartRates.Enqueue(new HeartRateSample(_nextHeartRateMs, (int)Math.Round(Rider.HeartRateBpm, MidpointRounding.AwayFromZero)));
                        _nextHeartRateMs += HeartRatePeriodMs;
                    }
                }
            }
        }

        /// <summary>Takes the next notification delivered by now.</summary>
        public bool TryReadTelemetry(out SimulatedBikeTelemetry telemetry)
        {
            return _link.TryDequeue(_clock.NowMs, out telemetry);
        }

        /// <summary>Takes the next heart-rate sample.</summary>
        public bool TryReadHeartRate(out HeartRateSample sample)
        {
            if (_heartRates.Count > 0)
            {
                sample = _heartRates.Dequeue();
                return true;
            }

            sample = default;
            return false;
        }

        /// <summary>Sets the pedal input directly (no virtual rider: tests, a keyboard-driven demo).</summary>
        public void SetPedalInput(double cadenceRpm, double powerW)
        {
            Model.SetPedalInput(cadenceRpm, powerW);
        }

        public void SetSimulation(IndoorBikeSimulationParameters parameters)
        {
            Model.SetSimulation(parameters);
        }

        public bool SetTargetPower(int watts)
        {
            return Model.SetTargetPower(watts);
        }

        public bool SetResistanceLevel(int level)
        {
            return Model.SetResistanceLevel(level);
        }

        /// <summary>App-driven shift (keyboard, touch), positive is harder; returns the new gear index.</summary>
        public int Shift(int steps)
        {
            return Model.Shift(steps);
        }

        public void SetRaceMode(bool enabled)
        {
            Model.SetRaceMode(enabled);
        }

        public void SetRiderMass(double riderKg, double bikeKg)
        {
            Model.SetRiderMass(riderKg, bikeKg);
        }
    }
}
