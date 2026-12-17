#nullable enable
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using ZSim.Unity.App;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;

namespace ZSim.Unity.Tests
{
    /// <summary>
    /// What one rider costs to draw: renderers, sub-meshes (draw calls before batching), triangles and distinct
    /// materials of the player's rider and of the NPC pool in a race of 40. The numbers are the baseline
    /// of the crowd budget.
    /// </summary>
    public class RiderCostPlayModeTests
    {
        [TearDown]
        public void Restore()
        {
            DemoRideController.ScriptedRaceField = 0;
        }

        [UnityTest]
        public IEnumerator TheCostOfOneRiderIsLogged()
        {
            RideSession.SelectedRoute = null;
            RideSession.SelectedWorkout = null;
            RideSession.Style = RideStyle.FreeRide;
            DemoRideController.ScriptedRaceField = 40;
            DeviceManager.Instance.UseDemoBike();
            yield return SceneManager.LoadSceneAsync(AppFlow.DemoRideScene);
            for (int i = 0; i < 30; i++)
            {
                yield return null;
            }

            Transform? player = ZSim.Unity.World.OccluderFade.MainTarget;
            Assert.That(player, Is.Not.Null);
            Cost mine = Measure(player!);
            Debug.Log("[RiderCost] player: " + mine);
            Assert.That(mine.Triangles, Is.GreaterThan(0));

            // The bike: frame, two wheels, crank and saddle in one shared material, plus the bottles.
            var bikeMaterials = new HashSet<Material>();
            int bikeRenderers = 0;
            foreach (Renderer renderer in player!.Find("Bike").GetComponentsInChildren<Renderer>(false))
            {
                bikeRenderers++;
                if (!renderer.name.StartsWith("Bottle"))
                {
                    bikeMaterials.Add(renderer.sharedMaterial);
                }
            }

            Debug.Log("[RiderCost] bike: " + bikeRenderers + " renderers, " + bikeMaterials.Count + " materials");
            Assert.That(bikeRenderers, Is.InRange(5, 7));
            Assert.That(bikeMaterials.Count, Is.EqualTo(1));

            DemoNpcRiders? riders = Object.FindFirstObjectByType<DemoNpcRiders>();
            Assert.That(riders, Is.Not.Null);
            Cost pool = Measure(riders!.transform);
            int count = Mathf.Max(1, riders.Count);
            Debug.Log("[RiderCost] NPC pool of " + riders.Count + " avatars, " + riders.Drawn + " drawn: " + pool
                + "; per avatar " + (pool.Renderers / count) + " renderers, " + (pool.SubMeshes / count) + " sub-meshes, "
                + (pool.Triangles / count) + " triangles");
            yield return SceneManager.LoadSceneAsync(AppFlow.HomeScene);
        }

        private static Cost Measure(Transform root)
        {
            var cost = new Cost();
            var materials = new HashSet<Material>();
            var meshes = new HashSet<Mesh>();
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Mesh? mesh = null;
                if (renderer is SkinnedMeshRenderer skinned)
                {
                    mesh = skinned.sharedMesh;
                }
                else if (renderer.TryGetComponent(out MeshFilter filter))
                {
                    mesh = filter.sharedMesh;
                }

                if (mesh == null)
                {
                    continue;
                }

                cost.Renderers++;
                if (renderer.HasPropertyBlock())
                {
                    cost.WithPropertyBlock++;
                }

                meshes.Add(mesh);
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    cost.SubMeshes++;
                    cost.Triangles += (int)(mesh.GetIndexCount(s) / 3);
                }

                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material != null)
                    {
                        materials.Add(material);
                    }
                }
            }

            cost.Materials = materials.Count;
            cost.Meshes = meshes.Count;
            return cost;
        }

        private sealed class Cost
        {
            public int Renderers;
            public int SubMeshes;
            public int Triangles;
            public int Materials;
            public int Meshes;
            public int WithPropertyBlock;

            public override string ToString()
            {
                return Renderers + " renderers (" + WithPropertyBlock + " with a property block), " + SubMeshes + " sub-meshes, "
                    + Triangles + " triangles, " + Meshes + " distinct meshes, " + Materials + " distinct materials";
            }
        }
    }
}
