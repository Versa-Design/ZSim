#nullable enable
using System;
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
using Object = UnityEngine.Object;

namespace ZSim.Unity.Tests
{
    /// <summary>The test tools: boosts on demand and jumps, behind ZSIM_TEST_TOOLS and the Settings switch.</summary>
    public class TestToolsPlayModeTests
    {
        private float timeScale;
        private float maximumDeltaTime;
        private int savedSwitch;

        [SetUp]
        public void Remember()
        {
            timeScale = Time.timeScale;
            maximumDeltaTime = Time.maximumDeltaTime;
            savedSwitch = PlayerPrefs.GetInt(TestTools.Key, 0);
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
            RideSession.Style = RideStyle.FreeRide;
        }

        [TearDown]
        public void Restore()
        {
            Time.timeScale = timeScale;
            Time.maximumDeltaTime = maximumDeltaTime;
            PlayerPrefs.SetInt(TestTools.Key, savedSwitch);
            RideSummaryView.Current?.Close();
        }

        [Test]
        public void TheToolsAreBuiltInAndOffUntilTurnedOn()
        {
            Assert.That(TestTools.Built, Is.True, "Assets/csc.rsp defines ZSIM_TEST_TOOLS");
            PlayerPrefs.DeleteKey(TestTools.Key);
            Assert.That(TestTools.On, Is.False, "off by default");
            TestTools.On = true;
            Assert.That(TestTools.On, Is.True);
        }

        [UnityTest]
        public IEnumerator WithTheSwitchOffARideHasNoTestCardAndNoBoosts()
        {
            TestTools.On = false;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(ride!.Engine!.BoostsEnabled, Is.False, "a free ride has no boosts of its own");
#if ZSIM_TEST_TOOLS
            Assert.That(Object.FindFirstObjectByType<TestToolsCard>(), Is.Null, "no TEST card");
#endif
        }

#if ZSIM_TEST_TOOLS
        [UnityTest]
        public IEnumerator AFreeRideWithTheToolsGivesABoostJumpsAndIsNeverSaved()
        {
            TestTools.On = true;
            int historyBefore = RideFiles.History().Count;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            DemoRideOverlay? overlay = Object.FindFirstObjectByType<DemoRideOverlay>();
            TestToolsCard? card = Object.FindFirstObjectByType<TestToolsCard>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(overlay, Is.Not.Null);
            Assert.That(card, Is.Not.Null, "the TEST card is under the pause menu");
            RideEngine engine = ride!.Engine!;
            Assert.That(engine.BoostsEnabled, Is.True, "the switch turns boosts on in a free ride");

            Time.maximumDeltaTime = 1f;
            Time.timeScale = 20f;
            float until = Time.realtimeSinceStartup + 20f;
            while ((engine.State != RideState.Riding || engine.MovingTimeS < 5.0) && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Time.timeScale = 1f;
            Assert.That(engine.State, Is.EqualTo(RideState.Riding));
            Assert.That(engine.IsTestRide, Is.False, "an ordinary ride until a tool is used");

            overlay!.TogglePause();
            yield return null;
            yield return null;
            Assert.That(card!.Card!.gameObject.activeInHierarchy, Is.True, "the card shows with the pause menu");
            Assert.That(card.MarkedS, Is.EqualTo(engine.Player.PositionS).Within(TestToolsCard.StepM), "the marker starts on the rider");

            Assert.That(ride.GiveBoost(BoostKind.Turbo), Is.True);
            Assert.That(engine.HumanBoost(0).Held, Is.EqualTo(BoostKind.Turbo));
            Assert.That(engine.IsTestRide, Is.True, "a given boost makes it a test ride");

            RouteTrack track = engine.CurrentRoute;
            double before = engine.Player.PositionS;
            double total = engine.Player.DistanceM;
            // Well short of the lap line: the demo route is a 2 km loop, and the rider rides on after the jump.
            double target = Math.Min(before + 1000.0, track.LastS - 600.0);
            Assert.That(target - before, Is.GreaterThan(500.0), "room to jump on the demo route");
            Assert.That(ride.JumpTo(target), Is.True);
            Assert.That(engine.Player.PositionS, Is.EqualTo(target).Within(0.01));
            Assert.That(ride.DistanceM, Is.EqualTo(target).Within(0.01), "the rider is placed at once, still paused");
            Assert.That(engine.Player.DistanceM, Is.EqualTo(total).Within(0.01), "a jump adds no distance");

            overlay.Continue();
            Time.timeScale = 10f;
            float riding = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < riding)
            {
                yield return null;
            }

            Time.timeScale = 1f;
            Assert.That(engine.Player.PositionS, Is.GreaterThan(target), "rides on from the new point");

            overlay.Exit();
            yield return null;
            Assert.That(ride.SavedPath, Is.Null, "a test ride is never saved");
            Assert.That(RideFiles.History().Count, Is.EqualTo(historyBefore), "nor added to the history");
            Assert.That(RideSummaryView.Current, Is.Not.Null, "it still ends on its summary");
            Assert.That(RideSummaryView.Current!.transform.Find("SummaryPanel/SummaryCard/Test"), Is.Not.Null, "with the TEST chip");
        }
#endif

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
