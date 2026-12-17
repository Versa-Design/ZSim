#nullable enable
using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Android;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.HeartRate;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Protocol.Dis;
using ZSim.Unity.App;
using ZSim.Unity.Devices.Android;

namespace ZSim.Unity.Devices
{
    /// <summary>
    /// The Devices screen on top of <see cref="DeviceManager"/>: the smart
    /// bike card (scan list with model badge, signal bars and Connect; the demo bike row that is always there), the
    /// heart-rate card, the connected panels (model, firmware and serial from the Device Information Service, live
    /// power/cadence or bpm, Disconnect, Forget, Bike setup pages) and the Reconnecting badge. Everything is wired
    /// by the scene builder (MenuSetup); rows are clones of an inactive template.
    /// </summary>
    public sealed class DevicesScreen : MonoBehaviour
    {
        private static readonly string[] SetupTabs = { "devices.setup.gears.title" };

        [Header("Header")]
        [SerializeField] private Button? back;
        [SerializeField] private TMP_Text? bluetoothChip;

        [Header("Smart bike")]
        [SerializeField] private Button? bikeRescan;
        [SerializeField] private TMP_Text? bikeStatus;
        [SerializeField] private RectTransform? bikeList;
        [SerializeField] private GameObject? bikeRowTemplate;
        [SerializeField] private Button? demoUse;
        [SerializeField] private TMP_Text? demoUseLabel;
        [SerializeField] private TMP_Text? bikeHint;

        [Header("Bike connected")]
        [SerializeField] private GameObject? bikeCard;
        [SerializeField] private GameObject? heartRateCard;
        [SerializeField] private GameObject? bikePanel;
        [SerializeField] private TMP_Text? bikeName;
        [SerializeField] private TMP_Text? bikeBadge;
        [SerializeField] private TMP_Text? bikeMeta;
        [SerializeField] private TMP_Text? bikeState;
        [SerializeField] private TMP_Text? bikePower;
        [SerializeField] private TMP_Text? bikeCadence;
        [SerializeField] private GameObject? bikeReconnecting;
        [SerializeField] private Button? bikeSetup;
        [SerializeField] private Button? bikeDisconnect;
        [SerializeField] private Button? bikeForget;

        [Header("Bike setup")]
        [SerializeField] private GameObject? setupPanel;
        [SerializeField] private Button[] setupTabs = Array.Empty<Button>();
        [SerializeField] private TMP_Text? setupTitle;
        [SerializeField] private TMP_Text? setupBody;
        [SerializeField] private Button? setupBack;

        [Header("Heart rate")]
        [SerializeField] private Button? heartRateRescan;
        [SerializeField] private TMP_Text? heartRateStatus;
        [SerializeField] private RectTransform? heartRateList;
        [SerializeField] private GameObject? heartRateRowTemplate;
        [SerializeField] private GameObject? heartRatePanel;
        [SerializeField] private TMP_Text? heartRateName;
        [SerializeField] private TMP_Text? heartRateMeta;
        [SerializeField] private TMP_Text? heartRateBpm;
        [SerializeField] private GameObject? heartRateReconnecting;
        [SerializeField] private Button? heartRateDisconnect;
        [SerializeField] private Button? heartRateForget;

        [Header("Bluetooth permission and diagnostics")]
        [SerializeField] private GameObject? permissionPanel;
        [SerializeField] private TMP_Text? permissionText;
        [SerializeField] private Button? permissionRetry;
        [SerializeField] private Button? permissionClose;
        [SerializeField] private Button? diagnosticsToggle;
        [SerializeField] private GameObject? diagnosticsPanel;
        [SerializeField] private TMP_Text? diagnosticsStatus;
        [SerializeField] private TMP_Text? diagnosticsText;
        [SerializeField] private Button? diagnosticsClose;

        private readonly ScanRows bikeSet = new ScanRows();
        private readonly ScanRows heartRateSet = new ScanRows();
        private readonly List<string> goneIds = new List<string>();
        private float nextPreview;
        private float nextDiagnostics;
        private long diagnosticsVersion = -1;
        private bool diagnosticsOpen;
        private bool permissionOpen;
        private IReadOnlyList<string> deniedPermissions = Array.Empty<string>();
        private float nextStatus;
        private float laidOutWidth = -1f;
        private bool layoutSample;
        private Color statusColour = new Color(1f, 1f, 1f, 0.72f);

        // The two columns at full size and the margins (MenuSetup.CreateDevices); below 1912 units of canvas width
        // (an aspect of about 1.76, so 16:10 and 4:3) both shrink in proportion and never meet.
        private const float ColumnEdge = 36f;
        private const float ColumnGap = 24f;
        private const float BikeColumnWidth = 994f;
        private const float HeartColumnWidth = 822f;
        private static readonly Color ProblemColour = new Color32(0xEA, 0xB3, 0x08, 0xFF);

        private void Awake()
        {
            // The scene no longer builds BIKE SETUP or its pages. Unity's unassigned fields are
            // "fake null" objects that ?. does not catch, so they become real nulls here and every ?. below stays safe.
            if (bikeSetup == null)
            {
                bikeSetup = null;
            }

            if (setupPanel == null)
            {
                setupPanel = null;
            }

            if (setupTitle == null)
            {
                setupTitle = null;
            }

            if (setupBody == null)
            {
                setupBody = null;
            }

            if (setupBack == null)
            {
                setupBack = null;
            }
        }

        private void Start()
        {
            DeviceManager devices = DeviceManager.Instance;
            back?.onClick.AddListener(AppFlow.LoadHome);
            bikeRescan?.onClick.AddListener(() => devices.RescanBike(OnPermissionsDenied, OnPermissionsGranted));
            heartRateRescan?.onClick.AddListener(() => devices.RescanHeartRate(OnPermissionsDenied, OnPermissionsGranted));
            if (bikeStatus != null)
            {
                statusColour = bikeStatus.color;
            }

            LayOut();
            demoUse?.onClick.AddListener(() =>
            {
                if (devices.DemoBikeSelected)
                {
                    devices.ForgetDemoBike();
                }
                else
                {
                    devices.UseDemoBike();
                }
            });
            bikeDisconnect?.onClick.AddListener(() =>
            {
                if (devices.Bike.State == ConnectionState.Ready || ConnectAttempts.IsBusy(devices.Bike.State))
                {
                    devices.DisconnectBike();
                }
                else
                {
                    devices.ForgetDemoBike();
                }
            });
            bikeForget?.onClick.AddListener(() =>
            {
                devices.ForgetBike();
                devices.ForgetDemoBike();
            });
            bikeSetup?.onClick.AddListener(() => ShowSetup(0));
            setupBack?.onClick.AddListener(HideSetup);
            for (int i = 0; i < setupTabs.Length; i++)
            {
                int index = i;
                setupTabs[i].onClick.AddListener(() => ShowSetup(index));
            }

            heartRateDisconnect?.onClick.AddListener(devices.DisconnectHeartRate);
            heartRateForget?.onClick.AddListener(devices.ForgetHeartRate);
            setupPanel?.SetActive(false);
            permissionRetry?.onClick.AddListener(RequestBluetoothPermissions);
            permissionClose?.onClick.AddListener(() => ShowPermissionPanel(false));
            diagnosticsToggle?.onClick.AddListener(() => ShowDiagnostics(!diagnosticsOpen));
            diagnosticsClose?.onClick.AddListener(() => ShowDiagnostics(false));
            permissionPanel?.SetActive(false);
            diagnosticsPanel?.SetActive(false);
            // The Diagnostics button only in builds with the test tools.
            diagnosticsToggle?.gameObject.SetActive(TestTools.Built);
            AndroidBle.PermissionsDenied += OnPermissionsDenied;
            AndroidBle.AdapterStateChanged += OnAdapterStateChanged;
            devices.Changed += Refresh;
            Refresh();
            if (devices.IsBluetoothAvailable)
            {
                // Android asks for its Bluetooth permissions first and scans once they are granted; elsewhere this scans at once.
                RequestBluetoothPermissions();
            }

            // The demo bike's row only with its switch on (a development tool).
            Transform? demoRow = demoUse != null ? demoUse.transform : null;
            while (demoRow != null && demoRow.name != "DemoRow")
            {
                demoRow = demoRow.parent;
            }

            bool demoShown = TestTools.DemoBike;
            demoRow?.gameObject.SetActive(demoShown);
            Button? first = demoUse != null && demoShown ? demoUse : back;
            if (first != null)
            {
                EventSystem.current?.SetSelectedGameObject(first.gameObject);
            }
        }

        private void OnDestroy()
        {
            AndroidBle.PermissionsDenied -= OnPermissionsDenied;
            AndroidBle.AdapterStateChanged -= OnAdapterStateChanged;
            if (DeviceManager.Exists)
            {
                DeviceManager.Instance.Changed -= Refresh;
                DeviceManager.Instance.StopScans();
            }
        }

        private void Update()
        {
            if (!AppFlow.IsScripted && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (diagnosticsOpen)
                {
                    ShowDiagnostics(false);
                }
                else if (permissionPanel != null && permissionPanel.activeSelf)
                {
                    ShowPermissionPanel(false);
                }
                else if (setupPanel != null && setupPanel.activeSelf)
                {
                    HideSetup();
                }
                else
                {
                    AppFlow.LoadHome();
                }

                return;
            }

            if (CanvasWidth() != laidOutWidth)
            {
                LayOut();
            }

            AnimateDots(bikeSet);
            AnimateDots(heartRateSet);
            if (Time.unscaledTime >= nextStatus)
            {
                // The radio, the permissions and the throttle change without an event the screen hears.
                nextStatus = Time.unscaledTime + 0.5f;
                RefreshStatus(DeviceManager.Instance);
            }

            if (Time.unscaledTime < nextPreview)
            {
                return;
            }

            nextPreview = Time.unscaledTime + 0.2f;
            RefreshPreview();
            if (diagnosticsOpen && Time.unscaledTime >= nextDiagnostics)
            {
                nextDiagnostics = Time.unscaledTime + 0.5f;
                RefreshDiagnostics();
            }
        }

        private void RefreshPreview()
        {
            DeviceManager devices = DeviceManager.Instance;
            if (devices.Bike.State == ConnectionState.Ready)
            {
                bool has = devices.Bike.TryGetTelemetry(out BikeTelemetry telemetry);
                bikePower?.SetText("{0}", has && telemetry.PowerW.HasValue ? telemetry.PowerW.Value : 0f);
                bikeCadence?.SetText("{0}", has && telemetry.CadenceRpm.HasValue ? (float)Math.Round(telemetry.CadenceRpm.Value) : 0f);
            }
            else if (devices.DemoBikeSelected)
            {
                BikeSample sample = devices.DemoBike.LastSample;
                bikePower?.SetText("{0}", (float)sample.PowerW);
                bikeCadence?.SetText("{0}", (float)sample.CadenceRpm);
            }

            if (devices.HeartRate.State == ConnectionState.Ready && devices.HeartRate.TryGetLatest(out HeartRateSample heartRate))
            {
                heartRateBpm?.SetText("{0}", (float)heartRate.HeartRateBpm);
            }
        }

        private void Refresh()
        {
            if (layoutSample)
            {
                return;
            }

            DeviceManager devices = DeviceManager.Instance;
            RefreshStatus(devices);
            RefreshBike(devices);
            RefreshHeartRate(devices);
        }

        /// <summary>
        /// The Bluetooth chip and the two cards' status lines from <see cref="DeviceManager.ScanStatus"/>: an
        /// off radio, a pending or refused permission, Location, a failed scan or the wait before the next start show as
        /// such (in amber), never as "Scanning".
        /// </summary>
        private void RefreshStatus(DeviceManager devices)
        {
            if (layoutSample)
            {
                return;
            }

            BluetoothScanStatus status = devices.ScanStatus;
            bool refused = deniedPermissions.Count > 0 && (status.State == BluetoothScanState.PermissionPending || status.State == BluetoothScanState.PermissionRefused);
            bool problem = !devices.IsBluetoothAvailable || status.IsProblem || refused;
            if (bluetoothChip != null)
            {
                bluetoothChip.text = refused ? Loc.T("devices.chip.permission_refused") : devices.BluetoothStatus;
            }

            if (bikeStatus != null)
            {
                ZBikeDeviceController bike = devices.Bike;
                string? line = !devices.IsBluetoothAvailable ? devices.BluetoothUnavailableText
                    : refused ? Loc.T("devices.status.denied")
                    : devices.StatusLine(status, devices.BikeScanResults.Count > 0);
                bikeStatus.text = line
                    ?? (bike.State == ConnectionState.Ready || bike.State == ConnectionState.Idle || bike.State == ConnectionState.Disconnected || bike.State == ConnectionState.Scanning
                        ? string.Empty
                        : DeviceManager.Describe(bike.State));
                bikeStatus.color = problem ? ProblemColour : statusColour;
            }

            if (heartRateStatus != null)
            {
                HeartRateDeviceController heartRate = devices.HeartRate;
                bool scanning = heartRate.State == ConnectionState.Scanning;
                bool shortProblem = status.IsProblem && status.State != BluetoothScanState.WaitingToStart && status.State != BluetoothScanState.LocationSuggested;
                heartRateStatus.text = !devices.IsBluetoothAvailable ? Loc.T("devices.hr.unavailable")
                    : refused ? Loc.T("devices.chip.permission_refused")
                    : shortProblem ? DeviceManager.ChipText(status)
                    : scanning && status.State == BluetoothScanState.WaitingToStart ? Loc.T("devices.hr.waiting")
                    : scanning && status.State == BluetoothScanState.Restarted && !devices.LastRescanWasBike ? Loc.T("devices.hr.restarted")
                    : scanning ? Loc.T("devices.hr.scanning")
                    : heartRate.State == ConnectionState.Ready || heartRate.State == ConnectionState.Idle || heartRate.State == ConnectionState.Disconnected ? string.Empty
                    : DeviceManager.Describe(heartRate.State);
                heartRateStatus.color = !devices.IsBluetoothAvailable || refused || shortProblem || (scanning && status.State == BluetoothScanState.WaitingToStart) ? ProblemColour : statusColour;
            }
        }

        private void RefreshBike(DeviceManager devices)
        {
            ZBikeDeviceController bike = devices.Bike;

            if (bikeHint != null)
            {
                bikeHint.text = devices.IsBluetoothAvailable
                    ? Loc.T("devices.bike.hint")
                    : Loc.T("devices.bike.hint_nostack");
            }

            if (bikeList != null && bikeRowTemplate != null)
            {
                bikeSet.Ids.Clear();
                foreach (BikeScanEntry entry in devices.BikeScanResults)
                {
                    bikeSet.Ids.Add(entry.Advertisement.PlatformId);
                }

                SyncRows(bikeSet, bikeList, bikeRowTemplate, ConnectAttempts.Pinned(bike.State, bike.PlatformId), id => OnBikeTap(devices, id));
                foreach (KeyValuePair<string, GameObject> pair in bikeSet.Rows)
                {
                    string id = pair.Key;
                    GameObject row = pair.Value;
                    // Whether a trainer is Zycle is known only once connected; a refused one stays listed, greyed out.
                    BikeRefusal refusal = devices.RefusalOf(id);
                    if (TryFindBike(devices, id, out BikeScanEntry entry))
                    {
                        BleAdvertisement ad = entry.Advertisement;
                        string meta = Loc.T(
                            refusal == BikeRefusal.NotZycle ? "devices.row.not_zycle"
                            : refusal == BikeRefusal.NoFitnessMachine ? "devices.row.no_ftms"
                            : entry.Model == BikeModel.ZBike20 ? "devices.row.meta_limited"
                            : "devices.row.meta",
                            Tail(id));
                        Fill(row, ad.LocalName ?? Loc.T("devices.badge.trainer"), Badge(entry.Model, "devices.badge.trainer"), meta, ad.Rssi);
                    }
                    else if (row.name == id)
                    {
                        // The connected bike stopped advertising before it was ever listed (a reconnection at start).
                        Fill(row, bike.ProductName ?? bike.AdvertisedName ?? "ZBike", Badge(bike.Model, "devices.badge.zycle"), Loc.T("devices.row.meta", Tail(id)), -50);
                    }

                    ScanRowState state = devices.BikeAttempts.RowState(id, bike.State, bike.PlatformId, refusal != BikeRefusal.None);
                    ApplyState(row, state, Note(state, bike.ReconnectAttempt));
                }
            }

            demoUseLabel?.SetText(Loc.T(devices.DemoBikeSelected ? "devices.demo.in_use" : "devices.demo.use"));

            IBikeDevice? active = devices.ActiveBike;
            bikePanel?.SetActive(!setupOpen && !permissionOpen && (active != null || devices.IsBikeReconnecting));
            if (active != null || devices.IsBikeReconnecting)
            {
                bool real = bike.State == ConnectionState.Ready || devices.IsBikeReconnecting;
                DeviceInformation? info = bike.DeviceInformation;
                bikeName?.SetText(real ? bike.ProductName ?? bike.AdvertisedName ?? "ZBike" : Loc.T("devices.demo.name"));
                bikeBadge?.SetText(real ? Badge(bike.Model, "devices.badge.zycle") : "DEMO");
                bikeMeta?.SetText(real
                    ? Loc.T("devices.bike.meta", info?.FirmwareRevisionText ?? "—", info?.SerialNumber ?? "—", info?.ModelNumber ?? "—")
                    : Loc.T("devices.demo.meta"));
                bool lacksGears = real && bike.Capabilities != null && !bike.Capabilities.HasGears;
                bikeState?.SetText(real
                    ? DeviceManager.Describe(bike.State) + (lacksGears ? " · " + Loc.T("devices.bike.no_shifting") : string.Empty)
                    : Loc.T("devices.demo.state", devices.DemoBike.GearCount, DeviceManager.DemoSteadyPowerW));
                bikeReconnecting?.SetActive(devices.IsBikeReconnecting);
                if (bikeForget != null)
                {
                    bikeForget.gameObject.SetActive(true);
                }
            }
        }

        private void RefreshHeartRate(DeviceManager devices)
        {
            HeartRateDeviceController heartRate = devices.HeartRate;
            if (heartRateList != null && heartRateRowTemplate != null)
            {
                heartRateSet.Ids.Clear();
                foreach (BleAdvertisement ad in devices.HeartRateScanResults)
                {
                    heartRateSet.Ids.Add(ad.PlatformId);
                }

                SyncRows(heartRateSet, heartRateList, heartRateRowTemplate, ConnectAttempts.Pinned(heartRate.State, heartRate.PlatformId), id => OnHeartRateTap(devices, id));
                foreach (KeyValuePair<string, GameObject> pair in heartRateSet.Rows)
                {
                    string id = pair.Key;
                    GameObject row = pair.Value;
                    if (TryFindSensor(devices, id, out BleAdvertisement ad))
                    {
                        Fill(row, ad.LocalName ?? Loc.T("devices.hr.sensor"), "HRS", "ID …" + Tail(id), ad.Rssi);
                    }
                    else if (row.name == id)
                    {
                        Fill(row, heartRate.AdvertisedName ?? Loc.T("devices.hr.sensor"), "HRS", "ID …" + Tail(id), -50);
                    }

                    ScanRowState state = devices.HeartRateAttempts.RowState(id, heartRate.State, heartRate.PlatformId, false);
                    ApplyState(row, state, Note(state, heartRate.ReconnectAttempt));
                }
            }

            bool connected = heartRate.State == ConnectionState.Ready || devices.IsHeartRateReconnecting;
            heartRatePanel?.SetActive(!setupOpen && !diagnosticsOpen && !permissionOpen && connected);
            if (connected)
            {
                heartRateName?.SetText(heartRate.AdvertisedName ?? Loc.T("devices.hr.sensor"));
                heartRateMeta?.SetText(heartRate.BatteryLevelPercent.HasValue
                    ? Loc.T("devices.hr.battery", heartRate.BatteryLevelPercent.Value, DeviceManager.Describe(heartRate.State))
                    : DeviceManager.Describe(heartRate.State));
                heartRateReconnecting?.SetActive(devices.IsHeartRateReconnecting);
            }
        }

        private const int DiagnosticsLines = 20;
        private bool setupOpen;

        /// <summary>Asks Android for its Bluetooth permissions (granted at once elsewhere) and starts the scans once granted; a denial opens the permission panel.</summary>
        public void RequestBluetoothPermissions()
        {
            DeviceManager devices = DeviceManager.Instance;
            if (!devices.IsBluetoothAvailable)
            {
                return;
            }

            AndroidBle.RequestPermissions(
                () =>
                {
                    deniedPermissions = Array.Empty<string>();
                    ShowPermissionPanel(false);
                    devices.StartBikeScan();
                    devices.StartHeartRateScan();
                    Refresh();
                },
                OnPermissionsDenied);
        }

        /// <summary>Shows or hides the panel that explains a denied Bluetooth permission, with RETRY (the UI tour and the layout test open it too).</summary>
        public void ShowPermissionPanel(bool show)
        {
            if (permissionText != null && show)
            {
                string names = deniedPermissions.Count > 0 ? string.Join(", ", ShortNames(deniedPermissions)) : Loc.T("devices.permission.nearby");
                permissionText.text = Loc.T("devices.permission.body", names);
            }

            // The panel takes the screen: the cards and the connected panels step aside, as for the setup pages.
            permissionOpen = show;
            permissionPanel?.SetActive(show);
            bikeCard?.SetActive(!show && !setupOpen);
            heartRateCard?.SetActive(!show && !setupOpen && !diagnosticsOpen);
            Focus(show ? permissionRetry : TestTools.DemoBike ? demoUse : back);
            Refresh();
        }

        /// <summary>Opens or closes the Bluetooth diagnostics column (the Android plugin's event log; the bridge status on Windows) in place of the heart-rate column.</summary>
        public void ShowDiagnostics(bool show)
        {
            diagnosticsOpen = show;
            diagnosticsPanel?.SetActive(show);
            heartRateCard?.SetActive(!show && !setupOpen && !permissionOpen);
            if (show)
            {
                // The column takes the heart-rate side, its connected panel included.
                heartRatePanel?.SetActive(false);
                diagnosticsVersion = -1;
                RefreshDiagnostics();
                Focus(diagnosticsClose);
            }
            else
            {
                Focus(diagnosticsToggle);
            }

            Refresh();
        }

        public void HideSetup()
        {
            setupOpen = false;
            setupPanel?.SetActive(false);
            bikeCard?.SetActive(!permissionOpen);
            heartRateCard?.SetActive(!diagnosticsOpen && !permissionOpen);
            heartRatePanel?.SetActive(false);
            Refresh();
        }

        private void OnPermissionsGranted()
        {
            deniedPermissions = Array.Empty<string>();
            if (permissionOpen)
            {
                ShowPermissionPanel(false);
            }
        }

        private void OnPermissionsDenied(IReadOnlyList<string> denied)
        {
            deniedPermissions = denied;
            ShowPermissionPanel(true);
            Refresh();
        }

        private void OnAdapterStateChanged(AndroidAdapterState state)
        {
            Refresh();
        }

        private void RefreshDiagnostics()
        {
            if (!diagnosticsOpen)
            {
                return;
            }

            AndroidBleLog log = AndroidBle.Log;
            DeviceManager devices = DeviceManager.Instance;
            if (diagnosticsStatus != null)
            {
                diagnosticsStatus.text = Loc.T("devices.diag.status", AndroidBle.IsAvailable ? DeviceManager.ScreenText(AndroidBle.Status) : devices.BluetoothStatus, devices.NearbyCount,
                    DeviceManager.Describe(devices.Bike.State), log.Count);
            }

            if (diagnosticsText == null || log.Version == diagnosticsVersion)
            {
                return;
            }

            diagnosticsVersion = log.Version;
            AndroidBleLogEntry[] entries = log.Snapshot();
            var text = new StringBuilder();
            for (int i = Math.Max(0, entries.Length - DiagnosticsLines); i < entries.Length; i++)
            {
                string line = entries[i].Format();
                text.AppendLine(line.Length > 118 ? line.Substring(0, 115) + "…" : line);
            }

            if (entries.Length == 0)
            {
                text.Append(AndroidBle.IsAvailable
                    ? Loc.T("devices.diag.no_events")
                    : Loc.T("devices.diag.no_log", devices.IsBluetoothAvailable ? Loc.T("devices.diag.windows_bridge") : devices.BluetoothUnavailableText ?? Loc.T("devices.diag.no_stack")));
            }

            diagnosticsText.text = text.ToString();
        }

        private static IEnumerable<string> ShortNames(IReadOnlyList<string> permissions)
        {
            foreach (string permission in permissions)
            {
                int dot = permission.LastIndexOf('.');
                yield return dot >= 0 ? permission.Substring(dot + 1) : permission;
            }
        }

        private static void Focus(Button? button)
        {
            EventSystem.current?.SetSelectedGameObject(button != null ? button.gameObject : null);
        }

        public void ShowSetup(int tab)
        {
            if (setupPanel == null)
            {
                return;
            }

            // The setup pages take the whole screen: the cards and the connected panels step aside.
            setupOpen = true;
            setupPanel.SetActive(true);
            bikeCard?.SetActive(false);
            heartRateCard?.SetActive(false);
            bikePanel?.SetActive(false);
            heartRatePanel?.SetActive(false);
            tab = Mathf.Clamp(tab, 0, SetupTabs.Length - 1);
            setupTitle?.SetText(Loc.T(SetupTabs[tab]));
            if (setupBody != null)
            {
                setupBody.text = SetupText(tab);
            }

            if (tab < setupTabs.Length)
            {
                EventSystem.current?.SetSelectedGameObject(setupTabs[tab].gameObject);
            }
        }

        private string SetupText(int tab)
        {
            DeviceManager devices = DeviceManager.Instance;
            IBikeDevice? active = devices.ActiveBike;
            var text = new StringBuilder(Loc.T("devices.setup.gears.intro")).Append("\n\n");
            if (active != null)
            {
                text.Append(Loc.T("devices.setup.gears.ring", active.GearCount)).Append('\n');
                string sprocket = Loc.T("devices.setup.gears.sprocket");
                for (int i = 0; i < active.GearCount; i++)
                {
                    double ratio = active.GearRatioAt(i);
                    text.Append(i % 5 == 0 ? "\n" : "    ").Append("<color=#FFFFFF7A>").Append(sprocket).Append(i + 1).Append("</color> ").Append(ratio.ToString("0.00"));
                }
            }

            text.Append("\n\n<color=#FFFFFF7A>").Append(Loc.T("devices.setup.gears.note")).Append("</color>");
            return text.ToString();
        }

        private void OnRectTransformDimensionsChange()
        {
            // The canvas this screen sits on changed size (a new window, a rotation, the layout test's resolutions).
            if (bikeCard != null)
            {
                LayOut();
            }
        }

        private float CanvasWidth()
        {
            return ((RectTransform)transform).rect.width;
        }

        /// <summary>
        /// Fits the two columns and everything in them to the canvas width: at 16:9 and wider both keep
        /// their designed widths (994 and 822); narrower, both shrink in proportion with a 24-unit gap, so at 16:10 and 4:3
        /// the heart-rate card no longer covers the bike card's RESCAN and CONNECT. The connected panels and the diagnostics
        /// column follow their column; titles, the status line and the rows' texts follow their card.
        /// </summary>
        public void LayOut()
        {
            float canvasWidth = CanvasWidth();
            if (canvasWidth <= 0f)
            {
                return;
            }

            laidOutWidth = canvasWidth;
            float available = canvasWidth - 2f * ColumnEdge - ColumnGap;
            float scale = Mathf.Min(1f, available / (BikeColumnWidth + HeartColumnWidth));
            float bikeWidth = Mathf.Floor(BikeColumnWidth * scale);
            float heartWidth = Mathf.Floor(HeartColumnWidth * scale);

            LayOutCard(bikeCard, bikeWidth, bikeStatus, bikeList);
            LayOutCard(heartRateCard, heartWidth, heartRateStatus, heartRateList);
            SetWidth(bikePanel, bikeWidth);
            SetWidth(heartRatePanel, heartWidth);
            if (bikePanel != null)
            {
                Fit(bikePanel.transform.Find("Name"), Mathf.Min(600f, bikeWidth - 24f - 192f), 24f);
            }

            if (heartRatePanel != null)
            {
                Fit(heartRatePanel.transform.Find("Name"), Mathf.Min(600f, heartWidth - 24f - 192f), 24f);
                SetWidth(heartRatePanel.transform.Find("Meta"), heartWidth - 48f);
            }

            if (diagnosticsPanel != null)
            {
                SetWidth(diagnosticsPanel, heartWidth);
                SetWidth(diagnosticsPanel.transform.Find("Title"), Mathf.Min(700f, heartWidth - 48f));
                SetWidth(diagnosticsPanel.transform.Find("Status"), heartWidth - 48f);
                SetWidth(diagnosticsPanel.transform.Find("Log"), heartWidth - 48f);
            }
        }

        private static void LayOutCard(GameObject? card, float width, TMP_Text? status, RectTransform? list)
        {
            if (card == null)
            {
                return;
            }

            SetWidth(card, width);
            Transform t = card.transform;

            // The title and subtitle stop short of RESCAN (top right, 150 wide at 24 from the edge).
            Fit(t.Find("Title"), Mathf.Min(500f, width - 96f - 190f), 26f);
            Fit(t.Find("Subtitle"), width - 280f, UiType.Floor);

            // The status line under the subtitle, the card's full width: it says what stops the scan, so it must show whole.
            if (status != null)
            {
                RectTransform rect = status.rectTransform;
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 1f);
                rect.anchoredPosition = new Vector2(96f, -86f);
                rect.sizeDelta = new Vector2(width - 96f - 24f, 26f);
                status.alignment = TextAlignmentOptions.Left;
                status.textWrappingMode = TextWrappingModes.NoWrap;
                status.enableAutoSizing = true;
                status.fontSizeMax = Mathf.Max(status.fontSize, UiType.Caption);
                status.fontSizeMin = UiType.Floor;
                status.overflowMode = TextOverflowModes.Ellipsis;
            }

            SetWidth(t.Find("Hint"), width - 48f);
            if (list != null)
            {
                SetWidth(list, width - 48f);
                foreach (Transform child in list)
                {
                    LayOutRow((RectTransform)child, width - 48f);
                }
            }
        }

        // A scan row (MenuSetup.Row): name and meta on the left, the badge, the signal bars (200 from the right) and the action.
        private static void LayOutRow(RectTransform row, float width)
        {
            SetWidth(row, width);
            float badgeWidth = width < 760f ? 110f : 150f;
            float badgeX = width - 216f - badgeWidth;
            Transform? badge = row.Find("Badge");
            if (badge != null)
            {
                var rect = (RectTransform)badge;
                rect.anchoredPosition = new Vector2(badgeX, rect.anchoredPosition.y);
                SetWidth(rect, badgeWidth);
                SetWidth(rect.Find("Text"), badgeWidth);
            }

            Fit(row.Find("Name"), badgeX - 76f - 8f, 18f);
            Fit(row.Find("Meta"), badgeX - 76f - 8f, UiType.Floor);
        }

        // Sets a text's width and lets it shrink to minSize before it ends in an ellipsis.
        private static void Fit(Transform? t, float width, float minSize)
        {
            if (t == null)
            {
                return;
            }

            SetWidth(t, width);
            TMP_Text? text = t.GetComponent<TMP_Text>();
            if (text != null && !text.enableAutoSizing)
            {
                text.fontSizeMax = text.fontSize;
                text.fontSizeMin = minSize;
                text.enableAutoSizing = true;
                text.overflowMode = TextOverflowModes.Ellipsis;
            }
        }

        private static void SetWidth(GameObject? go, float width)
        {
            if (go != null)
            {
                SetWidth(go.transform, width);
            }
        }

        private static void SetWidth(Transform? t, float width)
        {
            if (t is RectTransform rect)
            {
                rect.sizeDelta = new Vector2(Mathf.Max(0f, width), rect.sizeDelta.y);
            }
        }

        /// <summary>
        /// For the layout test and the UI tour: three trainers (one refused), two heart-rate straps, both connected panels and
        /// the longest status lines, held until called with false (live refreshes pause meanwhile).
        /// </summary>
        public void ShowLayoutSample(bool show)
        {
            layoutSample = false;
            ClearSet(bikeSet);
            ClearSet(heartRateSet);
            if (!show)
            {
                Refresh();
                return;
            }

            // The row states: a bike connecting (first, with the dots), another waiting, a refused trainer; the
            // connected strap first with its tag, another waiting.
            if (bikeList != null && bikeRowTemplate != null)
            {
                SampleRow(bikeSet, bikeList, bikeRowTemplate, "sample-a", "ZInfinity", "ZBIKE INFINITY", Loc.T("devices.row.meta", "A1:B2"), -52, ScanRowState.Connecting);
                SampleRow(bikeSet, bikeList, bikeRowTemplate, "sample-b", "ZBike2.0", "ZBIKE 2.0", Loc.T("devices.row.meta_limited", "C3:D4"), -71, ScanRowState.ConnectDisabled);
                SampleRow(bikeSet, bikeList, bikeRowTemplate, "sample-c", "Smart Trainer 5A1F", Loc.T("devices.badge.trainer"), Loc.T("devices.row.not_zycle", "5A:1F"), -84, ScanRowState.Refused);
            }

            if (heartRateList != null && heartRateRowTemplate != null)
            {
                SampleRow(heartRateSet, heartRateList, heartRateRowTemplate, "sample-h", "HR Strap 7A3B2C1D", "HRS", "ID …2C:1D", -58, ScanRowState.Connected);
                SampleRow(heartRateSet, heartRateList, heartRateRowTemplate, "sample-i", "HR Watch 654321", "HRS", "ID …43:21", -77, ScanRowState.ConnectDisabled);
            }

            bikePanel?.SetActive(!setupOpen && !permissionOpen);
            bikeName?.SetText("ZBike Infinity");
            bikeBadge?.SetText("ZBIKE INFINITY");
            bikeMeta?.SetText(Loc.T("devices.bike.meta", "1.42", "ZI-000123", "ZBIKE-INF"));
            bikeState?.SetText(DeviceManager.Describe(ConnectionState.Ready));
            heartRatePanel?.SetActive(!setupOpen && !diagnosticsOpen && !permissionOpen);
            heartRateName?.SetText("HR Strap 7A3B2C1D");
            heartRateMeta?.SetText(Loc.T("devices.hr.battery", 85, DeviceManager.Describe(ConnectionState.Ready)));

            // The longest lines each place can show.
            if (bluetoothChip != null)
            {
                bluetoothChip.text = Loc.T("devices.chip.permission_pending");
            }

            if (bikeStatus != null)
            {
                bikeStatus.text = Loc.T("devices.status.location_hint");
                bikeStatus.color = ProblemColour;
            }

            if (heartRateStatus != null)
            {
                heartRateStatus.text = Loc.T("devices.hr.waiting");
                heartRateStatus.color = ProblemColour;
            }

            layoutSample = true;
        }

        private static string Badge(BikeModel model, string otherKey)
        {
            return model == BikeModel.ZBikeInfinity ? "ZBIKE INFINITY" : model == BikeModel.ZBike20 ? "ZBIKE 2.0" : Loc.T(otherKey);
        }

        private static void SetText(GameObject root, string child, string text)
        {
            Transform? t = root.transform.Find(child);
            if (t != null)
            {
                TMP_Text? tmp = t.GetComponent<TMP_Text>();
                if (tmp == null)
                {
                    tmp = t.GetComponentInChildren<TMP_Text>();
                }

                if (tmp != null)
                {
                    tmp.text = text;
                }
            }
        }

        // ---- scan rows --------------------------------------------------------------------------------

        /// <summary>
        /// One card's scan rows, kept per device id. A row is built when its device first shows and destroyed when it
        /// leaves; in between only its texts, bars and button change. Adverts arrive several times a second while a scan
        /// runs, and rebuilding every row on each (as before) replaced the button under the finger between press and
        /// release, so the tap was lost.
        /// </summary>
        private sealed class ScanRows
        {
            public readonly ScanListOrder Order = new ScanListOrder();
            public readonly Dictionary<string, GameObject> Rows = new Dictionary<string, GameObject>(StringComparer.Ordinal);
            public readonly List<string> Ids = new List<string>();
        }

        private void SyncRows(ScanRows set, RectTransform list, GameObject template, string? pinned, Action<string> onTap)
        {
            set.Order.Update(set.Ids, pinned);
            goneIds.Clear();
            foreach (string id in set.Rows.Keys)
            {
                if (!Contains(set.Order.Ids, id))
                {
                    goneIds.Add(id);
                }
            }

            foreach (string id in goneIds)
            {
                GameObject gone = set.Rows[id];
                gone.SetActive(false);
                Destroy(gone);
                set.Rows.Remove(id);
            }

            for (int i = 0; i < set.Order.Ids.Count; i++)
            {
                string id = set.Order.Ids[i];
                if (!set.Rows.TryGetValue(id, out GameObject row))
                {
                    row = NewRow(list, template, id, () => onTap(id));
                    set.Rows[id] = row;
                }

                Place(row, i);
            }
        }

        private static bool Contains(IReadOnlyList<string> ids, string id)
        {
            for (int i = 0; i < ids.Count; i++)
            {
                if (string.Equals(ids[i], id, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static GameObject NewRow(RectTransform list, GameObject template, string id, Action onTap)
        {
            GameObject row = Instantiate(template, list);
            row.name = id;
            row.SetActive(true);
            LayOutRow((RectTransform)row.transform, list.rect.width);
            Transform? button = row.transform.Find("Action");
            if (button != null)
            {
                button.GetComponent<Button>().onClick.AddListener(() => onTap());
            }

            return row;
        }

        private static void Place(GameObject row, int index)
        {
            var rect = (RectTransform)row.transform;
            rect.anchoredPosition = new Vector2(0f, -index * (rect.sizeDelta.y + 8f));
        }

        private static void Fill(GameObject row, string name, string badge, string meta, int rssi)
        {
            row.name = name;
            SetText(row, "Name", name);
            SetText(row, "Badge", badge);
            SetText(row, "Meta", meta);
            int bars = rssi > -60 ? 4 : rssi > -70 ? 3 : rssi > -80 ? 2 : rssi > -90 ? 1 : 0;
            for (int i = 0; i < 4; i++)
            {
                Transform? bar = row.transform.Find("Rssi" + i);
                if (bar != null)
                {
                    bar.GetComponent<Image>().color = new Color(1f, 1f, 1f, i < bars ? 0.9f : 0.2f);
                }
            }
        }

        // The line under a row's name while it connects or after it failed; null keeps the device's own line.
        private static string? Note(ScanRowState state, int attempt)
        {
            switch (state)
            {
                case ScanRowState.Connecting: return attempt > 0 ? Loc.T("devices.row.retrying", attempt + 1) : Loc.T("devices.row.connecting");
                case ScanRowState.Failed: return Loc.T("devices.row.failed");
                default: return null;
            }
        }

        /// <summary>
        /// A row's button for its state: CONNECT, CONNECT greyed while another device connects or is connected, three moving
        /// dots while this one connects, TRY AGAIN after a failure, the CONNECTED tag with the red side bar (no button) for
        /// the connected device, and the whole row dimmed for a refused trainer.
        /// </summary>
        private static void ApplyState(GameObject row, ScanRowState state, string? note)
        {
            bool refused = state == ScanRowState.Refused;
            if (refused || row.TryGetComponent(out CanvasGroup _))
            {
                if (!row.TryGetComponent(out CanvasGroup group))
                {
                    group = row.AddComponent<CanvasGroup>();
                }

                group.alpha = refused ? 0.4f : 1f;
            }

            Transform? action = row.transform.Find("Action");
            if (action != null)
            {
                action.gameObject.SetActive(state != ScanRowState.Connected);
                action.GetComponent<Button>().interactable = state == ScanRowState.Connect || state == ScanRowState.Failed;
                SetText(action.gameObject, "Label", state == ScanRowState.Failed ? Loc.T("devices.try_again") : state == ScanRowState.Connecting ? string.Empty : Loc.T("devices.connect"));
                Dots(action, state == ScanRowState.Connecting);
            }

            ConnectedMarks(row, action, state == ScanRowState.Connected);
            Transform? metaText = row.transform.Find("Meta");
            if (note != null)
            {
                SetText(row, "Meta", note);
            }

            if (metaText != null && metaText.TryGetComponent(out TMP_Text meta))
            {
                meta.color = state == ScanRowState.Failed ? ProblemColour : UiRuntime.TextDim;
            }
        }

        // Three square dots in the button that grow and shrink one after another.
        private static void Dots(Transform action, bool on)
        {
            Transform? dots = action.Find("Dots");
            if (dots == null && on)
            {
                var holder = new GameObject("Dots", typeof(RectTransform));
                holder.transform.SetParent(action, false);
                var rect = (RectTransform)holder.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(56f, 14f);
                for (int i = 0; i < 3; i++)
                {
                    var dot = new GameObject("Dot" + i, typeof(RectTransform), typeof(Image));
                    dot.transform.SetParent(holder.transform, false);
                    var dotRect = (RectTransform)dot.transform;
                    dotRect.anchorMin = dotRect.anchorMax = new Vector2(0.5f, 0.5f);
                    dotRect.sizeDelta = new Vector2(9f, 9f);
                    dotRect.anchoredPosition = new Vector2((i - 1) * 17f, 0f);
                    Image image = dot.GetComponent<Image>();
                    image.color = Color.white;
                    image.raycastTarget = false;
                }

                dots = holder.transform;
            }

            dots?.gameObject.SetActive(on);
        }

        private static void AnimateDots(ScanRows set)
        {
            float t = Time.unscaledTime;
            foreach (GameObject row in set.Rows.Values)
            {
                Transform? dots = row.transform.Find("Action/Dots");
                if (dots == null || !dots.gameObject.activeInHierarchy)
                {
                    continue;
                }

                for (int i = 0; i < dots.childCount; i++)
                {
                    // Each dot peaks a third of a 1.2 s period after the one before it.
                    float wave = Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * (t / 1.2f - i / 3f)));
                    float scale = 0.45f + 0.75f * wave;
                    dots.GetChild(i).localScale = new Vector3(scale, scale, 1f);
                }
            }
        }

        // The connected device's row: a red bar down its left side and the CONNECTED tag where the button was.
        private static void ConnectedMarks(GameObject row, Transform? action, bool on)
        {
            Transform? bar = row.transform.Find("ConnectedBar");
            if (bar == null && on)
            {
                Image image = UiRuntime.Bar(row.transform, "ConnectedBar", UiRuntime.ZycleRed, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(4f, 72f));
                var rect = image.rectTransform;
                rect.anchorMin = new Vector2(0f, 0f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 0.5f);
                rect.sizeDelta = new Vector2(4f, 0f);
                rect.anchoredPosition = Vector2.zero;
                bar = rect;
            }

            bar?.gameObject.SetActive(on);
            Transform? tag = row.transform.Find("ConnectedTag");
            if (tag == null && on && action != null)
            {
                TMP_Text? label = action.GetComponentInChildren<TMP_Text>(true);
                if (label != null)
                {
                    GameObject copy = Instantiate(label.gameObject, row.transform);
                    copy.name = "ConnectedTag";
                    var rect = (RectTransform)copy.transform;
                    rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
                    rect.pivot = new Vector2(1f, 0.5f);
                    rect.anchoredPosition = new Vector2(-12f, 0f);
                    rect.sizeDelta = new Vector2(130f, 40f);
                    TMP_Text text = copy.GetComponent<TMP_Text>();
                    text.text = Loc.T("devices.connected");
                    text.color = Color.white;
                    text.fontStyle = FontStyles.Bold;
                    text.alignment = TextAlignmentOptions.Center;
                    tag = rect;
                }
            }

            tag?.gameObject.SetActive(on);
        }

        private void SampleRow(ScanRows set, RectTransform list, GameObject template, string id, string name, string badge, string meta, int rssi, ScanRowState state)
        {
            GameObject row = NewRow(list, template, id, () => { });
            set.Rows[id] = row;
            Place(row, set.Rows.Count - 1);
            Fill(row, name, badge, meta, rssi);
            ApplyState(row, state, Note(state, 0));
        }

        private static void ClearSet(ScanRows set)
        {
            // Destroy only takes effect at the end of the frame: hide the rows now, or the old list is drawn under the
            // new one for a frame (the overlap the layout test caught while real bikes were advertising).
            foreach (GameObject row in set.Rows.Values)
            {
                row.SetActive(false);
                Destroy(row);
            }

            set.Rows.Clear();
            set.Order.Clear();
        }

        private static void OnBikeTap(DeviceManager devices, string id)
        {
            ZBikeDeviceController bike = devices.Bike;
            ScanRowState state = devices.BikeAttempts.RowState(id, bike.State, bike.PlatformId, devices.RefusalOf(id) != BikeRefusal.None);
            if (state == ScanRowState.Connect || state == ScanRowState.Failed)
            {
                devices.ConnectBike(id, TryFindBike(devices, id, out BikeScanEntry entry) ? entry.Advertisement.LocalName : null);
            }
        }

        private static void OnHeartRateTap(DeviceManager devices, string id)
        {
            HeartRateDeviceController heartRate = devices.HeartRate;
            ScanRowState state = devices.HeartRateAttempts.RowState(id, heartRate.State, heartRate.PlatformId, false);
            if (state == ScanRowState.Connect || state == ScanRowState.Failed)
            {
                devices.ConnectHeartRate(id, TryFindSensor(devices, id, out BleAdvertisement ad) ? ad.LocalName : null);
            }
        }

        private static bool TryFindBike(DeviceManager devices, string id, out BikeScanEntry found)
        {
            foreach (BikeScanEntry entry in devices.BikeScanResults)
            {
                if (string.Equals(entry.Advertisement.PlatformId, id, StringComparison.Ordinal))
                {
                    found = entry;
                    return true;
                }
            }

            found = default;
            return false;
        }

        private static bool TryFindSensor(DeviceManager devices, string id, out BleAdvertisement found)
        {
            foreach (BleAdvertisement ad in devices.HeartRateScanResults)
            {
                if (string.Equals(ad.PlatformId, id, StringComparison.Ordinal))
                {
                    found = ad;
                    return true;
                }
            }

            found = default!;
            return false;
        }

        private static string Tail(string id)
        {
            return id.Length <= 5 ? id : id.Substring(id.Length - 5);
        }
    }
}
