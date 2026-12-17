#nullable enable
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSim.Core.Npc;
using ZSim.Core.Ride;
using ZSim.Unity.App;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;

namespace ZSim.Unity.Tests
{
    /// <summary>NPC riders on screen: a pool within the tier's cap, each rider in its own look.</summary>
    public class NpcRidersPlayModeTests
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
        }

        [TearDown]
        public void Restore()
        {
            Time.timeScale = timeScale;
            Time.maximumDeltaTime = maximumDeltaTime;
            DemoRideController.ScriptedRaceField = 0;
            RideSession.Style = RideStyle.FreeRide;
            RideSession.PacerWkg = 2.5;
            RideSession.RubberBand = true;
            RideSession.RaceField = 40;
            RideSession.RaceCategoryChosen = null;
            RideSession.RaceBoosts = false;
            RideSession.AgainstBest = true;
        }

        [UnityTest]
        public IEnumerator ARaceAgainst40NpcsRunsToItsFinishWithinTheTiersCrowd()
        {
            DemoRideController.ScriptedRaceField = 40;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            DemoNpcRiders? riders = Object.FindFirstObjectByType<DemoNpcRiders>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(riders, Is.Not.Null);
            Assert.That(ride!.Engine!.Mode, Is.EqualTo(RideMode.Race));
            Assert.That(ride.Engine.Npcs, Has.Count.EqualTo(40));
            int cap = riders!.Cap;

            // A few seconds of the race: the field is drawn in several kits.
            Time.maximumDeltaTime = 1f;
            float until = Time.realtimeSinceStartup + 10f;
            while (ride.Engine.ElapsedS < 8.0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            var kits = new HashSet<Color>();
            var kitMaterials = new HashSet<Material>();
            var heads = new HashSet<Mesh>();
            var frames = new HashSet<Mesh>();
            foreach (ZSim.Unity.Avatars.RiderKit kit in riders.GetComponentsInChildren<ZSim.Unity.Avatars.RiderKit>(false))
            {
                // Every rider on its own bike: the frame of its family and size, wheels rolling at their size.
                DemoRiderAvatar avatar = kit.GetComponent<DemoRiderAvatar>();
                ZSim.Core.Garage.BikeLook? bike = avatar.Bike;
                Assert.That(bike, Is.Not.Null, kit.name + " rides a bike");
                Mesh frame = kit.transform.Find("Bike/Frame").GetComponent<MeshFilter>().sharedMesh;
                Assert.That(frame, Is.SameAs(ZSim.Unity.Avatars.BikeBuilder.Frame(bike!.Family, bike.Size)), kit.name + " on its frame");
                Assert.That(avatar.RollingDiameterM, Is.EqualTo((float)bike.WheelDiameterM).Within(1e-4f));
                frames.Add(frame);

                // Every rider's kit is a property block on the one shared kit material.
                kits.Add(kit.Current.Main);
                Transform? head = kit.transform.Find("Body/Head");
                if (head != null)
                {
                    heads.Add(head.GetComponent<MeshFilter>().sharedMesh);
                }
                foreach (Renderer renderer in kit.Renderers)
                {
                    kitMaterials.Add(renderer.sharedMaterial);
                    Assert.That(renderer.HasPropertyBlock(), Is.True, renderer.name + " wears its kit");
                }
            }

            Assert.That(kitMaterials.Count, Is.EqualTo(Mathf.Min(1, riders.Drawn)), "one material for every kit");

            Assert.That(riders.Drawn, Is.GreaterThan(0), "riders are drawn");
            Assert.That(kits.Count, Is.GreaterThanOrEqualTo(Mathf.Min(3, riders.Drawn)), "in several kits");
            Assert.That(heads.Count, Is.GreaterThanOrEqualTo(Mathf.Min(3, riders.Drawn)), "with several heads");
            Assert.That(frames.Count, Is.GreaterThanOrEqualTo(Mathf.Min(2, riders.Drawn)), "on several frames");
            // One head mesh per shape, shared: no two meshes in the field are named for the same shape.
            var shapes = new HashSet<string>();
            foreach (Mesh mesh in heads)
            {
                Assert.That(shapes.Add(mesh.name), Is.True, "one mesh for the shape of " + mesh.name);
            }

            // The demo loop is 2 km: a few real seconds at 20x.
            Time.timeScale = 20f;
            until = Time.realtimeSinceStartup + 120f;
            while (ride.State != RideState.Finished && Time.realtimeSinceStartup < until)
            {
                Assert.That(riders.Count, Is.LessThanOrEqualTo(cap), "the pool never outgrows the tier's crowd");
                yield return null;
            }

            Time.timeScale = 1f;
            yield return null;
            Assert.That(ride.State, Is.EqualTo(RideState.Finished), "the race reached its finish");
            Assert.That(ride.Engine.RaceStandings, Has.Count.EqualTo(41));
            Assert.That(riders.MostDrawn, Is.InRange(1, cap));
            Assert.That(riders.Count, Is.LessThanOrEqualTo(cap));

            // On the results and the summary nobody on screen pedals or rolls any more.
            Assert.That(ride.IsStill, Is.True);
            yield return NobodyPedalsOrRolls("after the finish");

            // The test leaves no ride in the rider's history.
            if (ride.SavedPath != null)
            {
                RideFiles.Delete(RideFiles.StemOf(ride.SavedPath));
            }

            yield return Load(AppFlow.HomeScene);
        }

        [UnityTest]
        public IEnumerator APacePartnerRideHasThePacerChosenOnTheCardAndItsGroup()
        {
            RideSession.Style = RideStyle.PacePartner;
            RideSession.PacerWkg = 2.0;
            RideSession.RubberBand = false;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            NearbyPanel? nearby = Object.FindFirstObjectByType<NearbyPanel>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(nearby, Is.Not.Null);
            RideEngine engine = ride!.Engine!;
            Assert.That(engine.Mode, Is.EqualTo(RideMode.PacePartner));
            Assert.That(engine.Npcs, Has.Count.EqualTo(RideSession.PacerCompanions + 1), "the pacer and its group");
            RideNpc pacer = engine.Npcs[0];
            Assert.That(pacer.Personality.Role, Is.EqualTo(NpcRole.Pacer));
            Assert.That(pacer.Personality.TargetWkg, Is.EqualTo(2.0).Within(1e-9), "the pacer chosen on the card");

            Time.maximumDeltaTime = 1f;
            float until = Time.realtimeSinceStartup + 10f;
            while (engine.ElapsedS < 6.0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            nearby!.RefreshNow();
            yield return null;
            Assert.That(nearby.Shown, Is.True);
            Assert.That(GameObject.Find("PacerMarker"), Is.Not.Null, "a marker floats over the pacer");
            TMPro.TMP_Text? group = GameObject.Find("RidersNearbyPanel/Group")?.GetComponent<TMPro.TMP_Text>();
            Assert.That(group, Is.Not.Null);
            Assert.That(group!.text, Is.Not.Empty, "the group line");
            yield return Load(AppFlow.HomeScene);
        }

        /// <summary>
        /// The pace-partner group rides at the player's back, between the rear camera
        /// and the player; every rider of it stays drawn on every frame (before, the corridor switched most of them off).
        /// </summary>
        [UnityTest]
        public IEnumerator ThePacerGroupBehindThePlayerStaysDrawnOnEveryFrame()
        {
            RideSession.Style = RideStyle.PacePartner;
            RideSession.PacerWkg = 2.5;
            RideSession.RubberBand = true;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            DemoNpcRiders? riders = Object.FindFirstObjectByType<DemoNpcRiders>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(riders, Is.Not.Null);
            RideEngine engine = ride!.Engine!;
            int group = engine.Npcs.Count;
            Assert.That(group, Is.LessThanOrEqualTo(riders!.Cap), "the whole group fits in the tier's crowd");

            Time.maximumDeltaTime = 1f;
            Time.timeScale = 4f;
            float until = Time.realtimeSinceStartup + 20f;
            while (engine.ElapsedS < 40.0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Time.timeScale = 1f;
            yield return null;
            Camera eye = Camera.main;
            Assert.That(eye, Is.Not.Null);
            int frames = 0;
            int behind = 0;
            for (int frame = 0; frame < 180; frame++)
            {
                yield return null;
                frames++;
                Assert.That(riders.Drawn, Is.EqualTo(group), "every rider of the group is drawn, frame " + frame);
                foreach (Transform npc in riders.transform)
                {
                    if (npc.gameObject.activeSelf && npc.name.StartsWith("NPC ", System.StringComparison.Ordinal)
                        && Vector3.Dot(npc.position - ZSim.Unity.World.OccluderFade.MainTarget!.position, eye.transform.forward) < 0f)
                    {
                        behind++;
                    }
                }
            }

            Debug.Log("[SolidRiders] group " + group + ", drawn on " + frames + " frames; rider-frames between the camera and the player " + behind);
            Assert.That(behind, Is.GreaterThan(0), "riders were drawn between the camera and the player");
            yield return Load(AppFlow.HomeScene);
        }

        [UnityTest]
        public IEnumerator ARaceFromTheCardEndsOnItsResultsBoardAndThenTheSummary()
        {
            RideSession.Style = RideStyle.Race;
            RideSession.RaceField = 20;
            RideSession.RaceCategoryChosen = RaceCategory.E;
            RideSession.RaceBoosts = true;
            RideSession.Laps = 1;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            RaceHud? hud = Object.FindFirstObjectByType<RaceHud>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);
            RideEngine engine = ride!.Engine!;
            Assert.That(engine.Mode, Is.EqualTo(RideMode.Race));
            Assert.That(engine.RaceRiders, Is.EqualTo(21));
            Assert.That(engine.RaceCategoryId, Is.EqualTo("E"));
            Assert.That(engine.BoostsEnabled, Is.True, "boosts chosen on the card");
            Assert.That(engine.Npcs.All(n => n.Personality.FtpWkg < 2.0 + 1e-9), Is.True, "category E: under 2.0 W/kg");

            Time.maximumDeltaTime = 1f;
            Time.timeScale = 20f;
            float until = Time.realtimeSinceStartup + 120f;
            bool sawPen = false;
            while (ride.State != RideState.Finished && Time.realtimeSinceStartup < until)
            {
                sawPen |= hud!.PenShown;
                yield return null;
            }

            Time.timeScale = 1f;
            yield return null;
            Assert.That(sawPen, Is.True, "the start pen showed");
            Assert.That(ride.State, Is.EqualTo(RideState.Finished));
            Assert.That(RaceResultsView.Current, Is.Not.Null, "the race ends on its results board");
            Assert.That(ride.Result?.Summary?.Race, Is.Not.Null, "the race is in the summary");
            Assert.That(GameObject.Find("RaceResults/RaceResultsPanel/ResultsCard/Done"), Is.Not.Null);
            GameObject.Find("RaceResults/RaceResultsPanel/ResultsCard/Done").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return null;
            Assert.That(RaceResultsView.Current, Is.Null);
            Assert.That(RideSummaryView.Current, Is.Not.Null, "DONE goes on to the summary");

            if (ride.SavedPath != null)
            {
                RideFiles.Delete(RideFiles.StemOf(ride.SavedPath));
            }

            yield return Load(AppFlow.HomeScene);
        }

        /// <summary>A slow ghost (3 m/s) of the demo loop for the active rider, so the demo bike rides away from it.</summary>
        public static GhostFile SlowGhost(string routeId)
        {
            var times = new List<double>();
            var distances = new List<double>();
            for (int t = 0; t <= 900; t++)
            {
                times.Add(t);
                distances.Add(3.0 * t);
            }

            return new GhostFile(routeId, 1, 900.0, new GhostTrace("pb", "PB", times, distances));
        }

        [UnityTest]
        public IEnumerator ATimeTrialRacesTheGhostOfTheRidersBestWithSplits()
        {
            RideSession.Style = RideStyle.TimeTrial;
            RideSession.Laps = 1;
            RideSession.AgainstBest = true;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(ride!.Engine!.Mode, Is.EqualTo(RideMode.TimeTrial));
            string routeId = ride.Track!.Id;
            Ghosts.Delete(Riders.Active.Id, routeId, 1);
            yield return Load(AppFlow.HomeScene);
            Assert.That(Object.FindFirstObjectByType<TimeTrialHud>(), Is.Null);

            // Without a ghost: the card shows the clock, no ghost rides.
            yield return Load(AppFlow.DemoRideScene);
            ride = Object.FindFirstObjectByType<DemoRideController>()!;
            Assert.That(ride.Engine!.HasGhost, Is.False);
            Assert.That(Object.FindFirstObjectByType<TimeTrialHud>(), Is.Not.Null, "a time trial has its card");
            Assert.That(Object.FindFirstObjectByType<GhostRider>(), Is.Null);
            yield return Load(AppFlow.HomeScene);

            // With the rider's ghost of the route: the ghost rides, the gap shows, splits compare with it.
            Assert.That(Ghosts.Save(Riders.Active.Id, SlowGhost(routeId)), Is.True);
            try
            {
                yield return Load(AppFlow.DemoRideScene);
                ride = Object.FindFirstObjectByType<DemoRideController>()!;
                RideEngine engine = ride.Engine!;
                Assert.That(engine.HasGhost, Is.True, "the ghost of the rider's best was loaded");
                Time.maximumDeltaTime = 1f;
                Time.timeScale = 20f;
                float until = Time.realtimeSinceStartup + 60f;
                while (engine.Splits.Count == 0 && ride.State != RideState.Finished && Time.realtimeSinceStartup < until)
                {
                    yield return null;
                }

                Time.timeScale = 1f;
                yield return null;
                GhostRider? ghost = Object.FindFirstObjectByType<GhostRider>();
                Assert.That(ghost, Is.Not.Null);
                Assert.That(ghost!.Shown, Is.True, "the ghost is on the road");
                Assert.That(engine.Splits.Count, Is.GreaterThan(0), "a split was taken");
                Assert.That(engine.Splits[0].DeltaS, Is.LessThan(0.0), "ahead of a slow ghost");
                Assert.That(engine.GhostDeltaS, Is.LessThan(0.0));
                Assert.That(GameObject.Find("TimeTrialHud/TimeTrialCard"), Is.Not.Null);
                yield return Load(AppFlow.HomeScene);
            }
            finally
            {
                Ghosts.Delete(Riders.Active.Id, routeId, 1);
            }
        }

        [UnityTest]
        public IEnumerator TrafficWavesWhenTheRiderComesPast()
        {
            RideSession.Style = RideStyle.FreeRide;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            DemoNpcRiders? riders = Object.FindFirstObjectByType<DemoNpcRiders>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(riders, Is.Not.Null);

            // The demo rider is stronger than the traffic (55-75 % of its FTP): it comes past riders within minutes.
            Time.maximumDeltaTime = 1f;
            Time.timeScale = 20f;
            float until = Time.realtimeSinceStartup + 60f;
            while (riders!.WavesStarted == 0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Time.timeScale = 1f;
            Assert.That(riders.WavesStarted, Is.GreaterThan(0), "a traffic rider waved");
            Assert.That(riders.WavesStarted, Is.LessThanOrEqualTo(riders.PassesSeen), "a wave only at a pass");
            yield return Load(AppFlow.HomeScene);
        }

        [Test]
        public void AboutOnePassInFiveGetsAWave()
        {
            // 200 riders, 10 passes each: about 400 waves of 2,000 passes, and every rider decides the same way twice.
            int waves = 0;
            for (int r = 0; r < 200; r++)
            {
                uint seed = NpcLooks.Hash("traffic-" + r);
                for (int pass = 0; pass < 10; pass++)
                {
                    bool wave = DemoNpcRiders.WavesAtPass(seed, pass);
                    Assert.That(DemoNpcRiders.WavesAtPass(seed, pass), Is.EqualTo(wave), "deterministic");
                    waves += wave ? 1 : 0;
                }
            }

            Assert.That(waves, Is.InRange(320, 480), "about one pass in five");
        }

        [UnityTest]
        public IEnumerator TrafficRidersTakeTheirAvatarsFromAPoolCappedByTheTier()
        {
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            DemoNpcRiders? riders = Object.FindFirstObjectByType<DemoNpcRiders>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(riders, Is.Not.Null);
            int traffic = ride!.Engine!.Npcs.Count;
            Assert.That(traffic, Is.EqualTo(DemoRideController.TrafficFor(ride.Track!)), "traffic by tier and loop length");
            Assert.That(traffic, Is.InRange(10, 40));

            // A smaller crowd than the traffic: the pool stays at the cap while riders stream past.
            riders!.Cap = 6;
            yield return null;
            Time.maximumDeltaTime = 1f;
            Time.timeScale = 20f;
            float until = Time.realtimeSinceStartup + 15f;
            int poolAtStart = riders.Count;
            while (ride.Engine.ElapsedS < 120.0 && Time.realtimeSinceStartup < until)
            {
                Assert.That(riders.Drawn, Is.LessThanOrEqualTo(6));
                yield return null;
            }

            Time.timeScale = 1f;
            Assert.That(riders.Count, Is.EqualTo(poolAtStart), "no avatar is made after the start");
            Assert.That(riders.Drawn, Is.GreaterThan(0));
            yield return Load(AppFlow.HomeScene);
        }

        /// <summary>
        /// The riders are drawn between the engine's 20 ms steps, so at 120 frames a
        /// second the player and the NPCs move on every frame (before, most frames repeated the last step) and the player's
        /// speed on screen follows its real speed.
        /// </summary>
        [UnityTest]
        public IEnumerator RidersMoveOnEveryFrameBetweenTheEngineSteps()
        {
            RideSession.Style = RideStyle.PacePartner;
            RideSession.PacerWkg = 2.5;
            RideSession.RubberBand = true;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController? ride = Object.FindFirstObjectByType<DemoRideController>();
            DemoNpcRiders? riders = Object.FindFirstObjectByType<DemoNpcRiders>();
            Assert.That(ride, Is.Not.Null);
            Assert.That(riders, Is.Not.Null);
            RideEngine engine = ride!.Engine!;

            // Up to speed first.
            Time.maximumDeltaTime = 1f;
            Time.timeScale = 4f;
            float until = Time.realtimeSinceStartup + 20f;
            while (engine.ElapsedS < 40.0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Time.timeScale = 1f;
            int frameRate = Application.targetFrameRate;
            Application.targetFrameRate = 120;
            try
            {
                Transform player = ZSim.Unity.World.OccluderFade.MainTarget!;
                Assert.That(player, Is.Not.Null);
                yield return null;
                var npcLast = new Dictionary<Transform, Vector3>();
                Vector3 playerLast = player.position;
                int playerFrames = 0;
                int playerStill = 0;
                int playerOffSpeed = 0;
                int npcFrames = 0;
                int npcStill = 0;
                float sampled = 0f;
                for (int frame = 0; frame < 240; frame++)
                {
                    yield return null;
                    float dt = Time.deltaTime;
                    sampled += dt;
                    double speed = engine.Player.SpeedMps;
                    float moved = (player.position - playerLast).magnitude;
                    playerLast = player.position;
                    if (dt > 0f && speed > 3.0)
                    {
                        playerFrames++;
                        playerStill += moved < 0.0005f ? 1 : 0;
                        double onScreen = moved / dt;
                        playerOffSpeed += System.Math.Abs(onScreen - speed) > 0.15 * speed ? 1 : 0;
                    }

                    foreach (Transform npc in riders!.transform)
                    {
                        if (!npc.gameObject.activeSelf || !npc.name.StartsWith("NPC ", System.StringComparison.Ordinal))
                        {
                            npcLast.Remove(npc);
                            continue;
                        }

                        if (npcLast.TryGetValue(npc, out Vector3 last))
                        {
                            float step = (npc.position - last).magnitude;
                            // A pooled avatar handed to another rider jumps; that is not riding.
                            if (step < 1f)
                            {
                                npcFrames++;
                                npcStill += step < 0.0005f ? 1 : 0;
                            }
                        }

                        npcLast[npc] = npc.position;
                    }
                }

                float meanFrameS = sampled / 240f;
                Debug.Log("[StepSmoothing] mean frame " + (meanFrameS * 1000f).ToString("F2") + " ms; player " + playerFrames + " frames, " + playerStill + " still, " + playerOffSpeed
                    + " off speed; NPCs " + npcFrames + " frames, " + npcStill + " still");
                // Only frames shorter than the 20 ms engine step can repeat a step: the check means something only then.
                Assert.That(meanFrameS, Is.LessThan(0.015f), "frames faster than the engine's 50 Hz");
                Assert.That(playerFrames, Is.GreaterThan(150), "frames ridden at speed");
                Assert.That(playerStill, Is.LessThanOrEqualTo(playerFrames / 20), "the player moves on every frame");
                Assert.That(playerOffSpeed, Is.LessThanOrEqualTo(playerFrames / 10), "the player's speed on screen follows its speed");
                Assert.That(npcFrames, Is.GreaterThan(150), "NPC frames seen");
                Assert.That(npcStill, Is.LessThanOrEqualTo(npcFrames / 20), "the NPCs move on every frame");
            }
            finally
            {
                Application.targetFrameRate = frameRate;
            }

            yield return Load(AppFlow.HomeScene);
        }

        /// <summary>While the ride is paused the pacer group and the ghost stop pedalling and rolling, as the player does.</summary>
        [UnityTest]
        public IEnumerator DuringAPauseNoRiderPedalsOrRolls()
        {
            // The pace group: riding, cranks and wheels turn; paused, none turns over 2 s.
            RideSession.Style = RideStyle.PacePartner;
            RideSession.PacerWkg = 2.5;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            DemoRideController ride = Object.FindFirstObjectByType<DemoRideController>()!;
            yield return CranksStopWhilePaused(ride, "the pace group");
            yield return Load(AppFlow.HomeScene);

            // The ghost of a time trial: it pedals and rolls while riding, and stands still while paused.
            RideSession.Style = RideStyle.TimeTrial;
            RideSession.Laps = 1;
            RideSession.AgainstBest = true;
            yield return Load(AppFlow.DemoRideScene);
            string routeId = Object.FindFirstObjectByType<DemoRideController>()!.Track!.Id;
            yield return Load(AppFlow.HomeScene);
            Assert.That(Ghosts.Save(Riders.Active.Id, RollingGhost(routeId)), Is.True);
            try
            {
                yield return Load(AppFlow.DemoRideScene);
                ride = Object.FindFirstObjectByType<DemoRideController>()!;
                Assert.That(ride.Engine!.HasGhost, Is.True);
                yield return CranksStopWhilePaused(ride, "the ghost");
                Assert.That(Object.FindFirstObjectByType<GhostRider>()!.Shown, Is.True, "the ghost was on the road");
                yield return Load(AppFlow.HomeScene);
            }
            finally
            {
                Ghosts.Delete(Riders.Active.Id, routeId, 1);
            }
        }

        /// <summary>A slow ghost with its speed and cadence (kept in the file), so its wheels and cranks turn while riding.</summary>
        private static GhostFile RollingGhost(string routeId)
        {
            var times = new List<double>();
            var distances = new List<double>();
            var speeds = new List<double>();
            var cadences = new List<int>();
            for (int t = 0; t <= 900; t++)
            {
                times.Add(t);
                distances.Add(3.0 * t);
                speeds.Add(3.0);
                cadences.Add(85);
            }

            return new GhostFile(routeId, 1, 900.0, new GhostTrace("pb", "PB", times, distances, speeds, null, cadences));
        }

        private static IEnumerator CranksStopWhilePaused(DemoRideController ride, string who)
        {
            Time.maximumDeltaTime = 1f;
            Time.timeScale = 4f;
            float until = Time.realtimeSinceStartup + 20f;
            while (ride.Engine!.ElapsedS < 20.0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Time.timeScale = 1f;
            DemoRiderAvatar[] riders = Object.FindObjectsByType<DemoRiderAvatar>(FindObjectsSortMode.None).Where(a => a.isActiveAndEnabled).ToArray();
            Assert.That(riders.Length, Is.GreaterThan(1), who + " is drawn");
            float[] crank = riders.Select(a => a.CrankAngle).ToArray();
            float[] wheel = riders.Select(a => a.WheelAngle).ToArray();
            yield return new WaitForSeconds(0.5f);
            Assert.That(riders.Where((a, i) => Moved(a, crank[i], wheel[i], 1f)).Count(), Is.GreaterThan(1), who + ": cranks or wheels turn while riding");

            Object.FindFirstObjectByType<DemoRideOverlay>()!.TogglePause();
            yield return null;
            Assert.That(ride.IsPaused, Is.True);
            yield return new WaitForSeconds(0.5f);
            crank = riders.Select(a => a.CrankAngle).ToArray();
            wheel = riders.Select(a => a.WheelAngle).ToArray();
            yield return new WaitForSeconds(2f);
            for (int i = 0; i < riders.Length; i++)
            {
                Assert.That(Moved(riders[i], crank[i], wheel[i], 0.01f), Is.False, who + ": " + riders[i].name + " pedals or rolls while paused");
            }

            Object.FindFirstObjectByType<DemoRideOverlay>()!.TogglePause();
        }

        private static IEnumerator NobodyPedalsOrRolls(string when)
        {
            yield return new WaitForSeconds(0.5f);
            DemoRiderAvatar[] riders = Object.FindObjectsByType<DemoRiderAvatar>(FindObjectsSortMode.None).Where(a => a.isActiveAndEnabled).ToArray();
            Assert.That(riders.Length, Is.GreaterThan(0), "the player is drawn " + when);
            float[] crank = riders.Select(a => a.CrankAngle).ToArray();
            float[] wheel = riders.Select(a => a.WheelAngle).ToArray();
            yield return new WaitForSeconds(2f);
            for (int i = 0; i < riders.Length; i++)
            {
                Assert.That(Moved(riders[i], crank[i], wheel[i], 0.01f), Is.False, riders[i].name + " pedals or rolls " + when);
            }
        }

        private static bool Moved(DemoRiderAvatar rider, float crank, float wheel, float degrees)
        {
            return Mathf.Abs(Mathf.DeltaAngle(rider.CrankAngle, crank)) > degrees || Mathf.Abs(Mathf.DeltaAngle(rider.WheelAngle, wheel)) > degrees;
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
