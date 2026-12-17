#nullable enable
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ZSim.Core.Garage;
using ZSim.Unity.Avatars;

namespace ZSim.Unity.Tests.Editor
{
    /// <summary>The bikes built in code: frames of six families in five sizes, wheels, cranks and saddles.</summary>
    public class BikeBuilderEditModeTests
    {
        private const int BikeBudget = 9000;

        private static ItemCatalog Catalog => ItemCatalog.BuiltIn;

        [Test]
        public void EveryFrameBuildsOnceWithinBudgetAndClearOfTheGround()
        {
            foreach (FrameFamily family in (FrameFamily[])Enum.GetValues(typeof(FrameFamily)))
            {
                foreach (FrameSize size in (FrameSize[])Enum.GetValues(typeof(FrameSize)))
                {
                    Mesh frame = BikeBuilder.Frame(family, size);
                    string who = family + " " + size;
                    Assert.That(BikeBuilder.Frame(family, size), Is.SameAs(frame), who + ": made once");
                    Assert.That(frame.name, Does.Contain(family.ToString()));
                    Assert.That(Triangles(frame), Is.InRange(600, 4500), who + " triangles");
                    Assert.That(frame.bounds.min.y, Is.GreaterThan(0.15f), who + ": nothing hangs near the ground");
                    Assert.That(frame.bounds.size.z, Is.InRange(1.0f, 1.9f), who + " length");
                    Assert.That(frame.bounds.size.x, Is.InRange(0.3f, 0.85f), who + " width (the bar)");
                }
            }
        }

        [Test]
        public void EveryBikeOfTheCatalogueIsAboutEightThousandTriangles()
        {
            foreach (CatalogItem frame in Catalog.Of(ItemCategory.Frame))
            {
                foreach (CatalogItem wheels in Catalog.Of(ItemCategory.Wheels))
                {
                    foreach (string tyre in frame.AllowedTyres)
                    {
                        BikeLook look = BikeLook.For(new AvatarConfig { Frame = frame.Id, Wheels = wheels.Id, Tyres = tyre }, Catalog, 1.75);
                        int triangles = Triangles(BikeBuilder.Frame(look.Family, look.Size)) + Triangles(BikeBuilder.Wheel(look, false))
                            + Triangles(BikeBuilder.Wheel(look, true)) + Triangles(BikeBuilder.Crank(look.Crank, look.CrankLengthM)) + Triangles(BikeBuilder.Saddle(look.Saddle));
                        if (tyre == frame.AllowedTyres[0])
                        {
                            Debug.Log("[ZSim] bike " + frame.Id + " " + wheels.Id + " " + tyre + ": " + triangles + " triangles (frame "
                                + Triangles(BikeBuilder.Frame(look.Family, look.Size)) + ", wheels " + Triangles(BikeBuilder.Wheel(look, false)) + " and "
                                + Triangles(BikeBuilder.Wheel(look, true)) + ", crank " + Triangles(BikeBuilder.Crank(look.Crank, look.CrankLengthM))
                                + ", saddle " + Triangles(BikeBuilder.Saddle(look.Saddle)) + ")");
                        }

                        Assert.That(triangles, Is.LessThanOrEqualTo(BikeBudget), frame.Id + " " + wheels.Id + " " + tyre);
                    }
                }
            }
        }

        [Test]
        public void TheWheelsAreRoundAtTheirTyresSize()
        {
            foreach (CatalogItem frame in Catalog.Of(ItemCategory.Frame))
            {
                foreach (string tyre in frame.AllowedTyres)
                {
                    BikeLook look = BikeLook.For(new AvatarConfig { Frame = frame.Id, Tyres = tyre }, Catalog, 1.75);
                    foreach (bool rear in new[] { false, true })
                    {
                        Bounds b = BikeBuilder.Wheel(look, rear).bounds;
                        string who = frame.Id + " " + tyre + (rear ? " rear" : " front");
                        float radius = (float)look.WheelDiameterM * 0.5f;
                        float knobs = look.Tread == TyreTread.Knobby ? 0.0055f : 0.0016f;
                        Assert.That(b.extents.y, Is.InRange(radius - 0.002f, radius + knobs), who + ": rolls at its tyre's size");
                        Assert.That(b.extents.z, Is.EqualTo(b.extents.y).Within(0.003f), who + " round");
                        Assert.That(b.center.magnitude, Is.LessThan(0.02f), who + ": on its axle");
                    }
                }
            }

            BikeLook disc = BikeLook.For(new AvatarConfig { Frame = "frame_tt", Wheels = "wheels_disc" }, Catalog, 1.75);
            Assert.That(BikeBuilder.Wheel(disc, true).name, Does.Contain("disc"));
            Assert.That(BikeBuilder.Wheel(disc, false).name, Does.Contain("80 mm"));
        }

        [Test]
        public void TheCrankReachesItsLengthAndTheSaddleTopsItsClamp()
        {
            foreach (CrankKind kind in (CrankKind[])Enum.GetValues(typeof(CrankKind)))
            {
                foreach (double length in new[] { 0.165, 0.175 })
                {
                    Bounds b = BikeBuilder.Crank(kind, length).bounds;
                    Assert.That(b.max.y, Is.InRange((float)length + 0.005f, (float)length + 0.02f), kind + " " + length + ": the right arm up to its pedal");
                    Assert.That(b.min.y, Is.InRange(-(float)length - 0.02f, -(float)length - 0.005f), kind + " " + length + ": the left arm down to its pedal");
                }
            }

            foreach (SaddleKind kind in (SaddleKind[])Enum.GetValues(typeof(SaddleKind)))
            {
                Mesh saddle = BikeBuilder.Saddle(kind);
                float top = float.MinValue;
                foreach (Vector3 v in saddle.vertices)
                {
                    if (Mathf.Abs(v.z) < 0.05f && Mathf.Abs(v.x) < 0.02f)
                    {
                        top = Mathf.Max(top, v.y);
                    }
                }

                Assert.That(top, Is.EqualTo(BikeBuilder.SaddleTopM).Within(0.006f), kind + ": the top over the clamp where the hips expect it");
                Assert.That(saddle.bounds.min.y, Is.LessThan(-0.35f), kind + ": the post reaches down into the seat tube");
            }
        }

        [Test]
        public void TheGripsAndPadsAreOnTheBar()
        {
            foreach (FrameFamily family in (FrameFamily[])Enum.GetValues(typeof(FrameFamily)))
            {
                foreach (FrameSize size in new[] { FrameSize.XS, FrameSize.XL })
                {
                    FrameGeometry g = FrameGeometry.For(family, size);
                    Vector3[] vertices = BikeBuilder.Frame(family, size).vertices;
                    string who = family + " " + size;
                    foreach (float side in new[] { -1f, 1f })
                    {
                        var grip = new Vector3(side * (float)g.GripHalfWidthM, (float)g.Grip.Y, (float)g.Grip.Z);
                        Assert.That(Nearest(vertices, grip), Is.LessThan(0.035f), who + ": a hand's grip on the bar");
                        if (g.ElbowPad.HasValue)
                        {
                            var pad = new Vector3(side * (float)g.PadHalfWidthM, (float)g.ElbowPad.Value.Y, (float)g.ElbowPad.Value.Z);
                            Assert.That(Nearest(vertices, pad), Is.LessThan(0.03f), who + ": an elbow's pad");
                        }
                    }
                }
            }
        }

        [Test]
        public void EveryFrameColourHasOneSharedMaterial()
        {
            var seen = new HashSet<Material>();
            for (int i = 0; i < Catalog.FrameColours.Count; i++)
            {
                BikeLook look = BikeLook.For(new AvatarConfig { FrameColour = i }, Catalog, 1.75);
                Material? material = BikePaints.Material(look.FrameColour, look.Accent);
                Assert.That(material, Is.Not.Null);
                Assert.That(BikePaints.Material(look.FrameColour, look.Accent), Is.SameAs(material));
                Assert.That(material!.shader.name, Is.EqualTo("ZSim/Rider/Paint"));
                Assert.That(seen.Add(material), Is.True, Catalog.FrameColours[i]);
            }
        }

        private static int Triangles(Mesh mesh) => (int)(mesh.GetIndexCount(0) / 3);

        private static float Nearest(Vector3[] vertices, Vector3 point)
        {
            float best = float.MaxValue;
            foreach (Vector3 v in vertices)
            {
                best = Mathf.Min(best, (v - point).magnitude);
            }

            return best;
        }
    }
}
