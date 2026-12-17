#nullable enable
using System;
using ZSim.Core.Devices;
using ZSim.Core.Devices.HeartRate;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Protocol.Zycle;
using ZSim.Core.Trainer;

namespace ZSim.Unity.Devices
{
    /// <summary>
    /// A real ZBike behind the <see cref="IBikeDevice"/> seam: telemetry and gear state come from
    /// <see cref="ZBikeDeviceController"/> (new samples by arrival time), heart rate from the sensor controller, and
    /// control calls go out as fire-and-forget commands (the controller queues and reports them).
    /// </summary>
    public sealed class ZBikeDevice : IBikeDevice
    {
        private readonly ZBikeDeviceController bike;
        private readonly HeartRateDeviceController? heartRate;
        private TimeSpan lastTelemetry = TimeSpan.MinValue;
        private TimeSpan lastHeartRate = TimeSpan.MinValue;
        private int pendingBoostPresses;

        public ZBikeDevice(ZBikeDeviceController bike, HeartRateDeviceController? heartRate)
        {
            this.bike = bike ?? throw new ArgumentNullException(nameof(bike));
            this.heartRate = heartRate;
            bike.ButtonPressed += OnButtonPressed;
        }

        public string DisplayName => bike.ProductName ?? bike.AdvertisedName ?? bike.Model.ToString();

        public bool IsSimulated => false;

        public bool IsReady => bike.State == ConnectionState.Ready;

        public double NotificationPeriodS => bike.NominalTelemetryPeriod.TotalSeconds;

        // Only the Cw byte depends on it: K = Cw x 0.01 on a ZBike 2.0 before V1.16, half that everywhere else.
        public BikeGeneration Generation => bike.Capabilities?.AeroHalfFactor == false ? BikeGeneration.ZBike20 : BikeGeneration.Infinity;

        public int GearCount => bike.GearTable?.Count ?? 0;

        // A bike with gears whose table could not be read (no answer to Get Cogs) is shown without a gear, never with a guessed one.
        public bool HasGears => bike.Capabilities?.HasGears == true && bike.GearTable != null;

        public int ChainringCount => bike.GearTable?.ChainringCount ?? 1;

        public void Advance(int stepMs)
        {
        }

        public bool TryReadTelemetry(out BikeSample sample)
        {
            if (bike.TryGetTelemetry(out BikeTelemetry telemetry) && telemetry.ArrivalTime != lastTelemetry)
            {
                lastTelemetry = telemetry.ArrivalTime;
                // The core table and GearState are 1-based; the ride and HUD use 0-based gear indices.
                GearState? gear = bike.CurrentGear;
                int gearIndex = (gear?.TableIndex ?? 1) - 1;
                sample = new BikeSample(
                    telemetry.PowerW ?? 0,
                    (int)Math.Round(telemetry.CadenceRpm ?? 0.0),
                    gearIndex,
                    gear?.Ratio ?? GearRatioAt(gearIndex),
                    gear?.Chainring ?? 1,
                    gear?.Sprocket ?? gearIndex + 1,
                    AgeMs(telemetry.ArrivalTime),
                    NotificationPeriodS);
                return true;
            }

            sample = default;
            return false;
        }

        // The arrival on the device clock, as an age the ride subtracts from its own clock: a sample read a frame late
        // keeps its arrival time. Capped at 2 s: older than that, the link is down or the ride was paused.
        private int AgeMs(TimeSpan arrival)
        {
            double ms = (bike.Now - arrival).TotalMilliseconds;
            return ms > 0.0 ? (int)Math.Min(ms, 2000.0) : 0;
        }

        public bool TryReadHeartRate(out int bpm)
        {
            if (heartRate != null && heartRate.TryGetLatest(out HeartRateSample sample) && sample.ArrivalTime != lastHeartRate)
            {
                lastHeartRate = sample.ArrivalTime;
                bpm = sample.HeartRateBpm;
                return true;
            }

            bpm = 0;
            return false;
        }

        public bool HasBoostButton => bike.HasButtonEvents;

        public bool TryReadBoostButton()
        {
            if (pendingBoostPresses <= 0)
            {
                return false;
            }

            System.Threading.Interlocked.Decrement(ref pendingBoostPresses);
            return true;
        }

        public void SetMasses(double riderKg, double bikeKg)
        {
            using (CoreThreadScope.Enter())
            {
                _ = bike.SetMassesAsync(riderKg, bikeKg);
            }
        }

        /// <summary>
        /// A real press mapped to Enable (0x56) is the boost button; a Virtual Button Press (an app pressing
        /// for the rider) never is. Thumbs up (0x57) is logged; the menu functions go to <see cref="BikeMenuInput"/>.
        /// </summary>
        private void OnButtonPressed(ZycleButtonEvent press)
        {
            if (press.Source != ZycleButtonSource.Button)
            {
                return;
            }

            BikeMenuInput.Enqueue(press);

            if (press.Function == ZycleButtonFunction.Enable)
            {
                System.Threading.Interlocked.Increment(ref pendingBoostPresses);
            }
            else if (press.Function == ZycleButtonFunction.ThumbsUp)
            {
                ZSimRuntime.Log.Info("Devices", "bike: thumbs up (" + press + ")");
            }
        }

        public int Shift(int steps)
        {
            int current = (bike.CurrentGear?.TableIndex ?? 1) - 1;
            int target = Math.Clamp(current + steps, 0, Math.Max(0, GearCount - 1));
            using (CoreThreadScope.Enter())
            {
                _ = bike.ShiftToAsync(target + 1);
            }

            return target;
        }

        public void SetSimulation(IndoorBikeSimulationParameters parameters)
        {
            using (CoreThreadScope.Enter())
            {
                _ = bike.SetSimulationAsync(parameters.GradePercent, parameters.WindSpeedMps, parameters.Crr, parameters.CwKgPerM);
            }
        }

        public bool SetTargetPower(int watts)
        {
            using (CoreThreadScope.Enter())
            {
                _ = bike.SetTargetPowerAsync(watts);
            }

            return true;
        }

        public bool SetResistanceLevel(int level)
        {
            using (CoreThreadScope.Enter())
            {
                _ = bike.SetResistanceAsync(level);
            }

            return true;
        }

        public double GearRatioAt(int gearIndex)
        {
            return bike.GearTable != null && gearIndex >= 0 && gearIndex < bike.GearTable.Count ? bike.GearTable.GetRatio(gearIndex + 1) : 0.0;
        }
    }
}
