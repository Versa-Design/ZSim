#nullable enable
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using ZSim.Core.Ride;
using ZSim.Core.Trainer;
using ZSim.Unity.App;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;

namespace ZSim.Unity.Tests
{
    /// <summary>The single-rider modes chosen on the Routes card, on the demo bike with the clock sped up.</summary>
    public class RideModesPlayModeTests
    {
        private float timeScale;
        private float maximumDeltaTime;

        [SetUp]
        public void SpeedUp()
        {
            timeScale = Time.timeScale;
            maximumDeltaTime = Time.maximumDeltaTime;
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
        }

        [TearDown]
        public void Restore()
        {
            Time.timeScale = timeScale;
            Time.maximumDeltaTime = maximumDeltaTime;
            RideSession.Style = RideStyle.FreeRide;
            RideSession.Laps = 1;
            RideSession.WattLockTargetW = 0;
        }

        [UnityTest]
        public IEnumerator ARouteRideTimesItsSegmentsAndEndsOnTheFinishCard()
        {
            RideSession.Style = RideStyle.Route;
            RideSession.Laps = 1;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(ride!.Engine!.Mode, Is.EqualTo(RideMode.Route));
            Assert.That(Object.FindFirstObjectByType<RideBanners>(), Is.Not.Null);

            // The demo loop is 2 km: a few simulated minutes, a few real seconds at 20x.
            Time.maximumDeltaTime = 1f;
            Time.timeScale = 20f;
            float until = Time.realtimeSinceStartup + 90f;
            bool sawSegment = false;
            while (ride.State != RideState.Finished && Time.realtimeSinceStartup < until)
            {
                sawSegment |= Object.FindFirstObjectByType<RideBanners>()?.SegmentShown == true;
                yield return null;
            }

            Time.timeScale = 1f;
            yield return null;
            RideEngine engine = ride.Engine!;
            Assert.That(ride.State, Is.EqualTo(RideState.Finished), "the route ride reached its finish");
            Assert.That(engine.RouteTimeS, Is.GreaterThan(30.0));
            Assert.That(engine.SegmentResults.Select(s => s.SegmentId), Is.SupersetOf(new[] { "kom_hill", "sprint_marina" }));
            Assert.That(engine.SegmentResults.All(s => !s.CountsForPersonalBest), Is.True, "demo-bike times never count");
            Assert.That(engine.RouteIsPersonalBest, Is.False, "not on the demo bike");
            Assert.That(sawSegment, Is.True, "the segment timer showed on the way");
            Assert.That(RideSummaryView.Current, Is.Not.Null, "the ride ends on its summary");

            // The test leaves no ride in the rider's history.
            if (ride.SavedPath != null)
            {
                RideFiles.Delete(RideFiles.StemOf(ride.SavedPath));
            }

            yield return Load(AppFlow.HomeScene);
        }

        [UnityTest]
        public IEnumerator WattLockHoldsItsTargetAndTheKeysMoveIt()
        {
            RideSession.Style = RideStyle.WattLock;
            RideSession.WattLockTargetW = 180;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            Assert.That(ride, Is.Not.Null);
            float until = Time.realtimeSinceStartup + 20f;
            while (ride!.Engine!.Trainer.Mode != TrainerMode.WattLock && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Assert.That(ride.Engine.Mode, Is.EqualTo(RideMode.WattLock));
            Assert.That(ride.Engine.Trainer.Mode, Is.EqualTo(TrainerMode.WattLock));
            Assert.That(ride.Engine.Trainer.ErgTargetW, Is.EqualTo(180));
            Assert.That(ride.HoldsTargetPower, Is.True, "the gear tile gives way");
            ride.AdjustWattLock(+5);
            ride.AdjustWattLock(+5);
            ride.AdjustWattLock(-5);
            Assert.That(ride.Engine.Trainer.ErgTargetW, Is.EqualTo(185));
            Assert.That(RideSession.WattLockTargetW, Is.EqualTo(185), "kept for the next ride");
            yield return new WaitForSeconds(0.5f);
            Assert.That(GameObject.Find("WattLockTile"), Is.Not.Null, "the target tile is on screen");
            yield return Load(AppFlow.HomeScene);
        }

        [UnityTest]
        public IEnumerator LeavingARideShowsItsSummaryAndHistoryCanOpenAndDeleteIt()
        {
            RideSession.Style = RideStyle.FreeRide;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            DemoRideOverlay? overlay = Object.FindFirstObjectByType<DemoRideOverlay>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(overlay, Is.Not.Null);

            // Long enough to be kept (30 s of moving time), at 20x.
            Time.maximumDeltaTime = 1f;
            Time.timeScale = 20f;
            float until = Time.realtimeSinceStartup + 30f;
            while (ride!.Engine!.MovingTimeS < RideFiles.MinimumMovingTimeS + 20.0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Time.timeScale = 1f;
            overlay!.Exit();
            yield return null;
            Assert.That(ride.SavedPath, Is.Not.Null, "the ride was kept");
            Assert.That(RideSummaryView.Current, Is.Not.Null, "EXIT TO MENU ends on the summary");
            string stem = RideFiles.StemOf(ride.SavedPath!);
            Assert.That(RideFiles.History().Exists(e => e.Stem == stem), Is.True, "the index has the ride");

            RideSummaryView.Current!.Done();
            float home = Time.realtimeSinceStartup + 10f;
            while (Object.FindFirstObjectByType<HomeMenu>() == null && Time.realtimeSinceStartup < home)
            {
                yield return null;
            }

            yield return null;
            HomeMenu? menu = Object.FindFirstObjectByType<HomeMenu>();
            Assert.That(menu, Is.Not.Null, "LISTO goes home");
            menu!.Show("history");
            yield return null;
            int index = RideFiles.History().FindIndex(e => e.Stem == stem);
            Assert.That(index, Is.GreaterThanOrEqualTo(0));
            Assert.That(menu.OpenHistoryRide(index), Is.True);
            yield return null;
            Assert.That(RideSummaryView.Current, Is.Not.Null, "a History row opens the summary");

            // ELIMINAR, then the confirmation's button.
            RideSummaryView.Current!.ShowDeleteConfirm(true);
            yield return null;
            Button? confirm = GameObject.Find("DeleteConfirmPanel")?.transform.Find("ConfirmCard/Confirm")?.GetComponent<Button>();
            Assert.That(confirm, Is.Not.Null);
            confirm!.onClick.Invoke();
            yield return null;
            Assert.That(RideSummaryView.Current, Is.Null);
            Assert.That(System.IO.File.Exists(RideFiles.FitPath(stem)), Is.False, "the FIT file is gone");
            Assert.That(RideFiles.History().Exists(e => e.Stem == stem), Is.False, "and so is its History row");
        }

        [UnityTest]
        public IEnumerator AW1RouteRidesThroughTheWholeRoadNetwork()
        {
            Assert.That(AppRoutes.Catalog.TryGetDescriptor("w1_horta_loop", out ZSim.Core.Routes.Library.RouteDescriptor? horta), Is.True);
            RideSession.SelectedRoute = horta;
            RideSession.Style = RideStyle.FreeRide;
            DeviceManager.Instance.UseDemoBike();
            float started = Time.realtimeSinceStartup;
            yield return Load(AppFlow.DemoRideScene);
            float loadS = Time.realtimeSinceStartup - started;
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(ride!.Track!.Id, Is.EqualTo("w1_horta_loop"));

            // The world is the network, not the route: every road once (the town circuit and seven links), a plate at each fork.
            GameObject? roads = GameObject.Find("Roads");
            Assert.That(roads, Is.Not.Null);
            Assert.That(roads!.transform.Cast<Transform>().Count(t => t.name.StartsWith("w1_")), Is.EqualTo(8));
            Assert.That(roads.transform.Cast<Transform>().Count(t => t.name.StartsWith("Fork ")), Is.EqualTo(6));
            Assert.That(GameObject.Find("Marsh"), Is.Not.Null, "the rice fields and reeds are built although this route does not pass them");
            Assert.That(GameObject.Find("GeneratedCity"), Is.Not.Null);

            Time.maximumDeltaTime = 1f;
            Time.timeScale = 10f;
            float until = Time.realtimeSinceStartup + 30f;
            while (ride.Engine!.Player.PositionS < 300.0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Time.timeScale = 1f;
            Assert.That(ride.Engine.Player.PositionS, Is.GreaterThan(300.0), "the rider rides the W1 route");
            Debug.Log("W1 ride scene loaded in " + loadS.ToString("F1") + " s");
            yield return Load(AppFlow.HomeScene);
        }

        [UnityTest]
        public IEnumerator AFreeRideOnW1TurnsAtAForkWithoutRebuildingTheWorld()
        {
            // Vila Criterium: the first fork, 479 m from the line, leads onto the marsh road.
            Assert.That(AppRoutes.Catalog.TryGetDescriptor("w1_vila_criterium", out ZSim.Core.Routes.Library.RouteDescriptor? circuit), Is.True);
            RideSession.SelectedRoute = circuit;
            RideSession.Style = RideStyle.FreeRide;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            JunctionPrompt? prompt = Object.FindFirstObjectByType<JunctionPrompt>();
            RideBanners? banners = Object.FindFirstObjectByType<RideBanners>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(prompt, Is.Not.Null, "a free ride has the junction card");
            GameObject? roads = GameObject.Find("Roads");
            Assert.That(roads, Is.Not.Null);

            Time.maximumDeltaTime = 1f;
            Time.timeScale = 10f;
            float until = Time.realtimeSinceStartup + 60f;
            while (!prompt!.CardShown && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Assert.That(prompt.CardShown, Is.True, "the card shows before the fork");
            Assert.That(prompt.WayIds, Is.EquivalentTo(new[] { ZSim.Core.Routes.RouteJunction.ContinueId, "w1_link_marsh" }));
            prompt.Choose("w1_link_marsh");

            Vector3 last = RiderPosition(ride!);
            float worstExcess = 0f;
            bool toastSeen = false;
            while (ride.Track!.Id != "w1_link_marsh" && Time.realtimeSinceStartup < until)
            {
                yield return null;
                Vector3 now = RiderPosition(ride);
                float allowed = (float)ride.SpeedMps * Time.deltaTime + 1f;
                worstExcess = Mathf.Max(worstExcess, Vector3.Distance(now, last) - allowed);
                last = now;
            }

            for (int i = 0; i < 10; i++)
            {
                yield return null;
                Vector3 now = RiderPosition(ride);
                worstExcess = Mathf.Max(worstExcess, Vector3.Distance(now, last) - ((float)ride.SpeedMps * Time.deltaTime + 1f));
                last = now;
                toastSeen |= banners != null && banners.ToastShown;
            }

            Time.timeScale = 1f;
            Assert.That(ride.Track.Id, Is.EqualTo("w1_link_marsh"), "the ride follows the turn");
            Assert.That(ride.Engine!.CurrentRoute.Id, Is.EqualTo("w1_link_marsh"));
            Assert.That(worstExcess, Is.LessThan(0.01f), "the rider never jumps more than a metre beyond its speed, also at the turn");
            Assert.That(GameObject.Find("Roads"), Is.SameAs(roads), "the world is not rebuilt");
            Assert.That(prompt.CardShown, Is.False, "the card goes after the fork");
            Assert.That(toastSeen, Is.True, "a toast names the new road");
            yield return Load(AppFlow.HomeScene);
        }

        [UnityTest]
        public IEnumerator AW2RouteRidesThroughTheWholeRoadNetwork()
        {
            Assert.That(AppRoutes.Catalog.TryGetDescriptor("w2_alta_montana_loop", out ZSim.Core.Routes.Library.RouteDescriptor? loop), Is.True);
            RideSession.SelectedRoute = loop;
            RideSession.Style = RideStyle.FreeRide;
            DeviceManager.Instance.UseDemoBike();
            float started = Time.realtimeSinceStartup;
            yield return Load(AppFlow.DemoRideScene);
            float loadS = Time.realtimeSinceStartup - started;
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(ride!.Track!.Id, Is.EqualTo("w2_alta_montana_loop"));

            // The world is the network: five roads, a plate at each of the two forks, the river and lake, the village and the
            // dressing, whatever the route.
            GameObject? roads = GameObject.Find("Roads");
            Assert.That(roads, Is.Not.Null);
            Assert.That(roads!.transform.Cast<Transform>().Count(t => t.name.StartsWith("w2_")), Is.EqualTo(5));
            // Two forks of three roads, and two corners where two ribbons end (each with a plate).
            Assert.That(roads.transform.Cast<Transform>().Count(t => t.name.StartsWith("Fork ")), Is.EqualTo(4));
            Assert.That(GameObject.Find("Waters"), Is.Not.Null, "the river, its bridges and the lake");
            Assert.That(GameObject.Find("Soto"), Is.Not.Null, "the village");
            Assert.That(GameObject.Find("Asturias"), Is.Not.Null, "fields, plates, poles and the summit");
            Assert.That(GameObject.Find("Sea"), Is.Null, "no sea in W2");

            Time.maximumDeltaTime = 1f;
            Time.timeScale = 20f;
            float until = Time.realtimeSinceStartup + 30f;
            while (ride.Engine!.Player.PositionS < 600.0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Time.timeScale = 1f;
            Assert.That(ride.Engine.Player.PositionS, Is.GreaterThan(600.0), "the rider rides the W2 route");
            Debug.Log("W2 ride scene loaded in " + loadS.ToString("F1") + " s");
            yield return Load(AppFlow.HomeScene);
        }

        [UnityTest]
        public IEnumerator AFreeRideOnW2TurnsAtLaPonteWithoutRebuildingTheWorld()
        {
            // The River Loop: its fork at La Ponte, 2.8 km from Soto, leads up the west bank towards El Molín.
            Assert.That(AppRoutes.Catalog.TryGetDescriptor("w2_river_loop", out ZSim.Core.Routes.Library.RouteDescriptor? river), Is.True);
            RideSession.SelectedRoute = river;
            RideSession.Style = RideStyle.FreeRide;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            JunctionPrompt? prompt = Object.FindFirstObjectByType<JunctionPrompt>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(prompt, Is.Not.Null, "a free ride has the junction card");
            GameObject? roads = GameObject.Find("Roads");
            Assert.That(roads, Is.Not.Null);

            Time.maximumDeltaTime = 1f;
            Time.timeScale = 20f;
            float until = Time.realtimeSinceStartup + 90f;
            while (!prompt!.CardShown && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Assert.That(prompt.CardShown, Is.True, "the card shows before La Ponte");
            Assert.That(prompt.WayIds, Is.EquivalentTo(new[] { ZSim.Core.Routes.RouteJunction.ContinueId, "w2_link_rio_norte" }));
            prompt.Choose("w2_link_rio_norte");
            // The drawn rider (the branch starts at the corner, a few metres from the route's rounded turn; the rider glides
            // across instead of jumping).
            Vector3 last = ride!.DrawnRiderPosition;
            float worstExcess = 0f;
            while (ride.Track!.Id != "w2_link_rio_norte" && Time.realtimeSinceStartup < until)
            {
                yield return null;
                Vector3 now = ride.DrawnRiderPosition;
                worstExcess = Mathf.Max(worstExcess, Vector3.Distance(now, last) - ((float)ride.SpeedMps * Time.deltaTime + 1f));
                last = now;
            }

            for (int i = 0; i < 30; i++)
            {
                yield return null;
                Vector3 now = ride.DrawnRiderPosition;
                worstExcess = Mathf.Max(worstExcess, Vector3.Distance(now, last) - ((float)ride.SpeedMps * Time.deltaTime + 1f));
                last = now;
            }

            Time.timeScale = 1f;
            Assert.That(ride.Track.Id, Is.EqualTo("w2_link_rio_norte"), "the ride follows the turn");
            Assert.That(worstExcess, Is.LessThan(0.01f), "the rider never jumps more than a metre beyond its speed, also at the turn");
            Assert.That(GameObject.Find("Roads"), Is.SameAs(roads), "the world is not rebuilt");
            yield return Load(AppFlow.HomeScene);
        }

        [UnityTest]
        public IEnumerator ARouteRideOnW1FollowsItsRouteWithoutACard()
        {
            Assert.That(AppRoutes.Catalog.TryGetDescriptor("w1_vila_criterium", out ZSim.Core.Routes.Library.RouteDescriptor? circuit), Is.True);
            RideSession.SelectedRoute = circuit;
            RideSession.Style = RideStyle.Route;
            RideSession.Laps = 1;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(Object.FindFirstObjectByType<JunctionPrompt>(), Is.Null, "no card in a route ride");
            Time.maximumDeltaTime = 1f;
            Time.timeScale = 10f;
            float until = Time.realtimeSinceStartup + 60f;
            while (ride!.Engine!.Player.PositionS < 600.0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Time.timeScale = 1f;
            Assert.That(ride.Engine.Player.PositionS, Is.GreaterThan(600.0), "past the first fork");
            Assert.That(ride.Track!.Id, Is.EqualTo("w1_vila_criterium"), "the route ride stays on its route");
            yield return Load(AppFlow.HomeScene);
        }

        [UnityTest]
        public IEnumerator ADroppedZwoFileAppearsUnderImportedAndStarts()
        {
            string folder = System.IO.Path.Combine(Application.temporaryCachePath, "zsim-test-workouts-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(folder);
            AppWorkouts.FolderOverride = folder;
            try
            {
                yield return Load(AppFlow.HomeScene);
                HomeMenu? menu = Object.FindFirstObjectByType<HomeMenu>();
                Assert.That(menu, Is.Not.Null);
                menu!.Show("workouts");
                menu.ShowWorkoutShelf(ZSim.Core.Workouts.WorkoutCategory.Imported);
                yield return null;
                Assert.That(menu.ListedWorkouts, Is.Empty, "nothing imported yet");
                Assert.That(menu.SelectedWorkout, Is.Null);
                Assert.That(GameObject.Find("ImportedEmpty"), Is.Not.Null, "the empty shelf says where the files go");
                Assert.That(GameObject.Find("StartWorkout")!.GetComponent<Button>().interactable, Is.False);

                // Drop one good file and one broken file; the folder is read again when the panel opens.
                System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "My Intervals.zwo"),
                    "<workout_file><name>My Intervals</name><workout><Warmup Duration=\"120\" PowerLow=\"0.4\" PowerHigh=\"0.7\"/>"
                    + "<SteadyState Duration=\"240\" Power=\"0.9\"><textevent timeoffset=\"5\" message=\"Hold it steady\"/></SteadyState></workout></workout_file>");
                System.IO.File.WriteAllText(System.IO.Path.Combine(folder, "broken.zwo"), "<workout_file><name>x</name><workout><Swim Duration=\"60\"/></workout></workout_file>");
                menu.Show("home");
                menu.Show("workouts");
                yield return null;

                Assert.That(menu.ListedWorkouts.Select(w => w.Id), Is.EqualTo(new[] { "imported-my-intervals" }));
                Assert.That(menu.ListedFailures.Select(f => f.FileName), Is.EqualTo(new[] { "broken.zwo" }));
                Assert.That(menu.SelectedWorkout?.Name, Is.EqualTo("My Intervals"));
                Assert.That(GameObject.Find("ImportedEmpty"), Is.Null);
                Assert.That(GameObject.Find("ImportBar"), Is.Not.Null);
                Assert.That(GameObject.Find("Workout1")!.GetComponentInChildren<TMPro.TMP_Text>().text, Does.Contain("broken.zwo"));

                // The broken row shows its reason and keeps START off; back to the workout, then START.
                GameObject.Find("Workout1")!.GetComponent<Button>().onClick.Invoke();
                yield return null;
                Assert.That(menu.SelectedWorkout, Is.Null);
                Assert.That(GameObject.Find("WorkoutDescription")!.GetComponentInChildren<TMPro.TMP_Text>().text, Does.Contain("Swim"));
                Assert.That(GameObject.Find("StartWorkout")!.GetComponent<Button>().interactable, Is.False);
                GameObject.Find("Workout0")!.GetComponent<Button>().onClick.Invoke();
                yield return null;
                Button start = GameObject.Find("StartWorkout")!.GetComponent<Button>();
                Assert.That(start.interactable, Is.True);
                ZSim.Unity.Devices.DeviceManager.Instance.UseDemoBike(); // without a bike and the demo switch off, START opens Devices
                start.onClick.Invoke();

                float until = Time.realtimeSinceStartup + 20f;
                DemoRideController? ride = null;
                while (ride == null && Time.realtimeSinceStartup < until)
                {
                    yield return null;
                    ride = Object.FindFirstObjectByType<DemoRideController>();
                }

                Assert.That(ride, Is.Not.Null, "START loads the ride");
                yield return null;
                yield return null;
                Assert.That(ride!.ActiveWorkout?.Id, Is.EqualTo("imported-my-intervals"));
                Assert.That(ride.Engine!.Workout?.Workout.Id, Is.EqualTo("imported-my-intervals"), "the ride's engine runs the imported workout");
                yield return Load(AppFlow.HomeScene);
            }
            finally
            {
                AppWorkouts.FolderOverride = null;
                RideSession.SelectedWorkout = null;
                System.IO.Directory.Delete(folder, true);
            }
        }

        private static Vector3 RiderPosition(DemoRideController ride)
        {
            var path = ride.Track!;
            ZSim.Core.Routes.RoutePose pose = path.PoseAt(ride.DistanceM);
            return new Vector3((float)pose.X, (float)pose.Y, (float)pose.Z);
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
    }
}
