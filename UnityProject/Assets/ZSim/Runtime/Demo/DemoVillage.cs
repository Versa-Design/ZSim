#nullable enable
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Library;
using ZSim.Unity.App;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// A small village along the route from the Kenney City Kit (Suburban): houses set back from the road on both
    /// sides, each facing it, with a fence piece between neighbours and a tree in some gardens. Placeholder for the
    /// authored world props; everything is static-batched after placement.
    /// </summary>
    public sealed class DemoVillage : MonoBehaviour
    {
        [SerializeField] private GameObject[] houses = System.Array.Empty<GameObject>();
        [SerializeField] private GameObject[] fences = System.Array.Empty<GameObject>();
        [SerializeField] private GameObject[] gardenTrees = System.Array.Empty<GameObject>();
        [SerializeField] private float centreS = 1000f;
        [SerializeField] private int houseCount = 10;
        [SerializeField] private float spacingM = 26f;
        [SerializeField] private float setbackM = 14f;
        [SerializeField] private float houseHeightM = 6.5f;
        [SerializeField] private int layer = 9;
        [SerializeField] private int seed = 20261016;

        private const float HouseClearanceM = 6f;
        private const float FenceClearanceM = 3f;
        private const double ClearanceReachM = 90.0;

        private readonly Dictionary<GameObject, float> heights = new Dictionary<GameObject, float>();

        public int HouseCount { get; private set; }

        /// <summary>True when there are house models to place; the builder keeps the verge clear of trees around the village then.</summary>
        public bool HasHouses => houses.Length > 0;

        public float CentreS => centreS;

        public float LengthM => houseCount * spacingM * 0.5f + spacingM;

        public void Build(RouteTrack track, System.Func<float, float, float> groundHeight, RouteWorldTheme theme = RouteWorldTheme.Coast)
        {
            if (houses.Length == 0)
            {
                return;
            }

            // A city lines the whole route with houses; elsewhere it is one village around centreS.
            int count = theme == RouteWorldTheme.City ? (int)(track.LengthM / spacingM * 2.0) : houseCount;
            double start = theme == RouteWorldTheme.City ? track.FirstS + 30.0 : centreS - houseCount * spacingM * 0.25;
            var random = new System.Random(seed);
            for (int i = 0; i < count; i++)
            {
                int side = i % 2 == 0 ? -1 : 1;
                double s = start + (i / 2) * spacingM + (side < 0 ? 0.0 : spacingM * 0.5);
                if (s < track.FirstS + 20.0 || s > track.LastS - 20.0)
                {
                    continue;
                }

                RoutePose pose = track.PoseAt(s);
                Vector3 centre = RoadRibbonBuilder.ToUnity(pose);
                Vector3 right = RoadRibbonBuilder.RightOf(pose);
                Vector3 position = centre + right * (side * setbackM);
                position.y = groundHeight(position.x, position.z);
                Vector3 toRoad = -right * side;

                // On a bend another stretch of the road can pass close by: nothing stands within reach of it.
                if (!ClearOfRoad(track, s, position, HouseClearanceM))
                {
                    continue;
                }

                GameObject house = Place(houses[random.Next(houses.Length)], position, Quaternion.LookRotation(toRoad, Vector3.up), houseHeightM * (0.9f + (float)random.NextDouble() * 0.2f));
                house.name = "House " + (i + 1);
                HouseCount++;

                // The fence between this house and the next stands off the road at its own place on the route (taking
                // the house's heading instead put it on the road wherever the road bends).
                int fencePick = random.Next(Mathf.Max(1, fences.Length));
                double fenceS = s + spacingM * 0.5;
                if (fences.Length > 0 && fenceS < track.LastS - 20.0)
                {
                    RoutePose fencePose = track.PoseAt(fenceS);
                    Vector3 fenceRight = RoadRibbonBuilder.RightOf(fencePose);
                    Vector3 fencePosition = RoadRibbonBuilder.ToUnity(fencePose) + fenceRight * (side * (setbackM - 6f));
                    fencePosition.y = groundHeight(fencePosition.x, fencePosition.z);
                    if (ClearOfRoad(track, fenceS, fencePosition, FenceClearanceM))
                    {
                        Place(fences[fencePick], fencePosition, Quaternion.LookRotation(-fenceRight * side, Vector3.up) * Quaternion.Euler(0f, 90f, 0f), 1.1f);
                    }
                }

                if (gardenTrees.Length > 0 && random.NextDouble() < 0.6)
                {
                    Vector3 treePosition = centre + right * (side * (setbackM + 9f)) + new Vector3((float)pose.ForwardX, 0f, (float)pose.ForwardZ) * ((float)random.NextDouble() * 8f - 4f);
                    treePosition.y = groundHeight(treePosition.x, treePosition.z);
                    Place(gardenTrees[random.Next(gardenTrees.Length)], treePosition, Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f), 5f + (float)random.NextDouble() * 3f);
                }
            }

            StaticBatchingUtility.Combine(gameObject);
        }

        /// <summary>
        /// True when <paramref name="position"/> keeps <paramref name="clearanceM"/> from the road's edge along the
        /// stretch around <paramref name="s"/> (hairpins and S bends bring other parts of the road close).
        /// </summary>
        public static bool ClearOfRoad(RouteTrack track, double s, Vector3 position, float clearanceM)
        {
            for (double probe = s - ClearanceReachM; probe <= s + ClearanceReachM; probe += 3.0)
            {
                if (probe < track.FirstS || probe > track.LastS)
                {
                    continue;
                }

                RoutePose pose = track.PoseAt(probe);
                float dx = position.x - (float)pose.X;
                float dz = position.z - (float)pose.Z;
                float reach = (float)pose.WidthM * 0.5f + clearanceM;
                if (dx * dx + dz * dz < reach * reach)
                {
                    return false;
                }
            }

            return true;
        }

        private GameObject Place(GameObject prefab, Vector3 position, Quaternion rotation, float targetHeight)
        {
            GameObject instance = Instantiate(prefab, transform);
            float height = HeightOf(prefab, instance);
            float scale = height > 0.01f ? targetHeight / height : 1f;
            instance.transform.SetPositionAndRotation(position, rotation);
            instance.transform.localScale = Vector3.one * scale;
            SetLayer(instance.transform, layer);
            return instance;
        }

        private float HeightOf(GameObject prefab, GameObject instance)
        {
            if (heights.TryGetValue(prefab, out float cached))
            {
                return cached;
            }

            var bounds = new Bounds(instance.transform.position, Vector3.zero);
            bool first = true;
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
            {
                if (first)
                {
                    bounds = renderer.bounds;
                    first = false;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            heights[prefab] = bounds.size.y;
            return bounds.size.y;
        }

        private static void SetLayer(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            foreach (Transform child in root)
            {
                SetLayer(child, layer);
            }
        }
    }
}
