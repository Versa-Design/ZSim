#nullable enable
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSim.Core.Garage;
using ZSim.Core.Profiles;
using ZSim.Unity.App;
using ZSim.Unity.Avatars;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;

namespace ZSim.Unity.Tests
{
    /// <summary>
    /// The rider on its bike: knee bend at the bottom of the stroke like a bike fit,
    /// knees over the pedals rather than out to the sides, feet on the pedals and hands on the bars at every cadence from 30 to
    /// 130 rpm (no foot sliding), on a road position and on a time-trial tuck; and the head and helmet
    /// of the modular avatar.
    /// </summary>
    public class RiderFitPlayModeTests
    {
        [UnityTest]
        public IEnumerator TheRiderSitsOnItsBikeWithKneesOverThePedalsAtEveryCadence()
        {
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
            RideSession.Style = RideStyle.FreeRide;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            Transform? root = ZSim.Unity.World.OccluderFade.MainTarget;
            Assert.That(root, Is.Not.Null);
            DemoRiderAvatar? avatar = root!.GetComponent<DemoRiderAvatar>();
            Assert.That(avatar, Is.Not.Null);

            foreach ((float rpm, float tuck) in new[] { (30f, 0f), (60f, 0f), (90f, 0f), (130f, 0f), (90f, 12f) })
            {
                CheckFit(root, avatar!, rpm, tuck, string.Empty);
            }

            avatar!.TuckDeg = 0f;

            // The head and the helmet of the active preset (the road helmet on the DEMO ride), in metres on the head's centre.
            Transform? head = root.Find("Body/Head");
            Transform? helmet = root.Find("Body/Helmet");
            Transform? torso = root.Find("Body/Torso");
            Assert.That(head, Is.Not.Null);
            Assert.That(helmet, Is.Not.Null);
            Assert.That(head!.localScale, Is.EqualTo(Vector3.one));
            Mesh headMesh = head.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(headMesh.name, Does.StartWith("Rider head"));
            Assert.That(head.GetComponent<MeshRenderer>().sharedMaterial.shader.name, Is.EqualTo("ZSim/Rider/Kit"), "the head wears the kit shader");
            var headParts = new System.Collections.Generic.List<Vector2>();
            headMesh.GetUVs(1, headParts);
            Assert.That(headParts.Exists(part => Mathf.RoundToInt(part.x) == RiderKit.Head), Is.True, "the head's vertices say they are the head");
            Assert.That(root.Find("Body/Glasses"), Is.Null, "the glasses are part of the head");
            Assert.That(helmet!.localScale, Is.EqualTo(Vector3.one));
            Assert.That(helmet.localPosition, Is.EqualTo(head.localPosition));
            string helmetId = RideSession.DemoRide ? ZSim.Core.Garage.AvatarConfig.Reference().Helmet : Garages.Active.Active.Helmet;
            HelmetStyle style = HelmetBuilder.StyleFor(helmetId);
            MeshFilter shell = helmet.GetComponent<MeshFilter>();
            MeshRenderer paint = helmet.GetComponent<MeshRenderer>();
            if (style == HelmetStyle.None)
            {
                Assert.That(paint.enabled, Is.False);
            }
            else
            {
                Assert.That(shell.sharedMesh.name, Is.EqualTo(style + " helmet"));
                Assert.That(paint.sharedMaterial.shader.name, Is.EqualTo("ZSim/Rider/Paint"));
            }

            // The neck runs into the torso (the torso mesh is a unit capsule, scaled).
            Vector3 neckEnd = torso!.InverseTransformPoint(head.TransformPoint(HeadBuilder.NeckBottom));
            Debug.Log("[RiderFit] neck end in the torso's unit space: " + neckEnd.ToString("F2"));
            Assert.That(new Vector2(neckEnd.x, neckEnd.z).magnitude, Is.LessThan(0.5f), "the neck ends inside the torso");
            Assert.That(neckEnd.y, Is.InRange(0.4f, 1.1f), "under the collar");
            yield return Load(AppFlow.HomeScene);
        }

        /// <summary>
        /// Every body on the same bike: the skinned body scaled to heights from 1.55 to 1.98 m, both sexes and
        /// three builds, keeps its feet on the pedals, its hands on the bars and a bike-fit knee bend; the skin follows the bones.
        /// </summary>
        [UnityTest]
        public IEnumerator EveryBodyFitsTheBike()
        {
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
            RideSession.Style = RideStyle.FreeRide;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            Transform? root = ZSim.Unity.World.OccluderFade.MainTarget;
            Assert.That(root, Is.Not.Null);
            DemoRiderAvatar avatar = root!.GetComponent<DemoRiderAvatar>();
            SkinnedMeshRenderer? skin = root.Find("BodyMesh")?.GetComponent<SkinnedMeshRenderer>();
            Assert.That(skin, Is.Not.Null, "the skinned body");
            Assert.That(skin!.bones.Length, Is.EqualTo(BodyBuilder.BonePaths.Length));
            Assert.That(skin.sharedMaterials.Length, Is.EqualTo(1), "one material: the kit shader");
            Assert.That(skin.sharedMaterial.shader.name, Is.EqualTo("ZSim/Rider/Kit"));
            Assert.That(root.GetComponent<RiderKit>(), Is.Not.Null, "the rider wears a kit");

            var bodies = new[]
            {
                (Sex.Female, 1.55f, BodyBuild.Slim),
                (Sex.Female, 1.68f, BodyBuild.Athletic),
                (Sex.Female, 1.80f, BodyBuild.Heavy),
                (Sex.Male, 1.62f, BodyBuild.Heavy),
                (Sex.Male, 1.75f, BodyBuild.Slim),
                (Sex.Male, 1.90f, BodyBuild.Athletic),
                (Sex.Male, 1.98f, BodyBuild.Heavy),
            };
            foreach ((Sex sex, float height, BodyBuild build) in bodies)
            {
                BodyMeasures body = BodyMeasures.For(sex, height, build);
                RiderBody.Apply(root, body);
                string who = sex + " " + height.ToString("F2") + " m " + build + ", ";
                Assert.That(skin.sharedMesh, Is.SameAs(BodyBuilder.Mesh(sex, build)), who + "the body's own mesh");
                CheckFit(root, avatar, 90f, 0f, who);
                CheckFit(root, avatar, 90f, 12f, who);
                avatar.TuckDeg = 0f;
            }

            RiderBody.Apply(root, BodyMeasures.Reference);
            yield return Load(AppFlow.HomeScene);
        }

        /// <summary>
        /// Every frame of the catalogue under riders of 1.50, 1.75 and 2.00 m: the frame in the rider's size,
        /// the saddle on the seat tube's line under the hips, feet on the pedals, knees over them and hands on the bike's grips
        /// at every cadence from 30 to 130 rpm, and the wheels rolling at their own size.
        /// </summary>
        [UnityTest]
        public IEnumerator EveryFrameFitsShortAndTallRiders()
        {
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
            RideSession.Style = RideStyle.FreeRide;
            DeviceManager.Instance.UseDemoBike();
            yield return Load(AppFlow.DemoRideScene);
            Transform? root = ZSim.Unity.World.OccluderFade.MainTarget;
            Assert.That(root, Is.Not.Null);
            DemoRiderAvatar avatar = root!.GetComponent<DemoRiderAvatar>();
            Transform frameTransform = root.Find("Bike/Frame");
            Assert.That(frameTransform, Is.Not.Null, "the bike is built (BikeBuilder)");
            Assert.That(root.Find("Bike/TopTube"), Is.Null, "the scene builder's primitive bike is gone");
            Transform saddle = root.Find("Bike/Saddle");
            Transform body = root.Find("Body");
            avatar.TuckDeg = 0f;

            foreach (CatalogItem frame in ItemCatalog.BuiltIn.Of(ItemCategory.Frame))
            {
                foreach (float height in new[] { 1.50f, 1.75f, 2.00f })
                {
                    BodyMeasures measures = BodyMeasures.For(height < 1.6f ? Sex.Female : Sex.Male, height, BodyBuild.Athletic);
                    BikeLook look = BikeLook.For(new AvatarConfig { Frame = frame.Id }, ItemCatalog.BuiltIn, height);
                    BikeBuilder.Wear(root, look);
                    RiderBody.Apply(root, measures);
                    string who = frame.Id + " " + look.Size + " under " + height.ToString("F2") + " m, ";
                    Assert.That(look.Size, Is.EqualTo(FrameGeometry.SizeFor(height)), who + "the rider's size");
                    Assert.That(frameTransform.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(BikeBuilder.Frame(look.Family, look.Size)), who + "its frame");
                    Assert.That(avatar.RollingDiameterM, Is.EqualTo((float)look.WheelDiameterM).Within(1e-4f), who + "wheels at their size");
                    Assert.That(avatar.Bike, Is.SameAs(look));

                    // The saddle's clamp on the seat tube's line, the hips 2 cm ahead of it and 7 cm over it.
                    Vector3 clamp = saddle.localPosition;
                    BikePoint onLine = look.Geometry.SaddleAt(clamp.y - avatar.BikeLiftM - look.Geometry.BottomBracket.Y);
                    Assert.That(clamp.z, Is.EqualTo((float)onLine.Z).Within(0.001f), who + "the saddle on the seat tube's line");
                    avatar.PoseAt(90f);
                    Vector3 hips = (body.Find("HipL").position + body.Find("HipR").position) * 0.5f;
                    Vector3 overSaddle = root.InverseTransformPoint(hips) - clamp;
                    Assert.That(overSaddle.y, Is.EqualTo(0.07f).Within(0.005f), who + "the hips over the saddle");
                    Assert.That(overSaddle.z, Is.EqualTo(0.02f).Within(0.005f), who + "the hips over the saddle's middle");
                    foreach (float rpm in new[] { 30f, 60f, 90f, 130f })
                    {
                        CheckFit(root, avatar, rpm, 0f, who);
                    }
                }
            }

            BikeBuilder.Wear(root, BikeLook.Reference(ItemCatalog.BuiltIn));
            RiderBody.Apply(root, BodyMeasures.Reference);
            yield return Load(AppFlow.HomeScene);
        }

        /// <summary>One crank turn at a cadence and tuck: knee bend, feet on the pedals, knees over them, hands on the bars.</summary>
        private static void CheckFit(Transform root, DemoRiderAvatar avatar, float rpm, float tuck, string who)
        {
            avatar.TuckDeg = tuck;
            float leastBend = 180f;
            float mostBend = 0f;
            float worstSlide = 0f;
            float worstKneeOut = -1f;
            float worstHand = 0f;
            float dt = 5f / (rpm * 6f);
            for (int step = 0; step < 72; step++)
            {
                avatar.SetMotion(8f, rpm, dt);
                foreach (DemoRiderAvatar.Limb leg in new[] { avatar.LeftLeg, avatar.RightLeg })
                {
                    Vector3 hip = leg.Root!.position;
                    Vector3 knee = EndOf(leg.Upper!);
                    Vector3 ankle = EndOf(leg.Lower!);
                    Vector3 target = leg.End!.position + root.TransformDirection(leg.EndOffsetLocal);
                    float bend = 180f - Vector3.Angle(hip - knee, ankle - knee);
                    leastBend = Mathf.Min(leastBend, bend);
                    mostBend = Mathf.Max(mostBend, bend);
                    worstSlide = Mathf.Max(worstSlide, (ankle - target).magnitude);

                    // Sideways in the rider's own frame: the knee no further out than the hip or the ankle.
                    float kneeX = Mathf.Abs(root.InverseTransformPoint(knee).x);
                    float limitX = Mathf.Max(Mathf.Abs(root.InverseTransformPoint(hip).x), Mathf.Abs(root.InverseTransformPoint(ankle).x));
                    worstKneeOut = Mathf.Max(worstKneeOut, kneeX - limitX);
                }

                DemoRiderAvatar.Limb arm = avatar.RightArm;
                worstHand = Mathf.Max(worstHand, (EndOf(arm.Lower!) - arm.End!.position).magnitude);
            }

            string at = who + rpm + " rpm, tuck " + tuck + "°";
            Debug.Log("[RiderFit] " + at + ": knee bend " + leastBend.ToString("F1") + "-" + mostBend.ToString("F1") + "°, foot off the pedal "
                + (worstSlide * 1000f).ToString("F1") + " mm, knee out " + (worstKneeOut * 1000f).ToString("F1") + " mm, hand off the bar " + (worstHand * 1000f).ToString("F1") + " mm");
            Assert.That(leastBend, Is.InRange(25f, 40f), "knee bend at the bottom of the stroke, " + at);
            Assert.That(mostBend, Is.LessThan(125f), "knee bend at the top of the stroke, " + at);
            Assert.That(worstSlide, Is.LessThan(0.005f), "the foot stays on the pedal, " + at);
            Assert.That(worstKneeOut, Is.LessThan(0.02f), "the knee over the pedal, not out to the side, " + at);
            Assert.That(worstHand, Is.LessThan(0.005f), "the hand on the bar, " + at);
        }

        /// <summary>The far end of a limb capsule placed by <see cref="DemoRiderAvatar.PlaceCapsule"/> (2 units tall, scaled to half the length).</summary>
        private static Vector3 EndOf(Transform capsule)
        {
            return capsule.position + (capsule.up * capsule.localScale.y);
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
