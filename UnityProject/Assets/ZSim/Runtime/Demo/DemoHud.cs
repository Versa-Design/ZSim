#nullable enable
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ZSim.Core.Profiles;
using ZSim.Core.Routes;
using ZSim.Unity.App;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// uGUI + TextMeshPro HUD for the demo ride (P1 power card, P2 road panel, P5 gear
    /// panel) in the design's colours: power zones on the Coggan bounds, gradient bands, the
    /// cassette ladder with the engaged sprocket in red, the next 500 m of road as coloured slices. Refreshes ten
    /// times a second with allocation-free SetText calls; the scene builder (DemoHudBuilder) wires every reference.
    /// The presets that exist here: Minimal (reduced power card, gradient only, ratio and bars),
    /// Standard, Data-rich (plus NP, IF, lap time and the route profile); applied by activating and resizing panels.
    /// </summary>
    public sealed class DemoHud : MonoBehaviour
    {
        public const int ProfileSlices = 20;
        public const float ProfileLengthM = 500f;
        public const int RingTeeth = 52;
        public const int RouteSlices = 40;
        // Size C: HUD notes 22, values 32-34, gradient 64; the panels grow to hold them.
        public static readonly Vector2 PowerCardMinimal = new Vector2(450f, 280f);
        public static readonly Vector2 PowerCardStandard = new Vector2(450f, 364f);
        public static readonly Vector2 PowerCardDataRich = new Vector2(450f, 444f);
        public static readonly Vector2 RoadPanelMinimal = new Vector2(300f, 104f);
        public static readonly Vector2 RoadPanelFull = new Vector2(620f, 200f);
        /// <summary>The road panel's elevation and climb columns ("m desnivel" at 22).</summary>
        public const float RoadStatWidth = 136f;
        /// <summary>PAUSE at the top right (the camera and help buttons left of it).</summary>
        public const float PauseButtonWidth = 150f;
        public static readonly Vector2 GearPanelMinimal = new Vector2(480f, 157f);
        public static readonly Vector2 GearPanelFull = new Vector2(640f, 157f);
        public const float LadderMinimalX = 24f;
        public const float LadderFullX = 150f;

        /// <summary>
        /// The gear tile, bottom right where the shift buttons once were (the buttons went, the readout of the bike's gear stays).
        /// </summary>
        public static readonly Vector2 GearTileSize = new Vector2(180f, 132f);
        public static readonly Vector2 GearTilePosition = new Vector2(-24f, 24f);

        /// <summary>The colours of power zones Z1 to Z7.</summary>
        public static readonly Color[] ZoneColours =
        {
            new Color32(0x8A, 0x8F, 0x98, 0xFF), new Color32(0x3B, 0x82, 0xF6, 0xFF), new Color32(0x22, 0xC5, 0x5E, 0xFF), new Color32(0xEA, 0xB3, 0x08, 0xFF),
            new Color32(0xF9, 0x73, 0x16, 0xFF), new Color32(0xEF, 0x44, 0x44, 0xFF), new Color32(0xA8, 0x55, 0xF7, 0xFF),
        };

        /// <summary>Keys of the Z1 to Z7 names in strings.csv.</summary>
        public static readonly string[] ZoneNameKeys = { "zones.name.1", "zones.name.2", "zones.name.3", "zones.name.4", "zones.name.5", "zones.name.6", "zones.name.7" };
        public static readonly Color TextDim = new Color(1f, 1f, 1f, 0.72f);

        [SerializeField] private DemoRideController? ride;
        [SerializeField] private float refreshIntervalS = 0.1f;

        [Header("Power card")]
        [SerializeField] private TMP_Text? power;
        [SerializeField] private TMP_Text? wattsPerKg;
        [SerializeField] private Image[] zoneSegments = Array.Empty<Image>();
        [SerializeField] private Image? zoneChip;
        [SerializeField] private TMP_Text? zoneChipText;
        [SerializeField] private TMP_Text? zoneName;
        [SerializeField] private TMP_Text? averagePower;
        [SerializeField] private TMP_Text? cadence;
        [SerializeField] private TMP_Text? heartRate;
        [SerializeField] private TMP_Text? speed;
        [SerializeField] private TMP_Text? distance;
        [SerializeField] private TMP_Text? time;
        [SerializeField] private TMP_Text? energy;

        [Header("Road panel")]
        [SerializeField] private TMP_Text? grade;
        [SerializeField] private TMP_Text? elevation;
        [SerializeField] private TMP_Text? ascent;
        [SerializeField] private RectTransform[] profileSlices = Array.Empty<RectTransform>();
        [SerializeField] private Image[] profileSliceImages = Array.Empty<Image>();
        [SerializeField] private float profileMinHeight = 8f;
        [SerializeField] private float profileMaxHeight = 48f;

        [Header("Gear panel")]
        [SerializeField] private Image[] cassetteBars = Array.Empty<Image>();
        [SerializeField] private TMP_Text? sprocket;
        [SerializeField] private TMP_Text? ratio;
        [SerializeField] private TMP_Text? gearNumber;
        [SerializeField] private Color cassetteEngaged = ZSim.Unity.App.UiRuntime.ZycleRed;
        [SerializeField] private Color cassetteIdle = new Color(1f, 1f, 1f, 0.3f);

        [Header("Buttons")]
        [SerializeField] private Button? pauseButton;
        [SerializeField] private Button? helpButton;
        [SerializeField] private Button? cameraButton;
        [SerializeField] private TMP_Text? pauseLabel;
        [SerializeField] private DemoRideOverlay? overlay;

        [Header("Presets")]
        [SerializeField] private RectTransform? powerCard;
        [SerializeField] private RectTransform? roadPanel;
        [SerializeField] private RectTransform? gearPanel;
        [SerializeField] private RectTransform? gearLadder;
        [SerializeField] private GameObject[] standardItems = Array.Empty<GameObject>();
        [SerializeField] private GameObject[] dataRichItems = Array.Empty<GameObject>();
        [SerializeField] private TMP_Text? normalizedPower;
        [SerializeField] private TMP_Text? intensityFactor;
        [SerializeField] private TMP_Text? lapTime;
        [SerializeField] private TMP_Text? routeLabel;
        [SerializeField] private RectTransform[] routeSlices = Array.Empty<RectTransform>();
        [SerializeField] private Image[] routeSliceImages = Array.Empty<Image>();
        [SerializeField] private RectTransform? routeMarker;
        [SerializeField] private float routeMinHeight = 6f;
        [SerializeField] private float routeMaxHeight = 56f;

        private readonly float[] profileAltitude = new float[ProfileSlices + 1];
        private readonly float[] profileGrade = new float[ProfileSlices];
        private float nextRefresh;
        private bool gearCompact;
        private bool splitMode;
        private int gearsShown = -1;
        private int ergLayout = -1;
        private UnitSystem units = UnitSystem.Metric;
        private GameObject? gearRing;
        private bool routeProfileBuilt;

        // Texts in the app language, fetched once (the refresh only passes them to allocation-free SetText calls).
        private readonly string[] zoneNames = new string[7];
        private float zoneNameSize = 22f;
        private string pauseText = "PAUSE";
        private string resumeText = "RESUME";
        private string averageFormat = "<size=22><color=#FFFFFF7A>AVG </color></size>{0}<size=22> W</size>";
        private string gearRingFormat = "<size=40%><color=#FFFFFFB8>GEAR</color></size>\n{0}-{1}";
        private string gearFormat = "<size=40%><color=#FFFFFFB8>GEAR</color></size>\n{0}";
        private string gearNumberFormat = "Gear {0} / {1}";
        private string sprocketFormat = "Sprocket <b>{0}</b> · {1} T";

        /// <summary>The preset shown now.</summary>
        public HudPreset Preset { get; private set; } = HudPreset.Standard;

        /// <summary>
        /// Zone index 0 (Z1) to 6 (Z7) for a power at a given FTP, by the active rider's zones (Coggan's 55/75/90/105/120/150 %
        /// unless the profile has custom limits). Percent targets pass the percentage with an FTP of 100.
        /// </summary>
        public static int ZoneIndex(float powerW, float ftpW)
        {
            return ftpW > 1f ? App.Riders.Zones.ZoneOf(powerW, Mathf.RoundToInt(ftpW)) - 1 : 0;
        }

        /// <summary>Gradient band colour: descents blue, flat dim, then Z3 to Z7 colours for 1-3, 3-6, 6-9, 9-12 and over 12 %.</summary>
        public static Color BandColour(float gradePercent)
        {
            if (gradePercent < -1f)
            {
                return ZoneColours[1];
            }

            if (gradePercent <= 1f)
            {
                return TextDim;
            }

            if (gradePercent <= 3f)
            {
                return ZoneColours[2];
            }

            if (gradePercent <= 6f)
            {
                return ZoneColours[3];
            }

            if (gradePercent <= 9f)
            {
                return ZoneColours[4];
            }

            return gradePercent <= 12f ? ZoneColours[5] : ZoneColours[6];
        }

        /// <summary>
        /// Shows a preset by activating and resizing panels, nothing is rebuilt: Minimal hides the zone name, the
        /// average, the second row, the road details and the chainring and shrinks the three panels; Data-rich adds
        /// the third row and the route profile. The stored choice is applied in Start; the pause menu switches it.
        /// </summary>
        public void ApplyPreset(HudPreset preset)
        {
            Preset = preset;
            bool standard = preset != HudPreset.Minimal;
            bool rich = preset == HudPreset.DataRich;
            foreach (GameObject item in standardItems)
            {
                if (item != null)
                {
                    item.SetActive(standard);
                }
            }

            foreach (GameObject item in dataRichItems)
            {
                if (item != null)
                {
                    item.SetActive(rich);
                }
            }

            if (powerCard != null)
            {
                powerCard.sizeDelta = rich ? PowerCardDataRich : standard ? PowerCardStandard : PowerCardMinimal;
            }

            if (roadPanel != null)
            {
                roadPanel.sizeDelta = standard ? RoadPanelFull : RoadPanelMinimal;
            }

            if (gearPanel != null && !gearCompact)
            {
                gearPanel.sizeDelta = standard ? GearPanelFull : GearPanelMinimal;
            }

            if (gearLadder != null && !gearCompact)
            {
                gearLadder.anchoredPosition = new Vector2(standard ? LadderFullX : LadderMinimalX, gearLadder.anchoredPosition.y);
            }

            if (gearCompact && gearRing != null)
            {
                gearRing.SetActive(false);
            }

            // The panels that just appeared show current values at once, not on the next refresh tick; the ERG layout is
            // applied again over the preset's choice.
            ergLayout = -1;
            if (ride != null)
            {
                RefreshPower();
                RefreshRoad();
                RefreshGear();
            }
        }

        /// <summary>
        /// Split-screen rides have a small HUD in every pane (SplitHud): the single-rider cards and the camera
        /// button step aside; pause and help stay.
        /// </summary>
        public void SetSplitMode()
        {
            splitMode = true;
            foreach (RectTransform? panel in new[] { powerCard, roadPanel, gearPanel })
            {
                if (panel != null)
                {
                    panel.gameObject.SetActive(false);
                }
            }

            cameraButton?.gameObject.SetActive(false);

            // The caption and the corner mark sit where the first pane's strip goes.
            HideCornerMark();
        }

        /// <summary>The bottom-left Zycle mark and the "demo ride" caption go (split screen, and any real bike).</summary>
        private void HideCornerMark()
        {
            Canvas? canvas = GetComponentInParent<Canvas>();
            if (canvas != null)
            {
                foreach (Transform child in canvas.rootCanvas.transform)
                {
                    if (child.name == "Caption" || child.name == "Watermark")
                    {
                        child.gameObject.SetActive(false);
                    }
                }
            }
        }

        /// <summary>Lets a single-line text shrink down to <paramref name="minSize"/> when a translation is longer than its box.</summary>
        public static void ShrinkToFit(TMP_Text? text, float minSize)
        {
            if (text == null)
            {
                return;
            }

            text.fontSizeMax = text.fontSize;
            // Never under the floor of size C, whatever the caller asks.
            text.fontSizeMin = Mathf.Min(text.fontSize, Mathf.Max(minSize, UiType.Floor));
            text.enableAutoSizing = true;
        }

        private void Awake()
        {
            for (int i = 0; i < zoneNames.Length; i++)
            {
                zoneNames[i] = Loc.T(ZoneNameKeys[i]);
            }

            zoneNameSize = zoneName != null ? zoneName.fontSize : UiType.Notes;

            pauseText = Loc.T("hud.button.pause");
            resumeText = Loc.T("hud.button.resume");
            averageFormat = "<size=" + UiType.Notes + "><color=#FFFFFF7A>" + Loc.T("hud.avg") + " </color></size>{0}<size=" + UiType.Notes + "> W</size>";
            string gear = "<size=40%><color=#FFFFFFB8>" + Loc.T("hud.gear.tile") + "</color></size>\n";
            gearRingFormat = gear + "{0}-{1}";
            gearFormat = gear + "{0}";
            gearNumberFormat = Loc.T("hud.gear.number");
            sprocketFormat = Loc.T("hud.gear.sprocket");
            routeLabel?.SetText(Loc.T("hud.route"));
        }

        private void Start()
        {
            ApplyUnits(Riders.Units);
            CompactGearPanel();
            ApplyPreset(HudPresets.Current);
            if (ride != null)
            {
                cameraButton?.onClick.AddListener(() => Click(ride.CycleCamera));
                if (!ride.IsDemoBike)
                {
                    // Only the demo bike's ride shows the corner mark and its caption.
                    HideCornerMark();
                }
            }

            if (overlay != null)
            {
                pauseButton?.onClick.AddListener(() => Click(overlay.TogglePause));
                helpButton?.onClick.AddListener(() => Click(overlay.ToggleHelp));
            }
        }

        /// <summary>HUD buttons act and drop keyboard focus, so Space and the arrows keep their ride meaning afterwards.</summary>
        private static void Click(Action action)
        {
            action();
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
        }

        private void Update()
        {
            if (ride == null || Time.unscaledTime < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.unscaledTime + refreshIntervalS;
            if (pauseLabel != null)
            {
                string label = ride.IsPaused ? resumeText : pauseText;
                if (pauseLabel.text != label)
                {
                    pauseLabel.text = label;
                }
            }

            RefreshPower();
            RefreshRoad();
            RefreshGear();
        }

        private void RefreshPower()
        {
            if (ride == null)
            {
                return;
            }

            power?.SetText("{0}<size=40><color=#FFFFFFB8> W</color></size>", (float)ride.PowerW);
            HudText.Set(wattsPerKg, "{0:0.0}", ride.RiderKg > 1f ? ride.PowerW / ride.RiderKg : 0f);
            int zone = ZoneIndex(ride.PowerW, ride.FtpW);
            for (int i = 0; i < zoneSegments.Length && i < ZoneColours.Length; i++)
            {
                Color c = ZoneColours[i];
                c.a = i == zone ? 1f : 0.3f;
                zoneSegments[i].color = c;
            }

            if (zoneChip != null)
            {
                zoneChip.color = ZoneColours[zone];
            }

            zoneChipText?.SetText("Z{0}", (float)(zone + 1));
            if (zoneName != null && zoneName.text != zoneNames[zone])
            {
                zoneName.text = zoneNames[zone];

                // Long zone names ("Recuperación activa") shrink to their box instead of running into AVG (on a zone change only).
                zoneName.fontSize = zoneNameSize;
                float width = zoneName.GetPreferredValues(zoneName.text).x;
                // The free space before the right-aligned AVG figure, which shares this row (the rect itself runs under it).
                float box = Mathf.Min(zoneName.rectTransform.rect.width, 150f);
                if (width > box && width > 0f)
                {
                    zoneName.fontSize = Mathf.Max(UiType.Floor, zoneNameSize * box / width);
                }
            }

            averagePower?.SetText(averageFormat, (float)Math.Round(ride.AveragePowerW));
            cadence?.SetText("{0}", (float)ride.CadenceRpm);
            heartRate?.SetText("{0}", (float)ride.HeartRateBpm);
            HudText.Set(speed, "{0:0.0}", (float)Units.Speed(ride.SpeedMps, units));
            HudText.Set(distance, "{0:0.00}", (float)Units.Distance(ride.TotalDistanceM, units));
            int seconds = (int)ride.ElapsedS;
            time?.SetText("{0:00}:{1:00}", seconds / 60, seconds % 60);
            energy?.SetText("{0}", (float)Math.Round(ride.EnergyKj));
            if (Preset == HudPreset.DataRich)
            {
                normalizedPower?.SetText("{0}", (float)Math.Round(ride.NormalizedPowerW));
                HudText.Set(intensityFactor, "{0:0.00}", (float)ride.IntensityFactor);
                int lapSeconds = (int)ride.LapElapsedS;
                lapTime?.SetText("{0:00}:{1:00}", lapSeconds / 60, lapSeconds % 60);
            }
        }

        private void RefreshRoad()
        {
            if (ride == null)
            {
                return;
            }

            ApplyErgLayout(ride.InErgInterval);
            float gradePercent = (float)ride.GradePercent;
            if (grade != null)
            {
                HudText.Set(grade, "{0:0.0}<size=24> %</size>", gradePercent);
                grade.color = gradePercent > 1f || gradePercent < -1f ? BandColour(gradePercent) : Color.white;
            }

            elevation?.SetText("{0}", (float)Math.Round(Units.Height(ride.AltitudeM, units)));
            ascent?.SetText("{0}", (float)Math.Round(Units.Height(ride.AscentM, units)));

            RouteTrack? track = ride.Track;
            if (track == null)
            {
                return;
            }

            if (Preset == HudPreset.DataRich)
            {
                RefreshRouteProfile(track);
            }

            if (profileSlices.Length == 0)
            {
                return;
            }

            double first = track.FirstS;
            double length = track.LastS - first;
            double step = ProfileLengthM / ProfileSlices;
            float min = float.MaxValue;
            float max = float.MinValue;
            for (int k = 0; k <= ProfileSlices; k++)
            {
                double s = ride.DistanceM + k * step;
                if (length > 1.0 && s > track.LastS)
                {
                    s = first + (s - first) % length;
                }

                RoutePose pose = track.PoseAt(s);
                profileAltitude[k] = (float)pose.Y;
                if (k < ProfileSlices)
                {
                    profileGrade[k] = (float)pose.GradePercent;
                }

                min = Mathf.Min(min, profileAltitude[k]);
                max = Mathf.Max(max, profileAltitude[k]);
            }

            bool flat = max - min < 3f;
            for (int k = 0; k < profileSlices.Length && k < ProfileSlices; k++)
            {
                float altitude = 0.5f * (profileAltitude[k] + profileAltitude[k + 1]);
                float height = flat ? profileMinHeight + 10f : Mathf.Lerp(profileMinHeight, profileMaxHeight, Mathf.InverseLerp(min, max, altitude));
                Vector2 size = profileSlices[k].sizeDelta;
                if (Mathf.Abs(size.y - height) > 0.5f)
                {
                    profileSlices[k].sizeDelta = new Vector2(size.x, height);
                }

                if (k < profileSliceImages.Length)
                {
                    profileSliceImages[k].color = BandColour(profileGrade[k]);
                }
            }
        }

        /// <summary>
        /// P3b of the Data-rich preset: the whole route as forty slices coloured by gradient band and sized by
        /// altitude, built once per route, with a marker at the rider's position and the length and climb in the label.
        /// </summary>
        private void RefreshRouteProfile(RouteTrack track)
        {
            if (ride == null || routeSlices.Length == 0)
            {
                return;
            }

            double first = track.FirstS;
            double length = track.LastS - first;
            if (length < 1.0)
            {
                return;
            }

            if (!routeProfileBuilt)
            {
                routeProfileBuilt = true;
                int n = routeSlices.Length;
                var altitudes = new float[n + 1];
                float min = float.MaxValue;
                float max = float.MinValue;
                float climb = 0f;
                float previous = 0f;
                const int fine = 8;
                for (int k = 0; k <= n * fine; k++)
                {
                    double s = first + Math.Min(length, length * k / (n * fine));
                    float y = (float)track.PoseAt(s).Y;
                    if (k > 0 && y > previous)
                    {
                        climb += y - previous;
                    }

                    previous = y;
                    if (k % fine == 0)
                    {
                        altitudes[k / fine] = y;
                        min = Mathf.Min(min, y);
                        max = Mathf.Max(max, y);
                    }
                }

                bool flat = max - min < 3f;
                float sliceLengthM = (float)(length / n);
                for (int k = 0; k < n; k++)
                {
                    float altitude = 0.5f * (altitudes[k] + altitudes[k + 1]);
                    float height = flat ? routeMinHeight + 10f : Mathf.Lerp(routeMinHeight, routeMaxHeight, Mathf.InverseLerp(min, max, altitude));
                    Vector2 size = routeSlices[k].sizeDelta;
                    routeSlices[k].sizeDelta = new Vector2(size.x, height);
                    if (k < routeSliceImages.Length)
                    {
                        routeSliceImages[k].color = BandColour((altitudes[k + 1] - altitudes[k]) / sliceLengthM * 100f);
                    }
                }

                routeLabel?.SetText(Loc.T("hud.route.summary", Riders.Distance(length), Riders.Climb(climb)));
            }

            if (routeMarker != null && routeMarker.parent is RectTransform strip)
            {
                float u = Mathf.Clamp01((float)((ride.DistanceM - first) / length));
                routeMarker.anchoredPosition = new Vector2(u * strip.rect.width, 0f);
            }
        }

        /// <summary>
        /// Turns the scene's gear panel (chainring, cassette ladder, sprocket and teeth, ratio) into one small tile in the
        /// bottom right corner that only says the gear: "7", or "1-7" (ring and sprocket) on a bike with two chainrings.
        /// Done here rather than in DemoHudBuilder so the DemoRide scene is not regenerated.
        /// </summary>
        private void CompactGearPanel()
        {
            if (gearPanel == null || gearNumber == null || gearCompact)
            {
                return;
            }

            gearCompact = true;
            foreach (Transform child in gearPanel)
            {
                child.gameObject.SetActive(child == gearNumber.transform);
                if (child.name == "Ring")
                {
                    gearRing = child.gameObject;
                }
            }

            gearPanel.anchorMin = gearPanel.anchorMax = new Vector2(1f, 0f);
            gearPanel.pivot = new Vector2(1f, 0f);
            gearPanel.sizeDelta = GearTileSize;
            gearPanel.anchoredPosition = GearTilePosition;

            RectTransform rect = gearNumber.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(8f, 6f);
            rect.offsetMax = new Vector2(-8f, -6f);
            gearNumber.alignment = TextAlignmentOptions.Center;
            gearNumber.color = Color.white;
            gearNumber.fontStyle = FontStyles.Bold;
            gearNumber.fontSize = UiType.Primary;
            gearNumber.enableAutoSizing = false;
            gearNumber.richText = true;
        }

        /// <summary>The active rider's units: speed, distance, elevation and climb, with their labels.</summary>
        private void ApplyUnits(UnitSystem system)
        {
            units = system;
            Label(speed, "SpeedUnit", Units.SpeedUnit(system));
            Label(distance, "DistanceUnit", Units.DistanceUnit(system));
            Label(elevation, "ElevationUnit", Loc.T("hud.unit.elevation", Units.HeightUnit(system)));
            Label(ascent, "AscentUnit", Loc.T("hud.unit.ascent", Units.HeightUnit(system)));
        }

        private static void Label(TMP_Text? value, string name, string text)
        {
            Transform? label = value != null && value.transform.parent != null ? value.transform.parent.Find(name) : null;
            if (label != null && label.TryGetComponent(out TMP_Text tmp))
            {
                tmp.text = text;
            }
        }

        /// <summary>
        /// While a workout's ERG interval runs the workout sets the power, so the slope and elevation panel at the top and
        /// the route profile of the Data-rich preset are hidden; they come back for a
        /// free-ride or SIM interval.
        /// </summary>
        private void ApplyErgLayout(bool erg)
        {
            int state = erg ? 1 : 0;
            if (splitMode || ergLayout == state)
            {
                return;
            }

            ergLayout = state;
            roadPanel?.gameObject.SetActive(!erg);
            foreach (GameObject item in dataRichItems)
            {
                if (item != null && item.name == "RouteProfile")
                {
                    item.SetActive(!erg && Preset == HudPreset.DataRich);
                }
            }
        }

        /// <summary>
        /// The gear tile only shows while the bike reports its gear: a ZBike 2.0 without
        /// the Zycle protocol shifts by itself, so it would take room and say nothing. It also hides
        /// while the bike holds a target power (ERG, Watt Lock), where the gear does not change the effort.
        /// </summary>
        private void ShowGearControls(bool show)
        {
            int state = show ? 1 : 0;
            if (splitMode || gearsShown == state)
            {
                return;
            }

            gearsShown = state;
            gearPanel?.gameObject.SetActive(show);
        }

        private void RefreshGear()
        {
            if (ride == null)
            {
                return;
            }

            bool gears = ride.HasGears && !ride.HoldsTargetPower;
            ShowGearControls(gears);
            if (!gears)
            {
                return;
            }

            int engaged = ride.GearIndex;
            if (gearCompact)
            {
                if (ride.ChainringCount > 1)
                {
                    gearNumber?.SetText(gearRingFormat, (float)ride.RingIndex, (float)ride.SprocketIndex);
                }
                else
                {
                    gearNumber?.SetText(gearFormat, (float)(engaged + 1));
                }

                return;
            }

            for (int i = 0; i < cassetteBars.Length; i++)
            {
                cassetteBars[i].color = i == engaged ? cassetteEngaged : cassetteIdle;
            }

            // Sprocket is the bike's own 1-based number (1 is the largest cog); teeth from the 52 T ring and the ratio.
            float teeth = ride.GearRatio > 0.01 ? (float)Math.Round(RingTeeth / ride.GearRatio) : 0f;
            sprocket?.SetText(sprocketFormat, (float)ride.SprocketIndex, teeth);
            HudText.Set(ratio, "{0:0.00}", (float)ride.GearRatio);
            gearNumber?.SetText(gearNumberFormat, (float)(engaged + 1), (float)ride.GearCount);
        }
    }
}
