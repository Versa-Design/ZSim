#nullable enable
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;
using ZSim.Unity.World;

namespace ZSim.Unity.Tests.Editor
{
    /// <summary>
    /// The world built in fine steps behind the loading screen (the ground every few rows, the river, the paint
    /// every few thousand vertices) is the world <see cref="NetworkWorld.Build"/> makes with the builders' one-call forms,
    /// mesh for mesh (vertices, triangles, uvs and colours hashed), on W1 and W2.
    /// </summary>
    public sealed class WorldBuildStepsEditModeTests
    {
        private const int Seed = 20261016;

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

        [TestCase("w1")]
        [TestCase("w2")]
        public void TheSteppedBuildMakesTheSameMeshes(string worldId)
        {
            Assert.That(HeroWorlds.TryGet(worldId, out HeroWorld? world), Is.True, worldId);
            RouteTrack route = world!.Network.Routes[0];
            RouteSample first = route.GetSample(0);
            var rider = new GameObject("TestRider");
            rider.transform.position = new Vector3((float)first.X, (float)first.Y, (float)first.Z);
            var once = new GameObject("World once");
            var stepped = new GameObject("World stepped");
            try
            {
                NetworkWorld.Build(Inputs(once.transform, rider.transform, route));
                var result = new NetworkWorld.Result();
                IEnumerator steps = NetworkWorld.BuildSteps(Inputs(stepped.transform, rider.transform, route), result, true);
                int count = 0;
                float last = 0f;
                bool rising = true;
                while (steps.MoveNext())
                {
                    count++;
                    if (steps.Current is float share)
                    {
                        rising &= share >= last - 1e-6f;
                        last = share;
                    }
                }

                List<(string Name, ulong Hash, int Vertices)> a = Hashes(once);
                List<(string Name, ulong Hash, int Vertices)> b = Hashes(stepped);
                TestContext.WriteLine(worldId + ": " + a.Count + " meshes, " + count + " steps");
                Assert.That(count, Is.GreaterThan(60), "the fine build steps often");
                Assert.That(rising, Is.True, "the share done never goes back");
                Assert.That(b.Count, Is.EqualTo(a.Count), "as many meshes");
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.That(b[i].Name, Is.EqualTo(a[i].Name), "mesh " + i);
                    Assert.That(b[i].Vertices, Is.EqualTo(a[i].Vertices), a[i].Name + " vertices");
                    Assert.That(b[i].Hash, Is.EqualTo(a[i].Hash), a[i].Name + " hash");
                }
            }
            finally
            {
                Object.DestroyImmediate(once);
                Object.DestroyImmediate(stepped);
                Object.DestroyImmediate(rider);
            }
        }

        private static NetworkWorld.Inputs Inputs(Transform root, Transform rider, RouteTrack route)
        {
            return new NetworkWorld.Inputs
            {
                Root = root,
                Rider = rider,
                Seed = Seed,
                Route = route,
            };
        }

        /// <summary>Every mesh under <paramref name="root"/> in hierarchy order: its path, an FNV-1a hash of its data, its vertex count.</summary>
        private static List<(string Name, ulong Hash, int Vertices)> Hashes(GameObject root)
        {
            var list = new List<(string, ulong, int)>();
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null)
                {
                    continue;
                }

                ulong hash = 14695981039346656037UL;
                void Add(int value)
                {
                    unchecked
                    {
                        hash = (hash ^ (uint)value) * 1099511628211UL;
                    }
                }

                void AddFloat(float value) => Add(System.BitConverter.SingleToInt32Bits(value));
                foreach (Vector3 v in mesh.vertices)
                {
                    AddFloat(v.x);
                    AddFloat(v.y);
                    AddFloat(v.z);
                }

                foreach (int t in mesh.triangles)
                {
                    Add(t);
                }

                foreach (Vector2 uv in mesh.uv)
                {
                    AddFloat(uv.x);
                    AddFloat(uv.y);
                }

                foreach (Color c in mesh.colors)
                {
                    AddFloat(c.r);
                    AddFloat(c.g);
                    AddFloat(c.b);
                    AddFloat(c.a);
                }

                string path = filter.gameObject.name;
                for (Transform t = filter.transform.parent; t != null && t != root.transform; t = t.parent)
                {
                    path = t.name + "/" + path;
                }

                list.Add((path, hash, mesh.vertexCount));
            }

            return list;
        }
    }
}
