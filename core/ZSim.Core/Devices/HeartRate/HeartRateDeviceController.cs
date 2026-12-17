#nullable enable
using System;
using System.Threading.Tasks;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Protocol.HeartRate;

namespace ZSim.Core.Devices.HeartRate
{
    /// <summary>One heart-rate notification, time-stamped on arrival.</summary>
    public readonly struct HeartRateSample
    {
        public HeartRateSample(HeartRateMeasurement measurement, TimeSpan arrivalTime)
        {
            Measurement = measurement;
            ArrivalTime = arrivalTime;
        }

        public HeartRateMeasurement Measurement { get; }

        public TimeSpan ArrivalTime { get; }

        public int HeartRateBpm
        {
            get { return Measurement.HeartRateBpm; }
        }

        public HeartRateSensorContact SensorContact
        {
            get { return Measurement.SensorContact; }
        }
    }

    /// <summary>Settings of <see cref="HeartRateDeviceController"/>.</summary>
    public sealed class HeartRateControllerOptions : DeviceControllerOptions
    {
        /// <summary>A heart rate older than this is stale (5 s; sensors notify about once per second).</summary>
        public TimeSpan StaleAfter { get; set; } = TimeSpan.FromSeconds(5);

        /// <summary>Read the Battery Service (0x180F) when the sensor has it, and follow its notifications when it offers them.</summary>
        public bool ReadBatteryLevel { get; set; } = true;
    }

    /// <summary>
    /// Connects to any sensor with the standard Heart Rate Service (chest strap, armband, watch),
    /// subscribes to Heart Rate Measurement and, when present, reads the battery level. Reconnects like the bike.
    /// </summary>
    public sealed class HeartRateDeviceController : BleDeviceController
    {
        private readonly HeartRateControllerOptions options;
        private readonly TelemetryCache<HeartRateSample> samples;

        public HeartRateDeviceController(
            IBleConnector connector,
            IBleScanner? scanner,
            IDispatcher dispatcher,
            IClock clock,
            HeartRateControllerOptions? options = null,
            ReconnectPolicy? reconnectPolicy = null)
            : this(connector, scanner, dispatcher, clock, reconnectPolicy, options ?? new HeartRateControllerOptions())
        {
        }

        private HeartRateDeviceController(
            IBleConnector connector,
            IBleScanner? scanner,
            IDispatcher dispatcher,
            IClock clock,
            ReconnectPolicy? reconnectPolicy,
            HeartRateControllerOptions options)
            : base(connector, scanner, dispatcher, clock, options, reconnectPolicy)
        {
            this.options = options;
            samples = new TelemetryCache<HeartRateSample>(options.StaleAfter);
        }

        /// <summary>A sensor advertising the Heart Rate Service, seen while scanning.</summary>
        public event Action<BleAdvertisement>? SensorDiscovered;

        public event Action<HeartRateSample>? SampleReceived;

        public event Action<int>? BatteryLevelChanged;

        /// <summary>The sensor exposes the Battery Service (known after configuration).</summary>
        public bool HasBatteryService { get; private set; }

        /// <summary>Battery charge in percent; null when unknown.</summary>
        public int? BatteryLevelPercent { get; private set; }

        public bool IsStale
        {
            get { return samples.IsStale(Clock.Now); }
        }

        private protected override BleScanFilter ScanFilter
        {
            get { return new BleScanFilter(new[] { KnownUuids.HeartRateService }, null); }
        }

        public bool TryGetLatest(out HeartRateSample sample)
        {
            return samples.TryGetLatest(out sample);
        }

        private protected override void OnAdvertisement(BleAdvertisement advertisement)
        {
            SensorDiscovered?.Invoke(advertisement);
        }

        private protected override async Task ConfigureAsync(DeviceSession session)
        {
            GattServiceCollection services = session.Services;
            await ReadDeviceInformationAsync(session).ConfigureAwait(false);
            GattCharacteristic measurement = services.FindCharacteristic(KnownUuids.HeartRateService, KnownUuids.HeartRateMeasurement)
                ?? throw new UnsupportedDeviceException("The device has no Heart Rate Measurement (0x180D / 0x2A37).");
            await session.SubscribeAsync(measurement, indicate: false, OnMeasurement).ConfigureAwait(false);

            GattCharacteristic? battery = services.FindCharacteristic(KnownUuids.BatteryService, KnownUuids.BatteryLevel);
            HasBatteryService = battery != null;
            if (battery == null || !options.ReadBatteryLevel)
            {
                return;
            }

            byte[]? level = await TryReadAsync(session, battery).ConfigureAwait(false);
            if (level != null)
            {
                OnBatteryLevel(level, TimeSpan.Zero);
            }

            if (battery.CanNotify)
            {
                try
                {
                    await session.SubscribeAsync(battery, indicate: false, OnBatteryLevel).ConfigureAwait(false);
                }
                catch (Exception exception) when (session.IsActive && !(exception is OperationCanceledException))
                {
                    Report("Battery level notifications unavailable: " + exception.Message);
                }
            }
        }

        private void OnMeasurement(byte[] value, TimeSpan arrival)
        {
            if (!HeartRateMeasurementCodec.TryDecode(value, out HeartRateMeasurement measurement))
            {
                Report("Heart Rate Measurement frame of " + value.Length + " octets ignored.");
                return;
            }

            var sample = new HeartRateSample(measurement, arrival);
            samples.Update(sample, arrival);
            SampleReceived?.Invoke(sample);
        }

        private void OnBatteryLevel(byte[] value, TimeSpan arrival)
        {
            if (!BatteryLevelCodec.TryDecode(value, out int percent))
            {
                Report("Battery Level value ignored.");
                return;
            }

            if (BatteryLevelPercent != percent)
            {
                BatteryLevelPercent = percent;
                BatteryLevelChanged?.Invoke(percent);
            }
        }
    }
}
