#nullable enable
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZSim.Core.Routes.Library;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;

namespace ZSim.Unity.App
{
    /// <summary>
    /// Scripted walk through every UI screen for the menu QA: with -zsimUiTour &lt;dir&gt; it captures Home and its
    /// panels, Devices and its setup page, Routes, the Garage, and the ride HUD in its three presets with the pause and help overlays, once per window size
    /// (1920×1080, 2400×1080, and the tablets' 2880×1800, 2560×1600 and 2048×1536), then quits. Created by <see cref="AppFlow"/>
    /// from the command line; survives scene loads.
    /// </summary>
    public sealed class UiTour : MonoBehaviour
    {
        private static readonly (int w, int h)[] Sizes = { (1920, 1080), (2400, 1080), (2880, 1800), (2560, 1600), (2048, 1536) };

        private string directory = string.Empty;

        public static void Start(string directory)
        {
            var go = new GameObject("UiTour");
            DontDestroyOnLoad(go);
            UiTour tour = go.AddComponent<UiTour>();
            tour.directory = directory;
            Directory.CreateDirectory(directory);
            tour.StartCoroutine(tour.Run());
        }

        /// <summary>Writes the tour's imported workouts: one the rider made (English text, kept as written) and one with a broken tag.</summary>
        private static string WriteSampleWorkouts(string folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "saturday-over-unders.zwo"),
                "<workout_file><author>Rider</author><name>Saturday Over-Unders</name>"
                + "<description>My club's Saturday session: four sets of 3 min just under threshold and 1 min just over, with easy spinning between.</description>"
                + "<sportType>bike</sportType><tags><tag name=\"Threshold\"/></tags><workout>"
                + "<Warmup Duration=\"600\" PowerLow=\"0.45\" PowerHigh=\"0.75\"/>"
                + "<IntervalsT Repeat=\"4\" OnDuration=\"180\" OffDuration=\"60\" OnPower=\"0.95\" OffPower=\"1.05\"><textevent timeoffset=\"0\" message=\"Settle in just under threshold.\"/></IntervalsT>"
                + "<SteadyState Duration=\"300\" Power=\"0.55\"/>"
                + "<IntervalsT Repeat=\"4\" OnDuration=\"180\" OffDuration=\"60\" OnPower=\"0.95\" OffPower=\"1.05\"/>"
                + "<Cooldown Duration=\"600\" PowerLow=\"0.65\" PowerHigh=\"0.4\"/></workout></workout_file>");
            File.WriteAllText(Path.Combine(folder, "hill-repeats.zwo"),
                "<workout_file>\n<name>Hill repeats</name>\n<workout>\n<Warmup Duration=\"600\" PowerLow=\"0.4\" PowerHigh=\"0.7\"/>\n"
                + "<SteadyState Duration=\"300\" Power=\"1.1\">\n</Warmup>\n</workout>\n</workout_file>\n");
            return folder;
        }

        /// <summary>A sample workout, built through the draft, block 3 selected.</summary>
        private static void BuildSample(WorkoutBuilderView builder)
        {
            ZSim.Core.Workouts.Builder.WorkoutDraft d = builder.Draft;
            d.SetName("Saturday Over-Unders");
            d.Remove(1);
            d.Select(0);
            foreach (ZSim.Core.Workouts.WorkoutBlockType type in new[]
            {
                ZSim.Core.Workouts.WorkoutBlockType.SteadyState, ZSim.Core.Workouts.WorkoutBlockType.IntervalsT, ZSim.Core.Workouts.WorkoutBlockType.SteadyState,
                ZSim.Core.Workouts.WorkoutBlockType.IntervalsT, ZSim.Core.Workouts.WorkoutBlockType.FreeRide, ZSim.Core.Workouts.WorkoutBlockType.Cooldown,
            })
            {
                d.Add(type);
            }

            d.Set(1, ZSim.Core.Workouts.Builder.DraftField.Power, 0.85);
            d.Set(3, ZSim.Core.Workouts.Builder.DraftField.Power, 0.55);
            d.Set(5, ZSim.Core.Workouts.Builder.DraftField.Duration, 300);
            d.Set(6, ZSim.Core.Workouts.Builder.DraftField.Duration, 480);
            foreach (int i in new[] { 2, 4 })
            {
                d.Set(i, ZSim.Core.Workouts.Builder.DraftField.OnPower, 0.95);
                d.Set(i, ZSim.Core.Workouts.Builder.DraftField.OffDuration, 60);
                d.Set(i, ZSim.Core.Workouts.Builder.DraftField.OffPower, 1.05);
            }

            d.Set(2, ZSim.Core.Workouts.Builder.DraftField.Cadence, 95);
            d.SetMessage(2, "Settle in just under threshold.");
            d.Select(2);
            builder.Refresh();
        }

        private IEnumerator Run()
        {
            yield return new WaitForSeconds(1f);
            while (SplashOverlay.IsShowing)
            {
                yield return null;
            }

            foreach ((int sw, int sh) in Sizes)
            {
                // A display narrower than the size clamps the window; half the size keeps the aspect, and the canvas
                // (match 0.5) lays out exactly as at full size.
                bool fits = Display.main.systemWidth >= sw && Display.main.systemHeight >= sh;
                int w = fits ? sw : sw / 2;
                int h = fits ? sh : sh / 2;
                Screen.SetResolution(w, h, FullScreenMode.Windowed);
                yield return new WaitForSeconds(1.2f);
                string prefix = w + "x" + h + "-";

                yield return Load(AppFlow.HomeScene);
                HomeMenu? home = FindFirstObjectByType<HomeMenu>();
                yield return Capture(prefix + "01-home");
                string[] panels = { "workouts", "history", "settings" };
                for (int i = 0; i < panels.Length; i++)
                {
                    home?.Show(panels[i]);
                    yield return Capture(prefix + "0" + (2 + i) + "-home-" + panels[i]);
                }

                // The tests shelf of the Workouts panel, the 8-minute test selected.
                if (home != null)
                {
                    home.Show("workouts");
                    home.ShowWorkoutShelf(ZSim.Core.Workouts.WorkoutCategory.Tests);
                    yield return Capture(prefix + "02a-home-workouts-tests");

                    // The IMPORTED shelf: a sample .zwo and a broken file in a folder of the tour, then an empty folder.
                    AppWorkouts.FolderOverride = WriteSampleWorkouts(Path.Combine(directory, "zwo-sample"));
                    home.Show("workouts");
                    home.ShowWorkoutShelf(ZSim.Core.Workouts.WorkoutCategory.Imported);
                    yield return Capture(prefix + "02b-home-workouts-imported");
                    GameObject.Find("Workout1")?.GetComponent<UnityEngine.UI.Button>()?.onClick.Invoke();
                    yield return Capture(prefix + "02c-home-workouts-import-failed");
                    AppWorkouts.FolderOverride = Path.Combine(directory, "zwo-empty");
                    home.Show("workouts");
                    yield return Capture(prefix + "02d-home-workouts-imported-empty");

                    // The workout builder: the sample Saturday Over-Unders with the first intervals selected, a ramp
                    // dragged in, the leave card, then the saved workout on MY WORKOUTS with EDIT and DELETE.
                    string builderFolder = Path.Combine(directory, "zwo-builder-" + w);
                    if (Directory.Exists(builderFolder))
                    {
                        Directory.Delete(builderFolder, true);
                    }

                    AppWorkouts.FolderOverride = builderFolder;
                    home.Show("workouts");
                    WorkoutBuilderView builder = home.NewWorkout();
                    BuildSample(builder);
                    yield return Capture(prefix + "02e-builder");

                    // The name being typed: the caret at the end of the text.
                    // The tour's event system is off (ScriptedInputGuard); it is switched on for this one shot so the field can take focus.
                    UnityEngine.EventSystems.EventSystem? events = FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>(FindObjectsInactive.Include);
                    if (events != null && builder.transform.Find("WorkoutBuilderPanel/Name") is Transform nameTransform && nameTransform.TryGetComponent(out TMPro.TMP_InputField nameField))
                    {
                        events.enabled = true;
                        nameField.onFocusSelectAll = false;
                        events.SetSelectedGameObject(nameField.gameObject);
                        nameField.ActivateInputField();
                        yield return null;
                        yield return null;
                        nameField.MoveTextEnd(false);
                        nameField.caretBlinkRate = 0f;
                        yield return new WaitForSecondsRealtime(0.25f); // the red outline fades in over 80 ms
                        yield return Capture(prefix + "02e2-builder-name");
                        nameField.DeactivateInputField();
                        nameField.onFocusSelectAll = true;
                        nameField.caretBlinkRate = 0.85f;
                        events.SetSelectedGameObject(null);
                        events.enabled = false;
                    }
                    builder.PreviewDrag(ZSim.Core.Workouts.WorkoutBlockType.Ramp, 4);
                    yield return Capture(prefix + "02f-builder-drag");
                    builder.Refresh();
                    builder.RequestClose();
                    yield return Capture(prefix + "02g-builder-leave");
                    builder.Save();
                    yield return Capture(prefix + "02h-home-workouts-mine");
                    AppWorkouts.FolderOverride = null;
                    home.ShowWorkoutShelf(null);
                }

                home?.Show("profile");
                yield return Capture(prefix + "05a-home-profile");
                home?.Show("home");
                home?.ShowQuit(true);
                yield return Capture(prefix + "05b-home-quit");
                home?.ShowQuit(false);

                yield return Load(AppFlow.DevicesScene);
                DevicesScreen? devices = FindFirstObjectByType<DevicesScreen>();
                yield return new WaitForSeconds(2.5f);
                yield return Capture(prefix + "06-devices");
                devices?.ShowDiagnostics(true); // no bike setup pages
                yield return Capture(prefix + "07a-devices-diagnostics");
                devices?.ShowDiagnostics(false);
                devices?.ShowPermissionPanel(true);
                yield return Capture(prefix + "07c-devices-permission");
                devices?.ShowPermissionPanel(false);

                // Trainers and straps in the lists, both connected panels, the longest status lines.
                devices?.ShowLayoutSample(true);
                yield return Capture(prefix + "07d-devices-sample");
                devices?.ShowDiagnostics(true);
                yield return Capture(prefix + "07e-devices-sample-diagnostics");
                devices?.ShowDiagnostics(false);
                devices?.ShowLayoutSample(false);

                yield return Load(AppFlow.RoutesScene);
                yield return new WaitForSeconds(1f);
                yield return Capture(prefix + "07b-routes");

                // The mode row: Route with laps on the first loop, Watt Lock with its target.
                RoutesScreen? picker = FindFirstObjectByType<RoutesScreen>();
                if (picker != null && picker.SelectIndex(0))
                {
                    RideSession.Laps = 3;
                    picker.ChooseStyle(RideStyle.Route);
                    yield return Capture(prefix + "07d-routes-route-laps");
                    picker.ChooseStyle(RideStyle.WattLock);
                    yield return Capture(prefix + "07e-routes-wattlock");
                    picker.ChooseStyle(RideStyle.PacePartner);
                    yield return Capture(prefix + "07f-routes-pacer");
                    picker.ChooseStyle(RideStyle.Race);
                    yield return Capture(prefix + "07g-routes-race");
                    picker.ChooseStyle(RideStyle.TimeTrial);
                    yield return Capture(prefix + "07h-routes-tt");
                    picker.ChooseStyle(RideStyle.FreeRide);
                    RideSession.Laps = 1;
                }

                RideSession.SelectedRoute = null;

                // The Garage: every category, a close-up, a randomised look and a rename; nothing is saved,
                // and the garage is read back from its file before the ride.
                yield return Load(AppFlow.GarageScene);
                yield return new WaitForSeconds(1.5f);
                GarageScreen? garage = FindFirstObjectByType<GarageScreen>();
                if (garage != null)
                {
                    (GarageScreen.Category Category, int Tab, string Name)[] shots =
                    {
                        (GarageScreen.Category.Kit, 0, "kit"), (GarageScreen.Category.Kit, 2, "kit-socks"), (GarageScreen.Category.Body, 0, "body"),
                        (GarageScreen.Category.Head, 0, "head-helmets"), (GarageScreen.Category.Head, 3, "head-hair"), (GarageScreen.Category.Bike, 0, "bike"),
                        (GarageScreen.Category.Wheels, 0, "wheels"), (GarageScreen.Category.Tyres, 0, "tyres"), (GarageScreen.Category.Extras, 0, "extras"),
                    };
                    for (int i = 0; i < shots.Length; i++)
                    {
                        garage.ShowCategory(shots[i].Category, shots[i].Tab);
                        yield return new WaitForSeconds(0.6f);
                        float until = Time.realtimeSinceStartup + 8f;
                        while (garage.PicturesPending > 0 && Time.realtimeSinceStartup < until)
                        {
                            yield return null;
                        }
                        yield return Capture(prefix + "07i" + (char)('a' + i) + "-garage-" + shots[i].Name);
                    }

                    garage.ShowCategory(GarageScreen.Category.Head, 0);
                    garage.SetCloseUp(true);
                    yield return new WaitForSeconds(1.2f);
                    yield return Capture(prefix + "07j-garage-close-up");
                    garage.SetCloseUp(false);
                    garage.ShowCategory(GarageScreen.Category.Bike, 0);
                    garage.Randomise(11u);
                    garage.Turntable?.Face(90f);
                    yield return new WaitForSeconds(1.2f);
                    yield return Capture(prefix + "07k-garage-randomised");
                    garage.BeginRename(2);
                    yield return new WaitForSeconds(0.4f);
                    yield return Capture(prefix + "07l-garage-rename");
                }

                Garages.Reload();
                DeviceManager.Instance.UseDemoBike();
                yield return Load(AppFlow.DemoRideScene);
                yield return new WaitForSeconds(3f);
                DemoHud? hud = FindFirstObjectByType<DemoHud>();
                hud?.ApplyPreset(HudPreset.Standard);
                FindFirstObjectByType<NearbyPanel>()?.RefreshNow();
                yield return Capture(prefix + "08-ride-hud");
                hud?.ApplyPreset(HudPreset.Minimal);
                FindFirstObjectByType<NearbyPanel>()?.RefreshNow();
                yield return Capture(prefix + "08a-ride-hud-minimal");
                hud?.ApplyPreset(HudPreset.DataRich);
                FindFirstObjectByType<NearbyPanel>()?.RefreshNow();
                yield return Capture(prefix + "08b-ride-hud-data-rich");
                hud?.ApplyPreset(HudPresets.Current);

                // A traffic rider waving: a real wave, when the demo rider comes past a traffic rider (it closes on
                // the traffic), for up to a minute and a half.
                DemoNpcRiders? traffic = FindFirstObjectByType<DemoNpcRiders>();
                int wavesBefore = traffic != null ? traffic.WavesStarted : 0;
                float waveUntil = Time.realtimeSinceStartup + 90f;
                while (traffic != null && traffic.WavesStarted == wavesBefore && Time.realtimeSinceStartup < waveUntil)
                {
                    yield return null;
                }

                // Only about one pass in five gets a wave: without one in time, the nearest rider waves.
                if (traffic != null && (traffic.WavesStarted > wavesBefore || traffic.PreviewWave()))
                {
                    yield return new WaitForSeconds(0.45f);
                    yield return Capture(prefix + "08d-ride-traffic-wave");
                }

                DemoRideOverlay? overlay = FindFirstObjectByType<DemoRideOverlay>();
                overlay?.TogglePause();
                yield return Capture(prefix + "09-ride-paused");
                overlay?.ShowHelp(true);
                yield return Capture(prefix + "10-ride-help");
                overlay?.ShowHelp(false);
                overlay?.Continue();

                // The themed worlds: the mountain and city routes of OTHERS (Sierra Pass second, Old Town Circuit first, in
                // the order AuthoredRoutes registers them) and the first Grand Tour, one capture each.
                foreach ((RouteCategory category, int index, string label) in new[] { (RouteCategory.Others, 1, "mountain"), (RouteCategory.Others, 0, "city"), (RouteCategory.GrandTours, 0, "grand-tour") })
                {
                    yield return Load(AppFlow.RoutesScene);
                    RoutesScreen? routes = FindFirstObjectByType<RoutesScreen>();
                    yield return null;
                    routes?.SelectCategory(category);
                    if (routes != null && routes.SelectIndex(index))
                    {
                        routes.Ride();
                        yield return null;
                        yield return new WaitForSeconds(4f);
                        yield return Capture(prefix + "11-ride-" + label);
                    }
                }

                RideSession.SelectedRoute = null;

                // A Watt Lock ride on the demo loop: the target tile, the segment timer, a segment toast and the finish card.
                RideSession.Style = RideStyle.WattLock;
                SceneManager.LoadScene(AppFlow.DemoRideScene); // a new ride: Load() keeps a scene that is already open
                yield return null;
                yield return new WaitForSeconds(5f);
                RideBanners? banners = FindFirstObjectByType<RideBanners>();
                if (banners != null)
                {
                    banners.Preview("segment");
                    yield return Capture(prefix + "13-ride-wattlock-segment");
                    banners.Preview("toast");
                    yield return Capture(prefix + "13a-ride-segment-done");
                }

                // The junction card of a free or Watt Lock ride, with the default and with another way picked.
                JunctionPrompt? prompt = FindFirstObjectByType<JunctionPrompt>();
                if (prompt != null)
                {
                    banners?.Preview("segment");
                    prompt.Preview();
                    yield return Capture(prefix + "13b-ride-junction");
                    prompt.Preview(true);
                    yield return Capture(prefix + "13c-ride-junction-picked");
                    prompt.EndPreview();
                }

                // A pace-partner ride: the pacer with its marker and group, the group line in riders nearby.
                RideSession.Style = RideStyle.PacePartner;
                SceneManager.LoadScene(AppFlow.DemoRideScene);
                yield return null;
                yield return new WaitForSeconds(8f);
                FindFirstObjectByType<NearbyPanel>()?.RefreshNow();
                yield return Capture(prefix + "13d-ride-pacer");

                // A race: the start pen, the race card, the results board.
                RideSession.Style = RideStyle.Race;
                SceneManager.LoadScene(AppFlow.DemoRideScene);
                yield return null;
                yield return new WaitForSeconds(3f);
                RaceHud? raceHud = FindFirstObjectByType<RaceHud>();
                raceHud?.PreviewPen("3");
                yield return Capture(prefix + "13e-ride-race-pen");
                raceHud?.EndPreview();
                yield return new WaitForSeconds(25f);
                FindFirstObjectByType<NearbyPanel>()?.RefreshNow();
                yield return Capture(prefix + "13f-ride-race");
                RaceResultsView board = RaceResultsView.Show(RaceResultsView.Sample(), () => { });
                yield return new WaitForSeconds(0.3f);
                yield return Capture(prefix + "13g-race-results");
                board.Close();

                // A time trial against a ghost: a ghost of the demo loop a little faster than the demo rider (so it
                // rides ahead, in the picture), written for the tour and removed after it.
                RideSession.Style = RideStyle.TimeTrial;
                RideSession.Laps = 1;
                SceneManager.LoadScene(AppFlow.DemoRideScene);
                yield return null;
                string? tourRoute = FindFirstObjectByType<DemoRideController>()?.Track?.Id;
                if (tourRoute != null)
                {
                    var times = new System.Collections.Generic.List<double>();
                    var distances = new System.Collections.Generic.List<double>();
                    for (int t = 0; t <= 900; t++)
                    {
                        times.Add(t);
                        distances.Add(7.0 * t);
                    }

                    Ghosts.Save(Riders.Active.Id, new ZSim.Core.Ride.GhostFile(tourRoute, 1, 900.0, new ZSim.Core.Ride.GhostTrace("pb", "PB", times, distances)));
                    SceneManager.LoadScene(AppFlow.DemoRideScene);
                    yield return null;
                    yield return new WaitForSeconds(30f);
                    yield return Capture(prefix + "13h-ride-tt-ghost");
                    Ghosts.Delete(Riders.Active.Id, tourRoute, 1);
                }

                RideSession.Style = RideStyle.FreeRide;

                // The ride summary: a route ride with a best, and an FTP test with its result.
                // A sample FIT file behind it, for the CHART tab.
                System.IO.Directory.CreateDirectory(RideFiles.Folder);
                System.IO.File.WriteAllBytes(RideFiles.FitPath("ZSim-sample"), RideChartView.SampleFit());
                RideSummaryView summaryView = RideSummaryView.Show(RideSummaryView.Sample(), RideFiles.FitPath("ZSim-sample"), () => { });
                yield return new WaitForSeconds(0.3f);
                yield return Capture(prefix + "14-ride-summary");
                summaryView.ShowChart(true);
                yield return new WaitForSeconds(0.3f);
                yield return Capture(prefix + "14b-ride-chart");
                RideSummaryView.Show(RideSummaryView.Sample(true), RideFiles.FitPath("ZSim-sample"), () => { }, () => { });
                yield return new WaitForSeconds(0.3f);
                yield return Capture(prefix + "14a-ftp-test-summary");
                RideSummaryView.Current?.Close();
                RideFiles.Delete("ZSim-sample");

                RideSession.Style = RideStyle.FreeRide;

                // A workout in ERG: no gear tile, slope panel or route profile.
                if (ZSim.Core.Workouts.WorkoutLibrary.All.Count > 0)
                {
                    AppFlow.StartWorkout(ZSim.Core.Workouts.WorkoutLibrary.All[0]);
                    yield return null;
                    yield return new WaitForSeconds(5f);
                    DemoHud? workoutHud = FindFirstObjectByType<DemoHud>();
                    workoutHud?.ApplyPreset(HudPreset.DataRich);
                    yield return new WaitForSeconds(0.5f);
                    yield return Capture(prefix + "12-workout-erg-data-rich");
                    workoutHud?.ApplyPreset(HudPreset.Standard);
                    yield return new WaitForSeconds(0.5f);
                    yield return Capture(prefix + "12a-workout-erg");
                    workoutHud?.ApplyPreset(HudPresets.Current);
                    RideSession.SelectedWorkout = null;
                }
            }

            ZSimRuntime.Log.Info("App", "UI tour finished into " + directory);
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        private IEnumerator Load(string scene)
        {
            if (SceneManager.GetActiveScene().name != scene)
            {
                SceneManager.LoadScene(scene);
            }

            yield return null;
            yield return new WaitForSeconds(1.2f);
        }

        private IEnumerator Capture(string name)
        {
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(directory, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            ZSimRuntime.Log.Info("App", "UI tour capture " + path);
            yield return new WaitForSeconds(0.7f);
        }
    }
}
