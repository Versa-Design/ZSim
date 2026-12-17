#nullable enable
using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ZSim.Unity.App;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// Pause menu and controls help over the ride HUD: Space or Esc pause and continue (the
    /// ride engine stops, its clock does not advance), H shows the controls, 1–9 pick a camera preset and C cycles
    /// them, the arrows shift; phones use the HUD's PAUSE, CAM and ? buttons. The pause menu also switches the HUD
    /// preset (stored, and applied at once). The scene builder wires the panels.
    /// </summary>
    public sealed class DemoRideOverlay : MonoBehaviour
    {
        [SerializeField] private DemoRideController? ride;
        [SerializeField] private GameObject? pausePanel;
        [SerializeField] private GameObject? helpPanel;
        /// <summary>The 60 % black behind the pause and help cards, shown with either.</summary>
        [SerializeField] private GameObject? scrim;
        [SerializeField] private TMP_Text? pauseStats;
        [SerializeField] private TMP_Text? pauseBike;
        [SerializeField] private Button? continueButton;
        [SerializeField] private Button? exitButton;
        [SerializeField] private Button? closeHelpButton;
        [SerializeField] private DemoHud? hud;
        [SerializeField] private Button[] presetButtons = Array.Empty<Button>();
        private static readonly Color PresetSelected = ZSim.Unity.App.UiRuntime.ZycleRed;
        private static readonly Color PresetUnselected = new Color(1f, 1f, 1f, 0.12f);

        private bool exiting;
#if ZSIM_TEST_TOOLS
        private TestToolsCard? testCard;
#endif

        public bool IsHelpOpen => helpPanel != null && helpPanel.activeSelf;

        /// <summary>The scrim behind the cards, for tests.</summary>
        public GameObject? Scrim => scrim;

        public bool IsPaused => ride != null && ride.IsPaused;

        private void Start()
        {
            continueButton?.onClick.AddListener(Continue);
            exitButton?.onClick.AddListener(Exit);
            if (ride != null)
            {
                ride.Finished += ShowSummary;
            }
            closeHelpButton?.onClick.AddListener(() => ShowHelp(false));
            for (int i = 0; i < presetButtons.Length; i++)
            {
                int index = i;
                presetButtons[i].onClick.AddListener(() => SetPreset(index));
            }

#if ZSIM_TEST_TOOLS
            // The TEST card under the pause menu, with the switch on in Settings; the menu moves up to make room.
            testCard = ride != null && pausePanel != null ? TestToolsCard.Attach(ride, this, pausePanel) : null;
            if (testCard != null)
            {
                // Up by as much as the segment banner above allows (it ends about 350 px from the top at 1080).
                ((RectTransform)pausePanel!.transform).anchoredPosition += new Vector2(0f, 24f);
            }
#endif

            // The pause card's hint names keys (Space, Esc, H): not on a phone or tablet.
            if (Application.isMobilePlatform && pausePanel != null && pausePanel.transform.Find("Hint") is Transform hint)
            {
                hint.gameObject.SetActive(false);
            }

            pausePanel?.SetActive(false);
            helpPanel?.SetActive(false);
            SyncScrim();
        }

        private void LateUpdate()
        {
            SyncScrim();
        }

        /// <summary>The scrim shows while the pause or the help card does.</summary>
        private void SyncScrim()
        {
            bool on = (pausePanel != null && pausePanel.activeSelf) || IsHelpOpen;
            if (scrim != null && scrim.activeSelf != on)
            {
                scrim.SetActive(on);
            }
        }

        private void OnDestroy()
        {
            if (ride != null)
            {
                ride.Finished -= ShowSummary;
            }
        }

        private void Update()
        {
            Keyboard? keyboard = Keyboard.current;
            if (keyboard == null || ride == null || AppFlow.IsScripted || RideSummaryView.Current != null)
            {
                return;
            }

            // F1 to F4 use the boost of seats 1 to 4 of a split-screen ride (bikes without a boost button, and testing);
            // F1 the rider's own in a race with boosts.
            if ((ride.IsSplit || ride.Engine?.BoostsEnabled == true) && !ride.IsPaused)
            {
                if (keyboard.f1Key.wasPressedThisFrame)
                {
                    ride.RequestBoost(0);
                }

                if (keyboard.f2Key.wasPressedThisFrame)
                {
                    ride.RequestBoost(1);
                }

                if (keyboard.f3Key.wasPressedThisFrame)
                {
                    ride.RequestBoost(2);
                }

                if (keyboard.f4Key.wasPressedThisFrame)
                {
                    ride.RequestBoost(3);
                }
            }

            if (keyboard.hKey.wasPressedThisFrame)
            {
                ToggleHelp();
            }
            else if (keyboard.spaceKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame)
            {
                if (IsHelpOpen)
                {
                    ShowHelp(false);
                }
                else
                {
                    TogglePause();
                }
            }

            if (keyboard.cKey.wasPressedThisFrame)
            {
                ride.CycleCamera();
            }

            for (int digit = 1; digit <= 9; digit++)
            {
                if (DigitPressed(keyboard, digit))
                {
                    ride.SetCameraKey(digit);
                }
            }

            if (keyboard.upArrowKey.wasPressedThisFrame)
            {
                ride.ShiftUp();
            }
            else if (keyboard.downArrowKey.wasPressedThisFrame)
            {
                ride.ShiftDown();
            }
        }

        /// <summary>Pause when riding, continue when paused (Space, Esc, the PAUSE button).</summary>
        public void TogglePause()
        {
            if (ride == null)
            {
                return;
            }

            if (ride.IsPaused)
            {
                Continue();
            }
            else if (!ride.Pause())
            {
                // The engine refuses only once the ride has finished (it used to refuse before the start too, so a tap before pedalling did nothing).
                ZSimRuntime.Log.Info("Demo", "pause refused in state " + ride.State);
            }
            else
            {
                RefreshStats();
                RefreshPresetButtons();
                pausePanel?.SetActive(true);
                SyncScrim();
#if ZSIM_TEST_TOOLS
                testCard?.Prepare();
#endif
                Select(continueButton);
            }
        }

        public void Continue()
        {
            ride?.Resume();
            pausePanel?.SetActive(false);
            SyncScrim();
            Select(null);
        }

        /// <summary>
        /// EXIT TO MENU: a split-screen ride goes straight home (its results board was the end); any other ride is saved and
        /// ends on its summary, or goes home when it was too short to keep.
        /// </summary>
        public void Exit()
        {
            if (ride == null || ride.IsSplit || ride.Engine == null)
            {
                ride?.Pause();
                AppFlow.LoadHome();
                return;
            }

            exiting = true;
            ride.Pause();
            pausePanel?.SetActive(false);
            helpPanel?.SetActive(false);
            ride.FinishAndSave();
            if (RideSummaryView.Current == null)
            {
                AppFlow.LoadHome();
            }
        }

        /// <summary>The ride summary after the ride: every single-rider ride that ended, saved or finished.</summary>
        private void ShowSummary()
        {
            if (ride == null || ride.IsSplit)
            {
                return;
            }

            // A test ride is never saved but still ends on its summary, with a TEST chip.
            ZSim.Core.RideSummary.RideSummaryDto? summary = ride.Result?.Summary;
            bool test = ride.Engine?.IsTestRide == true;
            if (summary == null || (exiting && ride.SavedPath == null && !test))
            {
                return;
            }

            pausePanel?.SetActive(false);
            helpPanel?.SetActive(false);
            if (summary.Race != null)
            {
                // A race ends on its results board; DONE goes on to the summary.
                string? saved = ride.SavedPath;
                RaceResultsView.Show(summary, () => MarkTest(RideSummaryView.Show(summary, saved, AppFlow.LoadHome), test));
                return;
            }

            MarkTest(RideSummaryView.Show(summary, ride.SavedPath, AppFlow.LoadHome), test);
        }

        private static void MarkTest(RideSummaryView view, bool test)
        {
            if (test)
            {
                view.ShowTestChip();
            }
        }

        public void ToggleHelp()
        {
            ShowHelp(!IsHelpOpen);
        }

        public void ShowHelp(bool show)
        {
            helpPanel?.SetActive(show);
            // The pause menu steps aside while the help is up and comes back when it closes.
            pausePanel?.SetActive(!show && IsPaused);
            SyncScrim();
            if (show)
            {
                Select(closeHelpButton);
            }
            else
            {
                Select(IsPaused ? continueButton : null);
            }
        }

        /// <summary>HUD preset from the pause menu (0 Minimal, 1 Standard, 2 Data-rich): stored for the next rides and applied to the HUD at once.</summary>
        public void SetPreset(int index)
        {
            var preset = (HudPreset)Mathf.Clamp(index, 0, HudPresets.All.Length - 1);
            HudPresets.Current = preset;
            hud?.ApplyPreset(preset);
            RefreshPresetButtons();
            Select(continueButton);
        }

        private void RefreshPresetButtons()
        {
            int current = (int)(hud != null ? hud.Preset : HudPresets.Current);
            for (int i = 0; i < presetButtons.Length; i++)
            {
                Graphic? graphic = presetButtons[i].targetGraphic;
                if (graphic != null)
                {
                    graphic.color = i == current ? PresetSelected : PresetUnselected;
                }
            }
        }

        private void RefreshStats()
        {
            if (pauseStats == null || ride == null)
            {
                return;
            }

            int seconds = (int)ride.ElapsedS;
            string clock = (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
            pauseStats.text = Loc.T("pause.stats", App.Riders.Distance(ride.TotalDistanceM, "0.00"), clock, ride.AveragePowerW.ToString("0"), App.Riders.Climb(ride.AscentM));
            if (pauseBike != null)
            {
                // A split ride has no garage bike: the seats ride the reference bike.
                pauseBike.text = ZSim.Unity.Split.LocalRide.IsActive ? string.Empty : App.Garages.BikeName(App.RideSession.DemoRide);
            }
        }

        private static void Select(Button? button)
        {
            EventSystem.current?.SetSelectedGameObject(button != null ? button.gameObject : null);
        }

        private static bool DigitPressed(Keyboard keyboard, int digit)
        {
            switch (digit)
            {
                case 1: return keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame;
                case 2: return keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame;
                case 3: return keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame;
                case 4: return keyboard.digit4Key.wasPressedThisFrame || keyboard.numpad4Key.wasPressedThisFrame;
                case 5: return keyboard.digit5Key.wasPressedThisFrame || keyboard.numpad5Key.wasPressedThisFrame;
                case 6: return keyboard.digit6Key.wasPressedThisFrame || keyboard.numpad6Key.wasPressedThisFrame;
                case 7: return keyboard.digit7Key.wasPressedThisFrame || keyboard.numpad7Key.wasPressedThisFrame;
                case 8: return keyboard.digit8Key.wasPressedThisFrame || keyboard.numpad8Key.wasPressedThisFrame;
                default: return keyboard.digit9Key.wasPressedThisFrame || keyboard.numpad9Key.wasPressedThisFrame;
            }
        }
    }
}
