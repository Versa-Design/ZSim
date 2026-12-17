#nullable enable
#if ZSIM_TEST_TOOLS
using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Unity.App;
using U = ZSim.Unity.App.UiRuntime;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// The TEST card under the pause menu: a boost of any kind into the rider's
    /// slot and USE, and a jump to any point of the road (the profile with a marker: drag it or move it 100 m with Left
    /// and Right, the keyboard's or the bike's; -1 km, +1 km, next climb, next descent; GO jumps and rides on). On the PC,
    /// F5 to F9 give Lightweight, Slipstream, DRS, Ballast and Turbo and J opens the card. Only in a build with ZSIM_TEST_TOOLS, in a
    /// single-rider ride, with the switch on in Settings (<see cref="TestTools.On"/>). A ride where a tool was used is a
    /// test ride: shown, never saved.
    /// </summary>
    public sealed class TestToolsCard : MonoBehaviour
    {
        /// <summary>The marker moves in steps of this, m.</summary>
        public const double StepM = 100.0;

        /// <summary>A climb or descent the shortcuts look for: this grade or steeper ...</summary>
        public const double ClimbGradePercent = 3.0;

        /// <summary>... over this distance, m.</summary>
        public const double ClimbLengthM = 300.0;

        private const int Bars = 62;
        private const float Width = 680f;
        private const float ProfileWidth = 616f;
        private const float ProfileHeight = 56f;

        private static readonly BoostKind[] Kinds = { BoostKind.Lightweight, BoostKind.Slipstream, BoostKind.Drs, BoostKind.Ballast, BoostKind.Turbo };
        private static readonly Key[] GiveKeys = { Key.F5, Key.F6, Key.F7, Key.F8, Key.F9 };
        private static readonly string[] KindKeys = { "test.boost.lightweight", "test.boost.slipstream", "test.boost.drs", "test.boost.ballast", "test.boost.turbo" };

        private DemoRideController? ride;
        private DemoRideOverlay? overlay;
        private Slider? marker;
        private TMP_Text? readout;
        private Image[] bars = Array.Empty<Image>();
        private Button[] boostButtons = Array.Empty<Button>();
        private Button? useButton;
        private RouteTrack? drawnTrack;
        private double lowS;
        private double highS;
        private string message = string.Empty;

        /// <summary>The card's root, a child of the pause panel (null until built).</summary>
        public RectTransform? Card { get; private set; }

        /// <summary>The point the marker stands on, m along the road.</summary>
        public double MarkedS => marker != null ? Math.Min(highS, lowS + (marker.value * StepM)) : lowS;

        /// <summary>Builds the card under <paramref name="pausePanel"/> for <paramref name="rideController"/>; null when the tools are off or the ride is split.</summary>
        public static TestToolsCard? Attach(DemoRideController rideController, DemoRideOverlay rideOverlay, GameObject pausePanel)
        {
            if (!TestTools.On || rideController.IsSplit)
            {
                return null;
            }

            TestToolsCard card = rideOverlay.gameObject.AddComponent<TestToolsCard>();
            card.ride = rideController;
            card.overlay = rideOverlay;
            card.Build(pausePanel.transform);
            return card;
        }

        private void Build(Transform pausePanel)
        {
            // Under the pause panel, the same width: it shows and hides with it.
            RectTransform card = U.Panel(pausePanel, "TestCard", new Vector2(0.5f, 0f), new Vector2(0f, -16f), new Vector2(Width, 272f));
            card.pivot = new Vector2(0.5f, 1f);
            card.GetComponent<Image>().raycastTarget = true;
            Card = card;
            U.Bar(card, "Tab", U.Warn, U.TopLeft, new Vector2(32f, 0f), new Vector2(56f, 4f));
            U.Text(card, "Title", Loc.T("test.title"), UiType.Body, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(32f, -14f), new Vector2(300f, 32f));

            boostButtons = new Button[Kinds.Length];
            for (int i = 0; i < Kinds.Length; i++)
            {
                BoostKind kind = Kinds[i];
                boostButtons[i] = U.Secondary(card, "Give" + kind, Loc.T(KindKeys[i]), U.TopLeft, new Vector2(32f + (i * 104f), -54f), new Vector2(98f, 40f), UiType.Caption);
                boostButtons[i].onClick.AddListener(() => Give(kind));
            }

            useButton = U.Secondary(card, "Use", Loc.T("test.use"), U.TopLeft, new Vector2(32f + (Kinds.Length * 104f), -54f), new Vector2(96f, 40f), UiType.Caption);
            useButton.onClick.AddListener(Use);

            RectTransform profile = U.Empty(card, "Profile", U.TopLeft, new Vector2(32f, -106f), new Vector2(ProfileWidth, ProfileHeight));
            bars = new Image[Bars];
            float barWidth = ProfileWidth / Bars;
            for (int i = 0; i < Bars; i++)
            {
                bars[i] = U.Bar(profile, "Bar" + i, Color.white, new Vector2(0f, 0f), new Vector2(i * barWidth, 0f), new Vector2(barWidth - 1f, 4f));
            }

            marker = MarkerSlider(profile);
            marker.onValueChanged.AddListener(_ => Refresh());
            readout = U.Text(card, "Readout", string.Empty, UiType.Caption, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(32f, -168f), new Vector2(ProfileWidth, 26f));

            string[] keys = { "test.minus_km", "test.plus_km", "test.next_climb", "test.next_descent" };
            Action[] actions = { () => MoveBy(-1000.0), () => MoveBy(1000.0), () => Next(true), () => Next(false) };
            for (int i = 0; i < keys.Length; i++)
            {
                Action action = actions[i];
                Button button = U.Secondary(card, "Jump" + i, Loc.T(keys[i]), U.BottomLeft, new Vector2(32f + (i * 120f), 24f), new Vector2(112f, 44f), UiType.Caption);
                button.onClick.AddListener(() => action());
            }

            Button go = U.Cta(card, "Go", Loc.T("test.go"), U.BottomRight, new Vector2(-32f, 24f), new Vector2(120f, 44f), UiType.Label);
            go.onClick.AddListener(Go);
        }

        /// <summary>A slider over the profile: transparent track, the handle a red line the height of the profile.</summary>
        private static Slider MarkerSlider(RectTransform profile)
        {
            RectTransform root = U.Fill(profile, "Marker", 0f, 0f, 0f, 0f);
            Image hit = root.gameObject.AddComponent<Image>();
            hit.color = new Color(1f, 1f, 1f, 0f);
            RectTransform area = U.Fill(root, "HandleArea", 0f, 0f, 0f, 0f);
            RectTransform handle = U.Empty(area, "Handle", new Vector2(0f, 0.5f), Vector2.zero, new Vector2(4f, ProfileHeight + 12f));
            Image line = handle.gameObject.AddComponent<Image>();
            line.color = U.ZycleRed;
            Slider slider = root.gameObject.AddComponent<Slider>();
            slider.targetGraphic = line;
            slider.handleRect = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.wholeNumbers = true;
            slider.minValue = 0f;
            ColorBlock colours = slider.colors;
            colours.selectedColor = new Color(1.3f, 1.3f, 1.3f);
            slider.colors = colours;
            return slider;
        }

        private void OnEnable()
        {
            if (Card != null)
            {
                Prepare();
            }
        }

        private void Update()
        {
            if (Card != null && Card.gameObject.activeInHierarchy && drawnTrack == null)
            {
                Prepare();
            }
            else if (Card != null && !Card.gameObject.activeInHierarchy)
            {
                drawnTrack = null;
            }

            Keyboard? keyboard = Keyboard.current;
            if (keyboard == null || ride == null || AppFlow.IsScripted || RideSummaryView.Current != null)
            {
                return;
            }

            for (int i = 0; i < GiveKeys.Length; i++)
            {
                if (keyboard[GiveKeys[i]].wasPressedThisFrame)
                {
                    Give(Kinds[i]);
                }
            }

            if (keyboard.jKey.wasPressedThisFrame && overlay != null)
            {
                if (!ride.IsPaused)
                {
                    overlay.TogglePause();
                }

                if (marker != null && EventSystem.current != null)
                {
                    EventSystem.current.SetSelectedGameObject(marker.gameObject);
                }
            }
        }

        /// <summary>Each time the pause menu opens (the overlay calls it): the road's range, its profile and the marker on the rider.</summary>
        public void Prepare()
        {
            RouteTrack? track = ride != null ? ride.Engine?.CurrentRoute : null;
            if (ride == null || ride.Engine == null || track == null || marker == null)
            {
                return;
            }

            double position = ride.Engine.Player.PositionS;
            // The engine's own limits (RideEngine.MovePlayer): the current lap of a circuit, 20 m short of a road's end.
            bool laps = track.TryGetLapSpan(out double lapStart, out double lapEnd) && lapEnd > lapStart;
            lowS = laps && position >= lapStart ? lapStart : track.FirstS;
            highS = laps ? track.LastS : Math.Max(lowS, track.LastS - 20.0);
            marker.maxValue = Mathf.Max(1f, (float)Math.Ceiling((highS - lowS) / StepM));
            marker.SetValueWithoutNotify((float)Math.Round((position - lowS) / StepM));
            DrawProfile(track);
            drawnTrack = track;
            bool boosts = ride.Engine.BoostsEnabled;
            foreach (Button button in boostButtons)
            {
                button.interactable = boosts;
            }

            if (useButton != null)
            {
                useButton.interactable = boosts;
            }

            message = boosts ? string.Empty : Loc.T("test.no_boosts");
            Refresh();
        }

        private void DrawProfile(RouteTrack track)
        {
            double min = double.MaxValue;
            double max = double.MinValue;
            var heights = new double[Bars];
            for (int i = 0; i < Bars; i++)
            {
                double s = lowS + ((highS - lowS) * (i + 0.5) / Bars);
                heights[i] = track.ElevationAt(s);
                min = Math.Min(min, heights[i]);
                max = Math.Max(max, heights[i]);
            }

            double span = Math.Max(20.0, max - min);
            for (int i = 0; i < Bars; i++)
            {
                double s = lowS + ((highS - lowS) * (i + 0.5) / Bars);
                RectTransform rect = bars[i].rectTransform;
                rect.sizeDelta = new Vector2(rect.sizeDelta.x, 4f + (float)((heights[i] - min) / span * (ProfileHeight - 4f)));
                bars[i].color = DemoHud.BandColour((float)track.GradeAt(s));
            }
        }

        private void Refresh()
        {
            RouteTrack? track = drawnTrack;
            if (readout == null || track == null)
            {
                return;
            }

            double s = MarkedS;
            string at = Loc.T("test.at", (s / 1000.0).ToString("0.0", Loc.Culture), track.GradeAt(s).ToString("0.0", Loc.Culture), Math.Round(track.ElevationAt(s)).ToString("0", Loc.Culture));
            readout.text = message.Length > 0 ? at + "  ·  " + message : at;
        }

        private void MoveBy(double metres)
        {
            if (marker != null)
            {
                marker.value = Mathf.Clamp(marker.value + (float)(metres / StepM), marker.minValue, marker.maxValue);
            }
        }

        /// <summary>The marker to the start of the next climb (or descent) ahead of it: <see cref="ClimbGradePercent"/> over <see cref="ClimbLengthM"/>.</summary>
        private void Next(bool climb)
        {
            RouteTrack? track = drawnTrack;
            if (track == null || marker == null)
            {
                return;
            }

            const double step = 25.0;
            bool before = Steep(track, MarkedS, climb);
            for (double s = MarkedS + step; s + ClimbLengthM <= track.LastS; s += step)
            {
                bool steep = Steep(track, s, climb);
                if (steep && !before)
                {
                    marker.value = Mathf.Clamp((float)Math.Floor((s - lowS) / StepM), marker.minValue, marker.maxValue);
                    return;
                }

                before = steep;
            }

            message = Loc.T(climb ? "test.none_climb" : "test.none_descent");
            Refresh();
            message = string.Empty;
        }

        private static bool Steep(RouteTrack track, double s, bool climb)
        {
            double grade = (track.ElevationAt(s + ClimbLengthM) - track.ElevationAt(s)) / ClimbLengthM * 100.0;
            return climb ? grade >= ClimbGradePercent : grade <= -ClimbGradePercent;
        }

        private void Give(BoostKind kind)
        {
            if (ride != null && ride.GiveBoost(kind))
            {
                message = Loc.T("test.given", Loc.T(KindKeys[Array.IndexOf(Kinds, kind)]));
                Refresh();
            }
        }

        private void Use()
        {
            ride?.RequestBoost(0);
            overlay?.Continue();
        }

        private void Go()
        {
            if (ride != null && ride.JumpTo(MarkedS))
            {
                overlay?.Continue();
            }
        }
    }
}
#endif
