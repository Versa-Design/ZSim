#nullable enable
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using ZSim.Core.Routes.Library;
using ZSim.Unity.App;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;

namespace ZSim.Unity.Tests
{
    /// <summary>Home's CHANGE, the route card's map and the ride behind the loading screen.</summary>
    public class MenuStageIPlayModeTests
    {
        [SetUp]
        public void Reset()
        {
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
            RideSession.Style = RideStyle.FreeRide;
        }

        [UnityTest]
        public IEnumerator HomesChangeOpensTheRideMenu()
        {
            yield return Load(AppFlow.HomeScene);
            Button? change = GameObject.Find("ChangeButton")?.GetComponent<Button>();
            Assert.That(change, Is.Not.Null);
            Assert.That(GameObject.Find("Demo"), Is.Null, "no Demo entry on Home (point 7)");
            change!.onClick.Invoke();
            yield return WaitForScene(AppFlow.RoutesScene, 15f);
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(AppFlow.RoutesScene), "CHANGE opens the Ride menu (point 1)");
        }

        [UnityTest]
        public IEnumerator TheRouteCardDrawsTheChosenRoutesMap()
        {
            Assert.That(AppRoutes.Catalog.TryGetDescriptor(AppFlow.DefaultRouteId, out RouteDescriptor? horta), Is.True);
            RideSession.SelectedRoute = horta;
            yield return Load(AppFlow.RoutesScene);
            RoutesScreen? routes = Object.FindFirstObjectByType<RoutesScreen>();
            Assert.That(routes, Is.Not.Null);
            yield return null;
            yield return null;
            Assert.That(routes!.DetailMapRouteVertices, Is.GreaterThan(0), "the card's map draws the route (point 10)");
        }

        [UnityTest]
        public IEnumerator ARideStartsBehindTheLoadingScreenAndRunsWhenItCloses()
        {
            Assert.That(AppRoutes.Catalog.TryGetDescriptor(AppFlow.DefaultRouteId, out RouteDescriptor? horta), Is.True);
            yield return Load(AppFlow.HomeScene);
            RideSession.SelectedRoute = horta;
            DeviceManager.Instance.UseDemoBike();
            AppFlow.StartRide();
            Assert.That(LoadingScreen.Current, Is.Not.Null, "the screen is up the moment RIDE is pressed (point 9)");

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
            Assert.That(sawPending, Is.True, "the world built in steps, frames apart");
            Assert.That(ride!.WorldReady, Is.True);
            Assert.That(LoadingScreen.Current, Is.Null, "the screen closes when the world is built");

            float elapsed = ride.ElapsedS;
            float wait = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < wait)
            {
                yield return null;
            }

            Assert.That(ride.ElapsedS, Is.GreaterThan(elapsed), "the ride runs once the screen is gone");
            yield return Load(AppFlow.HomeScene);
        }

        private static IEnumerator WaitForScene(string scene, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (SceneManager.GetActiveScene().name != scene && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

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
