#nullable enable
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ZSim.Core.Garage;
using ZSim.Unity.Avatars;

namespace ZSim.Unity.Tests.Editor
{
    /// <summary>The helmets built in code: one per catalogue item, sized round the head, within budget.</summary>
    public class HelmetBuilderEditModeTests
    {
        private const int Lod0Budget = 9000;

        [Test]
        public void EveryCatalogueHelmetHasItsOwnStyle()
        {
            var seen = new HashSet<HelmetStyle>();
            foreach (CatalogItem item in ItemCatalog.BuiltIn.Of(ItemCategory.Helmet))
            {
                HelmetStyle style = HelmetBuilder.StyleFor(item.Id);
                Assert.That(seen.Add(style), Is.True, item.Id + " has a style of its own");
            }

            Assert.That(seen, Is.EquivalentTo(new List<HelmetStyle>(HelmetBuilder.Styles) { HelmetStyle.None }));
            Assert.That(HelmetBuilder.Build(HelmetStyle.None), Is.Null);
        }

        [Test]
        public void EveryHelmetBuildsWithinBudgetClearOfTheHeadAndSymmetric()
        {
            foreach (HelmetStyle style in HelmetBuilder.Styles)
            {
                HelmetStats stats = HelmetBuilder.Measure(style);
                Debug.Log("[ZSim] helmet " + style + ": " + stats.Triangles + " triangles, clearance " + (stats.MinClearanceM * 1000f).ToString("0.0") + " mm, "
                    + (stats.Bounds.size.z * 100f).ToString("0.0") + " x " + (stats.Bounds.size.x * 100f).ToString("0.0") + " cm");
                Assert.That(stats.Triangles, Is.InRange(1000, Lod0Budget), style + " triangles");
                Assert.That(stats.MinClearanceM, Is.GreaterThanOrEqualTo(0.003f), style + " clears the head by 3 mm");
                Assert.That(Mathf.Abs(stats.Bounds.center.x), Is.LessThan(0.001f), style + " is symmetric");
                Assert.That(stats.Bounds.size.x, Is.InRange(0.17f, 0.24f), style + " width");
            }
        }

        [Test]
        public void ShapesMatchTheirKind()
        {
            foreach (HelmetStyle style in new[] { HelmetStyle.Road, HelmetStyle.Climber, HelmetStyle.Aero, HelmetStyle.Gravel })
            {
                HelmetStats stats = HelmetBuilder.Measure(style);
                Assert.That(stats.Bounds.size.z, Is.InRange(0.25f, 0.29f), style + " length");
                Assert.That(stats.Bounds.size.x, Is.InRange(0.19f, 0.23f), style + " width");
            }

            Assert.That(HelmetBuilder.Measure(HelmetStyle.TimeTrialLong).Bounds.size.z, Is.GreaterThan(0.40f), "the long tail");
            Assert.That(HelmetBuilder.Measure(HelmetStyle.TimeTrialShort).Bounds.size.z, Is.InRange(0.30f, 0.38f), "the short tail");
            Assert.That(HelmetBuilder.Measure(HelmetStyle.Trail).Bounds.max.z, Is.GreaterThan(HelmetBuilder.Measure(HelmetStyle.Road).Bounds.max.z + 0.02f), "the trail peak");
        }

        [Test]
        public void VentedHelmetsHaveOpeningsAndClosedOnesFew()
        {
            HelmetStats road = HelmetBuilder.Measure(HelmetStyle.Road);
            HelmetStats climber = HelmetBuilder.Measure(HelmetStyle.Climber);
            Assert.That(road.Vents, Is.GreaterThanOrEqualTo(12));
            Assert.That(road.VentEdges, Is.GreaterThan(200), "the road vents are cut through");
            Assert.That(climber.Vents, Is.GreaterThan(road.Vents), "the climbing helmet has more vents");
            Assert.That(HelmetBuilder.Measure(HelmetStyle.Aero).Vents, Is.LessThanOrEqualTo(6));
            Assert.That(HelmetBuilder.Measure(HelmetStyle.Hairnet).Vents, Is.EqualTo(0));
        }

        [Test]
        public void TheRidingHeadIsWithinBudgetAndEveryHelmetClearsIt()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            GearMesh head = HeadBuilder.Gear();
            Debug.Log("[ZSim] rider head: " + head.TriangleCount + " triangles in " + watch.ElapsedMilliseconds + " ms");
            Assert.That(head.TriangleCount, Is.InRange(3000, 5000), "finer in the face");
            Mesh mesh = head.ToMesh("test");
            Assert.That(mesh.bounds.size.x, Is.InRange(0.15f, 0.18f), "ear to ear");
            Assert.That(mesh.bounds.max.y, Is.InRange(0.11f, 0.13f), "the crown");
            Object.DestroyImmediate(mesh);

            // The rider's neck leans back to the torso: it may bring no helmet part closer than 2 mm unless the C1 head was
            // already that close (the straps lie on the skin under the ears).
            var margins = new Dictionary<HelmetStyle, float>();
            foreach (HelmetStyle style in HelmetBuilder.Styles)
            {
                watch.Restart();
                GearMesh gear = HelmetBuilder.Gear(style, out _);
                long ms = watch.ElapsedMilliseconds;
                float worst = float.MaxValue;
                Vector3 where = Vector3.zero;
                for (int i = 0; i < gear.VertexCount; i++)
                {
                    Vector3 p = gear.PositionOf(i);
                    float margin = HeadBuilder.Distance(p) - Mathf.Min(HeadShape.Distance(p), 0.002f);
                    if (margin < worst)
                    {
                        worst = margin;
                        where = p;
                    }
                }

                Debug.Log("[ZSim] helmet " + style + " built in " + ms + " ms; the riding neck's worst margin " + (worst * 1000f).ToString("0.0") + " mm at " + where.ToString("F3"));
                margins.Add(style, worst);
            }

            foreach (KeyValuePair<HelmetStyle, float> margin in margins)
            {
                Assert.That(margin.Value, Is.GreaterThanOrEqualTo(-0.0005f), margin.Key + " clears the riding neck");
            }
        }

        [Test]
        public void NormalsAreReal()
        {
            // Unity's normalized returns zero for vectors under 1e-5, which once left the shell with flat normals.
            Mesh mesh = HelmetBuilder.Gear(HelmetStyle.Road, out _).ToMesh("test");
            Vector3[] normals = mesh.normals;
            int flat = 0;
            foreach (Vector3 normal in normals)
            {
                Assert.That(normal.magnitude, Is.EqualTo(1f).Within(1e-3f));
                flat += normal == Vector3.up ? 1 : 0;
            }

            Assert.That(flat, Is.LessThan(normals.Length / 50), "few normals point straight up");
            Object.DestroyImmediate(mesh);
        }
    }
}
