#nullable enable
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ZSim.Core.Garage;
using ZSim.Core.Profiles;
using ZSim.Unity.Avatars;

namespace ZSim.Unity.Tests.Editor
{
    /// <summary>The skinned body: within budget, two bones a vertex at most, closed parts facing out; its parts
    /// tagged for the kit shader.</summary>
    public class BodyBuilderEditModeTests
    {
        /// <summary>The body's share of the 12 k body budget once the head (3.4 k) is counted.</summary>
        private const int Budget = 8600;

        [Test]
        public void EveryBodyIsWithinBudgetWithTwoBonesAVertex()
        {
            foreach (Sex sex in new[] { Sex.Male, Sex.Female })
            {
                foreach (BodyBuild build in new[] { BodyBuild.Slim, BodyBuild.Athletic, BodyBuild.Heavy })
                {
                    Mesh mesh = BodyBuilder.Build(sex, build, Skeleton());
                    int triangles = 0;
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        int count = (int)mesh.GetIndexCount(s) / 3;
                        Assert.That(count, Is.GreaterThan(0), sex + " " + build + " sub-mesh " + s);
                        triangles += count;
                    }

                    Debug.Log("[ZSim] body " + sex + " " + build + ": " + triangles + " triangles, " + mesh.vertexCount + " vertices");
                    Assert.That(mesh.subMeshCount, Is.EqualTo(1), "one sub-mesh for the kit shader");
                    Assert.That(triangles, Is.InRange(3000, Budget));
                    Assert.That(mesh.bindposes.Length, Is.EqualTo(BodyBuilder.BonePaths.Length));
                    foreach (BoneWeight w in mesh.boneWeights)
                    {
                        Assert.That(w.weight0 + w.weight1, Is.EqualTo(1f).Within(1e-4f));
                        Assert.That(w.weight2 + w.weight3, Is.EqualTo(0f));
                        Assert.That(w.boneIndex0, Is.InRange(0, BodyBuilder.BonePaths.Length - 1));
                        Assert.That(w.boneIndex1, Is.InRange(0, BodyBuilder.BonePaths.Length - 1));
                    }

                    Object.DestroyImmediate(mesh);
                }
            }
        }

        [Test]
        public void EveryVertexSaysWhichPartItIsForTheKitShader()
        {
            Mesh mesh = BodyBuilder.Build(Sex.Female, BodyBuild.Athletic, Skeleton());
            var parts = new List<Vector2>();
            var places = new List<Vector3>();
            mesh.GetUVs(1, parts);
            mesh.GetUVs(0, places);
            Assert.That(parts, Has.Count.EqualTo(mesh.vertexCount));
            Assert.That(places, Has.Count.EqualTo(mesh.vertexCount));
            var seen = new HashSet<int>();
            float armMost = 0f;
            foreach (Vector2 part in parts)
            {
                seen.Add(Mathf.RoundToInt(part.x));
                Assert.That(part.y, Is.InRange(0f, 1f));
                if (Mathf.RoundToInt(part.x) == RiderKit.Arm)
                {
                    armMost = Mathf.Max(armMost, part.y);
                }
            }

            Assert.That(seen, Is.EquivalentTo(new[] { RiderKit.Torso, RiderKit.Seat, RiderKit.Thigh, RiderKit.Calf, RiderKit.Arm, RiderKit.Hand }));
            Assert.That(armMost, Is.EqualTo(1f).Within(1e-4f), "the arm runs from the shoulder to the wrist");
            Object.DestroyImmediate(mesh);
        }

        [Test]
        public void TheKitShaderLoadsFromResources()
        {
            Material? material = RiderKit.SharedMaterial;
            Assert.That(material, Is.Not.Null);
            Assert.That(material!.shader.name, Is.EqualTo("ZSim/Rider/Kit"));
            Assert.That(material.shader.isSupported, Is.True);
            foreach (string property in new[] { "_KitMain", "_KitSecond", "_KitTrim", "_Bib", "_Sock", "_SockStripe", "_Shoe", "_Glove", "_Skin", "_KitShape", "_KitCut" })
            {
                Assert.That(material.HasProperty(property), Is.True, property);
            }
        }

        [Test]
        public void ThePartsFaceOutwardsAsUnitysOwnSphereDoes()
        {
            GameObject primitive = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            float sphereSign = Mathf.Sign(SignedVolume(primitive.GetComponent<MeshFilter>().sharedMesh));
            Object.DestroyImmediate(primitive);
            Mesh body = BodyBuilder.Build(Sex.Male, BodyBuild.Athletic, Skeleton());
            Assert.That(Mathf.Sign(SignedVolume(body)), Is.EqualTo(sphereSign), "the body winds like the sphere");
            Object.DestroyImmediate(body);
        }

        [Test]
        public void AFemaleAndAHeavyBodyHaveTheirOwnShapes()
        {
            Matrix4x4[] skeleton = Skeleton();
            Mesh male = BodyBuilder.Build(Sex.Male, BodyBuild.Athletic, skeleton);
            Mesh female = BodyBuilder.Build(Sex.Female, BodyBuild.Athletic, skeleton);
            Mesh heavy = BodyBuilder.Build(Sex.Male, BodyBuild.Heavy, skeleton);
            // The chest and belly bands of the stand-in torso (unit y 0.35 to 0.6 and -0.45 to 0.05, scaled 0.205 about y 1).
            Assert.That(MostForward(female, 1.07f, 1.12f), Is.GreaterThan(MostForward(male, 1.07f, 1.12f) + 0.015f), "the bust");
            Assert.That(MostForward(heavy, 0.91f, 1.01f), Is.GreaterThan(MostForward(male, 0.91f, 1.01f) + 0.015f), "the belly");
            Object.DestroyImmediate(male);
            Object.DestroyImmediate(female);
            Object.DestroyImmediate(heavy);
        }

        /// <summary>A stand-in skeleton: the torso upright at the origin, the other bones well apart.</summary>
        private static Matrix4x4[] Skeleton()
        {
            var bones = new Matrix4x4[BodyBuilder.BonePaths.Length];
            bones[0] = Matrix4x4.TRS(new Vector3(0f, 1f, 0f), Quaternion.identity, new Vector3(0.3f, 0.205f, 0.3f));
            bones[1] = Matrix4x4.TRS(new Vector3(0f, 0.8f, -0.05f), Quaternion.identity, new Vector3(0.28f, 0.2f, 0.26f));
            for (int i = 2; i < bones.Length; i++)
            {
                var place = new Vector3(i * 0.5f, 0f, 2f);
                bones[i] = i >= 10 ? Matrix4x4.Translate(place) : Matrix4x4.TRS(place, Quaternion.identity, new Vector3(0.12f, 0.22f, 0.12f));
            }

            return bones;
        }

        /// <summary>The furthest point forward of the torso between two heights (the stand-in torso faces +z), m.</summary>
        private static float MostForward(Mesh mesh, float yMin, float yMax)
        {
            float most = float.MinValue;
            foreach (Vector3 v in mesh.vertices)
            {
                if (Mathf.Abs(v.x) < 0.3f && v.z < 1f && v.y >= yMin && v.y <= yMax)
                {
                    most = Mathf.Max(most, v.z);
                }
            }

            return most;
        }

        /// <summary>The signed volume of all sub-meshes together (each part of the body is closed).</summary>
        private static float SignedVolume(Mesh mesh)
        {
            Vector3[] v = mesh.vertices;
            float volume = 0f;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                int[] t = mesh.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                {
                    volume += Vector3.Dot(v[t[i]], Vector3.Cross(v[t[i + 1]], v[t[i + 2]]));
                }
            }

            return volume;
        }
    }
}
