#nullable enable
using UnityEngine;

namespace ZSim.Unity.Avatars
{
    /// <summary>
    /// The rider's head as a signed distance, in metres around the head transform: x right, y up,
    /// z forward. Skull, jaw, chin, nose, ears and neck from adult averages (head 20 × 15.4 cm, crown to chin 22.4 cm,
    /// the lower third of the face, nose to chin, about 7 cm). The
    /// helmets are sized round it, their straps lie on it, and the review mannequin is meshed from it.
    /// </summary>
    public static class HeadShape
    {
        public static readonly Vector3 SkullCentre = new Vector3(0f, 0.02f, -0.008f);
        public static readonly Vector3 SkullRadii = new Vector3(0.077f, 0.10f, 0.10f);

        private static readonly Vector3 JawCentre = new Vector3(0f, -0.046f, 0.03f);
        private static readonly Vector3 JawRadii = new Vector3(0.058f, 0.058f, 0.064f);
        private static readonly Vector3 ChinCentre = new Vector3(0f, -0.086f, 0.06f);
        private static readonly Vector3 ChinRadii = new Vector3(0.022f, 0.017f, 0.02f);
        private static readonly Vector3 NoseCentre = new Vector3(0f, -0.008f, 0.094f);
        private static readonly Vector3 NoseRadii = new Vector3(0.011f, 0.022f, 0.017f);
        private static readonly Vector3 EarCentre = new Vector3(0.076f, -0.005f, -0.012f);
        private static readonly Vector3 EarRadii = new Vector3(0.008f, 0.031f, 0.019f);
        private static readonly Vector3 NeckTop = new Vector3(0f, -0.07f, -0.025f);
        private static readonly Vector3 NeckBottom = new Vector3(0f, -0.26f, -0.035f);
        private const float NeckRadius = 0.053f;

        /// <summary>Signed distance in metres (negative inside), close to exact near the surface.</summary>
        public static float Distance(Vector3 p)
        {
            return SmoothMin(FaceDistance(p), Capsule(p, NeckTop, NeckBottom, NeckRadius), 0.03f);
        }

        /// <summary>The head without its neck (the rider's neck leans with the torso: <see cref="HeadBuilder"/>).</summary>
        public static float FaceDistance(Vector3 p)
        {
            float d = Ellipsoid(p - SkullCentre, SkullRadii);
            d = SmoothMin(d, Ellipsoid(p - JawCentre, JawRadii), 0.025f);
            d = SmoothMin(d, Ellipsoid(p - ChinCentre, ChinRadii), 0.012f);
            d = SmoothMin(d, Ellipsoid(p - NoseCentre, NoseRadii), 0.008f);
            d = SmoothMin(d, Ellipsoid(new Vector3(Mathf.Abs(p.x), p.y, p.z) - EarCentre, EarRadii), 0.004f);
            return d;
        }

        /// <summary>The outward surface normal near <paramref name="p"/>.</summary>
        public static Vector3 Normal(Vector3 p)
        {
            const float h = 0.0005f;
            var n = new Vector3(
                Distance(p + new Vector3(h, 0f, 0f)) - Distance(p - new Vector3(h, 0f, 0f)),
                Distance(p + new Vector3(0f, h, 0f)) - Distance(p - new Vector3(0f, h, 0f)),
                Distance(p + new Vector3(0f, 0f, h)) - Distance(p - new Vector3(0f, 0f, h)));
            return n.sqrMagnitude > 1e-20f ? n.Unit() : Vector3.up;
        }

        /// <summary>Moves <paramref name="p"/> along the normal until it lies <paramref name="offset"/> off the surface.</summary>
        public static Vector3 Project(Vector3 p, float offset)
        {
            for (int i = 0; i < 8; i++)
            {
                float d = Distance(p) - offset;
                if (Mathf.Abs(d) < 1e-5f)
                {
                    break;
                }

                p -= Normal(p) * d;
            }

            return p;
        }

        /// <summary>The radius of the skull ellipsoid along a unit direction from <see cref="SkullCentre"/>.</summary>
        public static float SkullRadius(Vector3 direction)
        {
            float x = direction.x / SkullRadii.x;
            float y = direction.y / SkullRadii.y;
            float z = direction.z / SkullRadii.z;
            return 1f / Mathf.Sqrt((x * x) + (y * y) + (z * z));
        }

        /// <summary>Inigo Quilez's ellipsoid bound: exact on the surface, close to it nearby.</summary>
        public static float Ellipsoid(Vector3 p, Vector3 radii)
        {
            float k0 = new Vector3(p.x / radii.x, p.y / radii.y, p.z / radii.z).magnitude;
            float k1 = new Vector3(p.x / (radii.x * radii.x), p.y / (radii.y * radii.y), p.z / (radii.z * radii.z)).magnitude;
            return k1 > 1e-9f ? k0 * (k0 - 1f) / k1 : -Mathf.Min(radii.x, Mathf.Min(radii.y, radii.z));
        }

        public static float Capsule(Vector3 p, Vector3 a, Vector3 b, float radius)
        {
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Vector3.Dot(ab, ab));
            return (p - (a + (ab * t))).magnitude - radius;
        }

        public static float SmoothMin(float a, float b, float k)
        {
            float h = Mathf.Clamp01(0.5f + (0.5f * (b - a) / k));
            return Mathf.Lerp(b, a, h) - (k * h * (1f - h));
        }
    }
}
