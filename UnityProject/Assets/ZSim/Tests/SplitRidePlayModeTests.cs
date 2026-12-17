#nullable enable
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSim.Core.Ride;
using ZSim.Core.Routes.Library;
using ZSim.Unity.App;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;
using ZSim.Unity.Split;

namespace ZSim.Unity.Tests
{
    /// <summary>The split-screen ride end to end on demo bikes: seats, engine guests, pane cameras, pane HUD.</summary>
    public class SplitRidePlayModeTests
    {
        [UnityTest]
        public IEnumerator AThreeRiderRideHasARiderACameraAndAPaneEach()
        {
            LocalRide.SeatDemoRiders(3);
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            Assert.That(ride, Is.Not.Null, "DemoRideController in the ride scene");
            Assert.That(ride!.IsSplit, Is.True);
            Assert.That(ride.SplitRiders, Has.Count.EqualTo(3));
            Assert.That(ride.Engine!.Guests, Has.Count.EqualTo(2));
            Assert.That(ride.Engine.Mode, Is.EqualTo(RideMode.FreeRide));

            yield return new WaitForSeconds(5f);

            PaneCamera[] panes = Object.FindObjectsByType<PaneCamera>(FindObjectsSortMode.None);
            Assert.That(panes, Has.Length.EqualTo(3), "one camera per rider");
            var rects = panes.Select(pane => pane.GetComponent<Camera>().rect).OrderBy(rect => -rect.y).ThenBy(rect => rect.x).ToList();
            Assert.That(rects[0], Is.EqualTo(new Rect(0f, 0.5f, 0.5f, 0.5f)));
            Assert.That(rects[1], Is.EqualTo(new Rect(0.5f, 0.5f, 0.5f, 0.5f)));
            Assert.That(rects[2], Is.EqualTo(new Rect(0f, 0f, 0.5f, 0.5f)));
            Assert.That(Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None), Has.Length.EqualTo(1), "one listener in the scene");
            Assert.That(Object.FindFirstObjectByType<SplitHud>(), Is.Not.Null);

            IReadOnlyList<SplitRider> riders = ride.SplitRiders;
            Assert.That(ride.State, Is.EqualTo(RideState.Riding));
            foreach (SplitRider rider in riders)
            {
                Assert.That(rider.State.DistanceM, Is.GreaterThan(2.0), rider.Seat.Name + " moves");
                Assert.That(rider.State.PowerW, Is.GreaterThan(50.0), rider.Seat.Name + " pedals");
            }

            Assert.That(riders.Select(rider => rider.Rank).OrderBy(rank => rank), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(riders.Select(rider => rider.Root).Distinct().Count(), Is.EqualTo(3), "an avatar each");
            Assert.That(Vector3.Distance(riders[0].Root.position, riders[1].Root.position), Is.GreaterThan(0.3f), "not on top of each other");

            // Leaving the ride empties the seats, so the next ride is an ordinary one, and nothing was saved.
            Assert.That(ride.Pause(), Is.True);
            yield return Load(AppFlow.HomeScene);
            Assert.That(LocalRide.Seats, Is.Empty);
            Assert.That(ride.SavedPath, Is.Null);
        }

        /// <summary>
        /// A split ride started from the lobby comes up behind the loading screen, its world builds in steps, and
        /// once it is built every rider is one of its viewers (they were seated before the world existed).
        /// </summary>
        [UnityTest]
        public IEnumerator ASplitRideBuildsItsWorldBehindTheLoadingScreen()
        {
            Assert.That(AppRoutes.Catalog.TryGetDescriptor(AppFlow.DefaultRouteId, out RouteDescriptor? horta), Is.True);
            yield return Load(AppFlow.HomeScene);
            RouteDescriptor? before = RideSession.SelectedRoute;
            RideSession.SelectedRoute = horta;
            LocalRide.SeatDemoRiders(2);
            LoadingScreen.Begin(horta);
            Assert.That(LoadingScreen.Current, Is.Not.Null, "the screen is up the moment START is pressed");

            float until = Time.realtimeSinceStartup + 120f;
            DemoRideController? ride = null;
            bool sawPending = false;
            while (Time.realtimeSinceStartup < until && (ride == null || !ride.WorldReady || LoadingScreen.Current != null))
            {
                yield return null;
                ride ??= Object.FindFirstObjectByType<DemoRideController>();
                sawPending |= ride != null && !ride.WorldReady;
            }

            Assert.That(ride, Is.Not.Null);
            Assert.That(ride!.IsSplit, Is.True);
            Assert.That(sawPending, Is.True, "the split world built in steps, frames apart");
            Assert.That(LoadingScreen.Current, Is.Null, "the screen closes when the world is built");
            Assert.That(ride.WorldViewerCount, Is.EqualTo(2), "both riders watch the world");
            PaneCamera[] panes = Object.FindObjectsByType<PaneCamera>(FindObjectsSortMode.None);
            Assert.That(panes, Has.Length.EqualTo(2));

            // The culling reaches the pane cameras (it used to run before they existed).
            ZSim.Core.Quality.QualityTier tier = QualityTierController.Applied ?? QualityTierController.EffectiveTier();
            foreach (PaneCamera pane in panes)
            {
                float[] distances = pane.GetComponent<Camera>().layerCullDistances;
                Assert.That(distances[RideCulling.SingleTreeLayer], Is.EqualTo(RideCulling.Trim(tier).TreeCullM), pane.name + " culls single trees");
                Assert.That(distances[RideCulling.SingleSmallLayer], Is.EqualTo(RideCulling.Trim(tier).NearCullM), pane.name + " culls small things");
            }

            Assert.That(ride.Pause(), Is.True);
            yield return Load(AppFlow.HomeScene);
            RideSession.SelectedRoute = before;
            Assert.That(LocalRide.Seats, Is.Empty);
        }

        /// <summary>
        /// In a 4-pane ride the pause card sits on its own canvas above the pane HUDs and the results card, behind a
        /// full-screen scrim that shows and hides with it, on the 85 % glass.
        /// </summary>
        [UnityTest]
        public IEnumerator ThePauseCardSitsAboveThePanesBehindAScrim()
        {
            LocalRide.SeatDemoRiders(4);
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            DemoRideOverlay? overlay = Object.FindFirstObjectByType<DemoRideOverlay>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(overlay, Is.Not.Null);
            Assert.That(overlay!.Scrim, Is.Not.Null, "the scene has the scrim (rebuild DemoRide)");
            yield return new WaitForSeconds(1f);
            Assert.That(overlay.Scrim!.activeSelf, Is.False, "no scrim while riding");

            overlay.TogglePause();
            yield return null;
            Assert.That(ride!.IsPaused, Is.True);
            GameObject scrim = overlay.Scrim;
            Assert.That(scrim.activeInHierarchy, Is.True, "the scrim shows with the card");
            var corners = new Vector3[4];
            ((RectTransform)scrim.transform).GetWorldCorners(corners);
            Assert.That(corners[0].x, Is.LessThanOrEqualTo(0.5f));
            Assert.That(corners[0].y, Is.LessThanOrEqualTo(0.5f));
            Assert.That(corners[2].x, Is.GreaterThanOrEqualTo(Screen.width - 0.5f));
            Assert.That(corners[2].y, Is.GreaterThanOrEqualTo(Screen.height - 0.5f), "the scrim covers the screen");
            Assert.That(scrim.GetComponent<UnityEngine.UI.Image>().color.a, Is.EqualTo(0.95f).Within(0.01f), "about a quarter of the brightness left as the eye sees it, in linear colour");

            Canvas layer = scrim.GetComponentInParent<Canvas>();
            Canvas? panes = GameObject.Find("SplitHud")?.GetComponent<Canvas>();
            Assert.That(panes, Is.Not.Null, "the pane HUDs");
            Assert.That(layer.sortingOrder, Is.GreaterThan(panes!.sortingOrder), "above the pane HUDs");
            Assert.That(layer.sortingOrder, Is.GreaterThan(40), "above the split results card");
            GameObject? card = GameObject.Find("PausePanel");
            Assert.That(card, Is.Not.Null);
            Assert.That(card!.GetComponentInParent<Canvas>(), Is.SameAs(layer), "the card is on the pause canvas");
            Assert.That(card.GetComponent<UnityEngine.UI.Image>().sprite.name, Is.EqualTo("GlassCard"), "the 85 % card (alpha 0.985 in linear colour)");

            overlay.Continue();
            yield return null;
            Assert.That(scrim.activeSelf, Is.False, "the scrim goes with the card");
            Assert.That(ride.Pause(), Is.True);
            yield return Load(AppFlow.HomeScene);
        }

        [UnityTest]
        public IEnumerator ABoostedDistanceRaceRunsToItsResults()
        {
            LocalRide.SeatDemoRiders(3);
            LocalRide.Race = RaceGoal.Distance(260.0);
            LocalRide.Boosts = true;

            // The third rider as on a bike without a boost button.
            LocalRide.Seats[2].AutoBoost = true;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            Assert.That(ride, Is.Not.Null, "DemoRideController in the ride scene");
            RideEngine engine = ride!.Engine!;
            Assert.That(engine.RaceGoal, Is.EqualTo(RaceGoal.Distance(260.0)));
            Assert.That(engine.BoostsEnabled, Is.True);
            Assert.That(engine.BoostGates, Is.Not.Empty);
            Assert.That(ride.BoostGateCount, Is.EqualTo(engine.BoostGates.Count), "a flagpole gate in the world for every gate of the engine");
            Assert.That(ride.SplitRiders.All(rider => rider.Aura != null), Is.True, "an aura per rider");
            Assert.That(ride.SplitRiders.All(rider => System.Math.Abs(rider.Seat.WeightKg - LocalRide.DefaultWeightKg) < 1e-9), Is.True);

            float before = Time.timeScale;
            Time.timeScale = 6f;
            try
            {
                yield return new WaitForSeconds(12f);
                Assert.That(ride.State, Is.EqualTo(RideState.Riding));
                Assert.That(ride.SplitRiders[1].ToFinishM, Is.InRange(1.0, 259.0), "the pane knows how far the line is");
                Assert.That(ride.HasRaisedFinishArch, Is.True, "the line is 260 m from the start: its arch stands");

                // A boost in a slot, used with the keyboard's request: it runs, and the rider shows it.
                Assert.That(engine.GrantBoost(1, BoostKind.Drs), Is.True);
                ride.RequestBoost(1);
                yield return new WaitForSeconds(0.6f);
                Assert.That(ride.SplitRiders[1].Boost.DrsLeftS, Is.GreaterThan(0.0));
                Assert.That(ride.SplitRiders[1].Boost.Held, Is.EqualTo(BoostKind.None));
                Assert.That(ride.SplitRiders[1].Aura!.Shown, Is.EqualTo(BoostKind.Drs));
                Assert.That(ride.SplitRiders[0].Aura!.Shown, Is.EqualTo(BoostKind.None));

                // The rider without a button: nothing asked for, the boost runs by itself.
                Assert.That(engine.GrantBoost(2, BoostKind.Lightweight), Is.True);
                yield return new WaitForSeconds(0.6f);
                Assert.That(ride.SplitRiders[2].Boost.Held, Is.EqualTo(BoostKind.None));
                Assert.That(ride.SplitRiders[2].Boost.LightweightLeftS, Is.GreaterThan(0.0));
                Assert.That(ride.SplitRiders[2].Aura!.Shown, Is.EqualTo(BoostKind.Lightweight));

                float waited = 0f;
                while (ride.State != RideState.Finished && waited < 240f)
                {
                    waited += Time.deltaTime;
                    yield return null;
                }
            }
            finally
            {
                Time.timeScale = before;
            }

            Assert.That(ride.State, Is.EqualTo(RideState.Finished), "everybody reached the line (or the cut-off came)");
            Assert.That(ride.SplitRiders.Count(rider => rider.HasFinished), Is.GreaterThanOrEqualTo(1));
            Assert.That(ride.SplitRiders.Select(rider => rider.Rank).OrderBy(rank => rank), Is.EqualTo(new[] { 1, 2, 3 }));
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.That(GameObject.Find("SplitResults"), Is.Not.Null, "the results card");
            Assert.That(ride.SavedPath, Is.Null, "nothing is recorded");
            yield return Load(AppFlow.HomeScene);
            Assert.That(LocalRide.Seats, Is.Empty);
            Assert.That(LocalRide.Boosts, Is.False);
            Assert.That(LocalRide.Race.Kind, Is.EqualTo(RaceGoalKind.None));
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
