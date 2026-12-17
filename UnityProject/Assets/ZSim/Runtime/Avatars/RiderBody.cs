#nullable enable
using UnityEngine;
using ZSim.Core.Garage;
using ZSim.Unity.Demo;

namespace ZSim.Unity.Avatars
{
    /// <summary>
    /// Puts a body (<see cref="BodyMeasures"/>) on a rider hierarchy and fits it to the bike: the limb sizes
    /// of the two-bone solve, the hips and shoulders, the torso and seat bones, the head and helmet on the neck, the
    /// name on the back, the hips' height over the saddle (the knee bend at the bottom of the stroke kept at the reference
    /// rider's 33°) with the saddle on the seat tube's line under them, the hands on the bike's grips, and the lean that brings
    /// them there as the reference rider's reach its hoods (the fit follows the bike, <see cref="BikeBuilder"/>). Cheap enough to run when a pooled NPC avatar
    /// changes riders; allocates nothing.
    /// </summary>
    public static class RiderBody
    {
        /// <summary>The reference rider's body height over the root at rest (the pelvis on the saddle), m.</summary>
        public const float ReferenceRestHeightM = 1.03f;

        /// <summary>The reference rider's forward lean, degrees.</summary>
        public const float ReferenceLeanDeg = 3f;

        // The scene builder's rig (DemoRiderBuilder) and its fit (body space: the Body transform's).
        private static readonly Vector3 TorsoBottom = new Vector3(0f, 0.04f, -0.17f);
        private static readonly Vector3 ReferenceNeck = new Vector3(0f, 0.33f, 0.12f);
        private static readonly Vector3 PelvisCentre = new Vector3(0f, 0.03f, -0.17f);
        private static readonly Vector3 HipCentre = new Vector3(0f, 0f, -0.15f);
        private static readonly Vector3 HeadOnNeck = new Vector3(0f, 0.12f, 0.09f);
        private static readonly Vector3 LeftKneePole = new Vector3(-0.03f, 0f, 1f);
        private static readonly Vector3 RightKneePole = new Vector3(0.03f, 0f, 1f);

        // The scene builder's bike, where the reference rider was fitted: the saddle's mount (the body sat 0.17 m ahead
        // of it and 0.07 m over it), the bottom bracket, the crank, and the hands on the hoods.
        private static readonly Vector3 SaddleMount = new Vector3(0f, 0.96f, -0.17f);
        private static readonly Vector3 LegacyBracket = new Vector3(0f, 0.28f, 0f);
        private static readonly Vector3 ReferenceGrip = new Vector3(0.21f, 1.005f, 0.58f);
        private static readonly Vector3 LeftElbowPole = new Vector3(-0.7f, -1f, 0.1f);
        private static readonly Vector3 RightElbowPole = new Vector3(0.7f, -1f, 0.1f);
        private const float LegacyCrankM = 0.17f;
        private const float HipsOverClampM = 0.07f;
        private const float KneeBendAtBottomDeg = 33f;
        private const float HeadCounterLean = 0.7f;

        /// <summary>Puts the body on the rider, fits it to the bike and gives the skinned body its sex and build.</summary>
        public static void Apply(Transform rider, BodyMeasures body)
        {
            Transform? bodyTransform = rider.Find("Body");
            if (bodyTransform == null || !rider.TryGetComponent(out DemoRiderAvatar avatar))
            {
                return;
            }

            float s = (float)(body.HeightM / BodyMeasures.ReferenceHeightM);
            Vector3 neck = Neck(body);
            Vector3 torsoAxis = (ReferenceNeck - TorsoBottom).normalized;

            Transform? torso = bodyTransform.Find("Torso");
            if (torso != null)
            {
                float radius = (float)body.TorsoRadiusM;
                float length = Vector3.Distance(TorsoBottom, neck);
                torso.localPosition = (TorsoBottom + neck) * 0.5f;
                torso.localRotation = Quaternion.FromToRotation(Vector3.up, torsoAxis);
                torso.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
            }

            Transform? pelvis = bodyTransform.Find("Pelvis");
            if (pelvis != null)
            {
                pelvis.localPosition = PelvisCentre;
                pelvis.localRotation = Quaternion.identity;
                pelvis.localScale = new Vector3((float)body.SeatWidthM, (float)body.SeatHeightM, (float)body.SeatDepthM);
            }

            Place(bodyTransform, "HipL", HipCentre + new Vector3(-(float)body.HipHalfWidthM, 0f, 0f));
            Place(bodyTransform, "HipR", HipCentre + new Vector3((float)body.HipHalfWidthM, 0f, 0f));
            Place(bodyTransform, "ShoulderL", Shoulder(body, neck, -1f));
            Place(bodyTransform, "ShoulderR", Shoulder(body, neck, 1f));
            Vector3 head = neck + HeadOnNeck;
            Place(bodyTransform, "Head", head);
            Place(bodyTransform, "Helmet", head);

            avatar.SetLimbSizes(
                (float)body.ThighM, (float)body.ShinM, (float)body.ThighRadiusM, (float)body.CalfRadiusM,
                (float)body.UpperArmM, (float)body.ForearmM, (float)body.UpperArmRadiusM, (float)body.ForearmRadiusM);

            BikeLook? bike = avatar.Bike;
            if (bike == null)
            {
                BikeBuilder.Wear(rider, BikeLook.Reference(ItemCatalog.BuiltIn));
                bike = avatar.Bike ?? BikeLook.Reference(ItemCatalog.BuiltIn);
            }

            // The saddle slides along the seat tube's line to the height the legs need; the hips sit over it.
            FrameGeometry g = bike.Geometry;
            float lift = avatar.BikeLiftM;
            Vector3 ankle = BottomAnkle(rider, avatar);
            float legacy = ReferenceRestHeightM - RestAt(BodyMeasures.Reference, LegacyBottomAnkle(avatar), 0f);
            float rest = ReferenceRestHeightM;
            float restZ = 0f;
            Vector3 mount = SaddleMount;
            for (int i = 0; i < 4; i++)
            {
                rest = RestAt(body, ankle, restZ) + legacy;
                BikePoint clamp = g.SaddleAt(rest - HipsOverClampM - lift - g.BottomBracket.Y);
                mount = new Vector3(0f, (float)clamp.Y + lift, (float)clamp.Z);
                restZ = mount.z - SaddleMount.z;
            }

            Vector3 grip = PutHandsOnBar(rider, avatar, body, g, lift);
            float lean = Lean(body, rest, restZ, grip, g, lift);
            avatar.Fit(rest, restZ, HipCentre, lean, LeftKneePole, RightKneePole);

            // A rider low over the bars looks up the road: the head turns back about the neck's base by most of the extra lean.
            Quaternion lookUp = Quaternion.Euler(-Mathf.Max(0f, lean - ReferenceLeanDeg) * HeadCounterLean, 0f, 0f);
            foreach (string part in new[] { "Head", "Helmet" })
            {
                Transform? t = bodyTransform.Find(part);
                if (t != null)
                {
                    t.localPosition = neck + (lookUp * HeadOnNeck);
                    t.localRotation = lookUp;
                }
            }
            PlaceSaddle(rider, mount);

            Transform? skin = rider.Find("BodyMesh");
            if (skin != null && skin.TryGetComponent(out SkinnedMeshRenderer renderer))
            {
                Mesh? mesh = BodyBuilder.Mesh(body.Sex, body.Build);
                if (mesh != null)
                {
                    renderer.sharedMesh = mesh;
                }
            }
        }

        /// <summary>The base of the neck in the body's space: up the torso's axis by the torso's length.</summary>
        public static Vector3 Neck(BodyMeasures body)
        {
            return TorsoBottom + ((ReferenceNeck - TorsoBottom).normalized * (float)body.TorsoM);
        }

        private static Vector3 Shoulder(BodyMeasures body, Vector3 neck, float side)
        {
            float s = (float)(body.HeightM / BodyMeasures.ReferenceHeightM);
            return neck + new Vector3(side * (float)body.ShoulderHalfWidthM, -0.03f * s, 0f);
        }

        private static void Place(Transform parent, string name, Vector3 localPosition)
        {
            Transform? child = parent.Find(name);
            if (child != null)
            {
                child.localPosition = localPosition;
            }
        }

        /// <summary>
        /// The body's height over the root that puts the knee at its bend at the bottom of the stroke with the hips
        /// <paramref name="restZ"/> forward, m (the solve's own small offsets are taken up by the reference rider's calibration).
        /// </summary>
        private static float RestAt(BodyMeasures body, Vector3 ankle, float restZ)
        {
            float upper = (float)body.ThighM;
            float lower = (float)body.ShinM;
            float bend = KneeBendAtBottomDeg * Mathf.Deg2Rad;
            float reach2 = (upper * upper) + (lower * lower) + (2f * upper * lower * Mathf.Cos(bend));
            float dx = ankle.x - (float)body.HipHalfWidthM;
            float dz = ankle.z - (restZ + HipCentre.z);
            return ankle.y + Mathf.Sqrt(Mathf.Max(0.01f, reach2 - (dx * dx) - (dz * dz)));
        }

        /// <summary>The right ankle with its pedal at the bottom of the stroke, in the root's space.</summary>
        private static Vector3 BottomAnkle(Transform rider, DemoRiderAvatar avatar)
        {
            Transform? crank = rider.Find("Bike/CrankPivot");
            Transform? pedal = rider.Find("Bike/CrankPivot/PedalR");
            Vector3 bracket = crank != null ? crank.localPosition : LegacyBracket;
            Vector3 onCrank = pedal != null ? pedal.localPosition : new Vector3(0.125f, LegacyCrankM, 0f);
            float crankLength = new Vector2(onCrank.y, onCrank.z).magnitude;
            return bracket + new Vector3(onCrank.x, -crankLength, 0f) + avatar.RightLeg.EndOffsetLocal;
        }

        /// <summary>The bottom ankle on the scene builder's bike, where the reference rider's rest height was calibrated.</summary>
        private static Vector3 LegacyBottomAnkle(DemoRiderAvatar avatar)
        {
            return LegacyBracket + new Vector3(0.125f, -LegacyCrankM, 0f) + avatar.RightLeg.EndOffsetLocal;
        }

        /// <summary>
        /// The hands on the bike's grips with the elbows pointing as on that bar; on the extensions the hands sit a forearm
        /// ahead of the elbows on the pads. Returns the right hand's end of the arm, in the root's space.
        /// </summary>
        private static Vector3 PutHandsOnBar(Transform rider, DemoRiderAvatar avatar, BodyMeasures body, FrameGeometry g, float lift)
        {
            var hand = new Vector3((float)g.GripHalfWidthM, (float)g.Grip.Y + lift, (float)g.Grip.Z);
            switch (g.Bar)
            {
                case BarKind.Extensions:
                {
                    Vector3 elbow = PadElbow(body, g, lift);
                    Vector3 toGrip = hand - elbow;
                    hand = elbow + (toGrip.normalized * Mathf.Min(toGrip.magnitude, (float)body.ForearmM));
                    avatar.SetArmPoles(new Vector3(-0.15f, -1f, -0.3f), new Vector3(0.15f, -1f, -0.3f));
                    break;
                }

                case BarKind.Flat:
                    avatar.SetArmPoles(new Vector3(-1f, -0.5f, 0f), new Vector3(1f, -0.5f, 0f));
                    break;
                default:
                    avatar.SetArmPoles(LeftElbowPole, RightElbowPole);
                    break;
            }

            Transform? left = rider.Find("Bike/HandL");
            if (left != null)
            {
                left.localPosition = new Vector3(-hand.x, hand.y, hand.z);
            }

            Transform? right = rider.Find("Bike/HandR");
            if (right != null)
            {
                right.localPosition = hand;
            }

            return hand + avatar.RightArm.EndOffsetLocal;
        }

        /// <summary>The right elbow resting on its pad of the extensions (the forearm's girth over the pad's top).</summary>
        private static Vector3 PadElbow(BodyMeasures body, FrameGeometry g, float lift)
        {
            BikePoint pad = g.ElbowPad ?? g.BarClamp;
            return new Vector3((float)g.PadHalfWidthM, (float)pad.Y + lift + 0.011f + (float)body.ForearmRadiusM, (float)pad.Z);
        }

        /// <summary>
        /// The lean that puts the right shoulder as far from the right hand, in arm lengths, as the reference rider's on its
        /// hoods (a little further on a flat bar); on the extensions, the lean that puts the shoulder an upper arm from the elbow on its pad.
        /// </summary>
        private static float Lean(BodyMeasures body, float rest, float restZ, Vector3 grip, FrameGeometry g, float lift)
        {
            BodyMeasures reference = BodyMeasures.Reference;
            float arm = (float)(body.UpperArmM + body.ForearmM);
            float ratio = ShoulderToGrip(reference, ReferenceRestHeightM, 0f, ReferenceLeanDeg, ReferenceGrip) / (float)(reference.UpperArmM + reference.ForearmM);
            float target = ratio * arm * (g.Bar == BarKind.Flat ? 1.06f : 1f);
            if (g.Bar == BarKind.Extensions)
            {
                // The first lean, coming down from upright, that brings the shoulder an upper arm from the elbow on its pad: the
                // elbow then rests on the pad and the forearm lies along the extension to the hand.
                Vector3 elbow = PadElbow(body, g, lift);
                float upper = (float)body.UpperArmM;
                for (float lean = -20f; lean < 70f; lean += 1f)
                {
                    if (ShoulderToGrip(body, rest, restZ, lean + 1f, elbow) <= upper)
                    {
                        float from = lean;
                        float to = lean + 1f;
                        for (int i = 0; i < 16; i++)
                        {
                            float mid = (from + to) * 0.5f;
                            if (ShoulderToGrip(body, rest, restZ, mid, elbow) > upper)
                            {
                                from = mid;
                            }
                            else
                            {
                                to = mid;
                            }
                        }

                        return (from + to) * 0.5f;
                    }
                }

                // The torso cannot bring the shoulder that close (a very short rider): as near to the pad as it gets.
                target = Vector3.Distance(elbow, grip) + upper;
            }

            target = Mathf.Min(target, arm * 0.97f);
            float low = -20f;
            float high = 60f;
            for (int i = 0; i < 24; i++)
            {
                float mid = (low + high) * 0.5f;
                if (ShoulderToGrip(body, rest, restZ, mid, grip) > target)
                {
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }

            return (low + high) * 0.5f;
        }

        private static float ShoulderToGrip(BodyMeasures body, float rest, float restZ, float leanDeg, Vector3 grip)
        {
            Quaternion turn = Quaternion.Euler(leanDeg, 0f, 0f);
            Vector3 bodyAt = new Vector3(0f, rest, restZ) + HipCentre - (turn * HipCentre);
            Vector3 shoulder = bodyAt + (turn * Shoulder(body, Neck(body), 1f));
            return Vector3.Distance(shoulder, grip);
        }

        /// <summary>The saddle's clamp on the seat tube's line (its post goes down into the tube).</summary>
        private static void PlaceSaddle(Transform rider, Vector3 mount)
        {
            Transform? saddle = rider.Find("Bike/Saddle");
            if (saddle != null)
            {
                saddle.localPosition = mount;
            }
        }
    }
}
