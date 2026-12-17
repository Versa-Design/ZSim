#nullable enable
using UnityEngine;
using ZSim.Core.Ride;
using ZSim.Unity.App;

namespace ZSim.Unity.Split
{
    /// <summary>
    /// The pictures, names and colours of the boosts. The icons are drawn in code the first
    /// time they are asked for, from a few shapes with soft edges, the way the generated UI sprites are: a balloon,
    /// wind lines ending in an arrow, an open rear wing, a weight and a lightning bolt. No asset is added.
    /// </summary>
    public static class BoostIcons
    {
        private const int Size = 96;
        private const float Pixel = 2f / Size;

        private static readonly Sprite?[] Icons = new Sprite?[BoostConfig.KindCount + 1];
        private static Sprite? ring;

        private static readonly Color White = new Color(0.96f, 0.97f, 1f);
        private static readonly Color Steel = new Color(0.72f, 0.75f, 0.82f);
        private static readonly Color Sky = new Color(0.5f, 0.62f, 0.76f);
        private static readonly Color Amber = new Color(1f, 0.62f, 0.16f);
        private static readonly Color Bolt = new Color(1f, 0.86f, 0.25f);
        private static readonly Color Green = new Color(0.2f, 0.88f, 0.42f);

        /// <summary>The name shown in the pane, in the app language.</summary>
        public static string Name(BoostKind kind)
        {
            switch (kind)
            {
                case BoostKind.Lightweight:
                    return Loc.T("split.boost.lightweight");
                case BoostKind.Slipstream:
                    return Loc.T("split.boost.slipstream");
                case BoostKind.Drs:
                    return Loc.T("split.boost.drs");
                case BoostKind.Ballast:
                    return Loc.T("split.boost.ballast");
                case BoostKind.Turbo:
                    return Loc.T("split.boost.turbo");
                default:
                    return string.Empty;
            }
        }

        /// <summary>The colour of a boost in the HUD and around the rider while it runs.</summary>
        public static Color Colour(BoostKind kind)
        {
            switch (kind)
            {
                case BoostKind.Lightweight:
                    return new Color(0.7f, 0.88f, 1f);
                case BoostKind.Slipstream:
                    return new Color(1f, 0.62f, 0.16f);
                case BoostKind.Drs:
                    return Green;
                case BoostKind.Ballast:
                    return new Color(0.66f, 0.62f, 0.9f);
                case BoostKind.Turbo:
                    return new Color(1f, 0.26f, 0.24f);
                default:
                    return Color.white;
            }
        }

        /// <summary>The running boost to show when several run at once: the one that ends first.</summary>
        public static BoostKind Primary(in RideBoostState boost)
        {
            BoostKind best = BoostKind.None;
            double left = double.MaxValue;
            for (int k = 1; k <= BoostConfig.KindCount; k++)
            {
                double remaining = boost.LeftS((BoostKind)k);
                if (remaining > 0.0 && remaining < left)
                {
                    left = remaining;
                    best = (BoostKind)k;
                }
            }

            return best;
        }

        /// <summary>The icon of a boost: one unit wide as a world sprite, any size in the UI; null for <see cref="BoostKind.None"/>.</summary>
        public static Sprite? Icon(BoostKind kind)
        {
            int index = (int)kind;
            if (index <= 0 || index >= Icons.Length)
            {
                return null;
            }

            if (Icons[index] == null)
            {
                Icons[index] = Draw("Boost " + kind, kind);
            }

            return Icons[index];
        }

        /// <summary>Draws every icon now (at the start of a ride) instead of when it is first shown.</summary>
        public static void Prepare()
        {
            for (int k = 1; k <= BoostConfig.KindCount; k++)
            {
                Icon((BoostKind)k);
            }

            Ring();
        }

        /// <summary>A soft white ring, tinted by whoever draws it (the mark under a boosted rider).</summary>
        public static Sprite Ring()
        {
            if (ring == null)
            {
                var pixels = new Color[Size * Size];
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        float r = Point(x, y).magnitude;
                        float band = Mathf.Clamp01(Mathf.Min(r - 0.7f, 0.94f - r) / Pixel + 0.5f);
                        float halo = Mathf.Clamp01((r - 0.3f) / 0.4f) * Mathf.Clamp01((0.98f - r) / Pixel + 0.5f) * 0.28f;
                        pixels[(y * Size) + x] = new Color(1f, 1f, 1f, Mathf.Max(band, halo));
                    }
                }

                ring = Make("Boost ring", pixels);
            }

            return ring;
        }

        private static Sprite Draw(string name, BoostKind kind)
        {
            var pixels = new Color[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    Vector2 p = Point(x, y);
                    Color colour = new Color(0f, 0f, 0f, 0f);
                    switch (kind)
                    {
                        case BoostKind.Lightweight:
                            Lightweight(p, ref colour);
                            break;
                        case BoostKind.Slipstream:
                            Slipstream(p, ref colour);
                            break;
                        case BoostKind.Drs:
                            Drs(p, ref colour);
                            break;
                        case BoostKind.Ballast:
                            Ballast(p, ref colour);
                            break;
                        default:
                            Turbo(p, ref colour);
                            break;
                    }

                    pixels[(y * Size) + x] = colour;
                }
            }

            return Make(name, pixels);
        }

        private static Sprite Make(string name, Color[] pixels)
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f), Size);
            sprite.name = name;
            return sprite;
        }

        /// <summary>The centre of a pixel in the icon's own coordinates: -1 to 1, y up.</summary>
        private static Vector2 Point(int x, int y)
        {
            return new Vector2(((x + 0.5f) * Pixel) - 1f, ((y + 0.5f) * Pixel) - 1f);
        }

        // A balloon: the envelope with a highlight, the knot under it and a short string.
        private static void Lightweight(Vector2 p, ref Color colour)
        {
            Over(ref colour, Sky, Fill(Box(p, new Vector2(0.03f, -0.72f), new Vector2(0.026f, 0.22f), 0.02f, 8f)));
            Over(ref colour, White, Fill(Triangle(p, new Vector2(-0.12f, -0.54f), new Vector2(0.12f, -0.54f), new Vector2(0f, -0.36f))));
            Over(ref colour, White, Fill(Ellipse(p, new Vector2(0f, 0.24f), new Vector2(0.58f, 0.68f), 0f)));
            Over(ref colour, new Color(0.7f, 0.88f, 1f), Fill(Ellipse(p, new Vector2(-0.24f, 0.46f), new Vector2(0.09f, 0.2f), 28f)));
        }

        // Wind lines running to the right, the middle one ending in an arrow head.
        private static void Slipstream(Vector2 p, ref Color colour)
        {
            Over(ref colour, Steel, Fill(Box(p, new Vector2(-0.05f, 0.46f), new Vector2(0.46f, 0.07f), 0.07f, 0f)));
            Over(ref colour, Steel, Fill(Box(p, new Vector2(-0.28f, -0.46f), new Vector2(0.46f, 0.07f), 0.07f, 0f)));
            Over(ref colour, White, Fill(Box(p, new Vector2(-0.14f, 0f), new Vector2(0.74f, 0.075f), 0.07f, 0f)));
            Over(ref colour, Amber, Fill(Triangle(p, new Vector2(0.5f, 0.32f), new Vector2(0.5f, -0.32f), new Vector2(0.96f, 0f))));
        }

        // A rear wing seen from behind with the flap open: two end plates, the main plane, the flap lifted clear of it.
        private static void Drs(Vector2 p, ref Color colour)
        {
            Over(ref colour, Steel, Fill(Box(p, new Vector2(0f, -0.62f), new Vector2(0.07f, 0.26f), 0.02f, 0f)));
            Over(ref colour, White, Fill(Box(p, new Vector2(0f, -0.26f), new Vector2(0.74f, 0.13f), 0.05f, 0f)));
            Over(ref colour, Green, Fill(Box(p, new Vector2(0f, 0.36f), new Vector2(0.74f, 0.075f), 0.04f, 0f)));
            foreach (float x in new[] { -0.8f, 0.8f })
            {
                Over(ref colour, White, Fill(Box(p, new Vector2(x, 0.04f), new Vector2(0.085f, 0.62f), 0.04f, 0f)));
            }
        }

        // A weight: a block wider at the foot, with a ring to lift it by.
        private static void Ballast(Vector2 p, ref Color colour)
        {
            float ring = Mathf.Abs(Circle(p, new Vector2(0f, 0.42f), 0.3f)) - 0.075f;
            Over(ref colour, Steel, Fill(ring));
            float block = Mathf.Max(
                Triangle(p, new Vector2(-0.86f, -0.82f), new Vector2(0.86f, -0.82f), new Vector2(0f, 1.6f)),
                Box(p, new Vector2(0f, -0.3f), new Vector2(0.9f, 0.52f), 0f, 0f));
            Over(ref colour, Steel, Fill(block));
            Over(ref colour, new Color(0.93f, 0.95f, 1f), Fill(Box(p, new Vector2(0f, 0.13f), new Vector2(0.42f, 0.035f), 0.02f, 0f)));
        }

        // A lightning bolt: two triangles that overlap in the middle.
        private static void Turbo(Vector2 p, ref Color colour)
        {
            float bolt = Triangle(p, new Vector2(0.24f, 0.95f), new Vector2(-0.48f, -0.06f), new Vector2(0.14f, -0.06f));
            bolt = Mathf.Min(bolt, Triangle(p, new Vector2(-0.24f, -0.95f), new Vector2(0.48f, 0.16f), new Vector2(-0.1f, 0.16f)));
            Over(ref colour, Bolt, Fill(bolt));
        }

        /// <summary>Coverage of a pixel by a shape from its signed distance (negative inside), with a one-pixel soft edge.</summary>
        private static float Fill(float distance)
        {
            return Mathf.Clamp01(0.5f - (distance / Pixel));
        }

        private static void Over(ref Color colour, Color paint, float alpha)
        {
            if (alpha <= 0f)
            {
                return;
            }

            float keep = colour.a * (1f - alpha);
            float total = alpha + keep;
            colour = new Color(
                ((paint.r * alpha) + (colour.r * keep)) / total,
                ((paint.g * alpha) + (colour.g * keep)) / total,
                ((paint.b * alpha) + (colour.b * keep)) / total,
                total);
        }

        private static Vector2 Local(Vector2 p, Vector2 centre, float degrees)
        {
            Vector2 d = p - centre;
            float a = -degrees * Mathf.Deg2Rad;
            return new Vector2((d.x * Mathf.Cos(a)) - (d.y * Mathf.Sin(a)), (d.x * Mathf.Sin(a)) + (d.y * Mathf.Cos(a)));
        }

        private static float Circle(Vector2 p, Vector2 centre, float radius)
        {
            return (p - centre).magnitude - radius;
        }

        private static float Ellipse(Vector2 p, Vector2 centre, Vector2 radii, float degrees)
        {
            Vector2 q = Local(p, centre, degrees);
            float k = new Vector2(q.x / radii.x, q.y / radii.y).magnitude;
            return (k - 1f) * Mathf.Min(radii.x, radii.y);
        }

        private static float Box(Vector2 p, Vector2 centre, Vector2 half, float round, float degrees)
        {
            Vector2 q = Local(p, centre, degrees);
            float qx = Mathf.Abs(q.x) - (half.x - round);
            float qy = Mathf.Abs(q.y) - (half.y - round);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - round;
        }

        private static float Triangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            // Wound either way: the largest signed distance to the three edges, flipped to "negative inside".
            float sign = Mathf.Sign(((b.x - a.x) * (c.y - a.y)) - ((b.y - a.y) * (c.x - a.x)));
            return Mathf.Max(Edge(p, a, b, sign), Mathf.Max(Edge(p, b, c, sign), Edge(p, c, a, sign)));
        }

        private static float Edge(Vector2 p, Vector2 a, Vector2 b, float sign)
        {
            Vector2 e = (b - a).normalized;
            return -sign * ((e.x * (p.y - a.y)) - (e.y * (p.x - a.x)));
        }
    }
}
