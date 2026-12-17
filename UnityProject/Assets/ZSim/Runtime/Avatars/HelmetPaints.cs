#nullable enable
using UnityEngine;

namespace ZSim.Unity.Avatars
{
    /// <summary>
    /// The helmet colourways: shell, stripe and lower band for the ZSim/Rider/Paint shader, one material
    /// each, shared by every helmet style and every rider wearing it. Colourway 0 is the player's (Zycle white, red and black).
    /// </summary>
    public static class HelmetPaints
    {
        private static readonly Color White = new Color(0.94f, 0.94f, 0.93f);
        private static readonly Color Black = new Color(0.07f, 0.07f, 0.08f);
        private static readonly Color Graphite = new Color(0.16f, 0.16f, 0.17f);
        private static readonly Color Red = new Color(0.78f, 0.07f, 0.12f);

        private static readonly (string Name, Color Shell, Color Stripe, Color Band)[] Colourways =
        {
            ("White red", White, Red, Black),
            ("Black red", Black, Red, Graphite),
            ("Red white", new Color(0.75f, 0.06f, 0.10f), White, White),
            ("White black", White, Black, Black),
            ("Grey white", new Color(0.45f, 0.47f, 0.50f), White, Black),
            ("Navy white", new Color(0.09f, 0.15f, 0.34f), White, new Color(0.05f, 0.08f, 0.18f)),
            ("Black yellow", Black, new Color(0.98f, 0.80f, 0.10f), Graphite),
            ("White teal", White, new Color(0.05f, 0.58f, 0.63f), Graphite),
        };

        private static readonly Material?[] materials = new Material?[Colourways.Length];

        public static int Count => Colourways.Length;

        /// <summary>The shell colour of a colourway (the NPC's shoes and bottle follow it).</summary>
        public static Color Shell(int colourway) => Colourways[Wrap(colourway)].Shell;

        /// <summary>The shared material of a colourway, made on first use (null if the shader is missing).</summary>
        public static Material? Material(int colourway)
        {
            int i = Wrap(colourway);
            if (materials[i] != null)
            {
                return materials[i];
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

            var material = new Material(shader) { name = "Helmet " + Colourways[i].Name };
            material.SetColor("_ShellColor", Colourways[i].Shell);
            material.SetColor("_StripeColor", Colourways[i].Stripe);
            material.SetColor("_BandColor", Colourways[i].Band);
            materials[i] = material;
            return material;
        }

        private static int Wrap(int colourway) => ((colourway % Colourways.Length) + Colourways.Length) % Colourways.Length;
    }
}
