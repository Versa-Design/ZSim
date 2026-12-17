#nullable enable
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSim.Core.Protocol.Zycle;
using ZSim.Unity.App;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;

namespace ZSim.Unity.Tests
{
    /// <summary>Home's background video, and the menus driven from the bike's buttons.</summary>
    public class MenuInputPlayModeTests
    {
        private static byte sequence;

        [UnityTest]
        public IEnumerator HomesVideoPlaysAndIsReleasedOnLeaving()
        {
            yield return Load(AppFlow.HomeScene);
            HomeVideo? video = Object.FindFirstObjectByType<HomeVideo>();
            Assert.That(video, Is.Not.Null, "the Video layer in the Home scene");
            float until = Time.realtimeSinceStartup + 8f;
            while (!video!.IsPlaying && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Assert.That(video.IsPlaying, Is.True, "the menu loop plays behind Home");
            Assert.That(HomeVideo.LiveTextures, Is.EqualTo(1));
            yield return Load(AppFlow.DevicesScene);
            Assert.That(HomeVideo.LiveTextures, Is.EqualTo(0), "its RenderTexture is released when Home goes");
        }

        /// <summary>Home's footer reads the app's version, and nothing else.</summary>
        [UnityTest]
        public IEnumerator HomesFooterReadsTheVersion()
        {
            yield return Load(AppFlow.HomeScene);
            GameObject? footer = GameObject.Find("Footer");
            Assert.That(footer, Is.Not.Null);
            Assert.That(footer!.GetComponent<TMPro.TMP_Text>().text, Is.EqualTo("ZSim V" + HomeMenu.ShortVersion(Application.version)));
            Assert.That(HomeMenu.ShortVersion("0.3.0"), Is.EqualTo("0.3"));
            Assert.That(HomeMenu.ShortVersion("0.3.1"), Is.EqualTo("0.3.1"));
        }

        [UnityTest]
        public IEnumerator HomesHeroCardShowsTheChosenRoute()
        {
            ZSim.Core.Routes.Library.RouteDescriptor? before = RideSession.SelectedRoute;
            try
            {
                // No route chosen: the Coast Loop fixture, drawn.
                RideSession.SelectedRoute = null;
                yield return Load(AppFlow.HomeScene);
                yield return null;
                HomeMenu? menu = Object.FindFirstObjectByType<HomeMenu>();
                Assert.That(menu, Is.Not.Null);
                Assert.That(Hero("RouteName"), Is.EqualTo(Loc.T("home.hero.route")));
                Assert.That(menu!.PreviewRouteVertices, Is.GreaterThan(20), "the fixture's map");

                // A W2 route: its name, its world, its map.
                Assert.That(AppRoutes.Catalog.TryGetDescriptor("w2_hard_side", out ZSim.Core.Routes.Library.RouteDescriptor? hard), Is.True);
                RideSession.SelectedRoute = hard;
                yield return Load(AppFlow.HomeScene);
                yield return null;
                menu = Object.FindFirstObjectByType<HomeMenu>();
                string name = Loc.Text(hard!.Name);
                Assert.That(Hero("RouteName"), Is.EqualTo(name), "the title is the chosen route");
                Assert.That(Hero("RouteMeta"), Does.StartWith(AppRoutes.Label(hard.Category)), "world · distance · climb");
                Assert.That(Hero("RouteMeta"), Does.Not.Contain(name), "without the name again");
                Assert.That(Hero("PictureCaption"), Does.Contain(AppRoutes.Label(hard.Category)), "the caption names the world");
                Assert.That(GameObject.Find("Greeting")!.GetComponent<TMPro.TMP_Text>().text, Does.Contain(name), "and so does the greeting");
                Assert.That(menu!.PreviewRouteVertices, Is.GreaterThan(20), "the route's map");
                Assert.That(GameObject.Find("HeroPanel")!.transform.Find("PictureMap/Roads").GetComponent<MinimapLines>().VertexCount, Is.GreaterThan(menu.PreviewRouteVertices), "with the rest of W2's roads");
            }
            finally
            {
                RideSession.SelectedRoute = before;
            }
        }

        private static string Hero(string name)
        {
            GameObject? hero = GameObject.Find("HeroPanel");
            Assert.That(hero, Is.Not.Null);
            Transform? child = hero!.transform.Find(name);
            Assert.That(child, Is.Not.Null, name);
            return child!.GetComponent<TMPro.TMP_Text>().text;
        }

        [UnityTest]
        public IEnumerator TheBikesButtonsWalkHomeToRoutesAndBack()
        {
            yield return Load(AppFlow.HomeScene);
            int before = BikeMenuInput.KeysPressed;

            // The batch test runner has no window or Game View focus, and the Input System drops keyboard input without it.
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode routing = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            try
            {
                // The splash clears the selection while it shows; a press skips it and Home then selects Ride.
                int skips = 0;
                if (SplashOverlay.IsShowing)
                {
                    yield return Press(ZycleButtonFunction.Down);
                    skips = 1;
                    float until = Time.realtimeSinceStartup + 6f;
                    while (SplashOverlay.IsShowing && Time.realtimeSinceStartup < until)
                    {
                        yield return null;
                    }

                    Assert.That(SplashOverlay.IsShowing, Is.False, "a bike button skips the splash");
                }

                // Down then Up: back on Ride, the entry Home selects first. A virtual press does nothing.
                yield return Press(ZycleButtonFunction.Down);
                yield return Press(ZycleButtonFunction.Up);
                yield return Press(ZycleButtonFunction.Select, ZycleButtonSource.Virtual);
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(AppFlow.HomeScene), "a Virtual Button Press is not the rider's");
                yield return Press(ZycleButtonFunction.Select);
                yield return WaitForScene(AppFlow.RoutesScene);
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(AppFlow.RoutesScene), "Select on Ride opens Routes");
                yield return Press(ZycleButtonFunction.Back);
                yield return WaitForScene(AppFlow.HomeScene);
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(AppFlow.HomeScene), "Back returns Home");
                Assert.That(BikeMenuInput.KeysPressed - before, Is.EqualTo(4 + skips), "every real press became a key");
            }
            finally
            {
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = routing;
            }
        }

        private static IEnumerator Press(byte function, ZycleButtonSource source = ZycleButtonSource.Button)
        {
            BikeMenuInput.Enqueue(new ZycleButtonEvent(++sequence, 5, ZycleButtonPress.Short, function, source));
            for (int i = 0; i < 4; i++)
            {
                yield return null;
            }
        }

        private static IEnumerator WaitForScene(string scene)
        {
            float until = Time.realtimeSinceStartup + 10f;
            while (SceneManager.GetActiveScene().name != scene && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            for (int i = 0; i < 3; i++)
            {
                yield return null;
            }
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
