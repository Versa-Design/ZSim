#nullable enable
using System.Collections.Generic;
using UnityEngine;

namespace ZSim.Unity.Avatars
{
    /// <summary>The eight helmets of the catalogue and none.</summary>
    public enum HelmetStyle
    {
        None,
        Road,
        Climber,
        Aero,
        TimeTrialLong,
        TimeTrialShort,
        Trail,
        Gravel,
        Hairnet,
    }

    /// <summary>
    /// A capsule drawn on the shell (a vent or a stripe): its ends as the arc length across from the centre line (metres)
    /// and the position front to back (0 at the brow, 1 at the tail), and its radius at each end in metres.
    /// </summary>
    internal readonly struct ShellCapsule
    {
        public readonly float U0;
        public readonly float B0;
        public readonly float U1;
        public readonly float B1;
        public readonly float R0;
        public readonly float R1;

        public ShellCapsule(float u0, float b0, float u1, float b1, float r0, float r1)
        {
            U0 = u0;
            B0 = b0;
            U1 = u1;
            B1 = b1;
            R0 = r0;
            R1 = r1;
        }

        public ShellCapsule Mirrored => new ShellCapsule(-U0, B0, -U1, B1, R0, R1);
    }

    /// <summary>
    /// One helmet's measurements. The shell is lofted between a rim curve and a crown curve (right side, brow to tail,
    /// ten knots each; the first and last are the poles where both meet), then held at least <see cref="Offset"/> off the
    /// skull, so it hugs the head and only the tail and other bulges come from the knots.
    /// </summary>
    internal sealed class HelmetSpec
    {
        public Vector3[] Rim = new Vector3[0];
        public Vector3[] Crown = new Vector3[0];

        /// <summary>Where the knots take over from the hugging surface (the rear shelf or the TT tail), front to back.</summary>
        public float TailFrom = 0.55f;
        public float TailTo = 0.85f;

        /// <summary>Clearance of the outer shell over the skull, and the extra on top.</summary>
        public float Offset = 0.025f;
        public float OffsetTop = 0.007f;

        /// <summary>Squareness of the cross sections (2 is an ellipse) and the fullness of the upper sides.</summary>
        public float Exponent = 2.6f;
        public float Bulge;

        /// <summary>Shell plus foam thickness at the rim and the extra on top; the tail's share of it.</summary>
        public float Thickness = 0.016f;
        public float ThicknessTop = 0.004f;
        public float TailThickness = 1f;

        /// <summary>Width of the contrasting lower band.</summary>
        public float Band = 0.012f;

        public readonly List<ShellCapsule> Vents = new List<ShellCapsule>();
        public readonly List<ShellCapsule> Stripes = new List<ShellCapsule>();

        public bool Visor;
        public bool Peak;
        public bool Cradle = true;

        /// <summary>Where the front and rear straps leave the rim, front to back.</summary>
        public float StrapFront = 0.30f;
        public float StrapRear = 0.60f;

        public float ShellSmoothness = 0.86f;
        public float BandSmoothness = 0.78f;

        /// <summary>A vent column at <paramref name="u"/> metres off the centre line (mirrored), wider at its front.</summary>
        public HelmetSpec Vent(float u, float b0, float b1, float radius)
        {
            Add(Vents, new ShellCapsule(u, b0, u, b1, radius, radius * 0.8f));
            return this;
        }

        public HelmetSpec Stripe(float u0, float b0, float u1, float b1, float radius)
        {
            Add(Stripes, new ShellCapsule(u0, b0, u1, b1, radius, radius));
            return this;
        }

        private static void Add(List<ShellCapsule> list, ShellCapsule capsule)
        {
            list.Add(capsule);
            if (Mathf.Abs(capsule.U0) > 1e-4f || Mathf.Abs(capsule.U1) > 1e-4f)
            {
                list.Add(capsule.Mirrored);
            }
        }
    }

    internal static class HelmetShapes
    {
        public static HelmetSpec For(HelmetStyle style)
        {
            switch (style)
            {
                case HelmetStyle.Climber:
                    return Climber();
                case HelmetStyle.Aero:
                    return Aero();
                case HelmetStyle.TimeTrialLong:
                    return TimeTrial(false);
                case HelmetStyle.TimeTrialShort:
                    return TimeTrial(true);
                case HelmetStyle.Trail:
                    return Trail();
                case HelmetStyle.Gravel:
                    return Gravel();
                default:
                    return Road();
            }
        }

        private static readonly Vector3 FrontPole = new Vector3(0f, 0.046f, 0.116f);

        private static Vector3[] RoadCrown() => new[]
        {
            FrontPole,
            new Vector3(0f, 0.090f, 0.117f),
            new Vector3(0f, 0.122f, 0.092f),
            new Vector3(0f, 0.142f, 0.050f),
            new Vector3(0f, 0.149f, 0.005f),
            new Vector3(0f, 0.146f, -0.045f),
            new Vector3(0f, 0.132f, -0.090f),
            new Vector3(0f, 0.100f, -0.128f),
            new Vector3(0f, 0.045f, -0.150f),
            new Vector3(0f, -0.040f, -0.154f),
        };

        private static Vector3[] RoadRim() => new[]
        {
            FrontPole,
            new Vector3(0.060f, 0.044f, 0.100f),
            new Vector3(0.090f, 0.041f, 0.065f),
            new Vector3(0.103f, 0.038f, 0.025f),
            new Vector3(0.105f, 0.035f, -0.015f),
            new Vector3(0.101f, 0.016f, -0.060f),
            new Vector3(0.090f, -0.014f, -0.100f),
            new Vector3(0.072f, -0.034f, -0.130f),
            new Vector3(0.045f, -0.042f, -0.148f),
            new Vector3(0f, -0.040f, -0.154f),
        };

        private static HelmetSpec Road()
        {
            var spec = new HelmetSpec { Rim = RoadRim(), Crown = RoadCrown() };
            spec.Vent(0f, 0.10f, 0.30f, 0.0085f).Vent(0f, 0.42f, 0.66f, 0.009f)
                .Vent(0.034f, 0.12f, 0.36f, 0.008f).Vent(0.034f, 0.43f, 0.70f, 0.0085f).Vent(0.034f, 0.77f, 0.90f, 0.0065f)
                .Vent(0.068f, 0.17f, 0.38f, 0.0075f).Vent(0.068f, 0.45f, 0.68f, 0.008f).Vent(0.068f, 0.75f, 0.87f, 0.006f)
                .Vent(0.102f, 0.33f, 0.52f, 0.006f);
            spec.Stripe(0.051f, 0.06f, 0.051f, 0.95f, 0.005f);
            return spec;
        }

        private static HelmetSpec Climber()
        {
            Vector3[] rim = RoadRim();
            rim[7] = new Vector3(0.072f, -0.026f, -0.126f);
            rim[8] = new Vector3(0.045f, -0.032f, -0.140f);
            rim[9] = new Vector3(0f, -0.030f, -0.145f);
            Vector3[] crown = RoadCrown();
            crown[7] = new Vector3(0f, 0.095f, -0.122f);
            crown[8] = new Vector3(0f, 0.045f, -0.142f);
            crown[9] = rim[9];
            var spec = new HelmetSpec { Rim = rim, Crown = crown, Offset = 0.023f, OffsetTop = 0.005f, Band = 0.010f };
            spec.Vent(0f, 0.08f, 0.32f, 0.0095f).Vent(0f, 0.40f, 0.68f, 0.0095f)
                .Vent(0.030f, 0.10f, 0.36f, 0.0085f).Vent(0.030f, 0.42f, 0.72f, 0.009f).Vent(0.030f, 0.78f, 0.92f, 0.007f)
                .Vent(0.060f, 0.13f, 0.38f, 0.0085f).Vent(0.060f, 0.44f, 0.72f, 0.0085f).Vent(0.060f, 0.76f, 0.88f, 0.0065f)
                .Vent(0.090f, 0.20f, 0.42f, 0.0075f).Vent(0.090f, 0.48f, 0.70f, 0.007f)
                .Vent(0.118f, 0.34f, 0.56f, 0.0055f);
            spec.Stripe(0.045f, 0.06f, 0.045f, 0.95f, 0.0045f);
            return spec;
        }

        private static HelmetSpec Aero()
        {
            Vector3[] rim = RoadRim();
            rim[7] = new Vector3(0.075f, -0.030f, -0.128f);
            rim[8] = new Vector3(0.048f, -0.040f, -0.150f);
            rim[9] = new Vector3(0f, -0.040f, -0.160f);
            Vector3[] crown = RoadCrown();
            crown[6] = new Vector3(0f, 0.135f, -0.098f);
            crown[7] = new Vector3(0f, 0.105f, -0.135f);
            crown[8] = new Vector3(0f, 0.055f, -0.157f);
            crown[9] = rim[9];
            var spec = new HelmetSpec
            {
                Rim = rim,
                Crown = crown,
                Offset = 0.028f,
                OffsetTop = 0.008f,
                Exponent = 2.9f,
                Bulge = 0.04f,
                Band = 0.014f,
                TailFrom = 0.50f,
                ShellSmoothness = 0.92f,
            };
            spec.Vent(0f, 0.11f, 0.17f, 0.0045f).Vent(0.038f, 0.13f, 0.19f, 0.0045f)
                .Vent(0.030f, 0.80f, 0.86f, 0.0065f);
            spec.Stripe(0.035f, 0.30f, 0.115f, 0.78f, 0.006f);
            return spec;
        }

        private static HelmetSpec TimeTrial(bool shortTail)
        {
            var pole = new Vector3(0f, 0.050f, 0.118f);
            Vector3[] rim =
            {
                pole,
                new Vector3(0.062f, 0.047f, 0.103f),
                new Vector3(0.092f, 0.040f, 0.068f),
                new Vector3(0.104f, -0.010f, 0.030f),
                new Vector3(0.104f, -0.045f, -0.010f),
                new Vector3(0.100f, -0.040f, -0.070f),
                shortTail ? new Vector3(0.080f, -0.040f, -0.130f) : new Vector3(0.078f, -0.040f, -0.140f),
                shortTail ? new Vector3(0.060f, -0.045f, -0.175f) : new Vector3(0.050f, -0.050f, -0.215f),
                shortTail ? new Vector3(0.035f, -0.045f, -0.198f) : new Vector3(0.022f, -0.065f, -0.285f),
                shortTail ? new Vector3(0f, -0.045f, -0.205f) : new Vector3(0f, -0.075f, -0.330f),
            };
            Vector3[] crown =
            {
                pole,
                new Vector3(0f, 0.092f, 0.120f),
                new Vector3(0f, 0.124f, 0.094f),
                new Vector3(0f, 0.143f, 0.050f),
                new Vector3(0f, 0.150f, 0.000f),
                new Vector3(0f, 0.140f, -0.060f),
                shortTail ? new Vector3(0f, 0.110f, -0.135f) : new Vector3(0f, 0.115f, -0.130f),
                shortTail ? new Vector3(0f, 0.070f, -0.190f) : new Vector3(0f, 0.075f, -0.205f),
                shortTail ? new Vector3(0f, 0.020f, -0.205f) : new Vector3(0f, 0.020f, -0.280f),
                rim[9],
            };
            var spec = new HelmetSpec
            {
                Rim = rim,
                Crown = crown,
                Offset = 0.032f,
                OffsetTop = 0.006f,
                TailFrom = 0.40f,
                TailTo = 0.62f,
                TailThickness = 0.4f,
                Band = 0.014f,
                Visor = true,
                Cradle = false,
                StrapFront = 0.36f,
                StrapRear = 0.52f,
                ShellSmoothness = 0.93f,
            };
            spec.Vent(0.030f, 0.10f, 0.14f, 0.0045f);
            if (shortTail)
            {
                spec.Vent(0.030f, 0.78f, 0.83f, 0.005f);
                spec.Stripe(0f, 0.22f, 0f, 0.95f, 0.007f);
            }
            else
            {
                spec.Stripe(0.040f, 0.25f, 0.040f, 0.97f, 0.006f);
            }

            return spec;
        }

        private static HelmetSpec Trail()
        {
            Vector3[] rim = RoadRim();
            rim[3] = new Vector3(0.103f, 0.031f, 0.025f);
            rim[4] = new Vector3(0.105f, 0.029f, -0.015f);
            rim[5] = new Vector3(0.100f, 0.000f, -0.060f);
            rim[6] = new Vector3(0.088f, -0.030f, -0.098f);
            rim[7] = new Vector3(0.068f, -0.050f, -0.122f);
            rim[8] = new Vector3(0.040f, -0.060f, -0.136f);
            rim[9] = new Vector3(0f, -0.062f, -0.140f);
            Vector3[] crown = RoadCrown();
            crown[7] = new Vector3(0f, 0.100f, -0.122f);
            crown[8] = new Vector3(0f, 0.040f, -0.142f);
            crown[9] = rim[9];
            var spec = new HelmetSpec
            {
                Rim = rim,
                Crown = crown,
                Offset = 0.027f,
                TailFrom = 0.60f,
                TailTo = 0.90f,
                Band = 0.016f,
                Peak = true,
                ShellSmoothness = 0.55f,
                BandSmoothness = 0.45f,
            };
            spec.Vent(0f, 0.14f, 0.30f, 0.010f).Vent(0f, 0.40f, 0.62f, 0.010f)
                .Vent(0.040f, 0.15f, 0.38f, 0.0095f).Vent(0.040f, 0.44f, 0.70f, 0.0095f)
                .Vent(0.080f, 0.22f, 0.46f, 0.0085f).Vent(0.036f, 0.76f, 0.88f, 0.0075f);
            return spec;
        }

        private static HelmetSpec Gravel()
        {
            Vector3[] rim = RoadRim();
            rim[6] = new Vector3(0.089f, -0.022f, -0.100f);
            rim[7] = new Vector3(0.070f, -0.042f, -0.127f);
            rim[8] = new Vector3(0.043f, -0.050f, -0.143f);
            rim[9] = new Vector3(0f, -0.050f, -0.148f);
            Vector3[] crown = RoadCrown();
            crown[9] = rim[9];
            var spec = new HelmetSpec { Rim = rim, Crown = crown, Offset = 0.026f, TailTo = 0.88f, Band = 0.014f, ShellSmoothness = 0.7f };
            spec.Vent(0f, 0.10f, 0.30f, 0.009f).Vent(0f, 0.42f, 0.66f, 0.0095f)
                .Vent(0.034f, 0.12f, 0.36f, 0.0085f).Vent(0.034f, 0.43f, 0.70f, 0.009f).Vent(0.034f, 0.77f, 0.89f, 0.007f)
                .Vent(0.068f, 0.17f, 0.38f, 0.008f).Vent(0.068f, 0.45f, 0.68f, 0.0085f);
            spec.Stripe(0.051f, 0.06f, 0.051f, 0.95f, 0.005f);
            return spec;
        }
    }
}
