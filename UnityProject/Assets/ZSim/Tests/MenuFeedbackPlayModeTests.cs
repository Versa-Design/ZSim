#nullable enable
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using ZSim.Core.Ride;
using ZSim.Unity.App;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;

namespace ZSim.Unity.Tests
{
    /// <summary>Menu behaviour that tablet testing asked for.</summary>
    public class MenuFeedbackPlayModeTests
    {
        [SetUp]
        public void Reset()
        {
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
            RideSession.Style = RideStyle.FreeRide;
        }

        /// <summary>
        /// Point H: after rides started and left again, PAUSE is still the first thing under a tap at its centre, and a tap
        /// pauses the ride in any state before the finish, the first seconds before the rider has pedalled included.
        /// </summary>
        [UnityTest]
        public IEnumerator ThePauseButtonAnswersEveryTimeAfterRidesComeAndGo()
        {
            bool sawBeforeStart = false;
            for (int cycle = 0; cycle < 5; cycle++)
            {
                yield return Load(AppFlow.HomeScene);
                DeviceManager.Instance.UseDemoBike();
                yield return Load(AppFlow.DemoRideScene);
                DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
                DemoRideOverlay? overlay = Object.FindFirstObjectByType<DemoRideOverlay>();
                Assert.That(ride, Is.Not.Null);
                Assert.That(overlay, Is.Not.Null);
                float until = Time.realtimeSinceStartup + 60f;
                while (!ride!.WorldReady && Time.realtimeSinceStartup < until)
                {
                    yield return null;
                }

                GameObject? pause = GameObject.Find("PauseButton");
                Assert.That(pause, Is.Not.Null);
                RideState before = ride.State;
                sawBeforeStart |= before == RideState.WaitingForRider || before == RideState.Countdown;
                GameObject? handler = TapTarget((RectTransform)pause!.transform, out List<RaycastResult> hits);
                Assert.That(handler, Is.SameAs(pause), "cycle " + cycle + ": a tap on PAUSE reaches it (top hit " + (hits.Count > 0 ? hits[0].gameObject.name : "none") + ")");
                Tap((RectTransform)pause.transform);
                yield return null;
                Assert.That(ride.IsPaused, Is.True, "cycle " + cycle + ": PAUSE paused the ride from " + before);
                overlay!.Continue();
                yield return null;
                Assert.That(ride.IsPaused, Is.False, "cycle " + cycle + ": CONTINUE");

                // A few seconds of riding, then the same tap again.
                float ride2 = Time.realtimeSinceStartup + 3f;
                while (Time.realtimeSinceStartup < ride2)
                {
                    yield return null;
                }

                Tap((RectTransform)pause.transform);
                yield return null;
                Assert.That(ride.IsPaused, Is.True, "cycle " + cycle + ": PAUSE while riding (" + ride.State + ")");
            }

            Assert.That(sawBeforeStart, Is.True, "at least one tap came before the ride had started");
            yield return Load(AppFlow.HomeScene);
        }

        /// <summary>Point K: the boxes top right share a height and even gaps (10 px apart; 48 px tall), and the two chips open Devices.</summary>
        [UnityTest]
        public IEnumerator HomesTopRightBoxesAreEvenAndTheChipsOpenDevices()
        {
            yield return Load(AppFlow.HomeScene);
            var rider = (RectTransform)GameObject.Find("RiderCard")!.transform;
            var heart = (RectTransform)GameObject.Find("HeartRateChip")!.transform;
            var bike = (RectTransform)GameObject.Find("BikeChip")!.transform;
            Rect r = Bounds(rider);
            Rect h = Bounds(heart);
            Rect b = Bounds(bike);
            float scale = rider.lossyScale.x;
            Assert.That(h.height, Is.EqualTo(r.height).Within(0.5f));
            Assert.That(b.height, Is.EqualTo(r.height).Within(0.5f));
            Assert.That(r.height / scale, Is.EqualTo(48f).Within(0.5f), "the rider box is as tall as its neighbours (48 px)");
            Assert.That((r.xMin - h.xMax) / scale, Is.EqualTo(10f).Within(0.5f));
            Assert.That((h.xMin - b.xMax) / scale, Is.EqualTo(10f).Within(0.5f));
            GameObject? gear = GameObject.Find("Settings");
            Assert.That(gear, Is.Not.Null, "the gear opens Settings");
            Rect g = Bounds((RectTransform)gear!.transform);
            Assert.That(g.height, Is.EqualTo(r.height).Within(0.5f));
            Assert.That((g.xMin - r.xMax) / scale, Is.EqualTo(10f).Within(0.5f), "the gear sits right of the rider box");
            Assert.That(heart.GetComponent<Button>(), Is.Not.Null);
            Assert.That(bike.GetComponent<Button>(), Is.Not.Null);

            GameObject? exit = GameObject.Find("Exit");
            if (exit != null)
            {
                Rect e = Bounds((RectTransform)exit.transform);
                Assert.That(e.height, Is.EqualTo(r.height).Within(0.5f));
                Assert.That((e.xMin - g.xMax) / scale, Is.EqualTo(10f).Within(0.5f), "EXIT is the last box, right of the gear");
            }

            bike.GetComponent<Button>().onClick.Invoke();
            yield return WaitForScene(AppFlow.DevicesScene, 15f);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(AppFlow.DevicesScene));
        }

        /// <summary>Point I: with the switch off (the default) Devices lists no demo bike, and RIDE without a bike opens Devices.</summary>
        [UnityTest]
        public IEnumerator WithTheDemoSwitchOffThereIsNoDemoBike()
        {
            int saved = PlayerPrefs.GetInt(TestTools.DemoBikeKey, 0);
            TestTools.DemoBike = false;
            try
            {
                DeviceManager.Instance.ForgetDemoBike();
                yield return Load(AppFlow.DevicesScene);
                Assert.That(GameObject.Find("DemoRow"), Is.Null, "no demo bike row");
                yield return Load(AppFlow.HomeScene);
                Assert.That(GameObject.Find("BikeChip")!.GetComponentInChildren<TMP_Text>().text, Is.EqualTo(Loc.T("home.chip.bike.none")));
                AppFlow.StartRide();
                yield return WaitForScene(AppFlow.DevicesScene, 15f);
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(AppFlow.DevicesScene), "RIDE without a Zycle device opens Devices");
                Assert.That(LoadingScreen.Current, Is.Null);
            }
            finally
            {
                PlayerPrefs.SetInt(TestTools.DemoBikeKey, saved);
            }
        }

        /// <summary>Point J: the Garage's back arrow sits where Routes and Devices have theirs and goes Home.</summary>
        [UnityTest]
        public IEnumerator TheGarageHasABackArrowThatGoesHome()
        {
            yield return Load(AppFlow.DevicesScene);
            Rect devicesBack = Bounds((RectTransform)GameObject.Find("Back")!.transform);
            yield return Load(AppFlow.GarageScene);
            GameObject? back = GameObject.Find("Back");
            Assert.That(back, Is.Not.Null);
            Rect garageBack = Bounds((RectTransform)back!.transform);
            Assert.That(garageBack.center.x, Is.EqualTo(devicesBack.center.x).Within(1f));
            Assert.That(garageBack.center.y, Is.EqualTo(devicesBack.center.y).Within(1f));
            back.GetComponent<Button>().onClick.Invoke();
            yield return WaitForScene(AppFlow.HomeScene, 15f);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(AppFlow.HomeScene));
        }

        /// <summary>Point G: the loading screen shows one of the tips, and its mark stands still.</summary>
        [UnityTest]
        public IEnumerator TheLoadingScreenShowsATipAndAStillMark()
        {
            for (int i = 0; i < LoadingScreen.TipCount; i++)
            {
                string key = LoadingScreen.TipKey(i);
                Assert.That(Loc.T(key), Is.Not.EqualTo(key), key + " is in the tables");
            }

            yield return Load(AppFlow.HomeScene);
            DeviceManager.Instance.UseDemoBike();
            AppFlow.StartRide();
            Assert.That(LoadingScreen.Current, Is.Not.Null);
            Transform screen = LoadingScreen.Current!.transform;
            string tip = screen.Find("Tip")!.GetComponent<TMP_Text>().text;
            Assert.That(tip, Is.Not.Empty);
            Transform? mark = screen.Find("Mark");
            Quaternion first = mark != null ? mark.localRotation : Quaternion.identity;
            yield return null;
            yield return null;
            yield return null;
            if (LoadingScreen.Current != null && mark != null)
            {
                Assert.That(Quaternion.Angle(first, mark.localRotation), Is.LessThan(0.01f), "the mark does not turn");
            }

            float until = Time.realtimeSinceStartup + 120f;
            while (LoadingScreen.Current != null && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            yield return Load(AppFlow.HomeScene);
        }

        private static Vector2 Centre(RectTransform rect)
        {
            return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        }

        /// <summary>The object a pointer click at the centre of <paramref name="rect"/> would reach.</summary>
        private static GameObject? TapTarget(RectTransform rect, out List<RaycastResult> hits)
        {
            var data = new PointerEventData(EventSystem.current) { position = Centre(rect) };
            hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, hits);
            return hits.Count > 0 ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) : null;
        }

        /// <summary>A click at the centre of <paramref name="rect"/> through the event system's raycast, as a finger's tap.</summary>
        private static void Tap(RectTransform rect)
        {
            GameObject? target = TapTarget(rect, out _);
            Assert.That(target, Is.Not.Null, "something answers a tap there");
            var data = new PointerEventData(EventSystem.current) { position = Centre(rect), button = PointerEventData.InputButton.Left };
            ExecuteEvents.Execute(target!, data, ExecuteEvents.pointerClickHandler);
        }

        private static Rect Bounds(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }

        private static IEnumerator WaitForScene(string scene, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (SceneManager.GetActiveScene().name != scene && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            yield return null;
            yield return null;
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
