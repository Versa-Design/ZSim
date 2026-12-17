#nullable enable
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using ZSim.Core.Garage;
using ZSim.Core.Profiles;

namespace ZSim.Unity.Avatars
{
    /// <summary>
    /// The head's details, in metres around the head transform as <see cref="HeadShape"/>: how far the face
    /// preset moves the skin below the brow, where hair grows and how thick it lies, where a cap sits, and the pieces a look
    /// adds (bun, ponytail, braid, long hair at the back, the cap's peak, the glasses). <see cref="HeadBuilder"/> puts them
    /// on the head's grid. The hairline here and in the kit shader (RiderKit.shader, HairlineY) must stay the same.
    /// </summary>
    public static class HeadDetails
    {
        /// <summary>Hair (and a cap over it) under a helmet lies no thicker than this, inside the helmet's clearance.</summary>
        public const float UnderHelmetM = 0.005f;

        /// <summary>The same under the leather hairnet, whose strips lie closer to the head.</summary>
        public const float UnderHairnetM = 0.003f;

        /// <summary>The cap's cloth over the hair.</summary>
        public const float CapClothM = 0.0025f;

        /// <summary>Under a cap without a helmet, hair is pressed to this.</summary>
        public const float UnderCapM = 0.003f;

        /// <summary>Face shaping stops above this height (the brow): the skull, and so the helmets' fit, stays as built.</summary>
        public const float FaceTopM = 0.045f;

        // The hairline: |azimuth| round the skull's vertical axis (0 the face, pi the nape) and the height above which hair grows.
        private static readonly Vector2[] Hairline =
        {
            new Vector2(0f, 0.072f),
            new Vector2(0.55f, 0.068f),
            new Vector2(0.85f, 0.05f),
            new Vector2(1.12f, 0.036f),
            new Vector2(1.62f, 0.036f),
            new Vector2(1.88f, 0.02f),
            new Vector2(2.15f, -0.035f),
            new Vector2(2.6f, -0.062f),
            new Vector2(Mathf.PI, -0.07f),
        };

        // Under a helmet, hair lies flat below this line round the sides and back: a little above the rim, where the straps
        // and the retention cradle lie on the head.
        private static readonly Vector2[] StrapLine =
        {
            new Vector2(1.0f, 0.044f),
            new Vector2(1.5f, 0.042f),
            new Vector2(1.9f, 0.03f),
            new Vector2(2.2f, 0.024f),
            new Vector2(2.5f, 0.006f),
            new Vector2(2.8f, -0.012f),
            new Vector2(Mathf.PI, -0.014f),
        };

        // The upper edge of a beard: from the sideburn down the cheek to the corners of the mouth. As the shader's.
        private static readonly Vector2[] BeardLine =
        {
            new Vector2(0.45f, -0.05f),
            new Vector2(0.9f, -0.034f),
            new Vector2(1.2f, -0.01f),
            new Vector2(1.3f, -0.006f),
        };

        // Where a cap's band runs.
        private static readonly Vector2[] CapLine =
        {
            new Vector2(0f, 0.038f),
            new Vector2(0.9f, 0.036f),
            new Vector2(1.4f, 0.034f),
            new Vector2(1.9f, 0.018f),
            new Vector2(2.4f, -0.012f),
            new Vector2(Mathf.PI, -0.028f),
        };

        /// <summary>|Azimuth| of a point round the skull's vertical axis: 0 straight ahead, pi straight back.</summary>
        public static float Azimuth(Vector3 p)
        {
            return Mathf.Abs(Mathf.Atan2(p.x, p.z - HeadShape.SkullCentre.z));
        }

        /// <summary>The height of the hairline at an azimuth; lower at the nape and without sideburns on a female head.</summary>
        public static float HairlineY(float azimuth, bool female)
        {
            float y = Table(Hairline, azimuth);
            if (female)
            {
                y -= 0.008f * Mathf.Clamp01((azimuth - 2.2f) / 0.9f);
            }
            else
            {
                // Sideburns in front of the ear.
                float sideburn = Mathf.Clamp01(1f - (Mathf.Abs(azimuth - 1.22f) / 0.08f));
                y = Mathf.Lerp(y, -0.008f, Mathf.Clamp01(sideburn * 3f));
            }

            return y;
        }

        /// <summary>0 to 1: how much of the head's grid at a point is hair (soft, for the thickness; the shader draws the edge).</summary>
        public static float HairCover(Vector3 p, HairStyle style, bool female)
        {
            float azimuth = Azimuth(p);
            float above = p.y - HairlineY(azimuth, female);
            if (style == HairStyle.Bald)
            {
                return 0f;
            }

            return Smooth(0f, 0.012f, above);
        }

        /// <summary>How thick the hair lies at a point of the head, m.</summary>
        public static float HairThickness(Vector3 p, HeadLook look)
        {
            bool female = look.Sex == Sex.Female;
            float cover = HairCover(p, look.Hair, female);
            if (cover <= 0f)
            {
                return 0f;
            }

            float t;
            switch (look.Hair)
            {
                case HairStyle.Buzz:
                    t = 0.0015f;
                    break;
                case HairStyle.Bald:
                    t = 0.0006f;
                    break;
                case HairStyle.Curly:
                    t = 0.015f * (1f + (0.22f * Mathf.Sin(p.x * 260f) * Mathf.Sin(p.y * 240f) * Mathf.Sin(p.z * 250f)));
                    break;
                case HairStyle.SidePart:
                    t = 0.008f + (0.004f * Smooth(-0.02f, 0.04f, p.x) * Smooth(0.04f, 0.1f, p.y));
                    break;
                case HairStyle.Quiff:
                    t = 0.006f + (0.016f * Bump(p - new Vector3(0f, 0.095f, 0.055f), 0.04f));
                    break;
                case HairStyle.Bun:
                case HairStyle.Ponytail:
                case HairStyle.Braid:
                    t = 0.004f;
                    break;
                case HairStyle.Long:
                    t = 0.008f;
                    break;
                default:
                    t = 0.006f - (0.002f * Smooth(0.02f, -0.03f, p.y));
                    break;
            }

            // Under a helmet hair is pressed into the room the helmet leaves.
            float room = look.Helmet ? (look.HelmetId == "helmet_hairnet" ? UnderHairnetM : UnderHelmetM) : float.MaxValue;
            t = Mathf.Min(t, room);

            t *= Flat(p, look);

            if (look.Cap)
            {
                t = Mathf.Lerp(t, Mathf.Min(t, Mathf.Min(UnderCapM, room - CapClothM)), CapCover(p));
            }

            return t * cover;
        }

        /// <summary>How far hair and a cap lift the head's surface at a point, m (the face's shaping apart).</summary>
        public static float Lift(Vector3 p, HeadLook look)
        {
            float hair = HairThickness(p, look);
            float cap = look.Cap ? CapCover(p) : 0f;
            float cloth = CapClothM * (look.Helmet ? Mathf.Max(0.1f, Flat(p, look)) : 1f);
            return Mathf.Lerp(hair, hair + cloth, cap);
        }

        /// <summary>
        /// 0.05 to 1: how flat hair lies at a point. Over the ears it lies flat; under a helmet also in front of and behind them
        /// and round the back below the rim, where the straps and the cradle lie on the head (a cap's cloth too).
        /// </summary>
        private static float Flat(Vector3 p, HeadLook look)
        {
            float azimuth = Azimuth(p);
            if (look.Helmet)
            {
                float line = Table(StrapLine, azimuth);
                return Mathf.Lerp(1f, 0.05f + (0.95f * Smooth(line - 0.004f, line + 0.008f, p.y)), Smooth(0.85f, 1.05f, azimuth));
            }

            float side = Smooth(0.85f, 1.05f, azimuth) * Smooth(2.05f, 1.85f, azimuth);
            return Mathf.Lerp(1f, Smooth(0.012f, 0.038f, p.y), side);
        }

        /// <summary>0 to 1: how much of a point lies under a cap.</summary>
        public static float CapCover(Vector3 p)
        {
            return Smooth(-0.003f, 0.003f, p.y - Table(CapLine, Azimuth(p)));
        }

        /// <summary>How far the face preset moves the skin at a point along its normal, m; nothing above the brow.</summary>
        public static float FaceOffset(Vector3 p, HeadLook look)
        {
            if (p.y > FaceTopM || p.z < -0.06f)
            {
                return 0f;
            }

            var q = new Vector3(Mathf.Abs(p.x), p.y, p.z);
            float front = Smooth(0.02f, 0.06f, p.z);
            float jaw = (float)look.Jaw;
            float cheeks = (float)look.Cheeks;
            float chin = (float)look.Chin;
            float brow = (float)look.Brow;
            float lips = (float)look.Lips;
            float noseLength = (float)look.NoseLength;
            float noseWidth = (float)look.NoseWidth;

            float d = 0f;

            // Every face: eye sockets with the eyeball in them, the brow ridge over them, cheekbones, the nostrils' wings, the lips.
            Vector2 eye = new Vector2((q.x - 0.032f) / 0.017f, (q.y - 0.008f) / 0.012f);
            d -= 0.0045f * Gauss(eye.sqrMagnitude) * front;
            d += 0.0018f * Gauss(new Vector2((q.x - 0.032f) / 0.009f, (q.y - 0.007f) / 0.006f).sqrMagnitude) * front;
            d += (0.0022f + (0.0016f * brow)) * Gauss(new Vector2((q.x - 0.03f) / 0.026f, (q.y - 0.027f) / 0.006f).sqrMagnitude) * front;
            d += (0.0025f + (0.0018f * cheeks)) * Gauss(new Vector2((q.x - 0.05f) / 0.016f, (q.y + 0.014f) / 0.013f).sqrMagnitude) * Smooth(0f, 0.04f, p.z);
            d += 0.004f * cheeks * Gauss(new Vector2((q.x - 0.045f) / 0.018f, (q.y + 0.045f) / 0.016f).sqrMagnitude) * Smooth(0f, 0.04f, p.z);
            d += (0.0014f + (0.0016f * noseWidth)) * Gauss(new Vector2((q.x - 0.012f) / 0.006f, (q.y + 0.024f) / 0.007f).sqrMagnitude) * front;
            d += 0.003f * noseLength * Gauss(new Vector2(q.x / 0.009f, (q.y + 0.012f) / 0.016f).sqrMagnitude) * front;
            d += (0.0018f + (0.0012f * lips)) * Gauss(new Vector2(q.x / 0.02f, (q.y + 0.045f) / 0.005f).sqrMagnitude) * front;
            d += (0.002f + (0.0012f * lips)) * Gauss(new Vector2(q.x / 0.018f, (q.y + 0.059f) / 0.006f).sqrMagnitude) * front;
            d += 0.0045f * chin * Gauss(new Vector2(q.x / 0.02f, (q.y + 0.088f) / 0.015f).sqrMagnitude) * front;
            d += 0.0045f * jaw * Gauss((q - new Vector3(0.05f, -0.068f, 0.025f)).sqrMagnitude / (0.022f * 0.022f));
            if (look.FacialHair == FacialHair.Beard)
            {
                d += 0.004f * BeardCover(p, FacialHair.Beard);
            }

            return d * Smooth(FaceTopM, FaceTopM - 0.01f, p.y);
        }

        /// <summary>0 to 1: where facial hair of a kind grows (the lips kept clear). Matches the shader's beard.</summary>
        public static float BeardCover(Vector3 p, FacialHair kind)
        {
            if (kind == FacialHair.None || p.z < -0.03f)
            {
                return 0f;
            }

            float ax = Mathf.Abs(p.x);
            float azimuth = Azimuth(p);
            float top = Table(BeardLine, azimuth);
            float beard = Smooth(0.002f, -0.002f, p.y - top) * Smooth(-0.115f, -0.105f, p.y) * Smooth(1.3f, 1.2f, azimuth);
            float moustache = Smooth(0.003f, 0f, Mathf.Abs(p.y + 0.039f) - 0.004f) * Smooth(0.03f, 0.024f, ax) * Smooth(0.05f, 0.07f, p.z);
            float lips = Gauss(new Vector2(ax / 0.022f, (p.y + 0.052f) / 0.011f).sqrMagnitude * 4f);
            switch (kind)
            {
                case FacialHair.Moustache:
                    return moustache;
                case FacialHair.Goatee:
                    float gx = ax / (0.009f + (0.009f * Mathf.Clamp01((-0.06f - p.y) / 0.025f)));
                    float gy = (p.y + 0.087f) / 0.029f;
                    float goatee = Smooth(1f, 0.6f, (gx * gx) + (gy * gy)) * Smooth(-0.057f, -0.062f, p.y) * Smooth(0.03f, 0.05f, p.z);
                    return Mathf.Max(moustache, goatee) * (1f - lips);
                default:
                    return Mathf.Max(beard, moustache) * (1f - lips);
            }
        }

        /// <summary>Baked occlusion of the skin at a point: the eye sockets, under the nose and chin, behind the ears.</summary>
        public static float Occlusion(Vector3 p, Vector3 normal)
        {
            var q = new Vector3(Mathf.Abs(p.x), p.y, p.z);
            float ao = 1f;
            ao -= 0.35f * Gauss(new Vector2((q.x - 0.032f) / 0.015f, (q.y - 0.006f) / 0.01f).sqrMagnitude) * Smooth(0.03f, 0.07f, p.z);
            ao -= 0.25f * Gauss(new Vector2(q.x / 0.014f, (q.y + 0.032f) / 0.005f).sqrMagnitude) * Smooth(0.06f, 0.09f, p.z);
            ao -= 0.3f * Smooth(-0.084f, -0.106f, p.y) * Smooth(-0.2f, -0.8f, normal.y) * Smooth(0.015f, 0.045f, p.z);
            ao -= 0.25f * Gauss((q - new Vector3(0.07f, -0.005f, -0.03f)).sqrMagnitude / (0.012f * 0.012f));
            return Mathf.Clamp01(ao);
        }

        /// <summary>The pieces a look adds to the head: hair at the back, the cap's peak, the glasses.</summary>
        public static void AddPieces(HeadMesh mesh, HeadLook look)
        {
            switch (look.Hair)
            {
                case HairStyle.Bun:
                    mesh.Ellipsoid(new Vector3(0f, -0.046f, -0.11f), new Vector3(0.026f, 0.02f, 0.017f), 12, 8, HeadMesh.HairPiece);
                    break;
                case HairStyle.Ponytail:
                    Ponytail(mesh);
                    break;
                case HairStyle.Braid:
                    Braid(mesh);
                    break;
                case HairStyle.Long:
                    LongHair(mesh, look.Helmet);
                    break;
            }

            if (look.Cap)
            {
                Peak(mesh);
            }

            switch (look.Glasses)
            {
                case GlassesShape.Wrap:
                    Wrap(mesh, false);
                    break;
                case GlassesShape.Shield:
                    Wrap(mesh, true);
                    break;
                case GlassesShape.HalfRim:
                    HalfRim(mesh);
                    break;
                case GlassesShape.Round:
                    Round(mesh);
                    break;
            }
        }

        // Down the nape and back over the top of the back, which the riding lean brings up nearly to the nape (head space).
        private static readonly Vector3[] Tail =
        {
            new Vector3(0f, -0.05f, -0.094f),
            new Vector3(0f, -0.06f, -0.118f),
            new Vector3(0f, -0.048f, -0.146f),
            new Vector3(0f, -0.037f, -0.174f),
            new Vector3(0f, -0.03f, -0.203f),
            new Vector3(0f, -0.026f, -0.23f),
        };

        private static void Ponytail(HeadMesh mesh)
        {
            mesh.Ribbon(Tail, new[] { 0.014f, 0.019f, 0.02f, 0.018f, 0.013f, 0.005f }, new[] { 0.01f, 0.01f, 0.009f, 0.008f, 0.006f, 0.003f }, new float[6], 12, HeadMesh.HairPiece);
            // The band round the tie.
            mesh.Tube(new[] { new Vector3(0f, -0.05f, -0.094f), new Vector3(0f, -0.054f, -0.104f) }, new[] { 0.0135f, 0.0135f }, 12, HeadMesh.HairPiece);
        }

        private static void Braid(HeadMesh mesh)
        {
            const int lobes = 10;
            for (int i = 0; i < lobes; i++)
            {
                float t = (i + 0.5f) / lobes * (Tail.Length - 1);
                int k = Mathf.Min((int)t, Tail.Length - 2);
                Vector3 centre = Vector3.Lerp(Tail[k], Tail[k + 1], t - k) + new Vector3((i % 2 == 0 ? 1f : -1f) * 0.004f, 0f, 0f);
                Vector3 along = Tail[k + 1] - Tail[k];
                float r = Mathf.Lerp(0.013f, 0.007f, i / (float)(lobes - 1));
                Quaternion turn = Quaternion.LookRotation(Vector3.Cross(along, Vector3.right), along) * Quaternion.Euler(0f, (i % 2 == 0 ? 1f : -1f) * 25f, 0f);
                mesh.Ellipsoid(centre, new Vector3(r, r * 1.5f, r * 0.7f), 8, 6, HeadMesh.HairPiece, turn);
            }
        }

        /// <summary>Hair gathered from inside the back of the head out over the nape, falling over the top of the back.</summary>
        private static void LongHair(HeadMesh mesh, bool helmet)
        {
            var path = new[]
            {
                new Vector3(0f, helmet ? -0.03f : -0.02f, -0.08f),
                new Vector3(0f, -0.05f, -0.1f),
                new Vector3(0f, -0.062f, -0.124f),
                new Vector3(0f, -0.05f, -0.156f),
                new Vector3(0f, -0.04f, -0.186f),
                new Vector3(0f, -0.033f, -0.218f),
                new Vector3(0f, -0.029f, -0.245f),
            };
            float[] widths = { 0.05f, 0.052f, 0.05f, 0.046f, 0.04f, 0.032f, 0.016f };
            float[] thick = { 0.012f, 0.01f, 0.008f, 0.007f, 0.006f, 0.005f, 0.003f };
            float[] curl = { 2f, 1f, 0f, 0f, 0f, 0f, 0f };
            mesh.Ribbon(path, widths, thick, curl, 16, HeadMesh.HairPiece);
        }

        /// <summary>The cap's short peak, from the band at the forehead, a little down.</summary>
        private static void Peak(HeadMesh mesh)
        {
            const int across = 9;
            const int outward = 5;
            var grid = new Vector3[across, outward];
            for (int u = 0; u < across; u++)
            {
                float x = Mathf.Lerp(-0.058f, 0.058f, u / (float)(across - 1));
                float rootZ = 0.091f - (9f * x * x) + 0.004f;
                float length = 0.048f * Mathf.Sqrt(Mathf.Max(0f, 1f - ((x / 0.062f) * (x / 0.062f))));
                for (int t = 0; t < outward; t++)
                {
                    float f = t / (float)(outward - 1);
                    grid[u, t] = new Vector3(x * (1f + (0.12f * f)), 0.037f - (0.011f * f) - (0.004f * f * f), rootZ + (length * f));
                }
            }

            mesh.Sheet(grid, _ => Vector3.up, 0.003f, HeadMesh.CapPiece);
        }

        /// <summary>Wraparound glasses, or a shield (one taller lens across both eyes); the lens band follows the face round.</summary>
        private static void Wrap(HeadMesh mesh, bool shield)
        {
            const int across = 17;
            const int high = 4;
            float halfWidth = shield ? 0.074f : 0.071f;
            float topY = shield ? 0.034f : 0.027f;
            float bottomY = shield ? -0.01f : -0.004f;
            var lens = new Vector3[across, high];
            var bar = new List<Vector3>();
            for (int u = 0; u < across; u++)
            {
                float x = Mathf.Lerp(-halfWidth, halfWidth, u / (float)(across - 1));
                float z = 0.109f - (12.5f * x * x);
                float edge = Mathf.Clamp01((Mathf.Abs(x) - (halfWidth * 0.7f)) / (halfWidth * 0.3f));
                float top = topY - (0.006f * edge);
                // The lens rises over the bridge of the nose.
                float bottom = Mathf.Lerp(bottomY, 0.012f, Gauss((x / 0.015f) * (x / 0.015f))) + (0.012f * edge * edge);
                for (int t = 0; t < high; t++)
                {
                    float y = Mathf.Lerp(top, bottom, t / (float)(high - 1));
                    lens[u, t] = new Vector3(x, y, z - (0.004f * (t / (float)(high - 1))));
                }

                bar.Add(new Vector3(x, top + 0.0015f, z - 0.001f));
            }

            mesh.Sheet(lens, p => new Vector3(p.x * 2f, 0f, p.z + 0.05f), 0.002f, HeadMesh.Lens);
            mesh.Tube(bar.ToArray(), Fill(bar.Count, shield ? 0.0034f : 0.0021f), 6, HeadMesh.Frame);
            Arms(mesh, lens[0, 0], lens[across - 1, 0]);
        }

        private static void HalfRim(HeadMesh mesh)
        {
            const int across = 7;
            const int high = 4;
            var bar = new List<Vector3>();
            foreach (float side in new[] { -1f, 1f })
            {
                var lens = new Vector3[across, high];
                for (int u = 0; u < across; u++)
                {
                    float x = side * Mathf.Lerp(0.009f, 0.066f, u / (float)(across - 1));
                    float z = 0.108f - (12f * x * x);
                    float f = u / (float)(across - 1);
                    float bottom = -0.002f + (0.008f * (1f - Mathf.Sin(f * Mathf.PI))) + (f < 0.2f ? 0.006f : 0f);
                    for (int t = 0; t < high; t++)
                    {
                        lens[u, t] = new Vector3(x, Mathf.Lerp(0.025f, bottom, t / (float)(high - 1)), z - (0.003f * t / (high - 1)));
                    }
                }

                mesh.Sheet(lens, p => new Vector3(p.x * 2f, 0f, p.z + 0.05f), 0.002f, HeadMesh.Lens);
            }

            for (int u = 0; u <= 16; u++)
            {
                float x = Mathf.Lerp(-0.068f, 0.068f, u / 16f);
                bar.Add(new Vector3(x, 0.0265f, 0.108f - (12f * x * x) - 0.001f));
            }

            mesh.Tube(bar.ToArray(), Fill(bar.Count, 0.0028f), 6, HeadMesh.Frame);
            Arms(mesh, bar[0], bar[bar.Count - 1]);
        }

        private static void Round(HeadMesh mesh)
        {
            const float radius = 0.0185f;
            foreach (float side in new[] { -1f, 1f })
            {
                var centre = new Vector3(side * 0.033f, 0.01f, 0.097f);
                Quaternion turn = Quaternion.Euler(0f, side * 10f, 0f);
                mesh.Disc(centre, turn * Vector3.forward, radius, 0.002f, 16, HeadMesh.Lens);
                var ring = new Vector3[17];
                for (int k = 0; k <= 16; k++)
                {
                    float a = k * Mathf.PI * 2f / 16f;
                    ring[k] = centre + (turn * new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
                }

                mesh.Tube(ring, Fill(ring.Length, 0.0016f), 5, HeadMesh.Frame);
            }

            mesh.Tube(new[] { new Vector3(-0.0145f, 0.016f, 0.1f), new Vector3(0f, 0.018f, 0.103f), new Vector3(0.0145f, 0.016f, 0.1f) }, Fill(3, 0.0014f), 5, HeadMesh.Frame);
            Arms(mesh, new Vector3(-0.051f, 0.012f, 0.094f), new Vector3(0.051f, 0.012f, 0.094f));
        }

        /// <summary>The arms from the frame's ends back over the ears.</summary>
        private static void Arms(HeadMesh mesh, Vector3 left, Vector3 right)
        {
            foreach (Vector3 end in new[] { left, right })
            {
                float side = Mathf.Sign(end.x);
                var path = new[]
                {
                    end,
                    new Vector3(side * 0.08f, 0.023f, 0.035f),
                    new Vector3(side * 0.083f, 0.03f, -0.012f),
                    new Vector3(side * 0.08f, 0.017f, -0.035f),
                };
                mesh.Tube(path, Fill(path.Length, 0.0016f), 5, HeadMesh.Frame);
            }
        }

        private static float[] Fill(int count, float value)
        {
            var values = new float[count];
            for (int i = 0; i < count; i++)
            {
                values[i] = value;
            }

            return values;
        }

        /// <summary>Piecewise linear in a table of (x, y) sorted by x, eased between knots.</summary>
        private static float Table(Vector2[] table, float x)
        {
            if (x <= table[0].x)
            {
                return table[0].y;
            }

            for (int i = 1; i < table.Length; i++)
            {
                if (x <= table[i].x)
                {
                    float t = (x - table[i - 1].x) / (table[i].x - table[i - 1].x);
                    return Mathf.Lerp(table[i - 1].y, table[i].y, t * t * (3f - (2f * t)));
                }
            }

            return table[table.Length - 1].y;
        }

        /// <summary>Smoothstep from <paramref name="from"/> (0) to <paramref name="to"/> (1); either order.</summary>
        public static float Smooth(float from, float to, float x)
        {
            float t = Mathf.Clamp01((x - from) / (to - from));
            return t * t * (3f - (2f * t));
        }

        private static float Gauss(float squared)
        {
            return Mathf.Exp(-squared);
        }

        private static float Bump(Vector3 offset, float radius)
        {
            return Gauss(offset.sqrMagnitude / (radius * radius));
        }
    }

    /// <summary>
    /// The head mesh as it is built: per vertex a position, a normal, its place on the head in uv0 (the
    /// point before hair and face shaping moved it), the kit shader's part in uv1, and in the colour: r 1 for a piece of hair,
    /// g the cap's cover, b baked occlusion.
    /// </summary>
    public sealed class HeadMesh
    {
        /// <summary>Colours of the pieces: hair, the cap, the glasses' frame and lens.</summary>
        public static readonly Piece HairPiece = new Piece(RiderKit.Head, new Color(1f, 0f, 0.85f, 1f));
        public static readonly Piece CapPiece = new Piece(RiderKit.Head, new Color(0f, 1f, 0.9f, 1f));
        public static readonly Piece Frame = new Piece(RiderKit.GlassesFrame, new Color(0f, 0f, 1f, 1f));
        public static readonly Piece Lens = new Piece(RiderKit.GlassesLens, new Color(0f, 0f, 1f, 1f));

        private readonly List<Vector3> positions = new List<Vector3>();
        private readonly List<Vector3> normals = new List<Vector3>();
        private readonly List<Vector3> places = new List<Vector3>();
        private readonly List<Vector2> parts = new List<Vector2>();
        private readonly List<Color> colours = new List<Color>();
        private readonly List<int> triangles = new List<int>();

        public int VertexCount => positions.Count;

        public int TriangleCount => triangles.Count / 3;

        public Vector3 PositionOf(int index) => positions[index];

        public int Vertex(Vector3 position, Vector3 normal, Vector3 place, int part, Color colour)
        {
            positions.Add(position);
            normals.Add(normal.Unit());
            places.Add(place);
            parts.Add(new Vector2(part, 0f));
            colours.Add(colour);
            return positions.Count - 1;
        }

        public int Vertex(Vector3 position, Vector3 normal, Piece piece)
        {
            return Vertex(position, normal, position, piece.Part, piece.Colour);
        }

        /// <summary>A triangle wound to face along <paramref name="facing"/>; degenerate ones are dropped.</summary>
        public void Triangle(int a, int b, int c, Vector3 facing)
        {
            Vector3 normal = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
            if (normal.sqrMagnitude < 1e-16f)
            {
                return;
            }

            bool flip = Vector3.Dot(normal, facing) < 0f;
            triangles.Add(a);
            triangles.Add(flip ? c : b);
            triangles.Add(flip ? b : c);
        }

        public void Quad(int a, int b, int c, int d, Vector3 facing)
        {
            Triangle(a, b, c, facing);
            Triangle(a, c, d, facing);
        }

        /// <summary>An ellipsoid, optionally turned (its y axis along the turn's up).</summary>
        public void Ellipsoid(Vector3 centre, Vector3 radii, int segments, int rings, Piece piece, Quaternion? turn = null)
        {
            Quaternion rotation = turn ?? Quaternion.identity;
            var index = new int[rings + 1, segments];
            for (int i = 0; i <= rings; i++)
            {
                float theta = i * Mathf.PI / rings;
                for (int k = 0; k < segments; k++)
                {
                    float phi = k * Mathf.PI * 2f / segments;
                    var unit = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi));
                    Vector3 local = Vector3.Scale(unit, radii);
                    Vector3 normal = new Vector3(unit.x / radii.x, unit.y / radii.y, unit.z / radii.z);
                    index[i, k] = Vertex(centre + (rotation * local), rotation * normal, piece);
                }
            }

            for (int i = 0; i < rings; i++)
            {
                for (int k = 0; k < segments; k++)
                {
                    int kn = (k + 1) % segments;
                    Quad(index[i, k], index[i, kn], index[i + 1, kn], index[i + 1, k], PositionOf(index[i, k]) + PositionOf(index[i + 1, kn]) - (2f * centre));
                }
            }
        }

        /// <summary>A round tube along a path with a radius per point, closed at both ends.</summary>
        public void Tube(IReadOnlyList<Vector3> path, IReadOnlyList<float> radii, int sides, Piece piece)
        {
            int count = path.Count;
            var rings = new int[count, sides];
            Vector3 previousSide = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                Vector3 tangent = (path[Mathf.Min(i + 1, count - 1)] - path[Mathf.Max(i - 1, 0)]).Unit();
                Vector3 side = i == 0
                    ? Vector3.Cross(tangent, Mathf.Abs(tangent.y) < 0.9f ? Vector3.up : Vector3.right).Unit()
                    : Vector3.ProjectOnPlane(previousSide, tangent).Unit();
                previousSide = side;
                Vector3 up = Vector3.Cross(tangent, side);
                for (int k = 0; k < sides; k++)
                {
                    float angle = k * Mathf.PI * 2f / sides;
                    Vector3 direction = (side * Mathf.Cos(angle)) + (up * Mathf.Sin(angle));
                    rings[i, k] = Vertex(path[i] + (direction * radii[i]), direction, piece);
                }
            }

            for (int i = 0; i + 1 < count; i++)
            {
                for (int k = 0; k < sides; k++)
                {
                    int next = (k + 1) % sides;
                    Vector3 facing = ((PositionOf(rings[i, k]) + PositionOf(rings[i + 1, next])) * 0.5f) - ((path[i] + path[i + 1]) * 0.5f);
                    Quad(rings[i, k], rings[i, next], rings[i + 1, next], rings[i + 1, k], facing);
                }
            }

            for (int end = 0; end < 2; end++)
            {
                int i = end == 0 ? 0 : count - 1;
                Vector3 axis = (end == 0 ? path[0] - path[1] : path[count - 1] - path[count - 2]).Unit();
                int centre = Vertex(path[i], axis, piece);
                var cap = new int[sides];
                for (int k = 0; k < sides; k++)
                {
                    cap[k] = Vertex(PositionOf(rings[i, k]), axis, piece);
                }

                for (int k = 0; k < sides; k++)
                {
                    Triangle(centre, cap[k], cap[(k + 1) % sides], axis);
                }
            }
        }

        /// <summary>
        /// A flattened tube along a path: per point a half width (across, along x at the start), a half thickness and a curl
        /// that bends the edges back along the path by curl × across² (hair wrapping round the head).
        /// </summary>
        public void Ribbon(IReadOnlyList<Vector3> path, IReadOnlyList<float> widths, IReadOnlyList<float> thicknesses, IReadOnlyList<float> curls, int sides, Piece piece)
        {
            int count = path.Count;
            var rings = new int[count, sides];
            Vector3 previousSide = Vector3.right;
            for (int i = 0; i < count; i++)
            {
                Vector3 tangent = (path[Mathf.Min(i + 1, count - 1)] - path[Mathf.Max(i - 1, 0)]).Unit();
                Vector3 side = Vector3.ProjectOnPlane(previousSide, tangent).Unit();
                previousSide = side;
                Vector3 up = Vector3.Cross(tangent, side);
                for (int k = 0; k < sides; k++)
                {
                    float angle = k * Mathf.PI * 2f / sides;
                    float across = widths[i] * Mathf.Sin(angle);
                    float through = thicknesses[i] * Mathf.Cos(angle);
                    Vector3 point = path[i] + (side * across) + (up * through) - (tangent * (curls[i] * across * across));
                    Vector3 normal = (side * (Mathf.Sin(angle) / widths[i])) + (up * (Mathf.Cos(angle) / thicknesses[i]));
                    rings[i, k] = Vertex(point, normal, piece);
                }
            }

            for (int i = 0; i + 1 < count; i++)
            {
                for (int k = 0; k < sides; k++)
                {
                    int next = (k + 1) % sides;
                    Vector3 facing = ((PositionOf(rings[i, k]) + PositionOf(rings[i + 1, next])) * 0.5f) - ((path[i] + path[i + 1]) * 0.5f);
                    Quad(rings[i, k], rings[i, next], rings[i + 1, next], rings[i + 1, k], facing);
                }
            }

            for (int end = 0; end < 2; end++)
            {
                int i = end == 0 ? 0 : count - 1;
                Vector3 axis = (end == 0 ? path[0] - path[1] : path[count - 1] - path[count - 2]).Unit();
                int centre = Vertex(path[i], axis, piece);
                var cap = new int[sides];
                for (int k = 0; k < sides; k++)
                {
                    cap[k] = Vertex(PositionOf(rings[i, k]), axis, piece);
                }

                for (int k = 0; k < sides; k++)
                {
                    Triangle(centre, cap[k], cap[(k + 1) % sides], axis);
                }
            }
        }

        /// <summary>A flat round disc of some thickness facing along <paramref name="axis"/>.</summary>
        public void Disc(Vector3 centre, Vector3 axis, float radius, float thickness, int sides, Piece piece)
        {
            Vector3 side = Vector3.Cross(axis, Vector3.up).Unit();
            Vector3 up = Vector3.Cross(side, axis).Unit();
            foreach (float sign in new[] { 1f, -1f })
            {
                Vector3 face = centre + (axis * (sign * thickness * 0.5f));
                int middle = Vertex(face, axis * sign, piece);
                var rim = new int[sides];
                for (int k = 0; k < sides; k++)
                {
                    float a = k * Mathf.PI * 2f / sides;
                    rim[k] = Vertex(face + (side * (Mathf.Cos(a) * radius)) + (up * (Mathf.Sin(a) * radius)), axis * sign, piece);
                }

                for (int k = 0; k < sides; k++)
                {
                    Triangle(middle, rim[k], rim[(k + 1) % sides], axis * sign);
                }
            }
        }

        /// <summary>A thin sheet through a grid (rows across, columns down), both faces and its edges.</summary>
        public void Sheet(Vector3[,] grid, System.Func<Vector3, Vector3> outward, float thickness, Piece piece)
        {
            int nu = grid.GetLength(0);
            int nt = grid.GetLength(1);
            var normal = new Vector3[nu, nt];
            for (int u = 0; u < nu; u++)
            {
                for (int t = 0; t < nt; t++)
                {
                    Vector3 du = grid[Mathf.Min(u + 1, nu - 1), t] - grid[Mathf.Max(u - 1, 0), t];
                    Vector3 dt = grid[u, Mathf.Min(t + 1, nt - 1)] - grid[u, Mathf.Max(t - 1, 0)];
                    Vector3 n = Vector3.Cross(du, dt).Unit();
                    normal[u, t] = Vector3.Dot(n, outward(grid[u, t])) < 0f ? -n : n;
                }
            }

            var front = new int[nu, nt];
            var back = new int[nu, nt];
            for (int u = 0; u < nu; u++)
            {
                for (int t = 0; t < nt; t++)
                {
                    Vector3 half = normal[u, t] * (thickness * 0.5f);
                    front[u, t] = Vertex(grid[u, t] + half, normal[u, t], piece);
                    back[u, t] = Vertex(grid[u, t] - half, -normal[u, t], piece);
                }
            }

            for (int u = 0; u + 1 < nu; u++)
            {
                for (int t = 0; t + 1 < nt; t++)
                {
                    Quad(front[u, t], front[u + 1, t], front[u + 1, t + 1], front[u, t + 1], normal[u, t]);
                    Quad(back[u, t], back[u + 1, t], back[u + 1, t + 1], back[u, t + 1], -normal[u, t]);
                }
            }

            var edge = new List<(int u, int t)>();
            for (int u = 0; u < nu; u++)
            {
                edge.Add((u, 0));
            }

            for (int t = 1; t < nt; t++)
            {
                edge.Add((nu - 1, t));
            }

            for (int u = nu - 2; u >= 0; u--)
            {
                edge.Add((u, nt - 1));
            }

            for (int t = nt - 2; t > 0; t--)
            {
                edge.Add((0, t));
            }

            Vector3 centre = grid[nu / 2, nt / 2];
            for (int i = 0; i < edge.Count; i++)
            {
                (int u0, int t0) = edge[i];
                (int u1, int t1) = edge[(i + 1) % edge.Count];
                Vector3 mid = (grid[u0, t0] + grid[u1, t1]) * 0.5f;
                Vector3 along = grid[u1, t1] - grid[u0, t0];
                Vector3 facing = Vector3.ProjectOnPlane(Vector3.ProjectOnPlane(mid - centre, along), normal[u0, t0]).Unit();
                Vector3 h0 = normal[u0, t0] * (thickness * 0.5f);
                Vector3 h1 = normal[u1, t1] * (thickness * 0.5f);
                int a = Vertex(grid[u0, t0] + h0, facing, piece);
                int b = Vertex(grid[u1, t1] + h1, facing, piece);
                int c = Vertex(grid[u1, t1] - h1, facing, piece);
                int d = Vertex(grid[u0, t0] - h0, facing, piece);
                Quad(a, b, c, d, facing);
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (positions.Count > 65000)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }

            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, places);
            mesh.SetUVs(1, parts);
            mesh.SetColors(colours);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>The kit shader's part of a piece and its colour tags.</summary>
        public readonly struct Piece
        {
            public Piece(int part, Color colour)
            {
                Part = part;
                Colour = colour;
            }

            public int Part { get; }

            public Color Colour { get; }
        }
    }
}
