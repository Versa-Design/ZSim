#nullable enable
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using ZSim.Core.Routes.Library;
using ZSim.Unity.App;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;
using ZSim.Unity.Split;

namespace ZSim.Unity.Tests
{
    /// <summary>
    /// Menu QA: every UI screen, at the common landscape resolutions, must have no overlapping
    /// interactable siblings, no text running under a sibling control, no TextMeshPro overflow and nothing outside
    /// the screen. The canvas is resized to what the CanvasScaler would give at each resolution (reference
    /// 1920×1080, match 0.5), so the check runs in any game view. Portrait is not checked: the app locks landscape.
    /// Every check runs in English and in Spanish (about a quarter longer), so a translation that does not fit fails.
    /// The resolutions include the tablets (2880×1800 and 2560×1600 at 16:10, 2048×1536 at 4:3) and
    /// 21:9 (2560×1080), and Devices is also checked for a card or column drawn over a control.
    /// No text may be under 14 canvas units (auto-size and &lt;size&gt; tags included), and no text may be drawn over another.
    /// </summary>
    [TestFixture(AppLanguage.English)]
    [TestFixture(AppLanguage.Spanish)]
    public class UiLayoutPlayModeTests
    {
        private static readonly (int w, int h)[] Resolutions =
        {
            (1920, 1080), (1600, 900), (1280, 720), (2400, 1080), (2340, 1080), (2880, 1800), (2560, 1600), (2048, 1536), (2560, 1080),
        };

        private readonly AppLanguage language;
        private string? storedLanguage;

        public UiLayoutPlayModeTests(AppLanguage language)
        {
            this.language = language;
        }

        [SetUp]
        public void UseTheLanguage()
        {
            storedLanguage = PlayerPrefs.HasKey(Loc.LanguageKey) ? PlayerPrefs.GetString(Loc.LanguageKey) : null;
            Loc.SetLanguage(language);
        }

        [TearDown]
        public void RestoreTheLanguage()
        {
            if (storedLanguage == null)
            {
                PlayerPrefs.DeleteKey(Loc.LanguageKey);
            }
            else
            {
                PlayerPrefs.SetString(Loc.LanguageKey, storedLanguage);
            }

            Loc.SetLanguage(Loc.StartLanguage);
            if (storedLanguage == null)
            {
                PlayerPrefs.DeleteKey(Loc.LanguageKey);
            }
        }

        [UnityTest]
        public IEnumerator HomeAndItsPanelsLayOutCleanly()
        {
            yield return Load(AppFlow.HomeScene);
            HomeMenu? home = Object.FindFirstObjectByType<HomeMenu>();
            Assert.That(home, Is.Not.Null, "HomeMenu in the Home scene");
            SplashOverlay? splash = Object.FindFirstObjectByType<SplashOverlay>();
            if (splash != null)
            {
                splash.gameObject.SetActive(false);
            }

            var violations = new List<string>();
            foreach ((int w, int h) in Resolutions)
            {
                foreach (string key in new[] { "home", "workouts", "history", "settings", "profile" })
                {
                    home!.Show(key);
                    yield return null;
                    Check("Home/" + key, w, h, violations);
                    if (key == "workouts")
                    {
                        CheckRowsAbove("Home/workouts", w, h, "WorkoutList", name => name.StartsWith("Workout"), "ImportBar", home.WorkoutsPerPage, violations);
                    }
                    if (key == "home")
                    {
                        CheckBrandInView("Home/home", w, h, violations);
                    }
                }

                // The Workouts panel on the tests shelf: the shelf row and a shorter list.
                home!.Show("workouts");
                home.ShowWorkoutShelf(ZSim.Core.Workouts.WorkoutCategory.Tests);
                yield return null;
                Check("Home/workouts-tests", w, h, violations);
                home.ShowWorkoutShelf(null);

                // The workout builder on a copy with every kind of block, intervals selected, then the leave card.
                home.ShowWorkoutShelf(ZSim.Core.Workouts.WorkoutCategory.Threshold);
                WorkoutBuilderView? builder = home.CopySelected();
                Assert.That(builder, Is.Not.Null, "COPY opens the builder");
                foreach (ZSim.Core.Workouts.WorkoutBlockType type in new[] { ZSim.Core.Workouts.WorkoutBlockType.IntervalsT, ZSim.Core.Workouts.WorkoutBlockType.Ramp, ZSim.Core.Workouts.WorkoutBlockType.FreeRide, ZSim.Core.Workouts.WorkoutBlockType.SteadyState })
                {
                    builder!.AddFromPalette(type);
                }

                builder!.SelectBlock(builder.Draft.Count - 4);
                yield return null;
                builder.Refresh();
                yield return null;
                Check("Builder/intervals", w, h, violations);
                builder.SelectBlock(builder.Draft.Count - 3);
                yield return null;
                Check("Builder/ramp", w, h, violations);
                builder.RequestClose();
                yield return null;
                Check("Builder/leave", w, h, violations);
                Object.Destroy(builder.gameObject);
                yield return null;

                home!.Show("home");
                home.ShowQuit(true);
                yield return null;
                Check("Home/quit", w, h, violations);
                home.ShowQuit(false);
            }

            Report(violations);
        }

        [UnityTest]
        public IEnumerator DevicesAndItsPanelsLayOutCleanly()
        {
            yield return Load(AppFlow.DevicesScene);
            DevicesScreen? devices = Object.FindFirstObjectByType<DevicesScreen>();
            Assert.That(devices, Is.Not.Null, "DevicesScreen in the Devices scene");
            var violations = new List<string>();
            foreach ((int w, int h) in Resolutions)
            {
                // No bike setup pages.
                yield return null;
                Check("Devices", w, h, violations, covers: true);
                devices!.ShowDiagnostics(true);
                yield return null;
                Check("Devices/diagnostics", w, h, violations, covers: true);
                devices.ShowDiagnostics(false);
                devices.ShowPermissionPanel(true);
                yield return null;
                Check("Devices/permission", w, h, violations);
                devices.ShowPermissionPanel(false);

                // Trainers and straps listed, both connected panels, the longest status lines, then the
                // diagnostics column beside them (the heart-rate card covered RESCAN and CONNECT at 16:10).
                devices.ShowLayoutSample(true);
                yield return null;
                Check("Devices/sample", w, h, violations, covers: true);
                devices.ShowDiagnostics(true);
                yield return null;
                Check("Devices/sample-diagnostics", w, h, violations, covers: true);
                devices.ShowDiagnostics(false);
                devices.ShowLayoutSample(false);
            }

            Report(violations);
        }

        /// <summary>The Garage: every category and sub-tab, the second page, the close-up, a frame refit and a rename.</summary>
        [UnityTest]
        public IEnumerator TheGarageLaysOutCleanly()
        {
            yield return Load(AppFlow.GarageScene);
            GarageScreen? garage = Object.FindFirstObjectByType<GarageScreen>();
            Assert.That(garage, Is.Not.Null, "GarageScreen in the Garage scene");
            yield return null;
            var violations = new List<string>();
            try
            {
                foreach ((int w, int h) in Resolutions)
                {
                    foreach (GarageScreen.Category category in (GarageScreen.Category[])System.Enum.GetValues(typeof(GarageScreen.Category)))
                    {
                        for (int tab = 0; tab < GarageScreen.TabsOf(category); tab++)
                        {
                            garage!.ShowCategory(category, tab);
                            yield return null;
                            Check("Garage/" + category + tab, w, h, violations);
                            if (garage.Pages > 1)
                            {
                                garage.ShowPage(1);
                                yield return null;
                                Check("Garage/" + category + tab + "-page2", w, h, violations);
                            }
                        }
                    }

                    garage!.SetCloseUp(true);
                    yield return null;
                    Check("Garage/close-up", w, h, violations);
                    garage.SetCloseUp(false);

                    // A frame that refits the wheels and tyres says so in the help line.
                    garage.ShowCategory(GarageScreen.Category.Bike);
                    garage.Choose(ZSim.Core.Garage.ItemCategory.Wheels, "wheels_80");
                    garage.Choose(ZSim.Core.Garage.ItemCategory.Frame, "frame_mtb");
                    yield return null;
                    Check("Garage/refitted", w, h, violations);
                    garage.Choose(ZSim.Core.Garage.ItemCategory.Frame, "frame_endurance");

                    garage.BeginRename(1);
                    yield return null;
                    Check("Garage/rename", w, h, violations);
                    garage.ShowPreset(0);
                }
            }
            finally
            {
                Garages.Reload();
            }

            Report(violations);
        }

        [UnityTest]
        public IEnumerator TheRoutePickerLaysOutCleanly()
        {
            yield return Load(AppFlow.RoutesScene);
            RoutesScreen? routes = Object.FindFirstObjectByType<RoutesScreen>();
            Assert.That(routes, Is.Not.Null, "RoutesScreen in the Routes scene");
            yield return null;
            var violations = new List<string>();
            foreach ((int w, int h) in Resolutions)
            {
                routes!.SelectCategory(null);
                yield return null;
                Check("Routes/all", w, h, violations);
                CheckRowsAbove("Routes/all", w, h, "List", name => name != "PreviousPage" && name != "NextPage" && name != "RowTemplate", "FolderText", routes.PageSize, violations);

                // The mode row and its stepper on a loop (laps) and on a point-to-point climb (to the end).
                foreach (int index in new[] { 0, 1 })
                {
                    routes.SelectIndex(index);
                    foreach (RideStyle style in new[] { RideStyle.FreeRide, RideStyle.Route, RideStyle.WattLock, RideStyle.PacePartner, RideStyle.Race, RideStyle.TimeTrial })
                    {
                        routes.ChooseStyle(style);
                        yield return null;
                        Check("Routes/" + index + "-" + style, w, h, violations);
                    }

                    // The pacer options with the rubber band off (its stepper hidden), then on again.
                    RideSession.RubberBand = false;
                    routes.ChoosePacer(4.0);
                    yield return null;
                    Check("Routes/" + index + "-pacer-no-band", w, h, violations);
                    RideSession.RubberBand = true;
                    routes.ChoosePacer(2.5);

                    // The race options with both switches on and another category.
                    RideSession.RaceOfTruth = true;
                    RideSession.RaceBoosts = true;
                    routes.ChooseStyle(RideStyle.Race);
                    routes.ChooseRaceCategory(ZSim.Core.Npc.RaceCategory.A);
                    yield return null;
                    Check("Routes/" + index + "-race-switches", w, h, violations);
                    RideSession.RaceOfTruth = false;
                    RideSession.RaceBoosts = false;
                    RideSession.RaceCategoryChosen = null;

                    // A time trial and a route ride with the rider's ghost of the route (the switch and the best's time).
                    string ghostRoute = routes.Listed[index].Id;
                    Ghosts.Save(Riders.Active.Id, NpcRidersPlayModeTests.SlowGhost(ghostRoute));
                    RideSession.Laps = 1;
                    routes.ChooseStyle(RideStyle.TimeTrial);
                    yield return null;
                    Check("Routes/" + index + "-tt-ghost", w, h, violations);
                    routes.ChooseStyle(RideStyle.Route);
                    yield return null;
                    Check("Routes/" + index + "-route-ghost", w, h, violations);
                    Ghosts.Delete(Riders.Active.Id, ghostRoute, 1);
                }

                routes.ChooseStyle(RideStyle.FreeRide);
                routes.SelectCategory(RouteCategory.AltaMontana);
                yield return null;
                Check("Routes/northern-valleys", w, h, violations);
                routes.SelectCategory(RouteCategory.Others);
                yield return null;
                Check("Routes/others", w, h, violations);
                routes.SelectCategory(RouteCategory.GrandTours);
                yield return null;
                Check("Routes/grand-tours", w, h, violations);
                routes.ShowPage(1);
                yield return null;
                Check("Routes/grand-tours-page2", w, h, violations);
                routes.SelectCategory(RouteCategory.Custom);
                yield return null;
                Check("Routes/custom", w, h, violations);
            }

            Report(violations);
        }

        [UnityTest]
        public IEnumerator TheRideSummaryAndHistoryLayOutCleanly()
        {
            // Two sample rides on disk for History, a route summary and an FTP test summary, and the delete confirmation.
            var stems = new List<string>();
            System.IO.Directory.CreateDirectory(RideFiles.Folder);
            foreach (bool test in new[] { false, true })
            {
                ZSim.Core.RideSummary.RideSummaryDto sample = RideSummaryView.Sample(test);
                string stem = "ZSim-layout-test-" + (test ? "ftp" : "route");
                System.IO.File.WriteAllText(System.IO.Path.Combine(RideFiles.Folder, stem + ".summary.json"), ZSim.Core.RideSummary.RideSummaryJson.Write(sample));
                // A real FIT file for the CHART tab.
                System.IO.File.WriteAllBytes(RideFiles.FitPath(stem), RideChartView.SampleFit());
                stems.Add(stem);
            }

            yield return Load(AppFlow.HomeScene);
            HomeMenu? home = Object.FindFirstObjectByType<HomeMenu>();
            SplashOverlay? splash = Object.FindFirstObjectByType<SplashOverlay>();
            if (splash != null)
            {
                splash.gameObject.SetActive(false);
            }

            var violations = new List<string>();
            try
            {
                foreach ((int w, int h) in Resolutions)
                {
                    home!.Show("history");
                    yield return null;
                    Check("Home/history-list", w, h, violations);
                    CheckRowsAbove("Home/history-list", w, h, "HistoryPanel", name => name.StartsWith("Ride"), "HistoryStatus", home.HistoryPerPage, violations);
                    foreach (bool test in new[] { false, true })
                    {
                        RideSummaryView view = RideSummaryView.Show(RideSummaryView.Sample(test), RideFiles.FitPath(stems[test ? 1 : 0]), () => { }, () => { });
                        yield return null;
                        Check("Summary/" + (test ? "ftp-test" : "route"), w, h, violations);
                        view.ShowChart(true);
                        yield return null;
                        yield return null;
                        Assert.That(view.Chart?.Trace, Is.Not.Null, "the chart reads the sample FIT file");
                        Check("Summary/chart", w, h, violations);
                        view.ShowChart(false);
                        view.ShowDeleteConfirm(true);
                        yield return null;
                        Check("Summary/delete", w, h, violations);
                        view.Close();
                        yield return null;
                    }
                }
            }
            finally
            {
                foreach (string stem in stems)
                {
                    RideFiles.Delete(stem);
                }
            }

            Report(violations);
        }

        [UnityTest]
        public IEnumerator TheRidePanelsLayOutCleanly()
        {
            // A Watt Lock ride on the demo loop shows the target tile; the segment timer, a segment toast and the finish
            // card are shown with sample values.
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
            RideSession.Style = RideStyle.WattLock;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            RideBanners? banners = Object.FindFirstObjectByType<RideBanners>();
            Assert.That(banners, Is.Not.Null, "RideBanners on a ride outside workouts");
            yield return new WaitForSeconds(1.5f);
            var violations = new List<string>();
            // Riders nearby with every row in its place: a row caught mid-slide lies over another.
            NearbyPanel? nearby = Object.FindFirstObjectByType<NearbyPanel>();
            foreach ((int w, int h) in Resolutions)
            {
                banners!.Preview("segment");
                yield return null;
                nearby?.RefreshNow();
                Check("Ride/segment", w, h, violations);
                banners.Preview("toast");
                yield return null;
                nearby?.RefreshNow();
                Check("Ride/toast", w, h, violations);
                banners.Preview("segment");
            }

            // The junction card (a Watt Lock ride has it), the default highlighted and another way picked.
            JunctionPrompt? prompt = Object.FindFirstObjectByType<JunctionPrompt>();
            Assert.That(prompt, Is.Not.Null, "JunctionPrompt on a Watt Lock ride");
            foreach ((int w, int h) in Resolutions)
            {
                prompt!.Preview();
                yield return null;
                nearby?.RefreshNow();
                Check("Ride/junction", w, h, violations);
                prompt.Preview(true);
                yield return null;
                nearby?.RefreshNow();
                Check("Ride/junction-picked", w, h, violations);
            }

            prompt!.EndPreview();

            RideSession.Style = RideStyle.FreeRide;
            Report(violations);
        }

        [UnityTest]
        public IEnumerator APacePartnerRideLaysOutCleanly()
        {
            // The riders-nearby panel with the group line, in Standard and Data-rich.
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
            RideSession.Style = RideStyle.PacePartner;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoHud? hud = Object.FindFirstObjectByType<DemoHud>();
            NearbyPanel? nearby = Object.FindFirstObjectByType<NearbyPanel>();
            Assert.That(hud, Is.Not.Null);
            Assert.That(nearby, Is.Not.Null);
            yield return new WaitForSeconds(1.5f);
            var violations = new List<string>();
            foreach ((int w, int h) in Resolutions)
            {
                foreach (HudPreset preset in new[] { HudPreset.Standard, HudPreset.DataRich })
                {
                    hud!.ApplyPreset(preset);
                    yield return null;
                    nearby!.RefreshNow();
                    yield return null;
                    Assert.That(nearby.Shown, Is.True);
                    Check("Ride/pacer-" + HudPresets.Name(preset), w, h, violations);
                }
            }

            hud!.ApplyPreset(HudPresets.Current);
            RideSession.Style = RideStyle.FreeRide;
            Report(violations);
        }

        [UnityTest]
        public IEnumerator ATimeTrialAgainstAGhostLaysOutCleanly()
        {
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
            RideSession.Style = RideStyle.TimeTrial;
            RideSession.Laps = 1;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            string routeId = Object.FindFirstObjectByType<DemoRideController>()!.Track!.Id;
            yield return Load(AppFlow.HomeScene);
            Ghosts.Save(Riders.Active.Id, NpcRidersPlayModeTests.SlowGhost(routeId));
            yield return Load(AppFlow.DemoRideScene);
            DemoHud? hud = Object.FindFirstObjectByType<DemoHud>();
            TimeTrialHud? card = Object.FindFirstObjectByType<TimeTrialHud>();
            Assert.That(card, Is.Not.Null);
            yield return new WaitForSeconds(1.0f);
            var violations = new List<string>();
            foreach ((int w, int h) in Resolutions)
            {
                foreach (HudPreset preset in new[] { HudPreset.Standard, HudPreset.DataRich })
                {
                    hud!.ApplyPreset(preset);
                    yield return null;
                    Check("TimeTrial/" + HudPresets.Name(preset), w, h, violations);
                }
            }

            hud!.ApplyPreset(HudPresets.Current);
            Ghosts.Delete(Riders.Active.Id, routeId, 1);
            RideSession.Style = RideStyle.FreeRide;
            Report(violations);
        }

        [UnityTest]
        public IEnumerator ARaceLaysOutCleanly()
        {
            // The start pen, the race card with riders nearby under it, and the results board.
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
            RideSession.Style = RideStyle.Race;
            RideSession.RaceField = 40;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoHud? hud = Object.FindFirstObjectByType<DemoHud>();
            RaceHud? race = Object.FindFirstObjectByType<RaceHud>();
            NearbyPanel? nearby = Object.FindFirstObjectByType<NearbyPanel>();
            Assert.That(hud, Is.Not.Null);
            Assert.That(race, Is.Not.Null, "a race has its HUD");
            Assert.That(nearby, Is.Not.Null);
            yield return new WaitForSeconds(1.0f);
            var violations = new List<string>();
            foreach ((int w, int h) in Resolutions)
            {
                race!.PreviewPen(string.Empty);
                yield return null;
                Check("Race/pen-waiting", w, h, violations);
                race.PreviewPen("3");
                yield return null;
                Check("Race/pen-3", w, h, violations);
                race.EndPreview();
                foreach (HudPreset preset in new[] { HudPreset.Standard, HudPreset.DataRich })
                {
                    hud!.ApplyPreset(preset);
                    yield return null;
                    nearby!.RefreshNow();
                    yield return null;
                    Check("Race/card-" + HudPresets.Name(preset), w, h, violations);
                }

                RaceResultsView board = RaceResultsView.Show(RaceResultsView.Sample(), () => { });
                yield return null;
                Check("Race/results", w, h, violations);
                board.Close();
                yield return null;
            }

            hud!.ApplyPreset(HudPresets.Current);
            RideSession.Style = RideStyle.FreeRide;
            Report(violations);
        }

        [UnityTest]
        public IEnumerator TheRideHudPauseAndHelpLayOutCleanly()
        {
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideOverlay? overlay = Object.FindFirstObjectByType<DemoRideOverlay>();
            Assert.That(overlay, Is.Not.Null, "DemoRideOverlay in the ride scene");
            DemoHud? hud = Object.FindFirstObjectByType<DemoHud>();
            Assert.That(hud, Is.Not.Null, "DemoHud in the ride scene");
            Assert.That(GameObject.Find("DemoBadge"), Is.Null, "no DEMO badge in the ride");
            NearbyPanel? nearby = Object.FindFirstObjectByType<NearbyPanel>();
            Assert.That(nearby, Is.Not.Null, "riders nearby on a free ride (it has traffic)");
            MinimapPanel? map = Object.FindFirstObjectByType<MinimapPanel>();
            Assert.That(map, Is.Not.Null, "the minimap on a free ride");
            bool mapSetting = HudPresets.MapShown;
            HudPresets.MapShown = true;
            yield return new WaitForSeconds(0.5f);
            var violations = new List<string>();
            foreach ((int w, int h) in Resolutions)
            {
                // Every preset at every resolution: the HUD, the pause menu (with the preset switch) and the help.
                foreach (HudPreset preset in HudPresets.All)
                {
                    string name = "Ride/" + HudPresets.Name(preset);
                    hud!.ApplyPreset(preset);
                    overlay!.ShowHelp(false);
                    overlay.Continue();
                    yield return null;
                    nearby!.RefreshNow();
                    yield return null;
                    Assert.That(nearby.Shown, Is.EqualTo(preset != HudPreset.Minimal), "riders nearby in " + name);
                    map!.RefreshNow();
                    Assert.That(map.Shown, Is.EqualTo(preset != HudPreset.Minimal), "the minimap in " + name);
                    Check(name + "/hud", w, h, violations);
                    overlay.TogglePause();
                    yield return null;
                    Check(name + "/paused", w, h, violations);
                    overlay.ShowHelp(true);
                    yield return null;
                    Check(name + "/help", w, h, violations);
                }
            }

            overlay!.ShowHelp(false);
            overlay.Continue();
            hud!.ApplyPreset(HudPresets.Current);
            HudPresets.MapShown = mapSetting;
            Report(violations);
        }

        [UnityTest]
        public IEnumerator TheSplitLobbyLaysOutCleanly()
        {
            yield return Load(AppFlow.HomeScene);
            SplashOverlay? splash = Object.FindFirstObjectByType<SplashOverlay>();
            if (splash != null)
            {
                splash.gameObject.SetActive(false);
            }

            SplitLobby lobby = SplitLobby.Open();
            yield return null;
            var violations = new List<string>();
            foreach ((int w, int h) in Resolutions)
            {
                lobby.SelectRace(ZSim.Core.Ride.RaceGoalKind.None);
                yield return null;
                Check("Lobby/empty", w, h, violations);
            }

            // Three demo riders take their seats (each after the join hold), so the weight fields and boost lines show.
            lobby.AddDemoRider();
            lobby.AddDemoRider();
            lobby.AddDemoRider();
            yield return new WaitForSecondsRealtime(6f);
            foreach ((int w, int h) in Resolutions)
            {
                lobby.SelectRace(ZSim.Core.Ride.RaceGoalKind.Distance);
                yield return null;
                Check("Lobby/distance", w, h, violations);
                lobby.SelectRace(ZSim.Core.Ride.RaceGoalKind.Time);
                yield return null;
                Check("Lobby/time", w, h, violations);
            }

            lobby.SelectRace(ZSim.Core.Ride.RaceGoalKind.None);
            lobby.Close();
            yield return null;
            Report(violations);
        }

        [UnityTest]
        public IEnumerator TheSplitHudWithBoostsAndARaceLaysOutCleanly()
        {
            var violations = new List<string>();
            foreach (int seats in new[] { 2, 3, 4 })
            {
                LocalRide.SeatDemoRiders(seats);
                LocalRide.Race = ZSim.Core.Ride.RaceGoal.Distance(5000.0);
                LocalRide.Boosts = true;
                DeviceManager.Instance.UseDemoBike();
                yield return Load(AppFlow.DemoRideScene);
                DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
                Assert.That(ride, Is.Not.Null, "DemoRideController in the ride scene");
                yield return new WaitForSeconds(2f);

                // Every rider with a boost running and the longest name in its slot: the fullest the panes get.
                for (int i = 0; i < seats; i++)
                {
                    ride!.Engine!.GrantBoost(i, ZSim.Core.Ride.BoostKind.Lightweight);
                    ride.RequestBoost(i);
                }

                yield return new WaitForSeconds(0.3f);
                for (int i = 0; i < seats; i++)
                {
                    ride!.Engine!.GrantBoost(i, ZSim.Core.Ride.BoostKind.Turbo);
                }

                yield return new WaitForSeconds(0.5f);
                foreach ((int w, int h) in Resolutions)
                {
                    Check("SplitHud/" + seats + " riders", w, h, violations);
                }

                ride!.Pause();
                yield return Load(AppFlow.HomeScene);
            }

            Report(violations);
        }

        private static IEnumerator Load(string scene)
        {
            AsyncOperation operation = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            while (!operation.isDone)
            {
                yield return null;
            }

            yield return null;
            yield return null;
        }

        /// <summary>Sizes every root canvas as the scaler would at the resolution, then checks the four rules.</summary>
        private static void Check(string screen, int w, int h, List<string> violations, bool covers = false)
        {
            var roots = new List<Canvas>();
            foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.isRootCanvas)
                {
                    continue;
                }

                // The canvas's own width/height match (0.5 for the generated scenes, 1 for the workout builder, whose layout is
                // always 1080 units high).
                CanvasScaler? scaler = canvas.GetComponent<CanvasScaler>();
                // By the app's aspect rule (CanvasAspect): width below 16:9, height above 2.25.
                float match = CanvasAspect.MatchFor((float)w / h, scaler != null ? CanvasAspect.DesignedMatch(scaler) : 0.5f);
                if (scaler != null)
                {
                    scaler.enabled = false;
                }

                float scale = Mathf.Pow(2f, (1f - match) * Mathf.Log(w / 1920f, 2f) + match * Mathf.Log(h / 1080f, 2f));
                var size = new Vector2(w / scale, h / scale);

                canvas.renderMode = RenderMode.WorldSpace;
                var rect = (RectTransform)canvas.transform;
                rect.localScale = Vector3.one;
                rect.position = Vector3.zero;
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = size;
                roots.Add(canvas);
            }

            Canvas.ForceUpdateCanvases();
            // The lists take as many rows as their panel holds at this size.
            foreach (RoutesScreen routes in Object.FindObjectsByType<RoutesScreen>(FindObjectsSortMode.None))
            {
                routes.FitRows();
            }

            foreach (HomeMenu home in Object.FindObjectsByType<HomeMenu>(FindObjectsSortMode.None))
            {
                home.FitLists();
            }

            // The Garage grid takes the rows its panel holds; the Home video slides clear of the column on 4:3.
            foreach (GarageScreen garage in Object.FindObjectsByType<GarageScreen>(FindObjectsSortMode.None))
            {
                garage.FitRows();
            }

            foreach (HomeVideo video in Object.FindObjectsByType<HomeVideo>(FindObjectsSortMode.None))
            {
                video.Frame();
            }

            Canvas.ForceUpdateCanvases();
            foreach (TMP_Text text in Object.FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
            {
                if (text.isActiveAndEnabled)
                {
                    text.ForceMeshUpdate();
                }
            }

            Canvas.ForceUpdateCanvases();
            string where = screen + " @" + w + "x" + h;
            foreach (Canvas canvas in roots)
            {
                Rect screenRect = Bounds((RectTransform)canvas.transform);
                foreach (Graphic graphic in canvas.GetComponentsInChildren<Graphic>(false))
                {
                    Rect r = Bounds(graphic.rectTransform);

                    // A graphic under a clip mask shows only inside it (the minimap's roads run far past the panel).
                    RectMask2D? mask = graphic.GetComponentInParent<RectMask2D>();
                    if (mask != null && mask.gameObject != graphic.gameObject)
                    {
                        Rect clip = Bounds(mask.rectTransform);
                        if (!r.Overlaps(clip))
                        {
                            continue;
                        }

                        r = Rect.MinMaxRect(Mathf.Max(r.xMin, clip.xMin), Mathf.Max(r.yMin, clip.yMin), Mathf.Min(r.xMax, clip.xMax), Mathf.Min(r.yMax, clip.yMax));
                    }
                    if (r.xMin < screenRect.xMin - 1f || r.xMax > screenRect.xMax + 1f || r.yMin < screenRect.yMin - 1f || r.yMax > screenRect.yMax + 1f)
                    {
                        violations.Add(where + ": " + Path(graphic.transform) + " leaves the screen " + Describe(r) + " of " + Describe(screenRect));
                    }
                }

                foreach (TMP_Text text in canvas.GetComponentsInChildren<TMP_Text>(false))
                {
                    CheckFloor(where, canvas, text, violations);

                    // An ellipsis is the intended end of a long name; everything else must fit, horizontally too (a
                    // single line in Overflow mode runs past its rect without TextMeshPro calling it overflow; a
                    // single line in Truncate mode too, which TextMeshPro cuts silently).
                    if (text.overflowMode == TextOverflowModes.Ellipsis)
                    {
                        continue;
                    }

                    if (text.isTextOverflowing)
                    {
                        violations.Add(where + ": text overflows " + Path(text.transform) + " '" + Short(text.text) + "'");
                    }
                    else if (text.textWrappingMode == TextWrappingModes.NoWrap && (text.overflowMode == TextOverflowModes.Overflow || (text.overflowMode == TextOverflowModes.Truncate && !text.enableAutoSizing)) && text.preferredWidth > text.rectTransform.rect.width + 1f)
                    {
                        violations.Add(where + ": text runs past its rect " + Path(text.transform) + " '" + Short(text.text) + "' (" + text.preferredWidth.ToString("F0") + " > " + text.rectTransform.rect.width.ToString("F0") + ")");
                    }
                }

                CheckPairs(where, canvas, violations);
                CheckTextPairs(where, canvas, violations);
                if (covers)
                {
                    CheckCovers(where, canvas, violations);
                }
            }
        }

        /// <summary>
        /// A list shows at least six rows per page and its last row ends above what lies under it (the folder line
        /// and the pager of Routes, the status line of History, the import bar of Workouts). Run right after <see cref="Check"/>.
        /// </summary>
        private static void CheckRowsAbove(string screen, int w, int h, string parentName, System.Func<string, bool> isRow, string belowName, int perPage, List<string> violations)
        {
            string where = screen + " @" + w + "x" + h;
            if (perPage < 6)
            {
                violations.Add(where + ": " + perPage + " rows per page, fewer than six");
            }

            GameObject? parent = GameObject.Find(parentName);
            GameObject? below = GameObject.Find(belowName);
            if (parent == null || below == null)
            {
                violations.Add(where + ": no " + (parent == null ? parentName : belowName));
                return;
            }

            float lowest = float.MaxValue;
            int shown = 0;
            foreach (Transform child in parent.transform)
            {
                if (child.gameObject.activeInHierarchy && child.GetComponent<Selectable>() != null && isRow(child.name))
                {
                    lowest = Mathf.Min(lowest, Bounds((RectTransform)child).yMin);
                    shown++;
                }
            }

            if (shown > perPage)
            {
                violations.Add(where + ": " + shown + " rows shown for " + perPage + " per page");
            }

            float top = Bounds((RectTransform)below.transform).yMax;
            if (shown > 0 && lowest < top - 1f)
            {
                violations.Add(where + ": the last row ends " + (top - lowest).ToString("F0") + " under the top of " + belowName);
            }
        }

        /// <summary>
        /// No card, panel or column drawn after a control lies over it: a top-level element of the canvas
        /// with a visible image that comes later in the drawing order than the control's own top-level element hides it
        /// (the heart-rate card hid the right end of RESCAN and CONNECT at 16:10 without taking their taps). Dialogs
        /// centred on the screen cover on purpose and are left out.
        /// </summary>
        private static void CheckCovers(string where, Canvas canvas, List<string> violations)
        {
            Rect screenRect = Bounds((RectTransform)canvas.transform);
            Vector2 centre = screenRect.center;
            foreach (Selectable control in canvas.GetComponentsInChildren<Selectable>(false))
            {
                Transform top = control.transform;
                while (top.parent != null && top.parent != canvas.transform)
                {
                    top = top.parent;
                }

                Rect c = Bounds((RectTransform)control.transform);
                for (int i = top.GetSiblingIndex() + 1; i < canvas.transform.childCount; i++)
                {
                    var cover = canvas.transform.GetChild(i) as RectTransform;
                    if (cover == null || !cover.gameObject.activeInHierarchy)
                    {
                        continue;
                    }

                    Image? image = cover.GetComponent<Image>();
                    if (image == null || !image.enabled || image.color.a < 0.01f)
                    {
                        continue;
                    }

                    Rect r = Bounds(cover);
                    if (r.Contains(centre))
                    {
                        continue;
                    }

                    float overlapW = Mathf.Min(c.xMax, r.xMax) - Mathf.Max(c.xMin, r.xMin);
                    float overlapH = Mathf.Min(c.yMax, r.yMax) - Mathf.Max(c.yMin, r.yMin);
                    if (overlapW > 2f && overlapH > 2f)
                    {
                        violations.Add(where + ": " + Path(cover) + " is drawn over " + Path(control.transform) + " by " + overlapW.ToString("F0") + "x" + overlapH.ToString("F0"));
                    }
                }
            }
        }

        /// <summary>
        /// Across the whole canvas: no two active elements overlap when at least one is a control (a Selectable or a
        /// raycast graphic) and the other is a control or a text, unless one contains the other or they belong to
        /// different modal panels (a raycast image named *Panel covers what lies beneath it on purpose, so its
        /// children are checked against each other and against nothing outside it).
        /// </summary>
        private static void CheckPairs(string where, Canvas canvas, List<string> violations)
        {
            var items = new List<(RectTransform rect, bool control, bool text, Transform? modal)>();
            foreach (RectTransform rect in canvas.GetComponentsInChildren<RectTransform>(false))
            {
                if (rect == canvas.transform || !rect.gameObject.activeInHierarchy || IsModal(rect))
                {
                    continue;
                }

                // The caret of an input field lies over its text by design.
                if (rect.GetComponent<TMP_SelectionCaret>() != null)
                {
                    continue;
                }

                Graphic? graphic = rect.GetComponent<Graphic>();
                bool control = rect.GetComponent<Selectable>() != null || (graphic != null && graphic.raycastTarget) || rect.name == "Watermark";
                bool text = rect.GetComponent<TMP_Text>() != null;
                if (control || text)
                {
                    items.Add((rect, control, text, ModalAncestor(rect)));
                }
            }

            for (int i = 0; i < items.Count; i++)
            {
                for (int j = i + 1; j < items.Count; j++)
                {
                    if ((!items[i].control && !items[j].control) || items[i].rect.IsChildOf(items[j].rect) || items[j].rect.IsChildOf(items[i].rect) || items[i].modal != items[j].modal)
                    {
                        continue;
                    }

                    Rect a = Bounds(items[i].rect);
                    Rect b = Bounds(items[j].rect);
                    float overlapW = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
                    float overlapH = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
                    if (overlapW > 2f && overlapH > 2f)
                    {
                        violations.Add(where + ": " + Path(items[i].rect) + " overlaps " + Path(items[j].rect) + " by " + overlapW.ToString("F0") + "x" + overlapH.ToString("F0"));
                    }
                }
            }
        }

        /// <summary>
        /// No text under 14 canvas units, after auto-size and in its <c>&lt;size=N&gt;</c> tags. The size is
        /// measured in the root canvas's units (a text scaled inside the canvas counts at its scale).
        /// </summary>
        private static void CheckFloor(string where, Canvas canvas, TMP_Text text, List<string> violations)
        {
            if (!Shows(text))
            {
                return;
            }

            float scale = Mathf.Abs(text.transform.lossyScale.y / canvas.transform.lossyScale.y);
            float size = text.fontSize * scale;
            if (size < UiType.Floor - 0.05f)
            {
                violations.Add(where + ": text under " + UiType.Floor + " (" + size.ToString("F1") + ") " + Path(text.transform) + " '" + Short(text.text) + "'");
            }

            foreach (System.Text.RegularExpressions.Match tag in SizeTag.Matches(text.text))
            {
                if (float.TryParse(tag.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float tagged)
                    && tagged * scale < UiType.Floor - 0.05f)
                {
                    violations.Add(where + ": <size=" + tag.Groups[1].Value + "> under " + UiType.Floor + " in " + Path(text.transform) + " '" + Short(text.text) + "'");
                }
            }
        }

        private static readonly System.Text.RegularExpressions.Regex SizeTag = new System.Text.RegularExpressions.Regex(@"<size=([0-9]+(?:\.[0-9]+)?)>");

        /// <summary>A text that draws something: not empty, not invisible.</summary>
        private static bool Shows(TMP_Text text)
        {
            if (!text.isActiveAndEnabled || string.IsNullOrWhiteSpace(text.text) || text.color.a < 0.02f || text.alpha < 0.02f)
            {
                return false;
            }

            CanvasGroup? group = text.GetComponentInParent<CanvasGroup>();
            return group == null || group.alpha >= 0.02f;
        }

        /// <summary>
        /// No text drawn over another text. Uses the drawn glyphs (<c>textBounds</c>), clipped to any mask, so
        /// two rects that overlap with room to spare pass and a line that grew into its neighbour fails.
        /// </summary>
        private static void CheckTextPairs(string where, Canvas canvas, List<string> violations)
        {
            var items = new List<(TMP_Text text, Rect drawn, Transform? modal)>();
            foreach (TMP_Text text in canvas.GetComponentsInChildren<TMP_Text>(false))
            {
                if (!Shows(text) || text.textInfo == null || text.textInfo.characterCount == 0)
                {
                    continue;
                }

                Bounds b = text.textBounds;
                if (b.size.x < 1f || b.size.y < 1f)
                {
                    continue;
                }

                Vector3 min = text.transform.TransformPoint(b.min);
                Vector3 max = text.transform.TransformPoint(b.max);
                Rect drawn = Rect.MinMaxRect(Mathf.Min(min.x, max.x), Mathf.Min(min.y, max.y), Mathf.Max(min.x, max.x), Mathf.Max(min.y, max.y));
                RectMask2D? mask = text.GetComponentInParent<RectMask2D>();
                if (mask != null)
                {
                    Rect clip = Bounds(mask.rectTransform);
                    if (!drawn.Overlaps(clip))
                    {
                        continue;
                    }

                    drawn = Rect.MinMaxRect(Mathf.Max(drawn.xMin, clip.xMin), Mathf.Max(drawn.yMin, clip.yMin), Mathf.Min(drawn.xMax, clip.xMax), Mathf.Min(drawn.yMax, clip.yMax));
                }

                items.Add((text, drawn, ModalAncestor(text.rectTransform)));
            }

            for (int i = 0; i < items.Count; i++)
            {
                for (int j = i + 1; j < items.Count; j++)
                {
                    if (items[i].modal != items[j].modal)
                    {
                        continue;
                    }

                    Rect a = items[i].drawn;
                    Rect b = items[j].drawn;
                    float overlapW = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
                    float overlapH = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
                    if (overlapW > 2f && overlapH > 2f)
                    {
                        violations.Add(where + ": text " + Path(items[i].text.transform) + " '" + Short(items[i].text.text) + "' runs into " + Path(items[j].text.transform) + " '" + Short(items[j].text.text) + "' by " + overlapW.ToString("F0") + "x" + overlapH.ToString("F0"));
                    }
                }
            }
        }

        private static bool IsModal(RectTransform rect)
        {
            Graphic? graphic = rect.GetComponent<Graphic>();
            return graphic != null && graphic.raycastTarget && rect.name.EndsWith("Panel");
        }

        /// <summary>The modal panel an element sits in, or null outside any.</summary>
        private static Transform? ModalAncestor(RectTransform rect)
        {
            Transform? t = rect.parent;
            while (t != null)
            {
                if (t is RectTransform r && IsModal(r))
                {
                    return t;
                }

                t = t.parent;
            }

            return null;
        }

        private static void Report(List<string> violations)
        {
            Debug.Log("UI layout check: " + violations.Count + " violation(s)" + (violations.Count > 0 ? "\n" + string.Join("\n", violations) : string.Empty));
            Assert.That(violations, Is.Empty, string.Join("\n", violations));
        }

        /// <summary>
        /// On Home nothing of the menu may cover the RooDol (the red rollers and their
        /// mat, bottom left of the video) and no text may sit on the Zycle logo on the wall. The boxes are measured on the
        /// 1920 x 1080 video frame, which is pinned left and fills the screen (HomeVideo, MenuSetup.HomeVideoLayer). Run
        /// right after <see cref="Check"/>, which sized the canvases for <paramref name="w"/> x <paramref name="h"/>.
        /// </summary>
        private static void CheckBrandInView(string screen, int w, int h, List<string> violations)
        {
            Rect rooDol = Rect.MinMaxRect(110f, 810f, 760f, 975f);
            Rect logo = Rect.MinMaxRect(213f, 90f, 834f, 243f);
            HomeVideo? video = Object.FindFirstObjectByType<HomeVideo>(FindObjectsInactive.Include);
            Canvas? canvas = video != null ? video.GetComponentInParent<Canvas>(true)?.rootCanvas : null;
            Assert.That(canvas, Is.Not.Null, "Home has its video");
            // The boxes on the picture as it lies (on 4:3 it slides left of the menu column).
            Rect area = Bounds((RectTransform)video!.transform);
            float scale = area.width / 1920f;
            float top = area.yMax;
            Rect ToCanvas(Rect frame) => Rect.MinMaxRect(area.xMin + frame.xMin * scale, top - frame.yMax * scale, area.xMin + frame.xMax * scale, top - frame.yMin * scale);
            Rect rooDolBox = ToCanvas(rooDol);
            Rect logoBox = ToCanvas(logo);
            string where = screen + " @" + w + "x" + h;
            foreach (Graphic graphic in canvas.GetComponentsInChildren<Graphic>(false))
            {
                Transform t = graphic.transform;

                // The scene's base colour (UiBuilder's "Background") lies behind the video.
                if (t.GetComponentInParent<HomeVideo>() != null || t.name == "Background" || t.name == "Sky" || t.name == "VideoFrame" || t.name == "Scrim"
                    || (t.parent != null && t.parent.name == "VideoFrame") || t.GetComponentInParent<SplashOverlay>() != null)
                {
                    continue;
                }

                bool text = graphic is TMP_Text tmp && tmp.text.Length > 0;
                if (!text && graphic.color.a < 0.02f)
                {
                    continue;
                }

                Rect r = Bounds(graphic.rectTransform);
                if (r.width < 1f || r.height < 1f)
                {
                    continue;
                }

                if (r.Overlaps(rooDolBox))
                {
                    violations.Add(where + ": " + graphic.name + " covers the RooDol " + Describe(r));
                }

                // "A corner of the logo covered is fine": up to 8 px either way.
                Rect onLogo = Rect.MinMaxRect(Mathf.Max(r.xMin, logoBox.xMin), Mathf.Max(r.yMin, logoBox.yMin), Mathf.Min(r.xMax, logoBox.xMax), Mathf.Min(r.yMax, logoBox.yMax));
                if (text && onLogo.width > 8f && onLogo.height > 8f)
                {
                    violations.Add(where + ": text " + graphic.name + " lies on the wall logo " + Describe(r));
                }
            }
        }

        private static Rect Bounds(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            float minX = Mathf.Min(corners[0].x, corners[2].x);
            float maxX = Mathf.Max(corners[0].x, corners[2].x);
            float minY = Mathf.Min(corners[0].y, corners[2].y);
            float maxY = Mathf.Max(corners[0].y, corners[2].y);
            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }

        private static string Describe(Rect r)
        {
            return "[" + r.xMin.ToString("F0") + "," + r.yMin.ToString("F0") + " .. " + r.xMax.ToString("F0") + "," + r.yMax.ToString("F0") + "]";
        }

        private static string Path(Transform t)
        {
            string path = t.name;
            while (t.parent != null)
            {
                t = t.parent;
                path = t.name + "/" + path;
            }

            return path;
        }

        private static string Short(string text)
        {
            return text.Length <= 40 ? text : text.Substring(0, 40) + "…";
        }
    }
}
