#nullable enable
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Unity.App;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;
using ZSim.Unity.Split;

namespace ZSim.Unity.Tests
{
    /// <summary>The minimap, heading-up: where it shows, the map turning over a lap, W1.</summary>
    public class MinimapPlayModeTests
    {
        private float timeScale;
        private float maximumDeltaTime;
        private bool mapShown;

        [SetUp]
        public void Remember()
        {
            timeScale = Time.timeScale;
            maximumDeltaTime = Time.maximumDeltaTime;
            mapShown = HudPresets.MapShown;
            HudPresets.MapShown = true;
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
        }

        [TearDown]
        public void Restore()
        {
            Time.timeScale = timeScale;
            Time.maximumDeltaTime = maximumDeltaTime;
            HudPresets.MapShown = mapShown;
            RideSession.Style = RideStyle.FreeRide;
            RideSession.Laps = 1;
            RideSession.SelectedRoute = null;
            LocalRide.Clear();
        }

        /// <summary>Shown in Standard and Data-rich under the left column, hidden in Minimal and when the setting is off.</summary>
        [UnityTest]
        public IEnumerator TheMapShowsWhereThePresetAndTheSettingSay()
        {
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoHud? hud = Object.FindFirstObjectByType<DemoHud>();
            MinimapPanel? map = Object.FindFirstObjectByType<MinimapPanel>();
            Assert.That(hud, Is.Not.Null);
            Assert.That(map, Is.Not.Null, "a ride has the minimap");
            HudPreset preset = hud!.Preset;

            hud.ApplyPreset(HudPreset.Standard);
            yield return null;
            map!.RefreshNow();
            Assert.That(map.Shown, Is.True, "Standard shows the map");
            Assert.That(map.Framing, Is.EqualTo(MinimapFraming.Ahead), "heading-up, also on the 2 km demo loop");
            Assert.That(map.PanelRect.width, Is.EqualTo(MinimapPanel.Width).Within(0.5f));
            Assert.That(MinimapPanel.Width, Is.EqualTo(260f), "about 260 x 200");
            Rect standard = map.PanelRect;
            RectTransform card = (RectTransform)GameObject.Find("PowerCard").transform;
            Assert.That(standard.y, Is.EqualTo(-card.anchoredPosition.y + card.sizeDelta.y + MinimapPanel.Gap).Within(0.5f), "under the Power card");
            Assert.That(standard.height, Is.EqualTo(MinimapPanel.FullHeight).Within(0.5f));

            hud.ApplyPreset(HudPreset.DataRich);
            yield return null;
            map.RefreshNow();
            Assert.That(map.Shown, Is.True, "Data-rich shows the map");
            Assert.That(map.PanelRect.y, Is.GreaterThan(standard.y + 200f), "under the route profile");

            hud.ApplyPreset(HudPreset.Minimal);
            yield return null;
            map.RefreshNow();
            Assert.That(map.Shown, Is.False, "Minimal hides the map");

            hud.ApplyPreset(HudPreset.Standard);
            HudPresets.MapShown = false;
            yield return null;
            map.RefreshNow();
            Assert.That(map.Shown, Is.False, "the setting hides the map");
            HudPresets.MapShown = true;
            yield return null;
            map.RefreshNow();
            Assert.That(map.Shown, Is.True, "and shows it again");

            hud.ApplyPreset(preset);
            yield return Load(AppFlow.HomeScene);
        }

        /// <summary>Over a lap of the demo loop at 20x the rider stays at the anchor, on its projected place, and the map turns full circle.</summary>
        [UnityTest]
        public IEnumerator TheRidersMarkerFollowsTheRouteOverALap()
        {
            RideSession.Style = RideStyle.Route;
            RideSession.Laps = 1;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            DemoHud? hud = Object.FindFirstObjectByType<DemoHud>();
            MinimapPanel? map = Object.FindFirstObjectByType<MinimapPanel>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(map, Is.Not.Null);
            HudPreset preset = hud!.Preset;
            hud.ApplyPreset(HudPreset.Standard);
            yield return null;

            Time.maximumDeltaTime = 1f;
            Time.timeScale = 20f;
            float until = Time.realtimeSinceStartup + 90f;
            float worst = 0f;
            float drift = 0f;
            float turned = 0f;
            float? lastTurn = null;
            int frames = 0;
            while (ride!.State != RideState.Finished && Time.realtimeSinceStartup < until)
            {
                yield return null;
                if (!map!.Shown || ride.State != RideState.Riding)
                {
                    continue;
                }

                // The map moves its marker in LateUpdate: compare after this frame's refresh.
                map.RefreshNow();
                Vector2 marker = map.RiderMarker;
                worst = Mathf.Max(worst, Vector2.Distance(marker, map.ExpectedRiderMarker()));
                drift = Mathf.Max(drift, Vector2.Distance(marker, map.RiderAnchor));
                if (lastTurn.HasValue)
                {
                    turned += Mathf.DeltaAngle(lastTurn.Value, map.MapRotationDeg);
                }

                lastTurn = map.MapRotationDeg;
                frames++;
            }

            Time.timeScale = 1f;
            Assert.That(frames, Is.GreaterThan(30), "the lap was watched");
            Assert.That(worst, Is.LessThanOrEqualTo(2f), "the marker sits on the rider's place");
            Assert.That(drift, Is.LessThan(1f), "the rider is held at the anchor");
            Vector2 size = map!.ViewportSize;
            Assert.That(map.RiderAnchor.x, Is.EqualTo(size.x * 0.5f).Within(0.5f), "in the middle across");
            Assert.That(map.RiderAnchor.y, Is.EqualTo(size.y / 6f).Within(0.5f), "100 m of 600 from the bottom");
            Assert.That(Mathf.Abs(turned), Is.GreaterThan(300f), "the map turned round with the loop");

            if (ride.SavedPath != null)
            {
                RideFiles.Delete(RideFiles.StemOf(ride.SavedPath));
            }

            hud.ApplyPreset(preset);
            yield return Load(AppFlow.HomeScene);
        }

        /// <summary>On W1 the map holds the rider at the anchor, with the network's other roads.</summary>
        [UnityTest]
        public IEnumerator OnW1TheMapHoldsTheRiderAndShowsTheOtherRoads()
        {
            Assert.That(AppRoutes.Catalog.TryGetDescriptor("w1_vila_criterium", out ZSim.Core.Routes.Library.RouteDescriptor? circuit), Is.True);
            RideSession.SelectedRoute = circuit;
            RideSession.Style = RideStyle.FreeRide;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            DemoHud? hud = Object.FindFirstObjectByType<DemoHud>();
            MinimapPanel? map = Object.FindFirstObjectByType<MinimapPanel>();
            Assert.That(map, Is.Not.Null);
            HudPreset preset = hud!.Preset;
            hud.ApplyPreset(HudPreset.Standard);
            yield return null;
            map!.RefreshNow();
            Assert.That(map.Framing, Is.EqualTo(MinimapFraming.Ahead), "heading-up on a network");
            Assert.That(map.RoadVertices, Is.GreaterThan(100), "the network's roads are drawn");
            Assert.That(map.RoadVertices, Is.LessThan(MinimapLines.MaxVertices), "in one mesh");

            Time.maximumDeltaTime = 1f;
            Time.timeScale = 10f;
            float until = Time.realtimeSinceStartup + 6f;
            double start = ride!.TotalDistanceM;
            float worst = 0f;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                map.RefreshNow();
                worst = Mathf.Max(worst, Vector2.Distance(map.RiderMarker, map.RiderAnchor));
            }

            Time.timeScale = 1f;
            Assert.That(ride.TotalDistanceM - start, Is.GreaterThan(100.0), "the rider moved on");
            Assert.That(worst, Is.LessThan(1f), "the rider stays at the anchor");
            hud.ApplyPreset(preset);
            yield return Load(AppFlow.HomeScene);
        }

        /// <summary>Split screen has no minimap.</summary>
        [UnityTest]
        public IEnumerator SplitScreenHasNoMap()
        {
            LocalRide.SeatDemoRiders(2);
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(ride!.IsSplit, Is.True);
            yield return null;
            Assert.That(Object.FindFirstObjectByType<MinimapPanel>(), Is.Null);
            LocalRide.Clear();
            yield return Load(AppFlow.HomeScene);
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
