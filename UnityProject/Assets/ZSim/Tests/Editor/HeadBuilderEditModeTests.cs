#nullable enable
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ZSim.Core.Garage;
using ZSim.Core.Profiles;
using ZSim.Unity.Avatars;

namespace ZSim.Unity.Tests.Editor
{
    /// <summary>The head's details: every look builds within budget, hair stays inside the helmets, the face
    /// presets leave the skull alone, glasses sit clear of the face, and one mesh serves every look of the same shape.</summary>
    public class HeadBuilderEditModeTests
    {
        /// <summary>The head with its hair, cap and glasses (the C2 head was 3.4 k).</summary>
        private const int Budget = 7000;

        private static ItemCatalog Catalog => ItemCatalog.BuiltIn;

        [Test]
        public void EveryHairstyleBuildsWithinBudgetWithAndWithoutAHelmet()
        {
            HeadBuilder.Gear();
            int most = 0;
            var total = System.Diagnostics.Stopwatch.StartNew();
            int built = 0;
            foreach (CatalogItem hair in Catalog.Of(ItemCategory.Hair))
            {
                foreach (string helmet in new[] { "helmet_road", "helmet_none" })
                {
                    foreach (string cap in new[] { "cap_none", "cap_white" })
                    {
                        HeadMesh head = HeadBuilder.Head(HeadLook.For(new AvatarConfig { Hair = hair.Id, Helmet = helmet, Cap = cap, Glasses = "glasses_shield_red" }, Sex.Female, Catalog));
                        built++;
                        most = Mathf.Max(most, head.TriangleCount);
                        Assert.That(head.TriangleCount, Is.LessThanOrEqualTo(Budget), hair.Id + " " + helmet + " " + cap);
                    }
                }
            }

            float each = total.ElapsedMilliseconds / (float)built;
            Debug.Log("[ZSim] head with hair, cap and glasses: at most " + most + " triangles, " + each.ToString("0.0") + " ms each once the grid is made");
            Assert.That(each, Is.LessThan(40f), "quick enough to build the field's heads at the ride's first step");
        }

        [Test]
        public void HairAndCapUnderAHelmetStayClearOfEveryPartOfIt()
        {
            foreach (CatalogItem helmet in Catalog.Of(ItemCategory.Helmet))
            {
                if (helmet.IsNone)
                {
                    continue;
                }

                GearMesh gear = HelmetBuilder.Gear(HelmetBuilder.StyleFor(helmet.Id), out _);
                var looks = new List<HeadLook>();
                foreach (CatalogItem hair in Catalog.Of(ItemCategory.Hair))
                {
                    looks.Add(HeadLook.For(new AvatarConfig { Hair = hair.Id, Helmet = helmet.Id }, Sex.Male, Catalog));
                    looks.Add(HeadLook.For(new AvatarConfig { Hair = hair.Id, Helmet = helmet.Id, Cap = "cap_kit" }, Sex.Female, Catalog));
                }

                // Each part of the helmet against the hair below it: no closer than it was to the bare head, less 0.5 mm, or 1 mm.
                float worst = float.MaxValue;
                Vector3 where = Vector3.zero;
                for (int i = 0; i < gear.VertexCount; i++)
                {
                    Vector3 v = gear.PositionOf(i);
                    float d = HeadShape.Distance(v);
                    if (d > 0.02f)
                    {
                        continue;
                    }

                    Vector3 q = HeadShape.Project(v, 0f);
                    float lift = 0f;
                    foreach (HeadLook look in looks)
                    {
                        lift = Mathf.Max(lift, HeadDetails.Lift(q, look));
                    }

                    float margin = (d - lift) - Mathf.Min(d - 0.0005f, 0.001f);
                    if (lift > 0f && margin < worst)
                    {
                        worst = margin;
                        where = v;
                    }
                }

                Debug.Log("[ZSim] " + helmet.Id + " over the hair: worst margin " + (worst * 1000f).ToString("0.0") + " mm at " + where.ToString("F3"));
                Assert.That(worst, Is.GreaterThanOrEqualTo(0f), helmet.Id + " clears the hair at " + where.ToString("F3"));
            }
        }

        [Test]
        public void TheFacesShapeOnlyBelowTheBrowAndDifferThere()
        {
            HeadMesh even = HeadBuilder.Head(HeadLook.For(new AvatarConfig { Hair = "hair_bald", Glasses = "glasses_none" }, Sex.Male, Catalog));
            GearMesh bare = HeadBuilder.Gear();
            int grid = bare.VertexCount;
            foreach (Sex sex in new[] { Sex.Male, Sex.Female })
            {
                foreach (CatalogItem face in Catalog.Of(ItemCategory.Face))
                {
                    HeadMesh other = HeadBuilder.Head(HeadLook.For(new AvatarConfig { Hair = "hair_bald", Glasses = "glasses_none", Face = face.Id }, sex, Catalog));
                    float above = 0f;
                    float below = 0f;
                    for (int i = 0; i < grid; i++)
                    {
                        float moved = (other.PositionOf(i) - even.PositionOf(i)).magnitude;
                        if (bare.PositionOf(i).y > HeadDetails.FaceTopM)
                        {
                            above = Mathf.Max(above, moved);
                        }
                        else
                        {
                            below = Mathf.Max(below, moved);
                        }
                    }

                    Assert.That(above, Is.LessThan(1e-5f), sex + " " + face.Id + " leaves the skull (and the helmets' fit) as it is");
                    if (face.Id != "face_1" || sex == Sex.Female)
                    {
                        Assert.That(below, Is.GreaterThan(0.0015f), sex + " " + face.Id + " has a face of its own");
                    }

                    Assert.That(below, Is.LessThan(0.012f), sex + " " + face.Id + " stays a face");
                }
            }
        }

        [Test]
        public void GlassesSitClearOfTheFace()
        {
            foreach (CatalogItem glasses in Catalog.Of(ItemCategory.Glasses))
            {
                if (glasses.IsNone)
                {
                    continue;
                }

                foreach (CatalogItem face in Catalog.Of(ItemCategory.Face))
                {
                    Mesh mesh = HeadBuilder.Head(HeadLook.For(new AvatarConfig { Glasses = glasses.Id, Face = face.Id }, Sex.Male, Catalog)).ToMesh("test");
                    var parts = new List<Vector2>();
                    mesh.GetUVs(1, parts);
                    Vector3[] vertices = mesh.vertices;
                    int lens = 0;
                    int frame = 0;
                    float closest = float.MaxValue;
                    Vector3 where = Vector3.zero;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        int part = Mathf.RoundToInt(parts[i].x);
                        if (part == RiderKit.GlassesLens || part == RiderKit.GlassesFrame)
                        {
                            lens += part == RiderKit.GlassesLens ? 1 : 0;
                            frame += part == RiderKit.GlassesFrame ? 1 : 0;
                            float d = HeadBuilder.Distance(vertices[i]);
                            if (d < closest)
                            {
                                closest = d;
                                where = vertices[i];
                            }
                        }
                    }

                    Assert.That(lens, Is.GreaterThan(0), glasses.Id + " has lenses");
                    Assert.That(frame, Is.GreaterThan(0), glasses.Id + " has a frame");
                    Assert.That(closest, Is.GreaterThan(0.0008f), glasses.Id + " on " + face.Id + " clears the face at " + where.ToString("F3"));
                    Object.DestroyImmediate(mesh);
                }
            }
        }

        [Test]
        public void HairAtTheBackLiesClearOfTheNeck()
        {
            foreach (string hair in new[] { "hair_bun", "hair_ponytail", "hair_braid", "hair_long" })
            {
                Mesh mesh = HeadBuilder.Head(HeadLook.For(new AvatarConfig { Hair = hair }, Sex.Female, Catalog)).ToMesh("test");
                var colours = new List<Color>();
                mesh.GetColors(colours);
                Vector3[] vertices = mesh.vertices;
                float closest = float.MaxValue;
                int pieces = 0;
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (colours[i].r > 0.5f && vertices[i].z < -0.13f)
                    {
                        pieces++;
                        closest = Mathf.Min(closest, HeadBuilder.Distance(vertices[i]));
                    }
                }

                Debug.Log("[ZSim] " + hair + ": the hanging hair is " + (closest * 1000f).ToString("0.0") + " mm off the neck at the closest");
                if (hair != "hair_bun")
                {
                    Assert.That(pieces, Is.GreaterThan(0), hair + " lies over the top of the back");
                    Assert.That(closest, Is.GreaterThan(0.002f), hair + " clears the neck");
                }

                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void LooksOfTheSameShapeShareOneMesh()
        {
            Mesh reference = HeadBuilder.Build(HeadLook.For(AvatarConfig.Reference(), Sex.Male, Catalog));
            Mesh recoloured = HeadBuilder.Build(HeadLook.For(new AvatarConfig { HairColour = 7, SkinTone = 6, Glasses = "glasses_wrap_mirror" }, Sex.Male, Catalog));
            Assert.That(recoloured, Is.SameAs(reference));
            Assert.That(HeadBuilder.Build(), Is.SameAs(reference));
            int before = HeadBuilder.CachedMeshes;
            Mesh bun = HeadBuilder.Build(HeadLook.For(new AvatarConfig { Hair = "hair_bun", Face = "face_6" }, Sex.Female, Catalog));
            Assert.That(bun, Is.Not.SameAs(reference));
            Assert.That(HeadBuilder.CachedMeshes, Is.LessThanOrEqualTo(before + 1));
        }

        [Test]
        public void TheKitShaderHasTheHeadsProperties()
        {
            Material? material = RiderKit.SharedMaterial;
            Assert.That(material, Is.Not.Null);
            Assert.That(material!.shader.isSupported, Is.True);
            foreach (string property in new[] { "_Hair", "_HairShape", "_Cap", "_GlassesFrame", "_GlassesLens", "_Face" })
            {
                Assert.That(material.HasProperty(property), Is.True, property);
            }
        }
    }
}
