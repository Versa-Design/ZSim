#nullable enable
using System;
using UnityEditor;
using UnityEngine;
using ZSim.Unity.Demo;
using Object = UnityEngine.Object;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// Builds the demo rider and bike from primitives and two torus meshes: a diamond frame of thin tubes, spoked
    /// wheels on roll pivots, cranks, chain, a leaning torso with head and helmet, and limb capsules whose anchors
    /// (hips, shoulders, hands, pedals) drive the two-bone solve of <see cref="DemoRiderAvatar"/>. Bike local
    /// space: +z forward, y up, 0.70 m wheels touching y = 0. Materials come by name from the scene builder.
    /// </summary>
    public static class DemoRiderBuilder
    {
        private const string MeshesFolder = "Assets/ZSim/Demo/Meshes";
        private const float WheelRadius = DemoRiderAvatar.WheelDiameterM * 0.5f;
        private const float CrankLength = 0.17f;
        private const float BarHalfWidth = 0.21f;

        private static readonly Vector3 BottomBracket = new Vector3(0f, 0.28f, 0f);
        private static readonly Vector3 RearAxle = new Vector3(0f, WheelRadius, -0.43f);
        private static readonly Vector3 FrontAxle = new Vector3(0f, WheelRadius, 0.60f);
        private static readonly Vector3 HeadTop = new Vector3(0f, 0.93f, 0.38f);
        private static readonly Vector3 HeadBottom = new Vector3(0f, 0.77f, 0.44f);
        private static readonly Vector3 SeatTop = new Vector3(0f, 0.84f, -0.13f);
        private static readonly Vector3 Saddle = new Vector3(0f, 0.96f, -0.17f);
        private static readonly Vector3 StemEnd = new Vector3(0f, 0.98f, 0.50f);

        public static DemoRiderAvatar Build(Transform root, Func<string, Material> material)
        {
            Transform bike = Child(root, "Bike", Vector3.zero);
            Material frame = material("Bike");
            Material rim = material("Rim");

            // Diamond frame, fork, stem and drop bars.
            Tube(bike, "TopTube", SeatTop, HeadTop, 0.017f, frame);
            Tube(bike, "DownTube", BottomBracket, HeadBottom, 0.02f, frame);
            Tube(bike, "SeatTube", BottomBracket, SeatTop, 0.016f, frame);
            Tube(bike, "SeatPost", SeatTop, Saddle, 0.013f, rim);
            Tube(bike, "HeadTube", HeadBottom, HeadTop, 0.02f, frame);
            Tube(bike, "Stem", HeadTop, StemEnd, 0.014f, frame);
            Tube(bike, "Bar", StemEnd + new Vector3(-BarHalfWidth, 0f, 0f), StemEnd + new Vector3(BarHalfWidth, 0f, 0f), 0.013f, frame);
            foreach (int side in new[] { -1, 1 })
            {
                string s = side < 0 ? "L" : "R";
                Tube(bike, "Chainstay" + s, BottomBracket + new Vector3(side * 0.035f, 0f, 0f), RearAxle + new Vector3(side * 0.05f, 0f, 0f), 0.011f, frame);
                Tube(bike, "Seatstay" + s, SeatTop + new Vector3(side * 0.025f, 0f, 0f), RearAxle + new Vector3(side * 0.05f, 0f, 0f), 0.009f, frame);
                Tube(bike, "Fork" + s, HeadBottom + new Vector3(side * 0.03f, 0f, 0f), FrontAxle + new Vector3(side * 0.05f, 0f, 0f), 0.011f, frame);
                Vector3 barEnd = StemEnd + new Vector3(side * BarHalfWidth, 0f, 0f);
                Vector3 hoodEnd = barEnd + new Vector3(0f, 0.01f, 0.11f);
                Tube(bike, "Hood" + s, barEnd, hoodEnd, 0.013f, frame);
                Tube(bike, "Drop" + s, hoodEnd, barEnd + new Vector3(0f, -0.11f, 0.05f), 0.012f, frame);
            }

            Transform leftHand = Child(bike, "HandL", StemEnd + new Vector3(-BarHalfWidth, 0.025f, 0.08f));
            Transform rightHand = Child(bike, "HandR", StemEnd + new Vector3(BarHalfWidth, 0.025f, 0.08f));
            Primitive(bike, "Saddle", PrimitiveType.Cube, Saddle + new Vector3(0f, 0.018f, 0.02f), Quaternion.Euler(-3f, 0f, 0f), new Vector3(0.11f, 0.035f, 0.27f), frame);

            // Chain line: ring on the crank, cassette on the rear hub, two tight runs between them.
            Vector3 chainTopA = BottomBracket + new Vector3(0.045f, 0.09f, 0f);
            Vector3 chainTopB = RearAxle + new Vector3(0.045f, 0.045f, 0f);
            Tube(bike, "ChainTop", chainTopA, chainTopB, 0.004f, rim);
            Tube(bike, "ChainBottom", BottomBracket + new Vector3(0.045f, -0.09f, 0f), RearAxle + new Vector3(0.045f, -0.045f, 0f), 0.004f, rim);

            // Wheels: an empty pivot per axle; the children carry the geometry, rolling is a rotation about the pivot's X.
            Mesh tyre = MeshAsset("WheelTyre", () => ProceduralMeshes.Torus(0.335f, 0.015f, 48, 10));
            Mesh rimMesh = MeshAsset("WheelRim", () => ProceduralMeshes.Torus(0.305f, 0.011f, 48, 8));
            Transform frontPivot = Child(bike, "FrontWheelPivot", FrontAxle);
            Transform rearPivot = Child(bike, "RearWheelPivot", RearAxle);
            BuildWheel(frontPivot, tyre, rimMesh, material("Tyre"), rim);
            BuildWheel(rearPivot, tyre, rimMesh, material("Tyre"), rim);
            Primitive(rearPivot, "Cassette", PrimitiveType.Cylinder, new Vector3(0.045f, 0f, 0f), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.09f, 0.018f, 0.09f), rim);

            // Cranks: arms and pedal anchors turn with the crank pivot; the shoes and pedal bodies stay level (placed by the avatar).
            Transform crank = Child(bike, "CrankPivot", BottomBracket);
            Primitive(crank, "Chainring", PrimitiveType.Cylinder, new Vector3(0.045f, 0f, 0f), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.18f, 0.003f, 0.18f), rim);
            Primitive(crank, "CrankArmR", PrimitiveType.Cube, new Vector3(0.07f, CrankLength * 0.5f, 0f), Quaternion.identity, new Vector3(0.016f, CrankLength, 0.03f), frame);
            Primitive(crank, "CrankArmL", PrimitiveType.Cube, new Vector3(-0.07f, -CrankLength * 0.5f, 0f), Quaternion.identity, new Vector3(0.016f, CrankLength, 0.03f), frame);
            Transform rightPedal = Child(crank, "PedalR", new Vector3(0.125f, CrankLength, 0f));
            Transform leftPedal = Child(crank, "PedalL", new Vector3(-0.125f, -CrankLength, 0f));

            // Body (bobs with the cadence): pelvis, torso leaning forward, head and helmet, hip and shoulder anchors.
            Transform body = Child(root, "Body", new Vector3(0f, 0.95f, 0f));
            var pelvis = new Vector3(0f, 0f, -0.17f);
            var neck = new Vector3(0f, 0.33f, 0.12f);
            Primitive(body, "Pelvis", PrimitiveType.Sphere, pelvis, Quaternion.identity, new Vector3(0.28f, 0.2f, 0.26f), material("Bib"));
            Transform torso = Primitive(body, "Torso", PrimitiveType.Capsule, Vector3.zero, Quaternion.identity, Vector3.one, material("Jersey"));
            DemoRiderAvatar.PlaceCapsule(torso, body.TransformPoint(pelvis + new Vector3(0f, 0.04f, 0f)), body.TransformPoint(neck), 0.15f);
            Primitive(body, "Head", PrimitiveType.Sphere, neck + new Vector3(0f, 0.12f, 0.09f), Quaternion.identity, new Vector3(0.21f, 0.23f, 0.22f), material("Skin"));
            Primitive(body, "Helmet", PrimitiveType.Sphere, neck + new Vector3(0f, 0.155f, 0.08f), Quaternion.Euler(-15f, 0f, 0f), new Vector3(0.26f, 0.21f, 0.3f), material("Helmet"));
            Transform leftHip = Child(body, "HipL", pelvis + new Vector3(-0.09f, 0f, 0.02f));
            Transform rightHip = Child(body, "HipR", pelvis + new Vector3(0.09f, 0f, 0.02f));
            Transform leftShoulder = Child(body, "ShoulderL", neck + new Vector3(-0.17f, -0.03f, 0f));
            Transform rightShoulder = Child(body, "ShoulderR", neck + new Vector3(0.17f, -0.03f, 0f));

            // Limbs: capsules the avatar places every frame, plus the shoes on the pedals and gloves on the hoods.
            Transform limbs = Child(root, "Limbs", Vector3.zero);
            DemoRiderAvatar avatar = root.gameObject.AddComponent<DemoRiderAvatar>();
            var so = new SerializedObject(avatar);
            so.FindProperty("frontWheelPivot").objectReferenceValue = frontPivot;
            so.FindProperty("rearWheelPivot").objectReferenceValue = rearPivot;
            so.FindProperty("crankPivot").objectReferenceValue = crank;
            so.FindProperty("body").objectReferenceValue = body;
            var ankle = new Vector3(0f, 0.075f, -0.03f);
            SetLimb(so.FindProperty("leftLeg"), Shoe(limbs, "ShoeL", material("Helmet"), frame), leftHip, leftPedal, ankle, 0.45f, 0.44f, 0.075f, 0.055f, new Vector3(-0.3f, 0f, 1f), material("Bib"), material("Skin"));
            SetLimb(so.FindProperty("rightLeg"), Shoe(limbs, "ShoeR", material("Helmet"), frame), rightHip, rightPedal, ankle, 0.45f, 0.44f, 0.075f, 0.055f, new Vector3(0.3f, 0f, 1f), material("Bib"), material("Skin"));
            SetLimb(so.FindProperty("leftArm"), Glove(limbs, "GloveL", material("Skin")), leftShoulder, leftHand, Vector3.zero, 0.31f, 0.32f, 0.048f, 0.04f, new Vector3(-0.7f, -1f, 0.1f), material("Jersey"), material("Skin"));
            SetLimb(so.FindProperty("rightArm"), Glove(limbs, "GloveR", material("Skin")), rightShoulder, rightHand, Vector3.zero, 0.31f, 0.32f, 0.048f, 0.04f, new Vector3(0.7f, -1f, 0.1f), material("Jersey"), material("Skin"));
            so.ApplyModifiedPropertiesWithoutUndo();
            return avatar;
        }

        private static void BuildWheel(Transform pivot, Mesh tyre, Mesh rimMesh, Material tyreMaterial, Material rimMaterial)
        {
            MeshObject(pivot, "Tyre", tyre, tyreMaterial);
            MeshObject(pivot, "Rim", rimMesh, rimMaterial);
            Primitive(pivot, "Hub", PrimitiveType.Cylinder, Vector3.zero, Quaternion.Euler(0f, 0f, 90f), new Vector3(0.05f, 0.05f, 0.05f), rimMaterial);
            for (int k = 0; k < 8; k++)
            {
                float a = k * 45f * Mathf.Deg2Rad;
                var dir = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                Tube(pivot, "Spoke" + k, Vector3.zero, dir * 0.30f, 0.0035f, rimMaterial);
            }
        }

        private static Transform Shoe(Transform parent, string name, Material shoe, Material pedal)
        {
            Transform tip = Child(parent, name, Vector3.zero);
            Primitive(tip, "Pedal", PrimitiveType.Cube, Vector3.zero, Quaternion.identity, new Vector3(0.09f, 0.014f, 0.07f), pedal);
            Primitive(tip, "Shoe", PrimitiveType.Cube, new Vector3(0f, 0.032f, 0.06f), Quaternion.identity, new Vector3(0.085f, 0.05f, 0.26f), shoe);
            return tip;
        }

        private static Transform Glove(Transform parent, string name, Material skin)
        {
            Transform tip = Child(parent, name, Vector3.zero);
            Primitive(tip, "Hand", PrimitiveType.Sphere, new Vector3(0f, 0.01f, 0f), Quaternion.identity, new Vector3(0.08f, 0.06f, 0.1f), skin);
            return tip;
        }

        private static void SetLimb(SerializedProperty limb, Transform tip, Transform root, Transform end, Vector3 endOffset, float upperLength, float lowerLength, float upperRadius, float lowerRadius, Vector3 pole, Material upperMaterial, Material lowerMaterial)
        {
            Transform parent = tip.parent;
            Transform upper = Primitive(parent, tip.name + " Upper", PrimitiveType.Capsule, Vector3.zero, Quaternion.identity, Vector3.one, upperMaterial);
            Transform lower = Primitive(parent, tip.name + " Lower", PrimitiveType.Capsule, Vector3.zero, Quaternion.identity, Vector3.one, lowerMaterial);
            limb.FindPropertyRelative("Root").objectReferenceValue = root;
            limb.FindPropertyRelative("End").objectReferenceValue = end;
            limb.FindPropertyRelative("EndOffsetLocal").vector3Value = endOffset;
            limb.FindPropertyRelative("Upper").objectReferenceValue = upper;
            limb.FindPropertyRelative("Lower").objectReferenceValue = lower;
            limb.FindPropertyRelative("Tip").objectReferenceValue = tip;
            limb.FindPropertyRelative("UpperLengthM").floatValue = upperLength;
            limb.FindPropertyRelative("LowerLengthM").floatValue = lowerLength;
            limb.FindPropertyRelative("UpperRadiusM").floatValue = upperRadius;
            limb.FindPropertyRelative("LowerRadiusM").floatValue = lowerRadius;
            limb.FindPropertyRelative("PoleLocal").vector3Value = pole;
        }

        /// <summary>A generated mesh saved under Assets/ZSim/Demo/Meshes so the scene can reference it; refreshed in place to keep its GUID.</summary>
        private static Mesh MeshAsset(string name, Func<Mesh> make)
        {
            if (!AssetDatabase.IsValidFolder(MeshesFolder))
            {
                AssetDatabase.CreateFolder("Assets/ZSim/Demo", "Meshes");
            }

            string path = MeshesFolder + "/" + name + ".asset";
            Mesh fresh = make();
            fresh.name = name;
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(fresh, path);
                return fresh;
            }

            EditorUtility.CopySerialized(fresh, existing);
            Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        /// <summary>A cylinder primitive (2 units tall along Y) stretched between two local points of the parent.</summary>
        private static Transform Tube(Transform parent, string name, Vector3 from, Vector3 to, float radius, Material material)
        {
            Vector3 dir = to - from;
            float length = Mathf.Max(dir.magnitude, 0.01f);
            return Primitive(parent, name, PrimitiveType.Cylinder, (from + to) * 0.5f, Quaternion.FromToRotation(Vector3.up, dir / length), new Vector3(radius * 2f, length * 0.5f, radius * 2f), material);
        }

        private static Transform MeshObject(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        private static Transform Child(Transform parent, string name, Vector3 localPosition)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            return go.transform;
        }

        private static Transform Primitive(Transform parent, string name, PrimitiveType type, Vector3 localPosition, Quaternion localRotation, Vector3 localScale, Material material)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = localScale;
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            return go.transform;
        }
    }
}
