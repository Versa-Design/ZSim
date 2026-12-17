#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using ZSim.Unity.Split;

namespace ZSim.Unity.World
{
    /// <summary>
    /// See-through occluders: before each camera draws, tells the world shader where that camera's rider is, and the
    /// shader dissolves whatever generated geometry (tree crowns, buildings, props) stands between the two. The main
    /// camera looks at <see cref="MainTarget"/>; a split-screen pane at its <see cref="PaneCamera.Target"/>; every
    /// other camera draws without the effect. Cameras closer than 6 m to their rider (handlebar view) are left alone
    /// by the shader.
    /// </summary>
    public static class OccluderFade
    {
        /// <summary>Radius in metres of the clear corridor from the camera to the rider.</summary>
        public const float CorridorRadiusM = 2.6f;

        /// <summary>The focus point sits this far above the rider's root (about the rider's chest).</summary>
        public const float FocusHeightM = 1.0f;

        private static readonly int FocusId = Shader.PropertyToID("_ZSimFocus");
        private static readonly Dictionary<Camera, PaneCamera?> Panes = new Dictionary<Camera, PaneCamera?>();
        private static bool installed;

        /// <summary>The rider the main (single-rider) camera follows.</summary>
        public static Transform? MainTarget { get; set; }

        /// <summary>Starts setting the focus before every camera; safe to call more than once.</summary>
        public static void Install(Transform mainTarget)
        {
            MainTarget = mainTarget;
            if (installed)
            {
                return;
            }

            installed = true;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            // The cache keeps cameras by reference: forget them with their scene, or every camera ever drawn stays.
            SceneManager.sceneUnloaded += _ => Panes.Clear();
        }

        private static void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            Transform? target = TargetOf(camera);
            if (target == null)
            {
                Shader.SetGlobalVector(FocusId, Vector4.zero);
                return;
            }

            Vector3 focus = target.position + Vector3.up * FocusHeightM;
            Shader.SetGlobalVector(FocusId, new Vector4(focus.x, focus.y, focus.z, CorridorRadiusM));
        }

        private static Transform? TargetOf(Camera camera)
        {
            if (camera == null || camera.cameraType != CameraType.Game)
            {
                return null;
            }

            if (!Panes.TryGetValue(camera, out PaneCamera? pane))
            {
                pane = camera.GetComponent<PaneCamera>();
                Panes[camera] = pane;
            }

            if (pane != null)
            {
                return pane.Target;
            }

            return camera.CompareTag("MainCamera") ? MainTarget : null;
        }
    }
}
