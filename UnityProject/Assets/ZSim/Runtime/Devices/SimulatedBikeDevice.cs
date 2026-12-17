#nullable enable
using ZSim.Core.Demo;
using ZSim.Core.Physics;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Session;
using ZSim.Core.Trainer;

namespace ZSim.Unity.Devices
{
    /// <summary>
    /// The demo bike behind the <see cref="IBikeDevice"/> seam: the core <see cref="SimulatedBike"/> ridden by a
    /// <see cref="VirtualRider"/> at a steady power with manual gears, on a manual clock the ride advances in fixed
    /// steps (deterministic from the seed). When no ride owns the clock the devices screen advances it in real time
    /// so its preview shows live numbers.
    /// </summary>
    public sealed class SimulatedBikeDevice : IBikeDevice
    {
        private readonly ManualClock clock = new ManualClock();
        private float realtimeAccumulatorMs;

        public SimulatedBikeDevice(int seed, float steadyPowerW, float ftpW, int initialGearIndex)
        {
            var profile = new SteadyPowerProfile(steadyPowerW);
            Rider = new VirtualRider(profile, XorShiftRandom.ForStream((ulong)seed, "demo-rider"), new VirtualRiderOptions { FtpW = ftpW, AutoShift = false });
            Bike = new SimulatedBike(clock, XorShiftRandom.ForStream((ulong)seed, "demo-link"), Rider, new SimulatedBikeOptions { RaceMode = true, InitialGearIndex = initialGearIndex });
            Bike.SetRiderMass(RiderSetup.Reference.RiderMassKg, RiderSetup.Reference.BikeMassKg);
        }

        public SimulatedBike Bike { get; }

        /// <summary>The demo bike's road model takes the same masses as a real one.</summary>
        public void SetMasses(double riderKg, double bikeKg)
        {
            Bike.SetRiderMass(riderKg, bikeKg);
        }

        public VirtualRider Rider { get; }

        public string DisplayName => "Demo bike (simulated)";

        public bool IsSimulated => true;

        public bool IsReady => true;

        public double NotificationPeriodS => Bike.Model.NotificationPeriodMs / 1000.0;

        public BikeGeneration Generation => BikeGeneration.Infinity;

        public int GearCount => Bike.Model.GearTable.Count;

        public bool HasGears => true;

        public int ChainringCount
        {
            get
            {
                int rings = 1;
                for (int i = 0; i < Bike.Model.GearTable.Count; i++)
                {
                    rings = System.Math.Max(rings, Bike.Model.GearTable[i].RingIndex);
                }

                return rings;
            }
        }

        /// <summary>The last telemetry notification read, for previews.</summary>
        public BikeSample LastSample { get; private set; }

        public int LastHeartRateBpm { get; private set; }

        public void Advance(int stepMs)
        {
            clock.Advance(stepMs);
            Bike.Update();
        }

        /// <summary>Real-time advance in whole bike steps, for the pairing preview when no ride drives the clock.</summary>
        public void AdvanceRealtime(float deltaS)
        {
            realtimeAccumulatorMs += deltaS * 1000f;
            int steps = 0;
            while (realtimeAccumulatorMs >= SimulatedBike.StepMs && steps < 25)
            {
                Advance(SimulatedBike.StepMs);
                realtimeAccumulatorMs -= SimulatedBike.StepMs;
                steps++;
            }

            if (steps == 25)
            {
                realtimeAccumulatorMs = 0f;
            }

            while (TryReadTelemetry(out _))
            {
            }

            while (TryReadHeartRate(out _))
            {
            }
        }

        public bool TryReadTelemetry(out BikeSample sample)
        {
            if (Bike.TryReadTelemetry(out SimulatedBikeTelemetry telemetry))
            {
                sample = new BikeSample(telemetry.PowerW, telemetry.CadenceRpm, telemetry.GearIndex, telemetry.GearRatio, telemetry.RingIndex, telemetry.SprocketIndex);
                LastSample = sample;
                return true;
            }

            sample = default;
            return false;
        }

        /// <summary>The demo bike has no handlebar: its rider's boosts are used by the ride (or the keyboard).</summary>
        public bool HasBoostButton => false;

        public bool TryReadBoostButton()
        {
            return false;
        }

        public bool TryReadHeartRate(out int bpm)
        {
            if (Bike.TryReadHeartRate(out HeartRateSample sample))
            {
                bpm = sample.Bpm;
                LastHeartRateBpm = bpm;
                return true;
            }

            bpm = 0;
            return false;
        }

        public int Shift(int steps)
        {
            return Bike.Shift(steps);
        }

        public void SetSimulation(IndoorBikeSimulationParameters parameters)
        {
            Bike.SetSimulation(parameters);
        }

        public bool SetTargetPower(int watts)
        {
            return Bike.SetTargetPower(watts);
        }

        public bool SetResistanceLevel(int level)
        {
            return Bike.SetResistanceLevel(level);
        }

        public double GearRatioAt(int gearIndex)
        {
            return gearIndex >= 0 && gearIndex < GearCount ? Bike.Model.GearTable[gearIndex].Ratio : 0.0;
        }
    }
}
