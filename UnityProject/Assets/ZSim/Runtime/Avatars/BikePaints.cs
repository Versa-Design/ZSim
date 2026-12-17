#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace ZSim.Unity.Avatars
{
    /// <summary>
    /// The bikes' paint: one ZSim/Rider/Paint material per frame colour and accent, shared by the frame,
    /// wheels, crank and saddle of every bike in that colour: Shell is the frame colour, Stripe the decals' accent, Band a
    /// near black; everything else on a bike carries its own vertex colour.
    /// </summary>
    public static class BikePaints
    {
        private static readonly Dictionary<ulong, Material> materials = new Dictionary<ulong, Material>();

        /// <summary>The shared material of a frame colour and accent (0xRRGGBB, sRGB), made on first use (null without the shader).</summary>
        public static Material? Material(uint frame, uint accent)
        {
            ulong key = ((ulong)frame << 32) | accent;
            if (materials.TryGetValue(key, out Material material))
            {
                return material;
            }

            Shader? shader = Resources.Load<Shader>("RiderPaint");
            if (shader == null)
            {
                shader = Shader.Find("ZSim/Rider/Paint");
            }

            if (shader == null)
            {
                return null;
            }

            material = new Material(shader) { name = "Bike " + frame.ToString("X6") + " " + accent.ToString("X6") };
            material.SetColor("_ShellColor", Colour(frame));
            material.SetColor("_StripeColor", Colour(accent));
            material.SetColor("_BandColor", new Color(0.07f, 0.07f, 0.08f));
            materials.Add(key, material);
            return material;
        }

        /// <summary>Materials made so far (tests).</summary>
        public static int Count => materials.Count;

        public static Color Colour(uint rgb)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
        }
    }
}
