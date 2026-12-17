#nullable enable
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSim.Core.Demo;
using ZSim.Core.Garage;
using ZSim.Core.Physics;
using ZSim.Core.Profiles;
using ZSim.Core.Ride;
using ZSim.Unity.App;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;

namespace ZSim.Unity.Tests
{
    /// <summary>
    /// The player rides the garage's active preset, on the demo bike with the clock sped up. The garage
    /// is changed in memory only and read back from its file after each test.
    /// </summary>
    public class GaragePlayModeTests
    {
        private float timeScale;
        private float maximumDeltaTime;

        [SetUp]
        public void Remember()
        {
            timeScale = Time.timeScale;
            maximumDeltaTime = Time.maximumDeltaTime;
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
            RideSession.Style = RideStyle.FreeRide;
            RideSession.DemoRide = false;
            Garages.Reload();
        }

        [TearDown]
        public void Restore()
        {
            Time.timeScale = timeScale;
            Time.maximumDeltaTime = maximumDeltaTime;
            DemoRideController.ScriptedRaceField = 0;
            RideSession.Style = RideStyle.FreeRide;
            RideSession.Laps = 1;
            RideSession.AgainstBest = true;
            Garages.Reload();
        }

        /// <summary>
        /// The aero preset (aero frame, 50 mm wheels, aero helmet, slick 25) against the reference bike: a time trial of the
        /// demo loop each, and the same two rides in core's headless ride at the demo bike's power. The speed gain matches
        /// within 1 %.
        /// </summary>
        [UnityTest]
        public IEnumerator AnAeroPresetRidesFasterByWhatCorePredicts()
        {
            RideSession.AgainstBest = false;
            Garages.Active.ActiveIndex = 0;
            double[] unity = new double[2];
            double[] predicted = new double[2];
            RiderSetup[] setups = new RiderSetup[2];
            for (int run = 0; run < 2; run++)
            {
                Garages.Active.ActiveIndex = run == 0 ? 0 : 1;
                RideSession.Style = RideStyle.TimeTrial;
                RideSession.Laps = 1;
                DeviceManager.Instance.UseDemoBike();
                yield return Load(AppFlow.DemoRideScene);
                DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
                Assert.That(ride, Is.Not.Null);
                RideEngine engine = ride!.Engine!;
                Assert.That(engine.Mode, Is.EqualTo(RideMode.TimeTrial));
                setups[run] = engine.Setup.Rider;
                RiderSetup expected = GarageSetup.ToRiderSetup(Garages.Active.Active, Riders.Active, Garages.Catalog);
                Assert.That(engine.Setup.Rider.Position, Is.EqualTo(expected.Position), "the ride takes the active preset");
                Assert.That(engine.Setup.Rider.Wheels, Is.EqualTo(expected.Wheels));
                Assert.That(engine.Setup.Rider.AeroHelmet, Is.EqualTo(expected.AeroHelmet));
                Assert.That(engine.Setup.Rider.TotalMassKg, Is.EqualTo(expected.TotalMassKg).Within(1e-9));

                Time.maximumDeltaTime = 1f;
                Time.timeScale = 20f;
                float until = Time.realtimeSinceStartup + 120f;
                while (ride.State != RideState.Finished && Time.realtimeSinceStartup < until)
                {
                    yield return null;
                }

                Time.timeScale = 1f;
                yield return null;
                Assert.That(ride.State, Is.EqualTo(RideState.Finished), "the time trial reached its finish");
                Assert.That(engine.RouteTimeS.HasValue, Is.True);
                unity[run] = engine.RouteTimeS!.Value;
                predicted[run] = Predict(engine.Setup);
                if (ride.SavedPath != null)
                {
                    RideFiles.Delete(RideFiles.StemOf(ride.SavedPath));
                }
            }

            yield return Load(AppFlow.HomeScene);
            double unityGain = unity[0] / unity[1];
            double coreGain = predicted[0] / predicted[1];
            Debug.Log("[ZSim] garage aero preset: Unity " + unity[0].ToString("0.0") + " s -> " + unity[1].ToString("0.0") + " s (x" + unityGain.ToString("0.0000")
                + "), core " + predicted[0].ToString("0.0") + " s -> " + predicted[1].ToString("0.0") + " s (x" + coreGain.ToString("0.0000") + "); CdA "
                + RidePhysicsConfig.Default.RiderCda(setups[0]).ToString("0.000") + " / " + RidePhysicsConfig.Default.RiderCda(setups[1]).ToString("0.000") + ", mass " + setups[0].TotalMassKg.ToString("0.0") + " / " + setups[1].TotalMassKg.ToString("0.0") + " kg");
            // The demo loop climbs and is ridden at about 25 km/h, so the gain is about 1 % (it is larger on the flat).
            Assert.That(unityGain, Is.GreaterThan(1.005), "the aero preset is faster");
            Assert.That(unityGain / coreGain, Is.EqualTo(1.0).Within(0.01), "by the amount core predicts");
        }

        /// <summary>A race start with riders 2 m ahead in the player's lane: the road bike drafts, the TT bike never does.</summary>
        [UnityTest]
        public IEnumerator ATimeTrialPresetGetsNoDraftBehindAnNpc()
        {
            Garages.Active.Set(2, new AvatarConfig { Frame = "frame_tt", Wheels = "wheels_disc", Helmet = "helmet_tt_long" });
            double[] maxDraft = new double[2];
            for (int run = 0; run < 2; run++)
            {
                Garages.Active.ActiveIndex = run == 0 ? 0 : 2;
                DemoRideController.ScriptedRaceField = 20;
                DeviceManager.Instance.UseDemoBike();
                yield return Load(AppFlow.DemoRideScene);
                DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
                Assert.That(ride, Is.Not.Null);
                RideEngine engine = ride!.Engine!;
                Assert.That(engine.Mode, Is.EqualTo(RideMode.Race));
                Assert.That(engine.Setup.Rider.IsTimeTrialBike, Is.EqualTo(run == 1));

                Time.maximumDeltaTime = 1f;
                Time.timeScale = 20f;
                float until = Time.realtimeSinceStartup + 2f;
                while (Time.realtimeSinceStartup < until)
                {
                    maxDraft[run] = System.Math.Max(maxDraft[run], engine.Player.DraftSaving);
                    yield return null;
                }

                Time.timeScale = 1f;
                yield return null;
            }

            yield return Load(AppFlow.HomeScene);
            Debug.Log("[ZSim] garage draft at a race start: road bike " + maxDraft[0].ToString("0.00") + ", TT bike " + maxDraft[1].ToString("0.00"));
            Assert.That(maxDraft[0], Is.GreaterThan(0.05), "the road bike drafts behind the riders ahead");
            Assert.That(maxDraft[1], Is.EqualTo(0.0), "a TT bike gets no draft");
        }

        /// <summary>The time core's headless ride takes for the same ride on the demo bike's steady power.</summary>
        private static double Predict(RideSetup source)
        {
            var setup = new RideSetup
            {
                Mode = source.Mode,
                Route = source.Route,
                Routes = source.Routes,
                StartDistanceM = source.StartDistanceM,
                Laps = source.Laps,
                Rider = source.Rider,
                FtpW = source.FtpW,
                PlayerLaneM = source.PlayerLaneM,
                Bike = new RideBikeSetup { Generation = source.Bike.Generation, IsDemo = true, TelemetryPeriodS = source.Bike.TelemetryPeriodS },
                Seed = source.Seed,
                CountdownS = source.CountdownS,
                CadenceStartHoldS = source.CadenceStartHoldS,
                AutoPause = source.AutoPause,
                DraftFeel = source.DraftFeel,
            };
            var headless = new HeadlessRide(setup, new SteadyPowerProfile(DeviceManager.DemoSteadyPowerW), new HeadlessRideOptions { KeepCommandLog = false });
            headless.RunToFinish(1800.0);
            Assert.That(headless.Engine.RouteTimeS.HasValue, Is.True, "core's ride finished");
            return headless.Engine.RouteTimeS!.Value;
        }

        /// <summary>
        /// The Garage end to end: pick the aero frame and 80 mm wheels on the third preset and a new height,
        /// leave with DONE, and the garage file, the profile and the next ride all carry the choice. The rider's files are put
        /// back afterwards.
        /// </summary>
        [UnityTest]
        public IEnumerator AGarageChoiceIsSavedAndRidden()
        {
            string? garageFile = File.Exists(Garages.FilePath) ? File.ReadAllText(Garages.FilePath) : null;
            string? profileFile = File.Exists(Riders.FilePath) ? File.ReadAllText(Riders.FilePath) : null;
            RiderProfile rider = Riders.Active;
            (Sex sex, int height, double weight) body = (rider.Sex, rider.HeightCm, rider.WeightKg);
            try
            {
                yield return Load(AppFlow.GarageScene);
                GarageScreen? screen = Object.FindFirstObjectByType<GarageScreen>();
                Assert.That(screen, Is.Not.Null, "GarageScreen in the Garage scene");
                screen!.ShowPreset(2);
                screen.ShowCategory(GarageScreen.Category.Bike);
                screen.Choose(ItemCategory.Frame, "frame_aero");
                screen.ShowCategory(GarageScreen.Category.Wheels);
                screen.Choose(ItemCategory.Wheels, "wheels_80");
                int newHeight = body.height == 168 ? 169 : 168;
                screen.SetBody(body.sex, newHeight, body.weight);
                yield return null;
                yield return null;
                Assert.That(screen.Turntable, Is.Not.Null);
                Assert.That(screen.Turntable!.Rider, Is.Not.Null, "a rider on the plinth");
                screen.Done();
                yield return null;
                yield return null;
                Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(AppFlow.HomeScene), "DONE goes back to Home");

                // The file holds the choice and the active preset.
                Garages.Reload();
                Assert.That(Garages.Active.ActiveIndex, Is.EqualTo(2));
                Assert.That(Garages.Active.Active.Frame, Is.EqualTo("frame_aero"));
                Assert.That(Garages.Active.Active.Wheels, Is.EqualTo("wheels_80"));
                Assert.That(File.ReadAllText(Riders.FilePath), Does.Contain(newHeight.ToString()), "the height is in the profile file");

                // The next ride rides it.
                RideSession.Style = RideStyle.FreeRide;
                DeviceManager.Instance.UseDemoBike();
                yield return Load(AppFlow.DemoRideScene);
                DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
                Assert.That(ride, Is.Not.Null);
                RiderSetup setup = ride!.Engine!.Setup.Rider;
                RiderSetup expected = GarageSetup.ToRiderSetup(Garages.Active.Active, Riders.Active, Garages.Catalog);
                Assert.That(setup.Position, Is.EqualTo(expected.Position));
                Assert.That(setup.Wheels, Is.EqualTo(WheelSet.Aero80mm));
                Assert.That(setup.HeightM, Is.EqualTo(newHeight / 100.0).Within(1e-9));
                Assert.That(setup.TotalMassKg, Is.EqualTo(expected.TotalMassKg).Within(1e-9));
            }
            finally
            {
                Restore(Garages.FilePath, garageFile);
                Restore(Riders.FilePath, profileFile);
                Riders.Active.Sex = body.sex;
                Riders.Active.HeightCm = body.height;
                Riders.Active.WeightKg = body.weight;
                Garages.Reload();
            }

            yield return Load(AppFlow.HomeScene);
        }

        /// <summary>A frame that cannot take the wheels and tyres refits them and says so; RANDOMISE and RESET keep the preset valid.</summary>
        [UnityTest]
        public IEnumerator AFrameChangeRefitsTheWheelsAndTyres()
        {
            yield return Load(AppFlow.GarageScene);
            GarageScreen? screen = Object.FindFirstObjectByType<GarageScreen>();
            Assert.That(screen, Is.Not.Null);
            screen!.ShowPreset(0);
            screen.Choose(ItemCategory.Wheels, "wheels_50");
            screen.Choose(ItemCategory.Tyres, "tyre_slick25");
            screen.ShowCategory(GarageScreen.Category.Bike);
            screen.Choose(ItemCategory.Frame, "frame_mtb");
            Assert.That(screen.Config.Tyres, Is.EqualTo("tyre_knobby"));
            Assert.That(screen.Config.Wheels, Is.EqualTo("wheels_shallow"));
            Assert.That(screen.HelpText, Does.Contain(Loc.T("garage.item.tyre_knobby")), "the help line names the new tyres");
            Assert.That(screen.HelpText, Does.Contain(Loc.T("garage.item.wheels_shallow")));

            for (uint seed = 1; seed <= 5; seed++)
            {
                screen.Randomise(seed);
                yield return null;
                AvatarConfig config = screen.Config;
                CatalogItem frame = Garages.Catalog.Find(config.Frame)!;
                Assert.That(frame.AllowedTyres, Does.Contain(config.Tyres));
                Assert.That(frame.AllowedWheels, Does.Contain(config.Wheels));
                Assert.That(screen.Turntable!.Rider, Is.Not.Null);
            }

            screen.ResetPreset();
            Assert.That(screen.Config.Frame, Is.EqualTo(RiderGarage.DefaultPreset(0).Frame));
            Garages.Reload();
            yield return Load(AppFlow.HomeScene);
        }

        /// <summary>
        /// Every tab with items gets a picture per item, each with something drawn in it, a tab at a time
        /// within a few seconds; a new hair colour draws the hair tab again. The time per tab goes to the log.
        /// </summary>
        [UnityTest]
        public IEnumerator EveryTabGetsItsPictures()
        {
            Time.timeScale = 1f;
            yield return Load(AppFlow.GarageScene);
            GarageScreen? screen = Object.FindFirstObjectByType<GarageScreen>();
            Assert.That(screen, Is.Not.Null);
            yield return null;
            Assert.That(screen!.Thumbnails, Is.Not.Null, "the Garage makes tile pictures");
            var log = new System.Text.StringBuilder();
            foreach (GarageScreen.Category category in (GarageScreen.Category[])System.Enum.GetValues(typeof(GarageScreen.Category)))
            {
                for (int tab = 0; tab < GarageScreen.TabsOf(category); tab++)
                {
                    screen.ShowCategory(category, tab);
                    if (screen.Listed.Count == 0)
                    {
                        continue;
                    }

                    yield return WaitForPictures(screen, 15f);
                    ItemCategory items = screen.Listed[0].Category;
                    foreach (CatalogItem item in screen.Listed)
                    {
                        Texture? picture = screen.Thumbnails!.Picture(items, item.Id);
                        Assert.That(picture, Is.Not.Null, "a picture of " + item.Id);
                        Save((RenderTexture)picture!, items + "-" + item.Id);
                    }

                    Assert.That(Spread((RenderTexture)screen.Thumbnails!.Picture(items, screen.Listed[0].Id)!), Is.GreaterThan(0.04f), "something is drawn in the picture of " + screen.Listed[0].Id);
                    if ((items == ItemCategory.Jersey || items == ItemCategory.Frame) && screen.Listed.Count > 1)
                    {
                        var first = (RenderTexture)screen.Thumbnails.Picture(items, screen.Listed[0].Id)!;
                        var second = (RenderTexture)screen.Thumbnails.Picture(items, screen.Listed[1].Id)!;
                        Assert.That(Difference(first, second), Is.GreaterThan(0.01f), "each " + items + " picture shows its own item");
                    }

                    if (screen.Thumbnails.Timings.TryGetValue(items, out (double Ms, int Frames, int Count) t))
                    {
                        log.Append(items).Append(": ").Append(t.Count).Append(" in ").Append(t.Ms.ToString("0")).Append(" ms over ").Append(t.Frames).Append(" frames; ");
                    }
                }
            }

            Debug.Log("Garage pictures: " + log);

            // A new hair colour draws the hair again.
            screen.ShowCategory(GarageScreen.Category.Head, 3);
            int colour = screen.Config.HairColour;
            screen.ChooseHairColour(colour == 0 ? 1 : 0);
            Assert.That(screen.PicturesPending, Is.GreaterThan(0), "the hair pictures are drawn again");
            yield return WaitForPictures(screen, 15f);
            Garages.Reload();
            yield return Load(AppFlow.HomeScene);
        }

        private static IEnumerator WaitForPictures(GarageScreen screen, float timeoutS)
        {
            float until = Time.realtimeSinceStartup + timeoutS;
            yield return null;
            while (screen.PicturesPending > 0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Assert.That(screen.PicturesPending, Is.EqualTo(0), "pictures drawn within " + timeoutS + " s");
        }

        /// <summary>Keeps a copy of a picture in builds/tests/garage-pictures for a look.</summary>
        private static void Save(RenderTexture picture, string name)
        {
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "builds", "tests", "garage-pictures"));
            Directory.CreateDirectory(folder);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = picture;
            var copy = new Texture2D(picture.width, picture.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, picture.width, picture.height), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), copy.EncodeToPNG());
            Object.Destroy(copy);
        }

        /// <summary>The mean difference of two pictures' pixels, 0 to 1.</summary>
        private static float Difference(RenderTexture a, RenderTexture b)
        {
            Color[] pa = Pixels(a);
            Color[] pb = Pixels(b);
            float sum = 0f;
            for (int i = 0; i < pa.Length; i++)
            {
                sum += (Mathf.Abs(pa[i].r - pb[i].r) + Mathf.Abs(pa[i].g - pb[i].g) + Mathf.Abs(pa[i].b - pb[i].b)) / 3f;
            }

            return sum / pa.Length;
        }

        private static Color[] Pixels(RenderTexture picture)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = picture;
            var copy = new Texture2D(picture.width, picture.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, picture.width, picture.height), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            Color[] pixels = copy.GetPixels();
            Object.Destroy(copy);
            return pixels;
        }

        /// <summary>The spread of the picture's brightness: near zero for an empty picture.</summary>
        private static float Spread(RenderTexture picture)
        {
            Color[] pixels = Pixels(picture);
            float sum = 0f;
            float squares = 0f;
            foreach (Color c in pixels)
            {
                float y = (0.2126f * c.r) + (0.7152f * c.g) + (0.0722f * c.b);
                sum += y;
                squares += y * y;
            }

            float mean = sum / pixels.Length;
            return Mathf.Sqrt(Mathf.Max(0f, (squares / pixels.Length) - (mean * mean)));
        }

        private static void Restore(string path, string? text)
        {
            if (text == null)
            {
                File.Delete(path);
            }
            else
            {
                File.WriteAllText(path, text);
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
