#nullable enable
using UnityEngine;
using UnityEngine.Rendering;
using ZSim.Core.Ride;
using ZSim.Core.Routes;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// The ghost of the rider's best: a see-through copy of the NPC rider template in the
    /// run-time WorldGhost shader, placed every frame where the engine's ghost rides (its route position and lane), pedalling
    /// at the cadence it rode. Only in a ride with a ghost.
    /// </summary>
    public sealed class GhostRider : MonoBehaviour
    {
        public static readonly Color Tint = new Color(0.62f, 0.83f, 1f, 0.38f);

        private DemoRideController ride = null!;
        private Transform? root;
        private DemoRiderAvatar? avatar;
        private float lean;
        private DemoRideController.StepPosition steps;

        /// <summary>True while the ghost is on the road (tests).</summary>
        public bool Shown => root != null && root.gameObject.activeSelf;

        private void Start()
        {
            ride = GetComponent<DemoRideController>();
            if (ride.Engine == null || !ride.Engine.HasGhost)
            {
                enabled = false;
                return;
            }

            GameObject? template = null;
            foreach (GameObject sceneRoot in gameObject.scene.GetRootGameObjects())
            {
                if (sceneRoot.name == "NpcTemplate")
                {
                    template = sceneRoot;
                    break;
                }
            }

            Shader? shader = Resources.Load<Shader>("WorldGhost");
            if (template == null || shader == null)
            {
                ZSimRuntime.Log.Warning("Ghost", "no rider template or ghost shader: the ghost is not drawn");
                enabled = false;
                return;
            }

            GameObject ghost = Instantiate(template);
            ghost.name = "GhostRider";
            var material = new Material(shader) { name = "Ghost" };
            material.SetColor("_BaseColor", Tint);
            foreach (Renderer renderer in ghost.GetComponentsInChildren<Renderer>(true))
            {
                if ((renderer is MeshRenderer || renderer is SkinnedMeshRenderer) && renderer.GetComponent<TMPro.TMP_Text>() == null)
                {
                    // Every sub-mesh in the ghost's material (the skinned body has three).
                    var materials = new Material[Mathf.Max(1, renderer.sharedMaterials.Length)];
                    for (int i = 0; i < materials.Length; i++)
                    {
                        materials[i] = material;
                    }

                    renderer.sharedMaterials = materials;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
                else
                {
                    // The text on the back stays off the ghost.
                    renderer.enabled = false;
                }
            }

            ghost.SetActive(true);
            root = ghost.transform;
            avatar = ghost.GetComponent<DemoRiderAvatar>();
            ride.Stepped += OnEngineStepped;
        }

        /// <summary>After every engine step: the ghost's new place, drawn in between until the next step.</summary>
        private void OnEngineStepped()
        {
            RideEngine? engine = ride.Engine;
            if (engine != null && engine.TryGetGhostPose(out RouteTrack track, out double s, out double lane))
            {
                steps.Push(track, s, lane);
            }
            else
            {
                steps.Clear();
            }
        }

        private void OnDestroy()
        {
            if (ride != null)
            {
                ride.Stepped -= OnEngineStepped;
            }

            if (root != null)
            {
                Destroy(root.gameObject);
            }
        }

        private void LateUpdate()
        {
            RideEngine? engine = ride.Engine;
            if (engine == null || root == null)
            {
                return;
            }

            if (!engine.TryGetGhostPose(out RouteTrack track, out double s, out double lane))
            {
                root.gameObject.SetActive(false);
                return;
            }

            if (steps.Track != null)
            {
                // Between the last two engine steps, so the ghost glides like the other riders.
                float alpha = ride.StepAlpha;
                track = steps.Track;
                s = steps.PositionS(alpha);
                lane = steps.LaneM(alpha);
            }

            GhostSample sample = engine.GhostState ?? default;
            SmoothPose pose = RouteSmoothing.PoseAt(track, s, lane);
            // While paused, and once the ride has finished, the ghost stands still as the player does.
            bool paused = ride.IsStill;
            lean = DemoRideController.LeanTowards(lean, track, s, lane, paused ? 0f : (float)sample.SpeedMps, paused ? 0f : Time.deltaTime);
            float pitchDeg = -Mathf.Atan(pose.GradePercent / 100f) * Mathf.Rad2Deg;
            root.SetPositionAndRotation(pose.Position, Quaternion.LookRotation(pose.Forward) * Quaternion.Euler(pitchDeg, 0f, -lean));
            avatar?.SetMotion(paused ? 0f : (float)sample.SpeedMps, paused ? 0f : sample.CadenceRpm, Time.deltaTime);
        }
    }
}
