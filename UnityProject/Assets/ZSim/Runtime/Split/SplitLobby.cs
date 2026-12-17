#nullable enable
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.ZBike;
using ZSim.Core.Local;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Ride;
using ZSim.Core.Routes.Library;
using ZSim.Unity.App;
using ZSim.Unity.Devices;
using ZSim.Unity.Devices.Android;

namespace ZSim.Unity.Split
{
    /// <summary>
    /// The lobby of a split-screen ride, an overlay over the Home screen. It scans for ZBikes,
    /// connects to every one it hears (up to four) and seats riders by "pedal to join" (core <see cref="JoinLobby"/>):
    /// the bike whose cranks turn takes the next seat. Demo riders can fill seats without a bike. START loads the
    /// ride with the seated riders in seat order; bikes that nobody pedalled are let go. Each seated rider has a
    /// weight (75 kg until somebody clicks the number and types another; remembered per bike), and the ride can be a
    /// race over a distance or a time, with or without boosts.
    /// </summary>
    public sealed class SplitLobby : MonoBehaviour
    {
        private const string DemoPrefix = "demo:";
        private const string WeightKeyPrefix = "zsim.split.weight.";
        private const string RaceKindKey = "zsim.split.race.kind";
        private const string RaceKmKey = "zsim.split.race.km";
        private const string RaceMinKey = "zsim.split.race.min";
        private const string BoostsKey = "zsim.split.boosts";
        private const string AutoBoostKey = "zsim.split.boosts.auto";
        private const float MinRaceKm = 0.5f;
        private const float MaxRaceKm = 300f;
        private const float MinRaceMin = 1f;
        private const float MaxRaceMin = 600f;
        private static readonly Vector2 BottomCentre = new Vector2(0.5f, 0f);

        private sealed class Card
        {
            public Image Chip = null!;
            public TMP_Text ChipText = null!;
            public TMP_Text Title = null!;
            public TMP_Text Detail = null!;
            public Button Remove = null!;
            public Image Progress = null!;
            public GameObject WeightRow = null!;
            public TMP_InputField Weight = null!;
            public string? ShownId;
            public int ShownKg;
        }

        private readonly JoinLobby lobby = new JoinLobby();
        private readonly List<Card> cards = new List<Card>(LocalRide.MaxSeats);
        private readonly List<string> demoRiders = new List<string>(LocalRide.MaxSeats);
        private readonly HashSet<int> slotsTaken = new HashSet<int>();
        private readonly List<RouteDescriptor?> routes = new List<RouteDescriptor?>();
        private readonly Dictionary<string, int> weights = new Dictionary<string, int>();
        private readonly Button[] raceModes = new Button[3];
        private TMP_InputField? raceValue;
        private TMP_Text? raceUnit;
        private TMP_Text? raceHint;
        private TMP_Text? boostsLabel;
        private Button? autoBoost;
        private TMP_Text? autoBoostLabel;
        private RaceGoalKind raceKind;
        private float raceKm;
        private float raceMin;
        private bool boostsOn;
        private bool autoBoostOn;
        private DeviceManager devices = null!;
        private TMP_Text? status;
        private TMP_Text? routeLabel;
        private Button? start;
        private Action? onClosed;
        private int routeIndex;
        private int demoCounter;
        private bool slotZeroWasBusy;
        private bool leaving;
        private string? permissionNote;
        private readonly Dictionary<string, float> nextAttemptAt = new Dictionary<string, float>();
        private const float RetryAfterS = 6f;

        /// <summary>Opens the lobby; <paramref name="onClosed"/> runs when it is left with BACK.</summary>
        public static SplitLobby Open(Action? onClosed = null)
        {
            var go = new GameObject("SplitLobby");
            SplitLobby opened = go.AddComponent<SplitLobby>();
            opened.onClosed = onClosed;
            return opened;
        }

        /// <summary>
        /// The scripted check (-zsimLobby): the lobby stays open for <paramref name="seconds"/> while it connects to the
        /// trainers it hears, a demo rider joins half way, then every pool slot is logged, a picture is saved and the
        /// player quits (the bikes are let go first).
        /// </summary>
        public void RunScripted(float seconds, string? shots)
        {
            StartCoroutine(Scripted(seconds, shots));
        }

        private System.Collections.IEnumerator Scripted(float seconds, string? shots)
        {
            if (!Application.isMobilePlatform)
            {
                Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            }

            yield return new WaitForSecondsRealtime(seconds * 0.5f);
            AddDemoRider();
            SelectRace(RaceGoalKind.Distance);
            yield return new WaitForSecondsRealtime(seconds * 0.5f);
            IReadOnlyList<ZBikeDeviceController> pool = devices.BikePool;
            for (int slot = 0; slot < pool.Count; slot++)
            {
                ZBikeDeviceController bike = pool[slot];
                string telemetry = bike.TryGetTelemetry(out BikeTelemetry sample) ? (sample.PowerW ?? 0) + " W " + (sample.CadenceRpm ?? 0.0).ToString("0") + " rpm" + (bike.IsTelemetryStale ? " (stale)" : string.Empty) : "no telemetry";
                ZSimRuntime.Log.Info("Split", "lobby slot " + (slot + 1) + ": " + (bike.AdvertisedName ?? "-") + " [" + (bike.PlatformId ?? "-") + "] " + bike.State + ", model " + bike.Model
                    + ", serial " + (bike.DeviceInformation?.SerialNumber ?? "-") + ", " + telemetry + ", boost button " + (bike.HasButtonEvents ? "yes" : "no")
                    + (bike.LastError != null ? ", last error: " + bike.LastError : string.Empty));
            }

            ZSimRuntime.Log.Info("Split", "lobby seats: " + string.Join(", ", lobby.Seats) + "; heard " + devices.LobbyScanResults.Count);
            if (!string.IsNullOrEmpty(shots))
            {
                System.IO.Directory.CreateDirectory(shots);
                yield return new WaitForEndOfFrame();
                // The texture route on a phone or tablet, as the ride's pictures.
                ZSim.Unity.Demo.DemoScreenshotScript.SaveScreen(System.IO.Path.Combine(shots!, "lobby.png"));
                yield return null;
                yield return null;
            }

            ReleaseBikes();
            yield return new WaitForSecondsRealtime(3f);
            Application.Quit();
        }

        /// <summary>Seats a demo rider (the ADD DEMO RIDER button; the UI tour and scripted captures use it too).</summary>
        public void AddDemoRider()
        {
            if (lobby.Seats.Count + PendingDemoRiders() >= LocalRide.MaxSeats)
            {
                return;
            }

            demoRiders.Add(DemoPrefix + (++demoCounter));
        }

        private void Awake()
        {
            devices = DeviceManager.Instance;
            LocalRide.Clear();
            slotZeroWasBusy = devices.Bike.State != ConnectionState.Idle && devices.Bike.State != ConnectionState.Disconnected;
            routes.Add(null);
            foreach (RouteDescriptor descriptor in AppRoutes.Catalog.Descriptors)
            {
                routes.Add(descriptor);
            }

            RouteDescriptor? chosen = RideSession.SelectedRoute;
            routeIndex = Mathf.Max(0, routes.FindIndex(route => route != null && chosen != null && route.Id == chosen.Id));
            int kind = PlayerPrefs.GetInt(RaceKindKey, (int)RaceGoalKind.None);
            raceKind = kind == (int)RaceGoalKind.Distance ? RaceGoalKind.Distance : kind == (int)RaceGoalKind.Time ? RaceGoalKind.Time : RaceGoalKind.None;
            raceKm = Mathf.Clamp(PlayerPrefs.GetFloat(RaceKmKey, 10f), MinRaceKm, MaxRaceKm);
            raceMin = Mathf.Clamp(PlayerPrefs.GetFloat(RaceMinKey, 30f), MinRaceMin, MaxRaceMin);
            boostsOn = PlayerPrefs.GetInt(BoostsKey, 1) != 0;
            autoBoostOn = PlayerPrefs.GetInt(AutoBoostKey, 1) != 0;
            Build();
            if (devices.IsBluetoothAvailable)
            {
                // Android asks for its Bluetooth permissions first; elsewhere the scan starts at once.
                AndroidBle.RequestPermissions(devices.StartLobbyScan, denied => permissionNote = Loc.T("split.status.denied"));
            }
        }

        private void OnDestroy()
        {
            if (DeviceManager.Exists)
            {
                devices.StopLobbyScan();
            }
        }

        private void Update()
        {
            if (leaving)
            {
                // The bikes are being let go or handed to the ride: nothing connects any more.
                return;
            }

            float now = Time.unscaledTime;
            ConnectHeardBikes(now);
            IReadOnlyList<ZBikeDeviceController> pool = devices.BikePool;
            for (int slot = 0; slot < pool.Count; slot++)
            {
                ZBikeDeviceController bike = pool[slot];
                if (string.IsNullOrEmpty(bike.PlatformId) || (slot == 0 && !slotsTaken.Contains(0) && !slotZeroWasBusy))
                {
                    continue;
                }

                bool ready = bike.State == ConnectionState.Ready;
                double cadence = ready && !bike.IsTelemetryStale && bike.TryGetTelemetry(out BikeTelemetry telemetry) ? telemetry.CadenceRpm ?? 0.0 : 0.0;
                lobby.Report(bike.PlatformId!, ready, cadence, now);
            }

            foreach (string demo in demoRiders)
            {
                // A demo rider "pedals" from the moment it is added, so it takes its seat like a bike would.
                lobby.Report(demo, true, 90.0, now);
            }

            Refresh(now);
            Keyboard? keyboard = Keyboard.current;
            if (keyboard != null && !AppFlow.IsScripted && keyboard.escapeKey.wasPressedThisFrame && !IsTyping())
            {
                Close();
            }
        }

        /// <summary>Every heard trainer gets a pool slot while there is one free.</summary>
        private void ConnectHeardBikes(float now)
        {
            IReadOnlyList<BleAdvertisement> heard = devices.LobbyScanResults;
            for (int i = 0; i < heard.Count; i++)
            {
                string id = heard[i].PlatformId;
                if (devices.PoolSlotOf(id) >= 0 || devices.RefusalOf(id) != BikeRefusal.None || (nextAttemptAt.TryGetValue(id, out float notBefore) && now < notBefore))
                {
                    continue;
                }

                // A bike that refuses (out of range, taken by another app) is tried again a few seconds later, not every frame.
                nextAttemptAt[id] = now + RetryAfterS;
                int slot = devices.ConnectPoolBike(heard[i]);
                if (slot < 0)
                {
                    return;
                }

                slotsTaken.Add(slot);
            }
        }

        private int PendingDemoRiders()
        {
            int pending = 0;
            foreach (string demo in demoRiders)
            {
                if (lobby.SeatOf(demo) < 0)
                {
                    pending++;
                }
            }

            return pending;
        }

        private void Build()
        {
            Canvas canvas = UiRuntime.Canvas("SplitLobbyCanvas", 60);
            canvas.transform.SetParent(transform, false);
            // Named *Panel: the layout check then knows it covers the Home screen beneath it on purpose.
            Image shade = UiRuntime.Bar(canvas.transform, "ShadePanel", new Color(0.04f, 0.045f, 0.06f, 1f), UiRuntime.Middle, Vector2.zero, Vector2.zero);
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = Vector2.one;
            shade.rectTransform.sizeDelta = Vector2.zero;
            shade.raycastTarget = true;

            RectTransform frame = UiRuntime.Empty(canvas.transform, "Frame", UiRuntime.Middle, Vector2.zero, new Vector2(1760f, 960f));
            UiRuntime.Text(frame, "Title", Loc.T("split.title"), 64f, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(0f, 0f), new Vector2(900f, 80f));
            UiRuntime.Text(frame, "Subtitle", Loc.T("split.subtitle"), 26f, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left,
                UiRuntime.TopLeft, new Vector2(4f, -84f), new Vector2(1400f, 36f));

            const float cardWidth = 416f;
            const float gap = 32f;
            for (int i = 0; i < LocalRide.MaxSeats; i++)
            {
                cards.Add(BuildCard(frame, i, new Vector2(i * (cardWidth + gap), -140f), new Vector2(cardWidth, 380f)));
            }

            status = UiRuntime.Text(frame, "Status", string.Empty, 22f, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(4f, -536f), new Vector2(1752f, 64f), true);

            RectTransform routeRow = UiRuntime.Panel(frame, "Route", UiRuntime.TopLeft, new Vector2(0f, -616f), new Vector2(1760f, 80f));
            UiRuntime.Text(routeRow, "Label", Loc.T("split.route"), 20f, UiRuntime.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(28f, -26f), new Vector2(120f, 28f));
            Button previous = UiRuntime.Secondary(routeRow, "Previous", "<", UiRuntime.TopLeft, new Vector2(150f, -12f), new Vector2(64f, 56f), 26f);
            routeLabel = UiRuntime.Text(routeRow, "Name", string.Empty, 28f, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, UiRuntime.TopLeft, new Vector2(230f, -18f), new Vector2(1300f, 44f));
            Button next = UiRuntime.Secondary(routeRow, "Next", ">", UiRuntime.TopRight, new Vector2(-150f, -12f), new Vector2(64f, 56f), 26f);
            previous.onClick.AddListener(() => StepRoute(-1));
            next.onClick.AddListener(() => StepRoute(+1));

            RectTransform raceRow = UiRuntime.Panel(frame, "Race", UiRuntime.TopLeft, new Vector2(0f, -708f), new Vector2(1760f, 80f));
            UiRuntime.Text(raceRow, "Label", Loc.T("split.race"), 20f, UiRuntime.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(28f, -26f), new Vector2(120f, 28f));
            raceModes[0] = UiRuntime.Secondary(raceRow, "FreeRide", Loc.T("split.race.free"), UiRuntime.TopLeft, new Vector2(150f, -12f), new Vector2(190f, 56f), 20f);
            raceModes[1] = UiRuntime.Secondary(raceRow, "Distance", Loc.T("split.race.distance"), UiRuntime.TopLeft, new Vector2(352f, -12f), new Vector2(190f, 56f), 20f);
            raceModes[2] = UiRuntime.Secondary(raceRow, "Time", Loc.T("split.race.time"), UiRuntime.TopLeft, new Vector2(554f, -12f), new Vector2(150f, 56f), 20f);
            raceModes[0].onClick.AddListener(() => SelectRace(RaceGoalKind.None));
            raceModes[1].onClick.AddListener(() => SelectRace(RaceGoalKind.Distance));
            raceModes[2].onClick.AddListener(() => SelectRace(RaceGoalKind.Time));
            raceValue = UiRuntime.NumberField(raceRow, "Value", string.Empty, true, 5, UiRuntime.TopLeft, new Vector2(728f, -12f), new Vector2(140f, 56f), 28f);
            raceValue.onEndEdit.AddListener(SetRaceValue);
            raceUnit = UiRuntime.Text(raceRow, "Unit", string.Empty, 24f, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(880f, -24f), new Vector2(60f, 32f));
            raceHint = UiRuntime.Text(raceRow, "Hint", string.Empty, 18f, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(948f, -12f), new Vector2(316f, 56f), true);

            // For bikes without a boost button: each boost starts by itself, or (off) waits for the keyboard.
            autoBoost = UiRuntime.Secondary(raceRow, "AutoBoost", string.Empty, UiRuntime.TopRight, new Vector2(-280f, -12f), new Vector2(200f, 56f), 20f);
            autoBoostLabel = autoBoost.GetComponentInChildren<TMP_Text>();
            autoBoost.onClick.AddListener(ToggleAutoBoost);
            Button boosts = UiRuntime.Secondary(raceRow, "Boosts", string.Empty, UiRuntime.TopRight, new Vector2(-28f, -12f), new Vector2(240f, 56f), 20f);
            boostsLabel = boosts.GetComponentInChildren<TMP_Text>();
            boosts.onClick.AddListener(ToggleBoosts);
            ShowRace();

            start = UiRuntime.Cta(frame, "Start", Loc.T("split.start"), UiRuntime.BottomRight, new Vector2(0f, 40f), new Vector2(420f, 80f), 28f);
            start.onClick.AddListener(StartRide);
            Button demo = UiRuntime.Secondary(frame, "Demo", Loc.T("split.add_demo"), UiRuntime.BottomRight, new Vector2(-452f, 40f), new Vector2(340f, 80f), 22f);
            demo.onClick.AddListener(AddDemoRider);
            Button back = UiRuntime.Secondary(frame, "Back", Loc.T("split.back"), UiRuntime.BottomLeft, new Vector2(0f, 40f), new Vector2(220f, 80f), 22f);
            back.onClick.AddListener(Close);
            // Demo riders only with the demo bike's switch on; scripted runs always have it.
            demo.gameObject.SetActive(TestTools.DemoBike);
            EventSystem.current?.SetSelectedGameObject(TestTools.DemoBike ? demo.gameObject : back.gameObject);
            ShowRoute();
        }

        private Card BuildCard(RectTransform frame, int seat, Vector2 position, Vector2 size)
        {
            RectTransform panel = UiRuntime.Panel(frame, "Seat " + (seat + 1), UiRuntime.TopLeft, position, size);
            var card = new Card();
            Color colour = LocalRide.SeatColours[seat];
            bool light = colour.r * 0.3f + colour.g * 0.55f + colour.b * 0.15f > 0.6f;
            card.ChipText = UiRuntime.Chip(panel, "Chip", LocalRide.SeatLabel(seat), colour, light ? UiRuntime.Ink : Color.white, 44f, UiRuntime.TopLeft, new Vector2(28f, -28f), new Vector2(120f, 96f));
            card.Chip = card.ChipText.transform.parent.GetComponent<Image>();
            card.Title = UiRuntime.Text(panel, "Title", string.Empty, 30f, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(28f, -150f), new Vector2(size.x - 56f, 40f));
            card.Detail = UiRuntime.Text(panel, "Detail", string.Empty, 22f, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, UiRuntime.TopLeft, new Vector2(28f, -198f), new Vector2(size.x - 56f, 80f), true);
            RectTransform weightRow = UiRuntime.Empty(panel, "Weight", UiRuntime.TopLeft, new Vector2(176f, -28f), new Vector2(212f, 96f));
            UiRuntime.Text(weightRow, "Label", Loc.T("split.weight"), 18f, UiRuntime.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(0f, -2f), new Vector2(140f, 24f));
            card.Weight = UiRuntime.NumberField(weightRow, "Value", LocalRide.DefaultWeightKg.ToString(), false, 3, UiRuntime.TopLeft, new Vector2(0f, -36f), new Vector2(128f, 58f), 30f);
            UiRuntime.Text(weightRow, "Unit", "kg", 24f, UiRuntime.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(140f, -50f), new Vector2(60f, 32f));
            card.Weight.onEndEdit.AddListener(text => SetWeight(seat, text));
            card.WeightRow = weightRow.gameObject;
            card.Progress = UiRuntime.Bar(panel, "Progress", colour, UiRuntime.BottomLeft, new Vector2(28f, 96f), new Vector2(0f, 6f));
            card.Remove = UiRuntime.Secondary(panel, "Remove", Loc.T("split.remove"), UiRuntime.BottomLeft, new Vector2(28f, 28f), new Vector2(180f, 52f), 18f);
            card.Remove.onClick.AddListener(() => RemoveSeat(seat));
            return card;
        }

        private void Refresh(float now)
        {
            IReadOnlyList<string> seats = lobby.Seats;
            string? candidate = FirstCandidate(now, out double progress);
            for (int i = 0; i < cards.Count; i++)
            {
                Card card = cards[i];
                bool taken = i < seats.Count;
                card.Chip.color = taken ? LocalRide.SeatColours[i] : new Color(1f, 1f, 1f, 0.14f);
                card.Remove.gameObject.SetActive(taken);
                card.WeightRow.SetActive(taken);
                float bar = 0f;
                if (taken)
                {
                    string id = seats[i];
                    if (id.StartsWith(DemoPrefix, StringComparison.Ordinal))
                    {
                        card.Title.text = Loc.T("split.card.demo");
                        card.Detail.text = Loc.T(boostsOn ? "split.card.demo_detail_boosts" : "split.card.demo_detail");
                    }
                    else
                    {
                        ZBikeDeviceController? bike = BikeOf(id);
                        card.Title.text = Label(bike, id);
                        string live = bike != null && bike.TryGetTelemetry(out BikeTelemetry telemetry) && !bike.IsTelemetryStale
                            ? Mathf.RoundToInt((float)(telemetry.CadenceRpm ?? 0.0)) + " rpm · " + (telemetry.PowerW ?? 0) + " W"
                            : DeviceManager.Describe(bike != null ? bike.State : ConnectionState.Disconnected);
                        card.Detail.text = boostsOn
                            ? live + "\n" + (bike != null && bike.HasButtonEvents ? Loc.T("split.card.button") : autoBoostOn ? Loc.T("split.card.auto") : Loc.T("split.card.key", i + 1))
                            : bike?.Capabilities != null && !bike.Capabilities.HasGears ? live + "\n" + Loc.T("split.card.no_shifting")
                            : live;
                    }

                    int kg = WeightOf(id);
                    if (!card.Weight.isFocused && (card.ShownId != id || card.ShownKg != kg))
                    {
                        card.Weight.SetTextWithoutNotify(kg.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        card.ShownId = id;
                        card.ShownKg = kg;
                    }
                }
                else if (i == seats.Count)
                {
                    card.Title.text = Loc.T(candidate != null ? "split.card.joining" : "split.card.free");
                    card.Detail.text = Loc.T("split.card.pedal");
                    bar = (float)progress;
                }
                else
                {
                    card.Title.text = Loc.T("split.card.free");
                    card.Detail.text = string.Empty;
                }

                card.Progress.rectTransform.sizeDelta = new Vector2(360f * bar, 6f);
            }

            if (start != null)
            {
                start.interactable = seats.Count >= 2;
            }

            if (status != null)
            {
                status.text = StatusLine();
            }
        }

        /// <summary>The bike (or demo rider) furthest through its hold for the next seat, for the progress bar.</summary>
        private string? FirstCandidate(float now, out double progress)
        {
            string? best = null;
            progress = 0.0;
            IReadOnlyList<ZBikeDeviceController> pool = devices.BikePool;
            for (int slot = 0; slot < pool.Count; slot++)
            {
                string? id = pool[slot].PlatformId;
                if (!string.IsNullOrEmpty(id) && lobby.SeatOf(id!) < 0)
                {
                    double p = lobby.Progress(id!, now);
                    if (p > progress)
                    {
                        progress = p;
                        best = id;
                    }
                }
            }

            foreach (string demo in demoRiders)
            {
                if (lobby.SeatOf(demo) < 0)
                {
                    double p = lobby.Progress(demo, now);
                    if (p > progress)
                    {
                        progress = p;
                        best = demo;
                    }
                }
            }

            return best;
        }

        private string StatusLine()
        {
            if (!devices.IsBluetoothAvailable)
            {
                return Loc.T("split.status.nobt", devices.BluetoothUnavailableText ?? string.Empty);
            }

            if (permissionNote != null)
            {
                return permissionNote;
            }

            int heard = devices.LobbyScanResults.Count;
            int ready = 0;
            int connecting = 0;
            IReadOnlyList<ZBikeDeviceController> pool = devices.BikePool;
            for (int slot = 0; slot < pool.Count; slot++)
            {
                if (string.IsNullOrEmpty(pool[slot].PlatformId))
                {
                    continue;
                }

                switch (pool[slot].State)
                {
                    case ConnectionState.Ready:
                        ready++;
                        break;
                    case ConnectionState.Connecting:
                    case ConnectionState.Discovering:
                    case ConnectionState.Configuring:
                    case ConnectionState.Lost:
                        connecting++;
                        break;
                }
            }

            string line = Loc.T("split.status.line", devices.BluetoothStatus, heard, ready) + (connecting > 0 ? " · " + Loc.T("split.status.connecting", connecting) : string.Empty);
            if (heard == 0)
            {
                line += "\n" + Loc.T("split.status.switch_on");
            }
            else if (lobby.Seats.Count < 2)
            {
                line += "\n" + Loc.T("split.status.two_riders");
            }

            return line;
        }

        private ZBikeDeviceController? BikeOf(string platformId)
        {
            IReadOnlyList<ZBikeDeviceController> pool = devices.BikePool;
            for (int slot = 0; slot < pool.Count; slot++)
            {
                if (pool[slot].PlatformId == platformId)
                {
                    return pool[slot];
                }
            }

            return null;
        }

        private int SlotOf(string platformId)
        {
            IReadOnlyList<ZBikeDeviceController> pool = devices.BikePool;
            for (int slot = 0; slot < pool.Count; slot++)
            {
                if (pool[slot].PlatformId == platformId)
                {
                    return slot;
                }
            }

            return -1;
        }

        /// <summary>A bike's name with the end of its serial number or address: every Infinity advertises as "ZInfinity".</summary>
        private static string Label(ZBikeDeviceController? bike, string platformId)
        {
            string name = bike?.ProductName ?? bike?.AdvertisedName ?? Loc.T("split.bike");
            string? serial = bike?.DeviceInformation?.SerialNumber;
            string tail = !string.IsNullOrEmpty(serial) ? serial! : platformId.Replace(":", string.Empty);
            return name + " ·" + (tail.Length > 4 ? tail.Substring(tail.Length - 4) : tail);
        }

        /// <summary>True while a number is being typed: Escape then leaves the field, not the lobby.</summary>
        private bool IsTyping()
        {
            if (raceValue != null && raceValue.isFocused)
            {
                return true;
            }

            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i].Weight.isFocused)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The key a seat's weight is remembered under: the bike's serial number when known, else its address; none for a demo rider.</summary>
        private string? WeightKey(string id)
        {
            if (id.StartsWith(DemoPrefix, StringComparison.Ordinal))
            {
                return null;
            }

            string? serial = BikeOf(id)?.DeviceInformation?.SerialNumber;
            return WeightKeyPrefix + (!string.IsNullOrEmpty(serial) ? serial! : id);
        }

        /// <summary>The weight of the rider on a bike: what was typed in this lobby, else what was typed for that bike before, else 75 kg.</summary>
        private int WeightOf(string id)
        {
            if (weights.TryGetValue(id, out int kg))
            {
                return kg;
            }

            string? key = WeightKey(id);
            return key != null ? Mathf.Clamp(PlayerPrefs.GetInt(key, LocalRide.DefaultWeightKg), LocalRide.MinWeightKg, LocalRide.MaxWeightKg) : LocalRide.DefaultWeightKg;
        }

        private void SetWeight(int seat, string text)
        {
            if (seat < 0 || seat >= lobby.Seats.Count)
            {
                return;
            }

            string id = lobby.Seats[seat];
            if (int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int typed))
            {
                int kg = Mathf.Clamp(typed, LocalRide.MinWeightKg, LocalRide.MaxWeightKg);
                weights[id] = kg;
                string? key = WeightKey(id);
                if (key != null)
                {
                    PlayerPrefs.SetInt(key, kg);
                    PlayerPrefs.Save();
                }
            }

            // Whatever was typed, the field shows the weight in force again.
            cards[seat].ShownId = null;
        }

        /// <summary>Chooses free ride, a distance or a time (the lobby's three race buttons; scripted captures use it too).</summary>
        public void SelectRace(RaceGoalKind kind)
        {
            raceKind = kind;
            PlayerPrefs.SetInt(RaceKindKey, (int)kind);
            PlayerPrefs.Save();
            ShowRace();
        }

        private void SetRaceValue(string text)
        {
            if (float.TryParse(text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float typed) && typed > 0f)
            {
                if (raceKind == RaceGoalKind.Distance)
                {
                    raceKm = Mathf.Clamp(Mathf.Round(typed * 10f) / 10f, MinRaceKm, MaxRaceKm);
                    PlayerPrefs.SetFloat(RaceKmKey, raceKm);
                }
                else if (raceKind == RaceGoalKind.Time)
                {
                    raceMin = Mathf.Clamp(Mathf.Round(typed), MinRaceMin, MaxRaceMin);
                    PlayerPrefs.SetFloat(RaceMinKey, raceMin);
                }

                PlayerPrefs.Save();
            }

            ShowRace();
        }

        private void ToggleBoosts()
        {
            boostsOn = !boostsOn;
            PlayerPrefs.SetInt(BoostsKey, boostsOn ? 1 : 0);
            PlayerPrefs.Save();
            ShowRace();
        }

        private void ToggleAutoBoost()
        {
            autoBoostOn = !autoBoostOn;
            PlayerPrefs.SetInt(AutoBoostKey, autoBoostOn ? 1 : 0);
            PlayerPrefs.Save();
            ShowRace();
        }

        private void ShowRace()
        {
            for (int i = 0; i < raceModes.Length; i++)
            {
                bool selected = i == (raceKind == RaceGoalKind.None ? 0 : raceKind == RaceGoalKind.Distance ? 1 : 2);
                if (raceModes[i] != null && raceModes[i].targetGraphic != null)
                {
                    raceModes[i].targetGraphic.color = selected ? UiRuntime.ZycleRed : Color.white;
                }
            }

            if (raceValue != null)
            {
                // Shown in the app language ("10,5" in Spanish); SetRaceValue reads either separator.
                raceValue.gameObject.SetActive(raceKind != RaceGoalKind.None);
                raceValue.SetTextWithoutNotify(raceKind == RaceGoalKind.Distance ? raceKm.ToString("0.#", Loc.Culture) : raceMin.ToString("0", Loc.Culture));
            }

            if (raceUnit != null)
            {
                raceUnit.text = raceKind == RaceGoalKind.Distance ? "km" : raceKind == RaceGoalKind.Time ? "min" : string.Empty;
            }

            if (raceHint != null)
            {
                RouteDescriptor? route = routes[routeIndex];
                bool roadEndsFirst = raceKind == RaceGoalKind.Distance && route != null && !route.IsLoop && raceKm * 1000f > route.LengthM;
                raceHint.text = raceKind == RaceGoalKind.None ? Loc.T("split.race.hint_free")
                    : raceKind == RaceGoalKind.Time ? Loc.T("split.race.hint_time")
                    : roadEndsFirst ? Loc.T("split.race.hint_road_ends")
                    : Loc.T("split.race.hint_distance");
            }

            if (boostsLabel != null)
            {
                boostsLabel.text = Loc.T(boostsOn ? "split.boosts.on" : "split.boosts.off");
                boostsLabel.color = boostsOn ? Color.white : UiRuntime.TextFaint;
            }

            if (autoBoost != null && autoBoostLabel != null)
            {
                autoBoost.gameObject.SetActive(boostsOn);
                autoBoostLabel.text = Loc.T(autoBoostOn ? "split.auto.on" : "split.auto.off");
                autoBoostLabel.color = autoBoostOn ? Color.white : UiRuntime.TextFaint;
            }
        }

        private RaceGoal ChosenRace()
        {
            switch (raceKind)
            {
                case RaceGoalKind.Distance:
                    return RaceGoal.Distance(raceKm * 1000.0);
                case RaceGoalKind.Time:
                    return RaceGoal.Time(raceMin * 60.0);
                default:
                    return RaceGoal.None;
            }
        }

        private void RemoveSeat(int seat)
        {
            if (seat < 0 || seat >= lobby.Seats.Count)
            {
                return;
            }

            string id = lobby.Seats[seat];
            if (id.StartsWith(DemoPrefix, StringComparison.Ordinal))
            {
                demoRiders.Remove(id);
                lobby.Report(id, false, 0.0, Time.unscaledTime);
            }
            else
            {
                lobby.Remove(id);
            }
        }

        private void StepRoute(int step)
        {
            routeIndex = (routeIndex + step + routes.Count) % routes.Count;
            ShowRoute();
            ShowRace();
        }

        private void ShowRoute()
        {
            if (routeLabel == null)
            {
                return;
            }

            RouteDescriptor? route = routes[routeIndex];
            routeLabel.text = route == null
                ? Loc.T("split.route.demo", Loc.Text("Coast Loop (demo)"), 2.0)
                : Loc.T("split.route.line", Loc.Text(route.Name), route.LengthM / 1000.0, route.AscentM);
        }

        /// <summary>Seats the riders in lobby order, lets the bikes nobody pedalled go and loads the ride.</summary>
        public void StartRide()
        {
            IReadOnlyList<string> seats = lobby.Seats;
            if (seats.Count < 2)
            {
                return;
            }

            leaving = true;
            LocalRide.Clear();
            var used = new HashSet<int>();
            for (int i = 0; i < seats.Count; i++)
            {
                string id = seats[i];
                if (id.StartsWith(DemoPrefix, StringComparison.Ordinal))
                {
                    LocalRide.Add(LocalRide.DemoBike(i), WeightOf(id));
                    continue;
                }

                int slot = SlotOf(id);
                if (slot >= 0)
                {
                    used.Add(slot);
                    IBikeDevice pooled = devices.PoolDevice(slot);
                    LocalRide.Add(pooled, WeightOf(id), boostsOn && autoBoostOn && !pooled.HasBoostButton);
                }
            }

            foreach (int slot in slotsTaken)
            {
                if (!used.Contains(slot))
                {
                    devices.DisconnectPoolBike(slot);
                }
            }

            devices.StopLobbyScan();
            RideSession.SelectedRoute = routes[routeIndex];
            RideSession.SelectedWorkout = null;
            LocalRide.Race = ChosenRace();
            LocalRide.Boosts = boostsOn;
            int automatic = 0;
            for (int i = 0; i < LocalRide.Seats.Count; i++)
            {
                automatic += LocalRide.Seats[i].AutoBoost ? 1 : 0;
            }

            ZSimRuntime.Log.Info("Split", "lobby: starting with " + LocalRide.Seats.Count + " riders, race " + LocalRide.Race + ", boosts " + (boostsOn ? "on" : "off")
                + ", auto-use " + (autoBoostOn ? "on" : "off") + " (" + automatic + " riders)");
            // Through the loading screen, as a single rider's ride (AppFlow.LoadRide); scripted runs load it directly.
            if (AppFlow.IsScripted)
            {
                SceneManager.LoadScene(AppFlow.DemoRideScene);
            }
            else
            {
                LoadingScreen.Begin(RideSession.SelectedRoute);
            }
        }

        private void ReleaseBikes()
        {
            leaving = true;
            devices.StopLobbyScan();
            foreach (int slot in slotsTaken)
            {
                if (slot != 0 || !slotZeroWasBusy)
                {
                    devices.DisconnectPoolBike(slot);
                }
            }

            LocalRide.Clear();
        }

        /// <summary>Leaves the lobby: the bikes it connected are let go (a bike that was already connected stays).</summary>
        public void Close()
        {
            ReleaseBikes();
            Action? closed = onClosed;
            Destroy(gameObject);
            closed?.Invoke();
        }
    }
}
