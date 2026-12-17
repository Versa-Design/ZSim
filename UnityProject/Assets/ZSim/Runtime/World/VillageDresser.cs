#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace ZSim.Unity.World
{
    /// <summary>
    /// Brings the placeholder village (Kenney City Kit houses) into the world's palette until authored houses replace it:
    /// the kit's teal roofs become terracotta (white walls, terracotta roofs) by repainting a copy of
    /// its colour atlas at ride start, and the kit's own garden trees give way to the generated ones.
    /// </summary>
    public static class VillageDresser
    {
        private static readonly Color Terracotta = new Color(0.72f, 0.34f, 0.23f);

        /// <summary>Returns the number of renderers given the repainted material.</summary>
        public static int Apply(Transform village)
        {
            int changed = 0;
            var repainted = new Dictionary<Material, Material?>();
            foreach (MeshRenderer renderer in village.GetComponentsInChildren<MeshRenderer>(true))
            {
                // The kit's trees are low-poly cones in its own greens; the generated vegetation takes their place.
                if (renderer.name.StartsWith("tree", System.StringComparison.OrdinalIgnoreCase) || renderer.transform.root != village.root)
                {
                    continue;
                }

                Material[] materials = renderer.sharedMaterials;
                bool any = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material? source = materials[i];
                    if (source == null)
                    {
                        continue;
                    }

                    if (!repainted.TryGetValue(source, out Material? replacement))
                    {
                        replacement = Repaint(source);
                        repainted[source] = replacement;
                    }

                    if (replacement != null)
                    {
                        materials[i] = replacement;
                        any = true;
                    }
                }

                if (any)
                {
                    renderer.sharedMaterials = materials;
                    changed++;
                }
            }

            foreach (Transform child in village)
            {
                if (child.name.StartsWith("tree", System.StringComparison.OrdinalIgnoreCase))
                {
                    child.gameObject.SetActive(false);
                }
            }

            return changed;
        }

        /// <summary>A copy of the material with its atlas repainted; null when it has no texture or the copy fails.</summary>
        private static Material? Repaint(Material source)
        {
            Texture? atlas = source.mainTexture;
            if (atlas == null || atlas.width > 2048 || atlas.height > 2048)
            {
                return null;
            }

            // The atlas is not readable: copy it through a render texture (kept linear so the values come back as stored).
            RenderTexture target = RenderTexture.GetTemporary(atlas.width, atlas.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture? previous = RenderTexture.active;
            Texture2D copy;
            try
            {
                Graphics.Blit(atlas, target);
                RenderTexture.active = target;
                copy = new Texture2D(atlas.width, atlas.height, TextureFormat.RGBA32, true, false) { name = atlas.name + " (village)", filterMode = atlas.filterMode, wrapMode = atlas.wrapMode };
                copy.ReadPixels(new Rect(0, 0, atlas.width, atlas.height), 0, 0);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
            }

            Color32[] pixels = copy.GetPixels32();
            int hits = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 c = pixels[i];
                float r = c.r / 255f;
                float g = c.g / 255f;
                float b = c.b / 255f;
                // Teal: green leads, blue close behind, red far below (the roofs); grass greens have much less blue, glass blues more blue than green.
                if (g > r * 1.35f && b > r * 1.1f && b > g * 0.62f && b < g * 1.02f && g > 0.25f)
                {
                    float value = Mathf.Max(g, b) / 0.72f;
                    pixels[i] = new Color(Mathf.Clamp01(Terracotta.r * value), Mathf.Clamp01(Terracotta.g * value), Mathf.Clamp01(Terracotta.b * value), c.a / 255f);
                    hits++;
                }
            }

            if (hits == 0)
            {
                Object.Destroy(copy);
                return null;
            }

            copy.SetPixels32(pixels);
            copy.Apply(true, true);
            var material = new Material(source) { name = source.name + " (village)" };
            material.mainTexture = copy;
            return material;
        }
    }
}
