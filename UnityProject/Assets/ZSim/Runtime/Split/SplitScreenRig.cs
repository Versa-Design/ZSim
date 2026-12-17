#nullable enable
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using ZSim.Core.Local;

namespace ZSim.Unity.Split
{
    /// <summary>
    /// The cameras of a split-screen ride: the scene's main camera becomes the first pane and a copy of it
    /// (same clip planes, culling distances, post-processing and anti-aliasing) is made for every further rider. Each
    /// gets a <see cref="PaneCamera"/> and its part of the screen from <see cref="SplitLayout"/>; Cinemachine is
    /// switched off for the ride, because one brain drives one camera.
    /// </summary>
    public sealed class SplitScreenRig
    {
        private readonly List<Camera> cameras = new List<Camera>();

        private SplitScreenRig()
        {
        }

        /// <summary>One camera per rider, in rider order.</summary>
        public IReadOnlyList<Camera> Cameras => cameras;

        public static SplitScreenRig Build(Camera main, IReadOnlyList<Transform> riders)
        {
            var rig = new SplitScreenRig();
            int count = Mathf.Clamp(riders.Count, 1, SplitLayout.MaxPanes);
            CinemachineBrain? brain = main.GetComponent<CinemachineBrain>();
            if (brain != null)
            {
                brain.enabled = false;
            }

            rig.cameras.Add(main);
            for (int i = 1; i < count; i++)
            {
                GameObject copy = Object.Instantiate(main.gameObject, main.transform.parent);
                copy.name = "Pane Camera " + (i + 1);
                copy.tag = "Untagged";
                foreach (Behaviour extra in copy.GetComponents<Behaviour>())
                {
                    // One listener for the scene, and no brain on the copies.
                    if (extra is AudioListener || extra is CinemachineBrain)
                    {
                        Object.DestroyImmediate(extra);
                    }
                }

                Camera pane = copy.GetComponent<Camera>();
                pane.layerCullDistances = main.layerCullDistances;
                pane.layerCullSpherical = main.layerCullSpherical;
                rig.cameras.Add(pane);
            }

            for (int i = 0; i < count; i++)
            {
                PaneRect rect = SplitLayout.Pane(i, count);
                rig.cameras[i].rect = new Rect((float)rect.X, (float)rect.Y, (float)rect.Width, (float)rect.Height);
                rig.cameras[i].gameObject.AddComponent<PaneCamera>().Target = riders[i];
            }

            if (SplitLayout.SparePane(count, out _))
            {
                // Nothing renders the spare quarter: a camera that draws nothing clears the screen first.
                var backdrop = new GameObject("Split Backdrop").AddComponent<Camera>();
                backdrop.transform.SetParent(main.transform.parent, false);
                backdrop.clearFlags = CameraClearFlags.SolidColor;
                backdrop.backgroundColor = new Color(0.05f, 0.06f, 0.08f);
                backdrop.cullingMask = 0;
                backdrop.depth = main.depth - 10f;
                backdrop.allowHDR = false;
                backdrop.allowMSAA = false;
            }

            return rig;
        }
    }
}
