#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Android;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.HeartRate;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Protocol.Dis;
using ZSim.Unity.App;
using ZSim.Unity.Devices.Android;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using ZSim.Core.Devices.Bridge;
using ZSim.Unity.Devices.Windows;
#endif

namespace ZSim.Unity.Devices
{
    /// <summary>A bike seen while scanning.</summary>
    public readonly struct BikeScanEntry
    {
        public BikeScanEntry(BleAdvertisement advertisement, BikeModel model)
        {
            Advertisement = advertisement;
            Model = model;
        }

        public BleAdvertisement Advertisement { get; }

        public BikeModel Model { get; }
    }

    /// <summary>
    /// App-level owner of the device layer: one <see cref="ZBikeDeviceController"/> and one
    /// <see cref="HeartRateDeviceController"/> on the platform's Bluetooth stack (<see cref="BlePlatform"/>), their
    /// dispatcher pumped on the main thread every frame, the demo bike that is always available, and the choice a
    /// ride sees through <see cref="ActiveBike"/>: the real bike when it is ready, else the demo bike when it was
    /// chosen. Survives scene loads; created on first use.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public sealed class DeviceManager : MonoBehaviour
    {
        public const int DemoSeed = 20261016;
        public const float DemoSteadyPowerW = 200f;
        public const float DemoFtpW = 220f;
        // Gear 10 of the demo bike's ladder (ratio 1.80): about 95 rpm at the speed the demo rider holds on the flat.
        public const int DemoInitialGearIndex = 9;

        /// <summary>Bikes a split-screen ride can hold at once.</summary>
        public const int MaxBikes = 4;
        private const string LastBikeKey = "zsim.devices.bike";
        private const string LastHeartRateKey = "zsim.devices.heartRate";

        private static DeviceManager? instance;
        private readonly QueuedDispatcher dispatcher = new QueuedDispatcher();
        private readonly StopwatchClock clock = new StopwatchClock();
        private readonly List<BikeScanEntry> bikeScan = new List<BikeScanEntry>();
        private readonly List<BleAdvertisement> heartRateScan = new List<BleAdvertisement>();
        private readonly HashSet<string> nearby = new HashSet<string>();
        private IDisposable? nearbyScan;
        private BleStack stack = null!;
        private ZBikeDevice realBike = null!;
        private SimulatedBikeDevice? demoBike;

        // Split screen: up to four bikes at once. Slot 0 is the single-rider controller above.
        private readonly List<ZBikeDeviceController> pool = new List<ZBikeDeviceController>(MaxBikes);
        private readonly List<ZBikeDevice> poolDevices = new List<ZBikeDevice>(MaxBikes);
        private readonly List<BleAdvertisement> lobbyScan = new List<BleAdvertisement>();
        private IDisposable? lobbyScanHandle;

        // The Bluetooth state the chip and the cards show, re-read at most twice a second (a few JNI calls).
        private const float ScanStatusPeriodS = 0.5f;
        private BluetoothScanStatus scanStatus = new BluetoothScanStatus(BluetoothScanState.Idle);
        private float scanStatusAt = float.NegativeInfinity;
        private float scanStartedAt;
        private float? rescannedAt;
        private bool rescannedBike;

        public static DeviceManager Instance
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("DeviceManager");
                    instance = go.AddComponent<DeviceManager>();
                }

                return instance;
            }
        }

        public static bool Exists => instance != null;

        public ZBikeDeviceController Bike { get; private set; } = null!;

        public HeartRateDeviceController HeartRate { get; private set; } = null!;

        public bool IsBluetoothAvailable => stack.IsAvailable;

        public string? BluetoothUnavailableReason => stack.UnavailableReason;

        /// <summary>Distinct Bluetooth devices heard since the current scan started (every advertiser, not only bikes): the proof that scanning works.</summary>
        public int NearbyCount => nearby.Count;

        /// <summary>
        /// What stops the scans from finding devices, or how they are doing: an off radio, a missing or refused
        /// permission, Location, a failed scan, the throttle's wait, a RESCAN just pressed. Re-read at most twice a second.
        /// </summary>
        public BluetoothScanStatus ScanStatus
        {
            get
            {
                float now = Time.unscaledTime;
                if (now - scanStatusAt >= ScanStatusPeriodS || now < scanStatusAt)
                {
                    scanStatusAt = now;
                    scanStatus = EvaluateScanStatus(now);
                }

                return scanStatus;
            }
        }

        /// <summary>Android 12+ asks for Nearby devices; Android 10 and 11 for location.</summary>
        public static bool UsesNearbyDevicesPermission => AndroidBlePermissions.Plan.UsesNearbyDevices;

        /// <summary>One line for the Bluetooth chip: the bridge state on Windows, the reason elsewhere; on Android the real state.</summary>
        public string BluetoothStatus
        {
            get
            {
                if (!stack.IsAvailable)
                {
                    return ScreenText(stack.UnavailableReason);
                }

                BluetoothScanStatus status = ScanStatus;
                if (status.IsProblem && status.State != BluetoothScanState.LocationSuggested && status.State != BluetoothScanState.WaitingToStart)
                {
                    return ChipText(status);
                }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
                BridgeClient? client = WindowsBleBridge.Instance != null ? WindowsBleBridge.Instance.Client : null;
                if (client != null)
                {
                    switch (client.State)
                    {
                        case BridgeClientState.Ready: return Loc.T("devices.bt.bridge_ready");
                        case BridgeClientState.Starting: return Loc.T("devices.bt.bridge_starting");
                        case BridgeClientState.Failed: return Loc.T("devices.bt.bridge_failed");
                        default: return Loc.T("devices.bt.bridge_state", client.State.ToString().ToLowerInvariant());
                    }
                }
#endif
                return Loc.T("devices.bt.on");
            }
        }

        /// <summary>Why this build has no Bluetooth, in the app language (null when it has); <see cref="BluetoothUnavailableReason"/> stays English for the log.</summary>
        public string? BluetoothUnavailableText => stack.IsAvailable ? null : ScreenText(stack.UnavailableReason);

        public IReadOnlyList<BikeScanEntry> BikeScanResults => bikeScan;

        public IReadOnlyList<BleAdvertisement> HeartRateScanResults => heartRateScan;

        public bool DemoBikeSelected { get; private set; }

        /// <summary>
        /// The bike controllers of a split-screen ride, created on first use: slot 0 is <see cref="Bike"/>, the
        /// other three are further controllers on the same Bluetooth stack. Any slot can hold any bike; the lobby
        /// decides who sits where.
        /// </summary>
        public IReadOnlyList<ZBikeDeviceController> BikePool
        {
            get
            {
                EnsurePool();
                return pool;
            }
        }

        /// <summary>ZBikes heard by the lobby scan.</summary>
        public IReadOnlyList<BleAdvertisement> LobbyScanResults => lobbyScan;

        public bool IsLobbyScanning => lobbyScanHandle != null;

        /// <summary>The bike of a pool slot behind the ride's seam (no heart rate: straps stay out of split-screen rides).</summary>
        public IBikeDevice PoolDevice(int slot)
        {
            EnsurePool();
            return poolDevices[slot];
        }

        /// <summary>The simulated bike, created on first use with the demo ride's seed and rider.</summary>
        public SimulatedBikeDevice DemoBike => demoBike ??= new SimulatedBikeDevice(DemoSeed, DemoSteadyPowerW, DemoFtpW, DemoInitialGearIndex);

        /// <summary>What a ride pedals on: the real bike when ready, else the demo bike when chosen, else nothing.</summary>
        public IBikeDevice? ActiveBike => Bike.State == ConnectionState.Ready ? realBike : DemoBikeSelected ? DemoBike : null;

        /// <summary>Set by a ride while it drives the demo bike's clock; the manager then stops advancing it in real time.</summary>
        public bool RideOwnsDemoBike { get; set; }

        /// <summary>The rider's connection attempts on the bike, for the scan rows.</summary>
        public ConnectAttempts BikeAttempts { get; } = new ConnectAttempts();

        /// <summary>The rider's connection attempts on the heart-rate strap, for the scan rows.</summary>
        public ConnectAttempts HeartRateAttempts { get; } = new ConnectAttempts();

        public bool IsBikeReconnecting => Bike.State == ConnectionState.Lost || (Bike.ReconnectAttempt > 0 && Bike.State != ConnectionState.Ready);

        public bool IsHeartRateReconnecting => HeartRate.State == ConnectionState.Lost || (HeartRate.ReconnectAttempt > 0 && HeartRate.State != ConnectionState.Ready);

        /// <summary>Raised on the main thread whenever a state, a scan list or the bike choice changes.</summary>
        public event Action? Changed;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            DontDestroyOnLoad(gameObject);
            stack = BlePlatform.Create();
            Bike = new ZBikeDeviceController(stack.Connector, stack.Scanner, dispatcher, clock);
            HeartRate = new HeartRateDeviceController(stack.Connector, stack.Scanner, dispatcher, clock);
            realBike = new ZBikeDevice(Bike, HeartRate);
            Bike.BikeDiscovered += OnBikeDiscovered;
            Bike.StateChanged += state =>
            {
                BikeAttempts.Observe(state, Bike.LastError);
                RaiseChanged();
            };
            Bike.Diagnostic += message => LogBike("bike: ", message);
            Bike.Refused += (id, refusal) => OnRefused("bike: ", id, refusal);
            HeartRate.SensorDiscovered += OnSensorDiscovered;
            HeartRate.StateChanged += state =>
            {
                HeartRateAttempts.Observe(state, HeartRate.LastError);
                RaiseChanged();
            };
            HeartRate.Diagnostic += message => ZSimRuntime.Log.Debug("Devices", "heart rate: " + message);
            ZSimRuntime.Log.Info("Devices", stack.IsAvailable ? "Bluetooth stack ready" : stack.UnavailableReason!);
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (WindowsBleBridge.Instance != null && WindowsBleBridge.Instance.Client != null)
            {
                WindowsBleBridge.Instance.Client.StateChanged += _ => RaiseChanged();
            }
#endif
        }

        private void Update()
        {
            using (CoreThreadScope.Enter())
            {
                dispatcher.Pump();
                Bike.Tick();
                HeartRate.Tick();
                for (int i = 1; i < pool.Count; i++)
                {
                    pool[i].Tick();
                }
            }

            if (DemoBikeSelected && !RideOwnsDemoBike)
            {
                DemoBike.AdvanceRealtime(Time.deltaTime);
            }
        }

        private void OnDestroy()
        {
            StopNearbyCount();
            lobbyScanHandle?.Dispose();
            lobbyScanHandle = null;
            if (instance == this)
            {
                instance = null;
            }
        }

        private void EnsurePool()
        {
            if (pool.Count > 0)
            {
                return;
            }

            pool.Add(Bike);
            poolDevices.Add(new ZBikeDevice(Bike, null));
            for (int i = 1; i < MaxBikes; i++)
            {
                int slot = i;
                var controller = new ZBikeDeviceController(stack.Connector, stack.Scanner, dispatcher, clock);
                controller.StateChanged += _ => RaiseChanged();
                controller.Diagnostic += message => LogBike("bike " + (slot + 1) + ": ", message);
                controller.Refused += (id, refusal) => OnRefused("bike " + (slot + 1) + ": ", id, refusal);
                pool.Add(controller);
                poolDevices.Add(new ZBikeDevice(controller, null));
            }
        }

        /// <summary>
        /// The lobby's scan: every ZBike in the air, kept running while bikes connect (the single-bike scan
        /// stops at the first connection). Results in <see cref="LobbyScanResults"/>.
        /// </summary>
        public void StartLobbyScan()
        {
            EnsurePool();
            if (!stack.IsAvailable || lobbyScanHandle != null)
            {
                RaiseChanged();
                return;
            }

            Guard("stop bike scan", Bike.StopScan);
            Guard("stop heart rate scan", HeartRate.StopScan);
            StopNearbyCount();
            lobbyScan.Clear();
            Guard("lobby scan", () =>
            {
                lobbyScanHandle = stack.Scanner.StartScan(ZBikeDeviceController.TrainerScanFilter(), advertisement =>
                {
                    if (!ZBikeDeviceController.IsTrainerCandidate(advertisement) || RefusalOf(advertisement.PlatformId) != BikeRefusal.None)
                    {
                        return;
                    }

                    for (int i = 0; i < lobbyScan.Count; i++)
                    {
                        if (lobbyScan[i].PlatformId == advertisement.PlatformId)
                        {
                            lobbyScan[i] = advertisement;
                            return;
                        }
                    }

                    lobbyScan.Add(advertisement);
                    ZSimRuntime.Log.Info("Devices", "lobby: heard " + advertisement.LocalName + " [" + advertisement.PlatformId + "] " + advertisement.Rssi + " dBm");
                    RaiseChanged();
                });
            });
            RaiseChanged();
        }

        public void StopLobbyScan()
        {
            lobbyScanHandle?.Dispose();
            lobbyScanHandle = null;
            lobbyScan.Clear();
            RaiseChanged();
        }

        /// <summary>The pool slot connected (or connecting) to a bike, -1 when none is.</summary>
        public int PoolSlotOf(string platformId)
        {
            for (int i = 0; i < pool.Count; i++)
            {
                ConnectionState state = pool[i].State;
                if (pool[i].PlatformId == platformId && state != ConnectionState.Idle && state != ConnectionState.Disconnected && state != ConnectionState.Scanning)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Connects a heard bike on the first free pool slot; returns the slot, or -1 when all four are taken.</summary>
        public int ConnectPoolBike(BleAdvertisement advertisement)
        {
            EnsurePool();
            int taken = PoolSlotOf(advertisement.PlatformId);
            if (taken >= 0)
            {
                return taken;
            }

            for (int i = 0; i < pool.Count; i++)
            {
                ZBikeDeviceController controller = pool[i];
                if (controller.State != ConnectionState.Idle && controller.State != ConnectionState.Disconnected && controller.State != ConnectionState.Scanning)
                {
                    continue;
                }

                int slot = i;
                Guard("connect bike " + (slot + 1), () =>
                {
                    controller.StopScan();
                    controller.Connect(advertisement.PlatformId, advertisement.LocalName);
                });
                ZSimRuntime.Log.Info("Devices", "lobby: connecting " + advertisement.LocalName + " [" + advertisement.PlatformId + "] on slot " + (slot + 1));
                if (slot == 0)
                {
                    DemoBikeSelected = false;
                }

                RaiseChanged();
                return slot;
            }

            return -1;
        }

        public void DisconnectPoolBike(int slot)
        {
            if (slot < 0 || slot >= pool.Count)
            {
                return;
            }

            ZBikeDeviceController controller = pool[slot];
            if (controller.State == ConnectionState.Idle || controller.State == ConnectionState.Disconnected)
            {
                return;
            }

            Guard("disconnect bike " + (slot + 1), () => _ = controller.DisconnectAsync());
            RaiseChanged();
        }

        /// <summary>
        /// Why a trainer was refused this session (not a Zycle device, no Fitness Machine Service), by any of the bike
        /// controllers; <see cref="BikeRefusal.None"/> when it never was or was accepted since.
        /// </summary>
        public BikeRefusal RefusalOf(string? platformId)
        {
            BikeRefusal refusal = Bike.RefusalOf(platformId);
            for (int i = 0; i < pool.Count && refusal == BikeRefusal.None; i++)
            {
                refusal = pool[i].RefusalOf(platformId);
            }

            return refusal;
        }

        // A refused trainer leaves the lobby's list and is not heard there again; the Devices list greys it out.
        private void OnRefused(string prefix, string platformId, BikeRefusal refusal)
        {
            ZSimRuntime.Log.Info("Devices", prefix + "refused [" + platformId + "]: " + refusal);
            lobbyScan.RemoveAll(advertisement => advertisement.PlatformId == platformId);
            RaiseChanged();
        }

        /// <summary>
        /// The bike card's RESCAN: asks for the Bluetooth permissions (a prompt that never came back is asked
        /// again), then stops the bike scan, clears its list and starts it over, with the OS scan restarted on Android even
        /// when its filters are unchanged. A denial goes to <paramref name="onDenied"/> and the scan is left as it was.
        /// </summary>
        public void RescanBike(Action<IReadOnlyList<string>>? onDenied = null, Action? onGranted = null)
        {
            Rescan(true, onDenied, onGranted);
        }

        /// <summary>The heart-rate card's RESCAN: as <see cref="RescanBike"/> for the heart-rate scan.</summary>
        public void RescanHeartRate(Action<IReadOnlyList<string>>? onDenied = null, Action? onGranted = null)
        {
            Rescan(false, onDenied, onGranted);
        }

        private void Rescan(bool bike, Action<IReadOnlyList<string>>? onDenied, Action? onGranted)
        {
            ZSimRuntime.Log.Info("Devices", "RESCAN " + (bike ? "bike" : "heart rate") + " (" + ScanStatus + ")");
            if (!stack.IsAvailable)
            {
                RaiseChanged();
                return;
            }

            AndroidBle.RequestPermissions(
                () =>
                {
                    onGranted?.Invoke();
                    RestartScan(bike);
                },
                denied =>
                {
                    ZSimRuntime.Log.Info("Devices", "RESCAN: Bluetooth permissions refused (" + string.Join(", ", denied) + ")");
                    scanStatusAt = float.NegativeInfinity;
                    onDenied?.Invoke(denied);
                    RaiseChanged();
                },
                fromTap: true);
        }

        private void RestartScan(bool bike)
        {
            Guard(bike ? "rescan bike" : "rescan heart rate", () =>
            {
                if (bike)
                {
                    Bike.StopScan();
                    bikeScan.Clear();
                    if (Bike.State == ConnectionState.Idle || Bike.State == ConnectionState.Disconnected)
                    {
                        Bike.StartScan();
                        StartNearbyCount();
                    }
                }
                else
                {
                    HeartRate.StopScan();
                    heartRateScan.Clear();
                    if (HeartRate.State == ConnectionState.Idle || HeartRate.State == ConnectionState.Disconnected)
                    {
                        HeartRate.StartScan();
                    }
                }

                // The shared Android scan starts over even when its filters did not change (else nothing restarts).
                AndroidBle.Client?.RestartScan();
            });
            rescannedAt = Time.unscaledTime;
            rescannedBike = bike;
            scanStatusAt = float.NegativeInfinity;
            RaiseChanged();
        }

        /// <summary>The last RESCAN was the bike card's (false: the heart-rate card's): the card that shows "Search restarted".</summary>
        public bool LastRescanWasBike => rescannedBike;

        public void StartBikeScan()
        {
            if (stack.IsAvailable)
            {
                Guard("bike scan", () =>
                {
                    if (Bike.State == ConnectionState.Idle || Bike.State == ConnectionState.Disconnected)
                    {
                        bikeScan.Clear();
                        Bike.StartScan();
                        StartNearbyCount();
                    }
                });
            }

            RaiseChanged();
        }

        public void StopBikeScan()
        {
            Guard("stop bike scan", Bike.StopScan);
            StopNearbyCount();
            RaiseChanged();
        }

        /// <summary>Stops every scan (bike, heart rate, nearby count): scans run only while the Devices screen is open, never during a ride.</summary>
        public void StopScans()
        {
            Guard("stop bike scan", Bike.StopScan);
            Guard("stop heart rate scan", HeartRate.StopScan);
            StopNearbyCount();
            lobbyScanHandle?.Dispose();
            lobbyScanHandle = null;
            RaiseChanged();
        }

        /// <summary>An unfiltered scan beside the bike scan, only to count what is in the air (the screen shows the number).</summary>
        private void StartNearbyCount()
        {
            StopNearbyCount();
            nearby.Clear();
            scanStartedAt = Time.unscaledTime;
            Guard("nearby count", () =>
            {
                nearbyScan = stack.Scanner.StartScan(new BleScanFilter(null, null), advertisement =>
                {
                    if (nearby.Add(advertisement.PlatformId))
                    {
                        if (nearby.Count <= 3 || nearby.Count % 10 == 0)
                        {
                            ZSimRuntime.Log.Info("Devices", "nearby: " + nearby.Count + " devices (" + (advertisement.LocalName ?? "no name") + " " + advertisement.Rssi + " dBm)");
                        }

                        RaiseChanged();
                    }
                });
            });
        }

        private void StopNearbyCount()
        {
            nearbyScan?.Dispose();
            nearbyScan = null;
        }

        public void ConnectBike(string platformId, string? advertisedName)
        {
            StopNearbyCount();
            BikeAttempts.Started(platformId);
            Guard("connect bike", () =>
            {
                Bike.StopScan();
                Bike.Connect(platformId, advertisedName);
                PlayerPrefs.SetString(LastBikeKey, platformId);
            });
            if (!ConnectAttempts.IsBusy(Bike.State) && Bike.State != ConnectionState.Ready)
            {
                // Connect refused to start (another link open): the row says so instead of doing nothing.
                BikeAttempts.Observe(ConnectionState.Disconnected, Bike.LastError);
            }
            DemoBikeSelected = false;
            RaiseChanged();
        }

        public void DisconnectBike()
        {
            BikeAttempts.Cancelled();
            Guard("disconnect bike", () => _ = Bike.DisconnectAsync());
            RaiseChanged();
        }

        public void ForgetBike()
        {
            DisconnectBike();
            PlayerPrefs.DeleteKey(LastBikeKey);
            RaiseChanged();
        }

        public void StartHeartRateScan()
        {
            if (stack.IsAvailable)
            {
                Guard("heart rate scan", () =>
                {
                    if (HeartRate.State == ConnectionState.Idle || HeartRate.State == ConnectionState.Disconnected)
                    {
                        heartRateScan.Clear();
                        HeartRate.StartScan();
                    }
                });
            }

            RaiseChanged();
        }

        public void ConnectHeartRate(string platformId, string? advertisedName)
        {
            HeartRateAttempts.Started(platformId);
            Guard("connect heart rate", () =>
            {
                HeartRate.StopScan();
                HeartRate.Connect(platformId, advertisedName);
                PlayerPrefs.SetString(LastHeartRateKey, platformId);
            });
            if (!ConnectAttempts.IsBusy(HeartRate.State) && HeartRate.State != ConnectionState.Ready)
            {
                HeartRateAttempts.Observe(ConnectionState.Disconnected, HeartRate.LastError);
            }
            RaiseChanged();
        }

        public void DisconnectHeartRate()
        {
            HeartRateAttempts.Cancelled();
            Guard("disconnect heart rate", () => _ = HeartRate.DisconnectAsync());
            RaiseChanged();
        }

        public void ForgetHeartRate()
        {
            DisconnectHeartRate();
            PlayerPrefs.DeleteKey(LastHeartRateKey);
            RaiseChanged();
        }

        /// <summary>Rides on the simulated bike until a real bike is ready or the demo bike is forgotten.</summary>
        public void UseDemoBike()
        {
            DemoBikeSelected = true;
            ZSimRuntime.Log.Info("Devices", "demo bike selected");
            RaiseChanged();
        }

        public void ForgetDemoBike()
        {
            DemoBikeSelected = false;
            RaiseChanged();
        }

        private BluetoothScanStatus EvaluateScanStatus(float now)
        {
            AndroidBluetoothState? android = null;
            AndroidScanActivity? activity = null;
            if (stack.IsAvailable && AndroidBle.IsAvailable)
            {
                android = AndroidBle.QueryBluetoothState();
                activity = AndroidBle.Client?.ScanActivity;
            }

            bool scanning = Bike.State == ConnectionState.Scanning || HeartRate.State == ConnectionState.Scanning || nearbyScan != null || lobbyScanHandle != null;
            TimeSpan? sinceRescan = rescannedAt.HasValue ? TimeSpan.FromSeconds(now - rescannedAt.Value) : (TimeSpan?)null;
            BluetoothScanStatus status = BluetoothScanStatus.Evaluate(
                stack.IsAvailable, stack.UnavailableReason, android, activity, scanning, nearby.Count, TimeSpan.FromSeconds(now - scanStartedAt), sinceRescan);
            if (status.State != scanStatus.State)
            {
                ZSimRuntime.Log.Info("Devices", "Bluetooth: " + status);
            }

            return status;
        }

        /// <summary>The chip's short words for a Bluetooth state, in the app language.</summary>
        public static string ChipText(BluetoothScanStatus status)
        {
            switch (status.State)
            {
                case BluetoothScanState.Unavailable: return ScreenText(status.Detail);
                case BluetoothScanState.NoBluetoothLe: return Loc.T("devices.bt.no_le");
                case BluetoothScanState.Off: return Loc.T("devices.chip.off");
                case BluetoothScanState.TurningOn: return Loc.T("devices.bt.turning_on");
                case BluetoothScanState.PermissionPending: return Loc.T("devices.chip.permission_pending");
                case BluetoothScanState.PermissionRefused: return Loc.T("devices.chip.permission_refused");
                case BluetoothScanState.LocationNeeded: return Loc.T("devices.chip.location_off");
                case BluetoothScanState.ScanFailed: return Loc.T("devices.chip.scan_failed");
                default: return Loc.T("devices.bt.on");
            }
        }

        /// <summary>
        /// The bike card's status line for a Bluetooth state; null when there is nothing to say about
        /// Bluetooth and the bike's own state decides.
        /// </summary>
        public string? StatusLine(BluetoothScanStatus status, bool bikeFound)
        {
            switch (status.State)
            {
                case BluetoothScanState.Unavailable: return ScreenText(status.Detail);
                case BluetoothScanState.NoBluetoothLe: return Loc.T("devices.bt.no_le");
                case BluetoothScanState.Off: return Loc.T("devices.bt.off");
                case BluetoothScanState.TurningOn: return Loc.T("devices.bt.turning_on");
                case BluetoothScanState.PermissionPending: return Loc.T(UsesNearbyDevicesPermission ? "devices.bt.allow_nearby" : "devices.bt.allow_location");
                case BluetoothScanState.PermissionRefused: return Loc.T("devices.status.denied");
                case BluetoothScanState.LocationNeeded: return Loc.T("devices.bt.location_off");
                case BluetoothScanState.ScanFailed: return Loc.T("devices.status.scan_failed");
                case BluetoothScanState.WaitingToStart:
                    return status.Seconds > 0 ? Loc.T("devices.status.waiting", status.Seconds) : Loc.T("devices.status.waiting_android");
                case BluetoothScanState.LocationSuggested: return Loc.T("devices.status.location_hint");
                case BluetoothScanState.Restarted when rescannedBike: return Loc.T("devices.status.restarted", NearbyCount);
                case BluetoothScanState.Restarted:
                case BluetoothScanState.Scanning:
                    return Bike.State == ConnectionState.Scanning
                        ? Loc.T(bikeFound ? "devices.status.scanning" : "devices.status.scanning_nobike", NearbyCount)
                        : null;
                default: return null;
            }
        }

        /// <summary>A connection state for the screens, in the app language.</summary>
        public static string Describe(ConnectionState state)
        {
            switch (state)
            {
                case ConnectionState.Idle: return Loc.T("devices.state.idle");
                case ConnectionState.Scanning: return Loc.T("devices.state.scanning");
                case ConnectionState.Connecting: return Loc.T("devices.state.connecting");
                case ConnectionState.Discovering: return Loc.T("devices.state.discovering");
                case ConnectionState.Configuring: return Loc.T("devices.state.configuring");
                case ConnectionState.Ready: return Loc.T("devices.state.ready");
                case ConnectionState.Lost: return Loc.T("devices.state.lost");
                case ConnectionState.Disconnected: return Loc.T("devices.state.disconnected");
                default: return state.ToString();
            }
        }

        /// <summary>
        /// The Bluetooth sentences other layers write in English (the stack's unavailable reasons, the Android chip line)
        /// by key: a known one in the app language, anything else (a plugin error) unchanged.
        /// </summary>
        private static readonly Dictionary<string, string> ScreenKeys = new Dictionary<string, string>
        {
            { NoBleScanner.Reason, "devices.bt.no_stack" },
            { BlePlatform.BridgeMissingReason, "devices.bt.bridge_missing" },
            { AndroidBle.EditorUnavailableReason, "devices.bt.android_editor" },
            { AndroidBle.PlatformUnavailableReason, "devices.bt.android_only" },
            { "This phone has no Bluetooth LE", "devices.bt.no_le" },
            { "Bluetooth is off · turn it on to find your bike", "devices.bt.off" },
            { "Bluetooth is turning on…", "devices.bt.turning_on" },
            { "Allow Nearby devices to find your bike", "devices.bt.allow_nearby" },
            { "Allow location to find your bike (Android 10 and 11 need it for Bluetooth)", "devices.bt.allow_location" },
            { "Turn on Location to find your bike (Android 10 and 11 need it for Bluetooth)", "devices.bt.location_off" },
            { "Bluetooth on", "devices.bt.on" },
        };

        private const string UnavailablePrefix = "Bluetooth unavailable: ";

        /// <summary>A Bluetooth status or reason written in English elsewhere, in the app language when it is a known sentence.</summary>
        public static string ScreenText(string? english)
        {
            if (string.IsNullOrEmpty(english))
            {
                return string.Empty;
            }

            if (ScreenKeys.TryGetValue(english!, out string key))
            {
                return Loc.T(key);
            }

            if (english!.StartsWith(UnavailablePrefix, StringComparison.Ordinal))
            {
                return Loc.T("devices.bt.unavailable", ScreenText(english.Substring(UnavailablePrefix.Length)));
            }

            return english;
        }

        /// <summary>For the PlayMode tests: a bike advert as if the scan had heard it.</summary>
        public void HearBikeForTests(BleAdvertisement advertisement, BikeModel model) => OnBikeDiscovered(advertisement, model);

        private void OnBikeDiscovered(BleAdvertisement advertisement, BikeModel model)
        {
            for (int i = 0; i < bikeScan.Count; i++)
            {
                if (bikeScan[i].Advertisement.PlatformId == advertisement.PlatformId)
                {
                    bikeScan[i] = new BikeScanEntry(advertisement, model);
                    RaiseChanged();
                    return;
                }
            }

            bikeScan.Add(new BikeScanEntry(advertisement, model));
            RaiseChanged();
        }

        private void OnSensorDiscovered(BleAdvertisement advertisement)
        {
            for (int i = 0; i < heartRateScan.Count; i++)
            {
                if (heartRateScan[i].PlatformId == advertisement.PlatformId)
                {
                    heartRateScan[i] = advertisement;
                    RaiseChanged();
                    return;
                }
            }

            heartRateScan.Add(advertisement);
            RaiseChanged();
        }

        private static void Guard(string what, Action action)
        {
            using (CoreThreadScope.Enter())
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    ZSimRuntime.Log.Warning("Devices", what + ": " + e.Message);
                }
            }
        }

        /// <summary>Raises <see cref="Changed"/> on the main thread, posting it there when called from another thread.</summary>
        private void RaiseChanged()
        {
            if (ZSimRuntime.MainThread.IsOwnerThread)
            {
                Changed?.Invoke();
            }
            else
            {
                ZSimRuntime.MainThread.Post(() => Changed?.Invoke());
            }
        }

        // The masses in use and lost button presses go to the release log (Info); the rest of the bike's chatter is Debug.
        private static void LogBike(string prefix, string message)
        {
            if (message.StartsWith("Set Masses", StringComparison.Ordinal) || message.StartsWith("Button Event", StringComparison.Ordinal))
            {
                ZSimRuntime.Log.Info("Devices", prefix + message);
            }
            else
            {
                ZSimRuntime.Log.Debug("Devices", prefix + message);
            }
        }
    }
}
