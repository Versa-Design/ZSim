#nullable enable
using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;
using ZSim.Unity.World;

namespace ZSim.Unity.Tests.Editor
{
    /// <summary>
    /// The ground of the built hero worlds: no ground above the asphalt, fence posts and spectators on the
    /// ground. Each world is built once, as a ride builds it, and measured against its own meshes.
    /// </summary>
    public sealed class WorldGroundEditModeTests
    {
        private const int Seed = 20261016;

        private readonly Dictionary<string, Built> worlds = new Dictionary<string, Built>();

        private sealed class Built
        {
            public GameObject Root = null!;
            public GameObject Rider = null!;
            public TriangleGrid Ground = null!;
            public NetworkWorld.Result Result = null!;
            public List<Vector3> PostFeet = new List<Vector3>();
            public List<Vector3> RailEnds = new List<Vector3>();
        }

        /// <summary>No guard rail within 25 m (two radii) of a turn at a place, both ends of every span tested.</summary>
        [TestCase("w1")]
        [TestCase("w2")]
        public void NoGuardRailWithin25MetresOfAPlaceTurn(string worldId)
        {
            Built built = Build(worldId);
            HeroWorlds.TryGet(worldId, out HeroWorld? world);
            int near = 0;
            var report = new System.Text.StringBuilder();
            foreach (WorldPlaceTurn turn in world!.Network.PlaceTurns)
            {
                float reach = Mathf.Max(WorldContext.RailClearOfTurnM, (float)turn.RadiusM * 2f) - 0.01f;
                foreach (Vector3 end in built.RailEnds)
                {
                    float dx = end.x - (float)turn.X;
                    float dz = end.z - (float)turn.Z;
                    if (dx * dx + dz * dz < reach * reach)
                    {
                        if (near++ < 5)
                        {
                            report.Append("\n  ").Append(turn.Track.Id).Append(": a rail ").Append(Mathf.Sqrt(dx * dx + dz * dz).ToString("0.0")).Append(" m from its corner");
                        }
                    }
                }
            }

            TestContext.WriteLine(worldId + ": " + built.RailEnds.Count / 2 + " rail spans, " + world.Network.PlaceTurns.Count + " place turns");
            Assert.That(built.RailEnds, Is.Not.Empty, "the world has guard rails");
            Assert.That(near, Is.EqualTo(0), "rails near a place turn:" + report);
        }

        /// <summary>
        /// Around every place the ground is a road's strip (or the river's channel), never only the coarse grid,
        /// which lies sunk deep under the strips: a gap there (the outside of a turn) showed as a pale hole.
        /// </summary>
        [TestCase("w1")]
        [TestCase("w2")]
        public void NoHoleInTheGroundAroundAPlace(string worldId)
        {
            Built built = Build(worldId);
            var near = new List<MeshFilter>();
            foreach (MeshFilter filter in built.Root.GetComponentsInChildren<MeshFilter>(true))
            {
                string name = filter.gameObject.name;
                if ((name.StartsWith("Ground ") || name == "RiverChannel") && filter.sharedMesh != null)
                {
                    near.Add(filter);
                }
            }

            var strips = new TriangleGrid(near, 16f);
            HeroWorlds.TryGet(worldId, out HeroWorld? world);
            int holes = 0;
            int checkedPoints = 0;
            var report = new StringBuilder();
            foreach (WorldPlace place in world!.Network.Map.Places)
            {
                int here = 0;
                for (float dz = -150f; dz <= 150f; dz += 3f)
                {
                    for (float dx = -150f; dx <= 150f; dx += 3f)
                    {
                        if (dx * dx + dz * dz > 150f * 150f)
                        {
                            continue;
                        }

                        float x = (float)place.X + dx;
                        float z = (float)place.Z + dz;
                        checkedPoints++;
                        if (!strips.HighestAt(x, z, out _))
                        {
                            here++;
                        }
                    }
                }

                holes += here;
                if (here > 0)
                {
                    report.Append("\n  ").Append(place.Id).Append(": ").Append(here).Append(" points");
                }
            }

            TestContext.WriteLine(worldId + ": " + checkedPoints + " points within 150 m of a place, " + holes + " only on the coarse grid" + report);
            Assert.That(holes, Is.EqualTo(0), "points within 150 m of a place covered by the coarse grid alone:" + report);
        }

        /// <summary>
        /// Between two stacked legs of a W2 pass the ground is one slope from road to road, no wall. Across from each
        /// point of a leg (every 40 m) to the nearest point of the leg above or below (30 to 140 m away, 8 m or more higher or
        /// lower, the line crossing both roads at 60 degrees or more: across the stack, not along a leg where two close in on
        /// a hairpin), the ground every 8 m, from 16 m off one road to 16 m off the other (past the shoulder and the bank, which
        /// bend the ground onto the slope), steps no more than 2 m beyond the straight slope between the two roads.
        /// </summary>
        [TestCase("puertu")]
        [TestCase("baxada")]
        public void NoGroundStepBetweenHairpinLegs(string linkId)
        {
            Built built = Build("w2");
            HeroWorlds.TryGet("w2", out HeroWorld? world);
            Assert.That(world!.Network.TryGetTrack(WorldNetwork.LinkTrackId("w2", linkId, true), out RouteTrack? leg), Is.True);
            int lines = 0;
            int steps = 0;
            int bad = 0;
            float worst = 0f;
            var report = new StringBuilder();
            var excesses = new List<float>();
            var worstLines = new List<(float Excess, string Line)>();
            for (double s = leg!.FirstS; s < leg.LastS; s += 40.0)
            {
                RoutePose a = leg.PoseAt(s);
                RouteSample? other = null;
                double otherD2 = 140.0 * 140.0;
                for (int i = 0; i < leg.SampleCount; i++)
                {
                    RouteSample b = leg.GetSample(i);
                    double d2 = (b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z);
                    if (d2 < otherD2 && d2 > 30.0 * 30.0 && System.Math.Abs(b.S - s) > 150.0 && System.Math.Abs(b.Y - a.Y) >= 8.0)
                    {
                        otherD2 = d2;
                        other = b;
                    }
                }

                if (other == null)
                {
                    continue;
                }

                RouteSample o = other.Value;
                float distance = Mathf.Sqrt((float)otherD2);
                var from = new Vector2((float)a.X, (float)a.Z);
                Vector2 along = (new Vector2((float)o.X, (float)o.Z) - from) / distance;
                if (Mathf.Abs(Vector2.Dot(along, Heading(leg, s))) > 0.5f || Mathf.Abs(Vector2.Dot(along, Heading(leg, o.S))) > 0.5f)
                {
                    continue;
                }

                lines++;
                float slope = (float)(o.Y - a.Y) / distance;
                float previous = float.NaN;
                float lineWorst = 0f;
                var profile = new StringBuilder();
                profile.Append(s.ToString("0")).Append(" (").Append(a.X.ToString("0")).Append(", ").Append(a.Z.ToString("0")).Append(", y ").Append(a.Y.ToString("0"))
                    .Append(") to ").Append(o.S.ToString("0")).Append(" (y ").Append(o.Y.ToString("0")).Append("), ").Append(distance.ToString("0")).Append(" m:");
                for (float t = 16f; t <= distance - 16f + 0.01f; t += 8f)
                {
                    Vector2 p = from + along * t;
                    if (!built.Ground.HighestAt(p.x, p.y, out float y))
                    {
                        previous = float.NaN;
                        profile.Append(" -");
                        continue;
                    }

                    profile.Append(' ').Append(y.ToString("0"));
                    if (!float.IsNaN(previous) && Mathf.Abs(y - previous) > 20f)
                    {
                        profile.Append(" [").Append(built.Ground.AllAt(p.x, p.y)).Append(" at ").Append(p.x.ToString("0")).Append(", ").Append(p.y.ToString("0")).Append(']');
                    }

                    if (!float.IsNaN(previous))
                    {
                        steps++;
                        float excess = Mathf.Abs(y - previous - slope * 8f);
                        worst = Mathf.Max(worst, excess);
                        lineWorst = Mathf.Max(lineWorst, excess);
                        excesses.Add(excess);
                        if (excess > 2f && bad++ < 6)
                        {
                            report.Append("\n  at ").Append(s.ToString("0")).Append(" m across ").Append(distance.ToString("0")).Append(" m to ")
                                .Append(o.S.ToString("0")).Append(" m: ").Append((y - previous).ToString("0.0")).Append(" m in 8 m where the slope gives ")
                                .Append((slope * 8f).ToString("0.0"));
                        }
                    }

                    previous = y;
                }

                worstLines.Add((lineWorst, profile.ToString()));
            }

            excesses.Sort();
            worstLines.Sort((x, y) => y.Excess.CompareTo(x.Excess));
            TestContext.WriteLine(linkId + ": " + lines + " lines across to the next leg, " + steps + " steps of 8 m, worst " + worst.ToString("0.00") + " m beyond the slope; "
                + "median " + (excesses.Count > 0 ? excesses[excesses.Count / 2] : 0f).ToString("0.00") + ", 95th " + (excesses.Count > 0 ? excesses[excesses.Count * 95 / 100] : 0f).ToString("0.00")
                + ", over 2 m " + excesses.FindAll(e => e > 2f).Count + ", over 5 m " + excesses.FindAll(e => e > 5f).Count + ", over 10 m " + excesses.FindAll(e => e > 10f).Count);
            for (int i = 0; i < Mathf.Min(8, worstLines.Count); i++)
            {
                TestContext.WriteLine("  " + worstLines[i].Excess.ToString("0.0") + ": " + worstLines[i].Line);
            }

            Assert.That(lines, Is.GreaterThan(40), "the pass has stacked legs");
            Assert.That(bad, Is.EqualTo(0), "steps of more than 2 m beyond the slope between two legs:" + report);
        }

        /// <summary>Where roads meet at a place, the edge lines and dashes of one never cross another's.</summary>
        [TestCase("w1")]
        [TestCase("w2")]
        public void NoMarkingsOfTwoRoadsCrossAtAPlace(string worldId)
        {
            Built built = Build(worldId);
            HeroWorlds.TryGet(worldId, out HeroWorld? world);
            var segments = new List<(Vector3 A, Vector3 B, int Road)>();
            Transform roads = built.Root.transform.Find("Roads");
            int roadIndex = 0;
            foreach (Transform road in roads)
            {
                if (road.name == "Turns")
                {
                    continue;
                }

                foreach (string part in new[] { "EdgeLines", "CentreDashes" })
                {
                    Transform? child = road.Find(part);
                    MeshFilter? filter = child != null ? child.GetComponent<MeshFilter>() : null;
                    if (filter == null || filter.sharedMesh == null)
                    {
                        continue;
                    }

                    Vector3[] v = filter.sharedMesh.vertices;
                    int[] t = filter.sharedMesh.triangles;
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        for (int e = 0; e < 3; e++)
                        {
                            Vector3 a = filter.transform.TransformPoint(v[t[i + e]]);
                            Vector3 b = filter.transform.TransformPoint(v[t[i + (e + 1) % 3]]);
                            if (NearAPlace(world!.Network, a, 40f))
                            {
                                segments.Add((a, b, roadIndex));
                            }
                        }
                    }
                }

                roadIndex++;
            }

            int crossings = 0;
            var report = new StringBuilder();
            for (int i = 0; i < segments.Count; i++)
            {
                for (int j = i + 1; j < segments.Count; j++)
                {
                    if (segments[i].Road == segments[j].Road || Mathf.Abs(segments[i].A.y - segments[j].A.y) > 2f)
                    {
                        continue;
                    }

                    if (Cross(segments[i].A, segments[i].B, segments[j].A, segments[j].B))
                    {
                        if (crossings++ < 5)
                        {
                            report.Append("\n  at ").Append(segments[i].A.x.ToString("0")).Append(",").Append(segments[i].A.z.ToString("0"));
                        }
                    }
                }
            }

            TestContext.WriteLine(worldId + ": " + segments.Count + " marking edges near places, " + crossings + " crossings" + report);
            Assert.That(crossings, Is.EqualTo(0), "markings of two roads cross:" + report);
        }

        private static Vector2 Heading(RouteTrack track, double s)
        {
            RoutePose before = track.PoseAt(System.Math.Max(track.FirstS, s - 4.0));
            RoutePose after = track.PoseAt(System.Math.Min(track.LastS, s + 4.0));
            return new Vector2((float)(after.X - before.X), (float)(after.Z - before.Z)).normalized;
        }

        private static bool NearAPlace(WorldNetwork network, Vector3 p, float reach)
        {
            foreach (WorldPlace place in network.Map.Places)
            {
                float dx = p.x - (float)place.X;
                float dz = p.z - (float)place.Z;
                if (dx * dx + dz * dz < reach * reach)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>True when segments ab and cd cross in plan (x, z), touching ends excluded.</summary>
        private static bool Cross(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            float Side(Vector3 p, Vector3 q, Vector3 r) => ((q.x - p.x) * (r.z - p.z)) - ((q.z - p.z) * (r.x - p.x));
            float d1 = Side(c, d, a);
            float d2 = Side(c, d, b);
            float d3 = Side(a, b, c);
            float d4 = Side(a, b, d);
            return ((d1 > 1e-4f && d2 < -1e-4f) || (d1 < -1e-4f && d2 > 1e-4f)) && ((d3 > 1e-4f && d4 < -1e-4f) || (d3 < -1e-4f && d4 > 1e-4f));
        }

        [OneTimeSetUp]
        public void Logger()
        {
            // Outside play mode the runtime has not started; the world builders log through it.
            if (ZSimRuntime.Log == null)
            {
                typeof(ZSimRuntime).GetProperty(nameof(ZSimRuntime.Log))!.GetSetMethod(true)!
                    .Invoke(null, new object[] { new ZSim.Core.Diagnostics.StructuredLogger(minimumLevel: ZSim.Core.Diagnostics.LogLevel.Warning) });
            }
        }

        [OneTimeTearDown]
        public void Destroy()
        {
            foreach (Built built in worlds.Values)
            {
                Object.DestroyImmediate(built.Root);
                Object.DestroyImmediate(built.Rider);
            }

            worlds.Clear();
        }

        [TestCase("w1")]
        [TestCase("w2")]
        public void NoGroundRisesAboveTheAsphalt(string worldId)
        {
            Built built = Build(worldId);
            var report = new StringBuilder();
            int points = 0;
            int above = 0;
            float worst = 0f;
            var byMesh = new SortedDictionary<string, (int Count, float Worst)>();
            Transform roads = built.Root.transform.Find("Roads");
            foreach (Transform road in roads)
            {
                Transform? ribbon = road.Find("Road");
                if (ribbon == null || !ribbon.TryGetComponent(out MeshFilter filter))
                {
                    continue;
                }

                Vector3[] v = filter.sharedMesh.vertices;
                int samples = v.Length / 2;
                double along = 0.0;
                for (int i = 0; i + 1 < samples; i++)
                {
                    Vector3 l0 = v[i * 2];
                    Vector3 r0 = v[(i * 2) + 1];
                    Vector3 l1 = v[(i * 2) + 2];
                    Vector3 r1 = v[(i * 2) + 3];
                    float length = Vector3.Distance((l0 + r0) * 0.5f, (l1 + r1) * 0.5f);
                    int steps = Mathf.Max(1, Mathf.CeilToInt(length / 2f));
                    for (int k = 0; k < steps; k++)
                    {
                        float t = (k + 0.5f) / steps;
                        Vector3 left = Vector3.Lerp(l0, l1, t);
                        Vector3 right = Vector3.Lerp(r0, r1, t);
                        float width = Vector3.Distance(left, right);
                        int across = Mathf.Max(1, Mathf.FloorToInt((width - 0.6f) / 2f));
                        for (int a = 0; a <= across; a++)
                        {
                            // Every 2 m across, 0.3 m in from each edge.
                            float u = Mathf.Lerp(0.3f / width, 1f - (0.3f / width), across == 0 ? 0.5f : (float)a / across);
                            Vector3 p = Vector3.Lerp(left, right, u);
                            points++;
                            if (!built.Ground.HighestAt(p.x, p.z, out float ground) || ground <= p.y + 0.01f)
                            {
                                continue;
                            }

                            above++;
                            string mesh = road.name + " under " + built.Ground.NameAt(p.x, p.z, ground);
                            byMesh.TryGetValue(mesh, out (int Count, float Worst) entry);
                            byMesh[mesh] = (entry.Count + 1, Mathf.Max(entry.Worst, ground - p.y));
                            if (ground - p.y > worst)
                            {
                                worst = ground - p.y;
                            }

                            if (above <= 12)
                            {
                                report.Append("\n  ").Append(road.name).Append(" at ").Append((along + (t * length)).ToString("0")).Append(" m (")
                                    .Append(p.x.ToString("0")).Append(", ").Append(p.z.ToString("0")).Append("): ground ")
                                    .Append((ground - p.y).ToString("0.00")).Append(" m above, ").Append(built.Ground.NameAt(p.x, p.z, ground));
                            }
                        }
                    }

                    along += length;
                }
            }

            foreach (KeyValuePair<string, (int Count, float Worst)> pair in byMesh)
            {
                report.Append("\n  ").Append(pair.Key).Append(": ").Append(pair.Value.Count).Append(" points, worst ").Append(pair.Value.Worst.ToString("0.00")).Append(" m");
            }

            TestContext.WriteLine(worldId + ": " + above + " of " + points + " road points under ground, worst " + worst.ToString("0.00") + " m" + report);
            Assert.That(points, Is.GreaterThan(1000));
            Assert.That(above, Is.EqualTo(0), worldId + ": ground above the asphalt" + report);
        }

        [TestCase("w1")]
        [TestCase("w2")]
        public void FencePostsSpectatorsAndAnimalsStandOnTheGround(string worldId)
        {
            Built built = Build(worldId);
            var report = new StringBuilder();
            int Check(string what, IEnumerable<Vector3> feet, float lift)
            {
                int count = 0;
                int off = 0;
                float worst = 0f;
                foreach (Vector3 foot in feet)
                {
                    if (!built.Ground.HighestAt(foot.x, foot.z, out float ground))
                    {
                        continue;
                    }

                    count++;
                    float gap = Mathf.Abs(foot.y + lift - ground);
                    worst = Mathf.Max(worst, gap);
                    if (gap > 0.1f)
                    {
                        off++;
                        if (off <= 5)
                        {
                            report.Append("\n  ").Append(what).Append(" at (").Append(foot.x.ToString("0")).Append(", ").Append(foot.z.ToString("0"))
                                .Append(") ").Append((foot.y + lift - ground).ToString("0.00")).Append(" m off the ground");
                        }
                    }
                }

                report.Append("\n").Append(what).Append(": ").Append(count).Append(", ").Append(off).Append(" more than 0.1 m off, worst ").Append(worst.ToString("0.00")).Append(" m");
                return off;
            }

            var spectators = new List<Vector3>();
            var animals = new List<Vector3>();
            foreach (Transform t in built.Root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Spectator")
                {
                    spectators.Add(t.position);
                }
                else if (t.name == "Cow" || t.name == "Sheep")
                {
                    animals.Add(t.position);
                }
            }

            // Where the fences stand along the ridden route, for captures.
            RouteTrack ridden = built.Result.Context!.Track;
            for (int i = 0; i < built.PostFeet.Count; i += 36)
            {
                double best = double.MaxValue;
                double at = 0.0;
                for (int k = 0; k < ridden.SampleCount; k++)
                {
                    RouteSample sample = ridden.GetSample(k);
                    double dx = sample.X - built.PostFeet[i].x;
                    double dz = sample.Z - built.PostFeet[i].z;
                    if ((dx * dx) + (dz * dz) < best)
                    {
                        best = (dx * dx) + (dz * dz);
                        at = sample.S;
                    }
                }

                report.Append("\n  a pasture by ").Append(ridden.Id).Append(" at ").Append(at.ToString("0")).Append(" m");
            }

            int offPosts = Check("fence posts", built.PostFeet, 0f);
            int offSpectators = Check("spectators", spectators, 0f);
            int offAnimals = Check("animals", animals, 0.03f);
            TestContext.WriteLine(worldId + ":" + report);
            Assert.That(spectators.Count, Is.GreaterThan(0), "the ridden route has spectators");
            Assert.That(offPosts + offSpectators + offAnimals, Is.EqualTo(0), "off the ground:" + report);
        }

        private Built Build(string worldId)
        {
            if (worlds.TryGetValue(worldId, out Built? done))
            {
                return done;
            }

            var postFeet = new List<Vector3>();
            MountainFeatures.PostFeetForTests = postFeet;
            var railEnds = new List<Vector3>();
            RoadsideProps.RailEndsForTests = railEnds;

            Assert.That(HeroWorlds.TryGet(worldId, out HeroWorld? world), Is.True, worldId);
            RouteTrack route = world!.Network.Routes[0];
            var root = new GameObject("TestWorld " + worldId);
            var rider = new GameObject("TestRider");
            rider.transform.position = RoadRibbonBuilderPosition(route);
            NetworkWorld.Result result = NetworkWorld.Build(new NetworkWorld.Inputs
            {
                Root = root.transform,
                Rider = rider.transform,
                Seed = Seed,
                Route = route,
            });

            var grounds = new List<MeshFilter>();
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                string name = filter.gameObject.name;
                if (name.StartsWith("Ground") || name == "RiverChannel")
                {
                    grounds.Add(filter);
                }
            }

            MountainFeatures.PostFeetForTests = null;
            RoadsideProps.RailEndsForTests = null;
            var built = new Built { Root = root, Rider = rider, Result = result, Ground = new TriangleGrid(grounds, 16f), PostFeet = postFeet, RailEnds = railEnds };
            TestContext.WriteLine(worldId + ": " + grounds.Count + " ground meshes, " + built.Ground.Triangles + " triangles");
            worlds.Add(worldId, built);
            return built;
        }

        private static Vector3 RoadRibbonBuilderPosition(RouteTrack route)
        {
            RouteSample first = route.GetSample(0);
            return new Vector3((float)first.X, (float)first.Y, (float)first.Z);
        }

        /// <summary>World-space triangles of some meshes in a grid of square cells over x and z, for height lookups.</summary>
        private sealed class TriangleGrid
        {
            private readonly float cell;
            private readonly List<Vector3> corners = new List<Vector3>();
            private readonly List<string> owners = new List<string>();
            private readonly List<int> ownerOf = new List<int>();
            private readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();

            public TriangleGrid(IEnumerable<MeshFilter> filters, float cellM)
            {
                cell = cellM;
                foreach (MeshFilter filter in filters)
                {
                    Mesh mesh = filter.sharedMesh;
                    Matrix4x4 m = filter.transform.localToWorldMatrix;
                    Vector3[] v = mesh.vertices;
                    int[] t = mesh.triangles;
                    owners.Add(filter.gameObject.name);
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        Vector3 a = m.MultiplyPoint3x4(v[t[i]]);
                        Vector3 b = m.MultiplyPoint3x4(v[t[i + 1]]);
                        Vector3 c = m.MultiplyPoint3x4(v[t[i + 2]]);
                        int index = corners.Count / 3;
                        corners.Add(a);
                        corners.Add(b);
                        corners.Add(c);
                        ownerOf.Add(owners.Count - 1);
                        int x0 = Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / cell);
                        int x1 = Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / cell);
                        int z0 = Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / cell);
                        int z1 = Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / cell);
                        for (int gz = z0; gz <= z1; gz++)
                        {
                            for (int gx = x0; gx <= x1; gx++)
                            {
                                long key = ((long)gx << 32) ^ (uint)gz;
                                if (!cells.TryGetValue(key, out List<int>? list))
                                {
                                    list = new List<int>();
                                    cells.Add(key, list);
                                }

                                list.Add(index);
                            }
                        }
                    }
                }
            }

            public int Triangles => corners.Count / 3;

            /// <summary>Every triangle over (x, z): its mesh, its height and its corners (diagnostics).</summary>
            public string AllAt(float x, float z)
            {
                long key = ((long)Mathf.FloorToInt(x / cell) << 32) ^ (uint)Mathf.FloorToInt(z / cell);
                if (!cells.TryGetValue(key, out List<int>? list))
                {
                    return "none";
                }

                var text = new StringBuilder();
                foreach (int i in list)
                {
                    if (HeightOn(i, x, z, out float y))
                    {
                        text.Append(owners[ownerOf[i]]).Append(' ').Append(y.ToString("0"));
                        for (int k = 0; k < 3; k++)
                        {
                            Vector3 c = corners[i * 3 + k];
                            text.Append(k == 0 ? " (" : " / ").Append(c.x.ToString("0")).Append(',').Append(c.y.ToString("0")).Append(',').Append(c.z.ToString("0"));
                        }

                        text.Append("); ");
                    }
                }

                return text.ToString();
            }

            /// <summary>The highest triangle over (x, z); false when none covers it.</summary>
            public bool HighestAt(float x, float z, out float height)
            {
                height = float.MinValue;
                long key = ((long)Mathf.FloorToInt(x / cell) << 32) ^ (uint)Mathf.FloorToInt(z / cell);
                if (!cells.TryGetValue(key, out List<int>? list))
                {
                    return false;
                }

                bool any = false;
                foreach (int i in list)
                {
                    if (HeightOn(i, x, z, out float y) && y > height)
                    {
                        height = y;
                        any = true;
                    }
                }

                return any;
            }

            /// <summary>The mesh whose triangle over (x, z) stands at <paramref name="height"/>.</summary>
            public string NameAt(float x, float z, float height)
            {
                long key = ((long)Mathf.FloorToInt(x / cell) << 32) ^ (uint)Mathf.FloorToInt(z / cell);
                foreach (int i in cells[key])
                {
                    if (HeightOn(i, x, z, out float y) && Mathf.Abs(y - height) < 1e-4f)
                    {
                        return owners[ownerOf[i]];
                    }
                }

                return "?";
            }

            private bool HeightOn(int i, float x, float z, out float y)
            {
                Vector3 a = corners[i * 3];
                Vector3 b = corners[(i * 3) + 1];
                Vector3 c = corners[(i * 3) + 2];
                float d = ((b.z - c.z) * (a.x - c.x)) + ((c.x - b.x) * (a.z - c.z));
                y = 0f;
                if (Mathf.Abs(d) < 1e-9f)
                {
                    return false;
                }

                float w1 = (((b.z - c.z) * (x - c.x)) + ((c.x - b.x) * (z - c.z))) / d;
                float w2 = (((c.z - a.z) * (x - c.x)) + ((a.x - c.x) * (z - c.z))) / d;
                float w3 = 1f - w1 - w2;
                const float e = -1e-5f;
                if (w1 < e || w2 < e || w3 < e)
                {
                    return false;
                }

                y = (w1 * a.y) + (w2 * b.y) + (w3 * c.y);
                return true;
            }
        }
    }
}
