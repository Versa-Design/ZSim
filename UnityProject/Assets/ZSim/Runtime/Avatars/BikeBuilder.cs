#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Garage;
using ZSim.Unity.Demo;
using Object = UnityEngine.Object;

namespace ZSim.Unity.Avatars
{
    /// <summary>
    /// The bikes: meshes in the gear paint format (<see cref="GearMesh"/>, shader ZSim/Rider/Paint) made
    /// from a <see cref="FrameGeometry"/> when first needed and shared by every rider: one frame mesh per family and size
    /// with every fixed part (tubes, fork, stem, bar, levers or extensions, chain, derailleurs, brakes, cages; the frame
    /// colour as Shell paint and its decals as Stripe paint, the rest in their own colours), one wheel mesh per family,
    /// wheel set, tyre and end, one crank mesh per kind and length, one saddle with its post per kind. <see cref="Wear"/>
    /// puts a bike on a rider hierarchy of the scene builder: the frame, the wheels on their roll pivots, the crank on its
    /// pivot with the pedals at its length, the hands on the grips, the bottles on the cages, and the bike in the avatar
    /// for the fit (<see cref="RiderBody"/>). Bike space is the rider's: +z forward, y up, the ground at y = 0, the bottom
    /// bracket at z = 0, the drive side at +x.
    /// </summary>
    public static class BikeBuilder
    {
        /// <summary>The chain's plane and the big ring's (the crank's rings and the frame's chain share it), m.</summary>
        public const float ChainLineM = 0.048f;

        /// <summary>The saddle's top over its clamp, m.</summary>
        public const float SaddleTopM = 0.037f;

        private const float Gloss = 0.78f;
        private const int TyreSegments = 40;

        private static readonly Color CarbonBlack = new Color(0.08f, 0.08f, 0.09f);
        private static readonly Color Rubber = new Color(0.06f, 0.06f, 0.065f);
        private static readonly Color Tape = new Color(0.075f, 0.075f, 0.08f);
        private static readonly Color AlloyGrey = new Color(0.24f, 0.24f, 0.26f);
        private static readonly Color Silver = new Color(0.62f, 0.63f, 0.65f);
        private static readonly Color Polished = new Color(0.8f, 0.8f, 0.82f);
        private static readonly Color ChainGrey = new Color(0.36f, 0.36f, 0.38f);
        private static readonly Color Leather = new Color(0.42f, 0.24f, 0.12f);
        private static readonly Color GumWall = new Color(0.62f, 0.46f, 0.28f);

        private static readonly Mesh?[,] frames = new Mesh?[6, 5];
        private static readonly Dictionary<(FrameFamily, int, bool, int, TyreTread, bool), Mesh> wheels = new Dictionary<(FrameFamily, int, bool, int, TyreTread, bool), Mesh>();
        private static readonly Dictionary<(CrankKind, int), Mesh> cranks = new Dictionary<(CrankKind, int), Mesh>();
        private static readonly Dictionary<SaddleKind, Mesh> saddles = new Dictionary<SaddleKind, Mesh>();

        /// <summary>Tube sizes of a family: half widths across the bike (x) and half depths in the bike's plane, m.</summary>
        private readonly struct FrameStyle
        {
            public FrameStyle(Vector2 down, Vector2 top, Vector2 seat, Vector2 head, Vector2 chainstay, Vector2 seatstay, Vector2 forkTop, Vector2 forkBottom, bool droppedStays, int sides)
            {
                Down = down;
                Top = top;
                Seat = seat;
                Head = head;
                Chainstay = chainstay;
                Seatstay = seatstay;
                ForkTop = forkTop;
                ForkBottom = forkBottom;
                DroppedStays = droppedStays;
                Sides = sides;
            }

            public Vector2 Down { get; }

            public Vector2 Top { get; }

            public Vector2 Seat { get; }

            public Vector2 Head { get; }

            public Vector2 Chainstay { get; }

            public Vector2 Seatstay { get; }

            public Vector2 ForkTop { get; }

            public Vector2 ForkBottom { get; }

            public bool DroppedStays { get; }

            public int Sides { get; }
        }

        /// <summary>Puts the bike on a rider hierarchy of the scene builder (once converted, only meshes and anchors change).</summary>
        public static void Wear(Transform rider, BikeLook look)
        {
            Transform? bike = rider.Find("Bike");
            if (bike == null || !rider.TryGetComponent(out DemoRiderAvatar avatar))
            {
                return;
            }

            Convert(bike);
            FrameGeometry g = look.Geometry;
            float lift = (float)((look.WheelDiameterM * 0.5) - g.WheelRadiusM);
            var up = new Vector3(0f, lift, 0f);
            Material? paint = BikePaints.Material(look.FrameColour, look.Accent);

            Set(bike.Find("Frame"), Frame(look.Family, look.Size), paint, up);
            Set(bike.Find("FrontWheelPivot"), Wheel(look, false), paint, P(g.FrontAxle) + up);
            Set(bike.Find("RearWheelPivot"), Wheel(look, true), paint, P(g.RearAxle) + up);
            Transform? crank = bike.Find("CrankPivot");
            Set(crank, Crank(look.Crank, look.CrankLengthM), paint, P(g.BottomBracket) + up);
            if (crank != null)
            {
                float length = (float)look.CrankLengthM;
                float q = PedalOffset(look.Family);
                Place(crank.Find("PedalR"), new Vector3(q, length, 0f));
                Place(crank.Find("PedalL"), new Vector3(-q, -length, 0f));
            }

            float grip = (float)g.GripHalfWidthM;
            Place(bike.Find("HandL"), P(g.Grip, -grip) + up);
            Place(bike.Find("HandR"), P(g.Grip, grip) + up);

            Transform? saddle = bike.Find("Saddle");
            if (saddle != null)
            {
                Set(saddle, Saddle(look.Saddle), paint, saddle.localPosition);
                saddle.localRotation = Quaternion.identity;
                saddle.localScale = Vector3.one;
            }

            PlaceBottles(bike, look, up);
            avatar.SetBike(look, lift);
        }

        /// <summary>Builds the meshes and the material of a bike ahead of its first use (NPCs at the ride's first step).</summary>
        public static void Prebuild(BikeLook look)
        {
            Frame(look.Family, look.Size);
            Wheel(look, false);
            Wheel(look, true);
            Crank(look.Crank, look.CrankLengthM);
            Saddle(look.Saddle);
            BikePaints.Material(look.FrameColour, look.Accent);
        }

        /// <summary>How far out the pedal's centre is from the bike's middle, m.</summary>
        public static float PedalOffset(FrameFamily family) => family == FrameFamily.Mountain ? 0.13f : 0.125f;

        /// <summary>The frame of a family and size with all its fixed parts (made once).</summary>
        public static Mesh Frame(FrameFamily family, FrameSize size)
        {
            int f = Mathf.Clamp((int)family, 0, 5);
            int s = Mathf.Clamp((int)size, 0, 4);
            return frames[f, s] ??= BuildFrame(FrameGeometry.For((FrameFamily)f, (FrameSize)s));
        }

        /// <summary>A wheel with its tyre (the rear one with its cassette), in the roll pivot's space (the axle along x).</summary>
        public static Mesh Wheel(BikeLook look, bool rear)
        {
            int rimMm = Mathf.RoundToInt((float)((rear ? look.RearRimM : look.FrontRimM) * 1000.0));
            bool disc = rear && look.RearDisc;
            int widthMm = Mathf.RoundToInt((float)(look.TyreWidthM * 1000.0));
            var key = (look.Family, rimMm, disc, widthMm, look.Tread, rear);
            if (!wheels.TryGetValue(key, out Mesh mesh))
            {
                mesh = BuildWheel(look.Family, rimMm * 0.001f, disc, widthMm * 0.001f, look.Tread, rear);
                wheels.Add(key, mesh);
            }

            return mesh;
        }

        /// <summary>A crankset (rings, arms, spindle) in the crank pivot's space: the right arm up +y, the left down.</summary>
        public static Mesh Crank(CrankKind kind, double lengthM)
        {
            int lengthTenths = Mathf.RoundToInt((float)(lengthM * 10000.0));
            if (!cranks.TryGetValue((kind, lengthTenths), out Mesh mesh))
            {
                mesh = BuildCrank(kind, lengthTenths * 0.0001f);
                cranks.Add((kind, lengthTenths), mesh);
            }

            return mesh;
        }

        /// <summary>A saddle with its rails, clamp and seat post, its clamp at the origin, the post down the seat tube's line.</summary>
        public static Mesh Saddle(SaddleKind kind)
        {
            if (!saddles.TryGetValue(kind, out Mesh mesh))
            {
                mesh = BuildSaddle(kind);
                saddles.Add(kind, mesh);
            }

            return mesh;
        }

        /// <summary>The meshes made so far (tests).</summary>
        public static int CachedMeshes
        {
            get
            {
                int count = wheels.Count + cranks.Count + saddles.Count;
                foreach (Mesh? frame in frames)
                {
                    count += frame != null ? 1 : 0;
                }

                return count;
            }
        }

        /// <summary>The seat tube's angle of the frames a saddle kind goes on, degrees.</summary>
        public static float SeatAngleDeg(SaddleKind kind)
        {
            switch (kind)
            {
                case SaddleKind.TimeTrial: return (float)FrameGeometry.For(FrameFamily.TimeTrial, FrameSize.M).SeatAngleDeg;
                case SaddleKind.Mountain: return (float)FrameGeometry.For(FrameFamily.Mountain, FrameSize.M).SeatAngleDeg;
                case SaddleKind.Classic: return (float)FrameGeometry.For(FrameFamily.Classic, FrameSize.M).SeatAngleDeg;
                default: return (float)FrameGeometry.For(FrameFamily.Endurance, FrameSize.M).SeatAngleDeg;
            }
        }

        // ---------------------------------------------------------------- the rider's hierarchy

        /// <summary>
        /// Once per rider: the scene builder's primitive bike (tubes, torus wheels, cube crank arms, the seat post) goes; the
        /// roll and crank pivots, the pedal and hand anchors, the saddle and the bottles stay and get meshes.
        /// </summary>
        private static void Convert(Transform bike)
        {
            if (bike.Find("Frame") != null)
            {
                return;
            }

            var keep = new HashSet<string> { "FrontWheelPivot", "RearWheelPivot", "CrankPivot", "HandL", "HandR", "Saddle", "Bottle", "Bottle2" };
            var doomed = new List<GameObject>();
            foreach (Transform child in bike)
            {
                if (!keep.Contains(child.name))
                {
                    doomed.Add(child.gameObject);
                }
                else if (child.name.EndsWith("Pivot", StringComparison.Ordinal))
                {
                    foreach (Transform part in child)
                    {
                        if (part.name != "PedalR" && part.name != "PedalL")
                        {
                            doomed.Add(part.gameObject);
                        }
                    }
                }
            }

            foreach (GameObject gone in doomed)
            {
                Object.DestroyImmediate(gone);
            }

            var frame = new GameObject("Frame");
            frame.layer = bike.gameObject.layer;
            frame.transform.SetParent(bike, false);
            foreach (string name in new[] { "Frame", "FrontWheelPivot", "RearWheelPivot", "CrankPivot", "Saddle" })
            {
                Transform? part = bike.Find(name);
                if (part == null)
                {
                    continue;
                }

                if (part.TryGetComponent(out Collider collider))
                {
                    Object.DestroyImmediate(collider);
                }

                if (!part.TryGetComponent(out MeshFilter _))
                {
                    part.gameObject.AddComponent<MeshFilter>();
                }

                if (!part.TryGetComponent(out MeshRenderer _))
                {
                    part.gameObject.AddComponent<MeshRenderer>();
                }
            }

            Transform? bottle = bike.Find("Bottle");
            if (bottle != null && bike.Find("Bottle2") == null)
            {
                GameObject second = Object.Instantiate(bottle.gameObject, bike);
                second.name = "Bottle2";
            }
        }

        private static void Set(Transform? part, Mesh mesh, Material? material, Vector3 localPosition)
        {
            if (part == null)
            {
                return;
            }

            part.localPosition = localPosition;
            if (part.TryGetComponent(out MeshFilter filter))
            {
                filter.sharedMesh = mesh;
            }

            if (material != null && part.TryGetComponent(out MeshRenderer renderer))
            {
                renderer.sharedMaterial = material;
            }
        }

        private static void Place(Transform? anchor, Vector3 localPosition)
        {
            if (anchor != null)
            {
                anchor.localPosition = localPosition;
            }
        }

        /// <summary>
        /// The bottles on the cages: on the down tube's upper side, and on the seat tube's front, pointing up the tube, where
        /// core's <see cref="FrameGeometry.Bottles"/> puts them (slid apart where two would touch).
        /// </summary>
        private static void PlaceBottles(Transform bike, BikeLook look, Vector3 up)
        {
            BottleLayout layout = look.Geometry.Bottles(look.Geometry.Cages);
            for (int i = 0; i < 2; i++)
            {
                Transform? bottle = bike.Find(i == 0 ? "Bottle" : "Bottle2");
                if (bottle == null)
                {
                    continue;
                }

                bool shown = i < look.Bottles;
                bottle.gameObject.SetActive(shown);
                if (!shown)
                {
                    continue;
                }

                // The bottle's mesh runs along +y from -0.09 to 0.125 m round its middle (BottleLayout.BottomM to TopM).
                bottle.localPosition = P(i == 0 ? layout.DownBottle : layout.SeatBottle) + up;
                bottle.localRotation = Quaternion.FromToRotation(Vector3.up, P(i == 0 ? layout.DownAxis : layout.SeatAxis));
            }
        }

        // ---------------------------------------------------------------- the frame

        /// <summary>A family's tube sections; the down and seat tubes' depths (each section's y) are core's FrameGeometry.TubeHalfDepthM: keep them in step.</summary>
        private static FrameStyle StyleOf(FrameFamily family)
        {
            switch (family)
            {
                case FrameFamily.Aero:
                    return new FrameStyle(new Vector2(0.0135f, 0.032f), new Vector2(0.013f, 0.02f), new Vector2(0.0125f, 0.028f), new Vector2(0.018f, 0.03f), new Vector2(0.009f, 0.014f), new Vector2(0.007f, 0.012f), new Vector2(0.012f, 0.026f), new Vector2(0.008f, 0.017f), true, 12);
                case FrameFamily.TimeTrial:
                    return new FrameStyle(new Vector2(0.013f, 0.04f), new Vector2(0.012f, 0.025f), new Vector2(0.0125f, 0.034f), new Vector2(0.017f, 0.036f), new Vector2(0.009f, 0.016f), new Vector2(0.007f, 0.013f), new Vector2(0.012f, 0.03f), new Vector2(0.008f, 0.02f), true, 12);
                case FrameFamily.Gravel:
                    return new FrameStyle(new Vector2(0.021f, 0.024f), new Vector2(0.016f, 0.017f), new Vector2(0.015f, 0.015f), new Vector2(0.022f, 0.025f), new Vector2(0.009f, 0.012f), new Vector2(0.0075f, 0.009f), new Vector2(0.014f, 0.02f), new Vector2(0.009f, 0.012f), true, 10);
                case FrameFamily.Mountain:
                    return new FrameStyle(new Vector2(0.026f, 0.029f), new Vector2(0.019f, 0.021f), new Vector2(0.016f, 0.016f), new Vector2(0.025f, 0.026f), new Vector2(0.01f, 0.015f), new Vector2(0.0085f, 0.01f), new Vector2(0.018f, 0.018f), new Vector2(0.021f, 0.021f), false, 10);
                case FrameFamily.Classic:
                    return new FrameStyle(new Vector2(0.0143f, 0.0143f), new Vector2(0.0127f, 0.0127f), new Vector2(0.0143f, 0.0143f), new Vector2(0.0165f, 0.0165f), new Vector2(0.008f, 0.0105f), new Vector2(0.0068f, 0.0068f), new Vector2(0.011f, 0.016f), new Vector2(0.0065f, 0.0075f), false, 8);
                default:
                    return new FrameStyle(new Vector2(0.02f, 0.024f), new Vector2(0.015f, 0.017f), new Vector2(0.015f, 0.016f), new Vector2(0.021f, 0.024f), new Vector2(0.0085f, 0.0125f), new Vector2(0.007f, 0.009f), new Vector2(0.013f, 0.02f), new Vector2(0.008f, 0.011f), false, 10);
            }
        }

        private static Mesh BuildFrame(FrameGeometry g)
        {
            FrameFamily family = g.Family;
            FrameStyle st = StyleOf(family);
            bool classic = family == FrameFamily.Classic;
            bool mountain = family == FrameFamily.Mountain;
            var m = new GearMesh();
            int sides = st.Sides;
            Vector3 bb = P(g.BottomBracket);
            Vector3 rear = P(g.RearAxle);
            Vector3 front = P(g.FrontAxle);
            Vector3 steer = P(g.SteeringAxis);
            Vector3 forward = new Vector3(0f, -steer.z, steer.y);
            if (forward.z < 0f)
            {
                forward = -forward;
            }

            Vector3 seatAxis = P(g.SeatAxis);
            Vector3 headTop = P(g.HeadTubeTop);
            Vector3 headBottom = P(g.HeadTubeBottom);
            Vector3 seatTop = P(g.SeatTubeTop);
            Vector3 cluster = P(g.SeatCluster);
            Vector3 downTop = P(g.DownTubeTop);
            float dropX = mountain ? 0.071f : 0.066f;
            float forkX = mountain ? 0.057f : 0.05f;
            Color parts = classic ? Polished : CarbonBlack;

            // The main triangle, the head tube and the bottom bracket's shell.
            Vector3 topFront = headTop + (steer * 0.02f);
            Pipe(m, new[] { cluster, topFront }, st.Top, st.Top * 0.95f, sides, GearMesh.Shell, Color.white, Gloss);
            Pipe(m, new[] { bb + ((downTop - bb).normalized * 0.01f), downTop }, st.Down, st.Down, sides, GearMesh.Shell, Color.white, Gloss);
            Pipe(m, new[] { bb, seatTop }, st.Seat, st.Seat, sides, GearMesh.Shell, Color.white, Gloss);
            Pipe(m, new[] { headBottom, headTop }, st.Head * 1.04f, st.Head, sides, GearMesh.Shell, Color.white, Gloss);
            float shell = mountain ? 0.0365f : 0.034f;
            Lathe(m, bb, Box(-shell, shell, 0f, 0.021f), 14, false, false, GearMesh.Shell, Color.white, Gloss);

            // The rear triangle and its dropouts.
            Vector3 stayTop = st.DroppedStays ? bb + (seatAxis * (float)(g.SeatTubeLengthM * 0.74)) : cluster;
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 dropout = rear + new Vector3(s * dropX, 0f, 0f);
                Pipe(m, new[] { bb + new Vector3(s * 0.02f, 0f, -0.012f), Vector3.Lerp(bb, rear, 0.45f) + new Vector3(s * 0.042f, 0f, 0f), dropout + new Vector3(0f, 0.004f, 0.012f) }, st.Chainstay, st.Chainstay * 0.75f, sides - 2, GearMesh.Shell, Color.white, Gloss);
                Pipe(m, new[] { stayTop + new Vector3(s * 0.014f, 0f, -0.004f), dropout + new Vector3(0f, 0.012f, 0.004f) }, st.Seatstay, st.Seatstay * 0.85f, sides - 2, GearMesh.Shell, Color.white, Gloss);
                m.Box(dropout + new Vector3(0f, 0.006f, 0.004f), new Vector3(0.004f, 0.016f, 0.02f), Quaternion.identity, GearMesh.Shell, Color.white, Gloss, 0.9f);
            }

            // The fork: a rigid fork with its crown, or a suspension fork.
            Quaternion alongSteerer = Quaternion.LookRotation(forward, -steer);
            float lowerHeadset = (float)FrameGeometry.LowerHeadsetM;
            Pipe(m, new[] { headBottom, headBottom + (steer * lowerHeadset) }, st.Head * 1.08f, st.Head * 1.08f, sides, GearMesh.Own, Rubber, 0.5f);
            Vector3 crown = headBottom + (steer * (lowerHeadset + 0.014f));
            float offset = (float)g.ForkOffsetM;
            if (mountain)
            {
                Vector3 legTop = headBottom + (steer * (lowerHeadset + 0.03f)) + (forward * offset);
                m.Box(crown + (forward * offset * 0.5f), new Vector3(forkX + 0.022f, 0.016f, (offset * 0.5f) + 0.02f), alongSteerer, GearMesh.Own, CarbonBlack, 0.6f, 0.9f);
                foreach (float s in new[] { -1f, 1f })
                {
                    Vector3 x = new Vector3(s * forkX, 0f, 0f);
                    Vector3 split = legTop + (steer * 0.17f);
                    Pipe(m, new[] { legTop + x, split + x }, new Vector2(0.017f, 0.017f), new Vector2(0.017f, 0.017f), 10, GearMesh.Own, new Color(0.7f, 0.55f, 0.25f), 0.85f);
                    Pipe(m, new[] { split + x - (steer * 0.02f), front + x + (steer * 0.012f) }, new Vector2(0.022f, 0.022f), new Vector2(0.02f, 0.024f), 10, GearMesh.Shell, Color.white, Gloss);
                }

                Vector3 arch = legTop + (steer * 0.19f) + (forward * 0.03f);
                Pipe(m, new[] { arch + new Vector3(-forkX, 0f, -0.02f), arch + new Vector3(-forkX * 0.5f, -0.012f, 0.004f), arch + new Vector3(0f, -0.016f, 0.01f), arch + new Vector3(forkX * 0.5f, -0.012f, 0.004f), arch + new Vector3(forkX, 0f, -0.02f) }, new Vector2(0.01f, 0.014f), new Vector2(0.01f, 0.014f), 8, GearMesh.Shell, Color.white, Gloss, across: forward);
            }
            else
            {
                m.Box(crown + (forward * 0.006f), new Vector3(0.052f, 0.013f, st.ForkTop.y + 0.004f), alongSteerer, classic ? GearMesh.Own : GearMesh.Shell, classic ? Polished : Color.white, Gloss, 0.95f);
                foreach (float s in new[] { -1f, 1f })
                {
                    Vector3 top = crown + (forward * 0.008f) + new Vector3(s * 0.042f, 0f, 0f);
                    Vector3 bottom = front + new Vector3(s * forkX, 0.006f, 0f);
                    Vector3 middle = Vector3.Lerp(top, bottom, 0.6f) + (classic ? forward * 0.01f : Vector3.zero);
                    Pipe(m, new[] { top, middle, bottom }, st.ForkTop, st.ForkBottom, sides - 2, GearMesh.Shell, Color.white, Gloss);
                }
            }

            // Steerer and spacers, stem, the bar's clamp, the seat collar.
            Vector3 steererTop = P(g.SteererTop);
            Vector3 clamp = P(g.BarClamp);
            if (classic)
            {
                Pipe(m, new[] { headTop, headTop - (steer * 0.012f) }, st.Head * 1.15f, st.Head * 1.15f, sides, GearMesh.Own, Polished, 0.9f);
                Pipe(m, new[] { headTop, steererTop }, new Vector2(0.011f, 0.011f), new Vector2(0.011f, 0.011f), 10, GearMesh.Own, Polished, 0.9f);
                Pipe(m, new[] { steererTop + (steer * 0.01f), clamp }, new Vector2(0.011f, 0.012f), new Vector2(0.009f, 0.01f), 10, GearMesh.Own, Polished, 0.9f);
            }
            else
            {
                Pipe(m, new[] { headTop, steererTop }, new Vector2(0.0165f, 0.0165f), new Vector2(0.0165f, 0.0165f), 12, GearMesh.Own, CarbonBlack, 0.55f);
                Pipe(m, new[] { steererTop + (steer * 0.022f), steererTop - (steer * 0.006f) }, new Vector2(0.019f, 0.019f), new Vector2(0.019f, 0.019f), 12, GearMesh.Own, CarbonBlack, 0.6f);
                Pipe(m, new[] { steererTop + (steer * 0.006f), clamp }, new Vector2(0.015f, 0.017f), new Vector2(0.013f, 0.015f), 10, GearMesh.Own, CarbonBlack, 0.6f);
            }

            Pipe(m, new[] { clamp + new Vector3(-0.026f, 0f, 0f), clamp + new Vector3(0.026f, 0f, 0f) }, new Vector2(0.018f, 0.018f), new Vector2(0.018f, 0.018f), 12, GearMesh.Own, parts, 0.6f, across: Vector3.up);
            Pipe(m, new[] { seatTop - (seatAxis * 0.014f), seatTop + (seatAxis * 0.004f) }, st.Seat + new Vector2(0.0025f, 0.0025f), st.Seat + new Vector2(0.0025f, 0.0025f), sides, GearMesh.Own, parts, 0.6f);

            Bar(m, g);

            // Decals: two stripes on each side of the down tube, a band on the seat tube, a badge on the head tube.
            Vector3 dtFrom = Vector3.Lerp(bb, downTop, 0.3f);
            Vector3 dtTo = Vector3.Lerp(bb, downTop, 0.78f);
            Vector2 decal = st.Down + new Vector2(0.0005f, 0.0005f);
            foreach (float a in new[] { 0f, 180f })
            {
                Pipe(m, new[] { dtFrom, dtTo }, decal, decal, 8, GearMesh.Stripe, Color.white, Gloss, a0: a - 55f, a1: a + 55f);
                Pipe(m, new[] { Vector3.Lerp(bb, downTop, 0.82f), Vector3.Lerp(bb, downTop, 0.86f) }, decal, decal, 6, GearMesh.Stripe, Color.white, Gloss, a0: a - 55f, a1: a + 55f);
            }

            Vector2 band = st.Seat + new Vector2(0.0005f, 0.0005f);
            Pipe(m, new[] { bb + (seatAxis * (float)(g.SeatTubeLengthM - 0.075)), bb + (seatAxis * (float)(g.SeatTubeLengthM - 0.05)) }, band, band, sides, GearMesh.Stripe, Color.white, Gloss, caps: false);
            Pipe(m, new[] { Vector3.Lerp(headBottom, headTop, 0.3f), Vector3.Lerp(headBottom, headTop, 0.75f) }, st.Head + new Vector2(0.0006f, 0.0006f), st.Head + new Vector2(0.0006f, 0.0006f), 6, GearMesh.Stripe, Color.white, Gloss, a0: 235f, a1: 305f);
            if (classic)
            {
                // Polished lugs at the joints.
                Vector3 seatLug = bb + (seatAxis * (float)(g.SeatTubeLengthM - 0.04));
                Pipe(m, new[] { seatLug, seatLug + (seatAxis * 0.03f) }, st.Seat * 1.2f, st.Seat * 1.2f, sides, GearMesh.Own, Polished, 0.9f);
                Pipe(m, new[] { headTop + (steer * 0.04f), headTop + (steer * 0.008f) }, st.Head * 1.12f, st.Head * 1.12f, sides, GearMesh.Own, Polished, 0.9f);
                Pipe(m, new[] { headBottom - (steer * 0.045f), headBottom }, st.Head * 1.12f, st.Head * 1.12f, sides, GearMesh.Own, Polished, 0.9f);
            }

            Drivetrain(m, g, rear, bb, seatAxis);
            Brakes(m, g, st, stayTop, dropX, forkX, steer);
            Cages(m, g, st);
            return m.ToMesh("Bike frame " + family + " " + g.Size);
        }

        /// <summary>The bar of the frame's kind with its tape, levers or extensions, in its clamp's place.</summary>
        private static void Bar(GearMesh m, FrameGeometry g)
        {
            Vector3 c = P(g.BarClamp);
            float h = (float)g.BarHalfWidthM;
            bool classic = g.Bar == BarKind.ClassicDrop;
            Color tape = classic ? Leather : Tape;
            Color bar = classic ? Polished : CarbonBlack;
            switch (g.Bar)
            {
                case BarKind.Flat:
                {
                    foreach (float s in new[] { -1f, 1f })
                    {
                        Vector3 end = c + new Vector3(s * h, 0.02f, -0.03f);
                        Vector3 bend = c + new Vector3(s * (h - 0.16f), 0.012f, -0.012f);
                        Pipe(m, new[] { c, c + new Vector3(s * 0.06f, 0.004f, -0.002f), bend, end }, new Vector2(0.0125f, 0.0125f), new Vector2(0.011f, 0.011f), 10, GearMesh.Own, CarbonBlack, 0.55f, across: Vector3.up);
                        Vector3 gripFrom = Vector3.Lerp(bend, end, 0.18f);
                        Pipe(m, new[] { gripFrom, Vector3.Lerp(bend, end, 0.69f), end + ((end - bend).normalized * 0.004f) }, new Vector2(0.016f, 0.016f), new Vector2(0.016f, 0.016f), 10, GearMesh.Own, Rubber, 0.2f, across: Vector3.up);
                        Vector3 lever = Vector3.Lerp(bend, end, 0.08f);
                        m.Box(lever + new Vector3(0f, 0.012f, 0.012f), new Vector3(0.014f, 0.01f, 0.016f), Quaternion.identity, GearMesh.Own, CarbonBlack, 0.5f, 0.9f);
                        Pipe(m, new[] { lever + new Vector3(0f, 0.008f, 0.025f), lever + new Vector3(s * 0.06f, 0.006f, 0.04f), lever + new Vector3(s * 0.085f, 0.004f, 0.03f) }, new Vector2(0.0035f, 0.007f), new Vector2(0.003f, 0.006f), 6, GearMesh.Own, AlloyGrey, 0.6f, across: Vector3.up);
                    }

                    return;
                }

                case BarKind.Extensions:
                {
                    BikePoint padPoint = g.ElbowPad ?? g.BarClamp;
                    Vector3 pad = P(padPoint);
                    Vector3 grip = P(g.Grip);
                    float padX = (float)g.PadHalfWidthM;
                    float gripX = (float)g.GripHalfWidthM;
                    foreach (float s in new[] { -1f, 1f })
                    {
                        // The base bar: a wing out to the sides, then horns forward with the brake levers at their ends.
                        Pipe(m, new[] { c, c + new Vector3(s * 0.12f, -0.002f, 0.004f), c + new Vector3(s * (h - 0.03f), -0.006f, 0.014f) }, new Vector2(0.008f, 0.02f), new Vector2(0.007f, 0.017f), 10, GearMesh.Own, CarbonBlack, 0.65f, across: Vector3.up);
                        Pipe(m, new[] { c + new Vector3(s * (h - 0.035f), -0.006f, 0.008f), c + new Vector3(s * (h - 0.006f), -0.012f, 0.04f), c + new Vector3(s * h, -0.02f, 0.1f), c + new Vector3(s * h, -0.024f, 0.15f) }, new Vector2(0.012f, 0.012f), new Vector2(0.011f, 0.011f), 8, GearMesh.Own, CarbonBlack, 0.6f);
                        Pipe(m, new[] { c + new Vector3(s * h, -0.026f, 0.148f), c + new Vector3(s * h, -0.034f, 0.2f) }, new Vector2(0.006f, 0.009f), new Vector2(0.005f, 0.008f), 6, GearMesh.Own, CarbonBlack, 0.6f);

                        // The pads on their risers, and the extensions from under the pads to the hands with a little upturn.
                        Vector3 padAt = new Vector3(s * padX, pad.y, pad.z);
                        Pipe(m, new[] { new Vector3(s * padX, c.y, c.z - 0.005f), padAt - new Vector3(0f, 0.012f, 0f) }, new Vector2(0.01f, 0.012f), new Vector2(0.01f, 0.012f), 8, GearMesh.Own, CarbonBlack, 0.55f);
                        m.Box(padAt, new Vector3(0.038f, 0.011f, 0.055f), Quaternion.identity, GearMesh.Own, Rubber, 0.25f, 0.95f);
                        Vector3 from = new Vector3(s * (padX - 0.02f), pad.y - 0.02f, pad.z + 0.02f);
                        Vector3 tip = new Vector3(s * gripX, grip.y + 0.012f, grip.z + 0.03f);
                        Vector3 bend = new Vector3(s * gripX, grip.y - 0.012f, grip.z - 0.04f);
                        Pipe(m, new[] { from, Vector3.Lerp(from, bend, 0.5f), bend, new Vector3(s * gripX, grip.y - 0.004f, grip.z), tip }, new Vector2(0.011f, 0.011f), new Vector2(0.011f, 0.011f), 8, GearMesh.Own, CarbonBlack, 0.65f);
                    }

                    return;
                }

                default:
                {
                    // Drop bars: the tops, the ramps forward to the hoods, the hook down and back; the levers on the curve.
                    float flare = g.Bar == BarKind.FlaredDrop ? 0.035f : 0f;
                    float deep = classic ? 0.145f : 0.125f;
                    float reach = classic ? 0.07f : 0.08f;
                    bool aero = g.Bar == BarKind.AeroDrop;
                    foreach (float s in new[] { -1f, 1f })
                    {
                        Vector3 X(float x, float y, float z) => c + new Vector3(s * x, y, z);
                        if (aero)
                        {
                            Pipe(m, new[] { c, X(h * 0.5f, 0.002f, 0.004f), X(h - 0.035f, 0.002f, 0.006f) }, new Vector2(0.008f, 0.019f), new Vector2(0.007f, 0.016f), 10, GearMesh.Own, CarbonBlack, 0.7f, across: Vector3.up);
                        }
                        else
                        {
                            Pipe(m, new[] { c, X(h - 0.04f, 0f, 0f) }, new Vector2(0.0125f, 0.0125f), new Vector2(0.0118f, 0.0118f), 10, GearMesh.Own, bar, 0.7f, across: Vector3.up);
                        }

                        Vector3[] hook =
                        {
                            X(h - 0.045f, 0f, 0f), X(h - 0.012f, 0f, 0.012f), X(h, -0.002f, 0.04f), X(h, -0.006f, reach - 0.005f),
                            X(h + (flare * 0.15f), -0.02f, reach + 0.025f), X(h + (flare * 0.35f), -deep * 0.45f, reach + 0.038f),
                            X(h + (flare * 0.65f), -deep * 0.78f, reach + 0.02f), X(h + (flare * 0.9f), -deep, reach - 0.015f),
                            X(h + flare, -deep - 0.004f, reach - 0.06f), X(h + flare, -deep + 0.002f, reach - 0.11f),
                        };
                        Pipe(m, hook, new Vector2(0.0135f, 0.0135f), new Vector2(0.0135f, 0.0135f), 8, GearMesh.Own, tape, 0.25f);

                        // The hood: from the bar up and forward to its horn; the lever blade down along the hook.
                        Color hood = classic ? new Color(0.24f, 0.16f, 0.1f) : Rubber;
                        Pipe(m, new[] { X(h, -0.012f, reach - 0.02f), X(h, 0.012f, reach + 0.004f), X(h, 0.022f, reach + 0.03f), X(h, 0.024f, reach + 0.042f) }, new Vector2(0.0125f, 0.016f), new Vector2(0.01f, 0.012f), 8, GearMesh.Own, hood, 0.3f);
                        Pipe(m, new[] { X(h, 0.016f, reach + 0.044f), X(h + (flare * 0.3f), -deep * 0.4f, reach + 0.052f), X(h + (flare * 0.7f), -deep * 0.78f, reach + 0.035f) }, new Vector2(0.0045f, 0.009f), new Vector2(0.004f, 0.007f), 6, GearMesh.Own, classic ? Polished : CarbonBlack, 0.6f);
                    }

                    return;
                }
            }
        }

        /// <summary>The chain (top run, round the cog, through the derailleur's pulleys, back to the ring) and the derailleurs.</summary>
        private static void Drivetrain(GearMesh m, FrameGeometry g, Vector3 rear, Vector3 bb, Vector3 seatAxis)
        {
            CrankKind kind = BikeLook.CrankFor(g.Family);
            float ring = BigRingRadius(kind);
            float cog = g.Family == FrameFamily.Mountain ? 0.04f : 0.03f;
            float x = ChainLineM;
            Vector3 X(Vector3 p) => new Vector3(x, p.y, p.z);
            Vector3 upper = rear + new Vector3(0f, -0.05f, -0.012f);
            Vector3 lower = rear + new Vector3(0f, -0.112f, 0.018f);
            const float pulley = 0.016f;
            var chain = new List<Vector3> { X(bb + new Vector3(0f, ring, 0f)), X(rear + new Vector3(0f, cog, 0f)) };
            for (int k = 1; k <= 4; k++)
            {
                float a = Mathf.PI * 0.5f + (k * Mathf.PI * 0.25f);
                chain.Add(X(rear + new Vector3(0f, Mathf.Sin(a) * cog, Mathf.Cos(a) * cog)));
            }

            chain.Add(X(upper + new Vector3(0f, 0.004f, pulley)));
            chain.Add(X(upper + new Vector3(0f, -pulley, 0.004f)));
            chain.Add(X(lower + new Vector3(0f, 0.004f, -pulley)));
            chain.Add(X(lower + new Vector3(0f, -pulley, 0f)));
            chain.Add(X(lower + new Vector3(0f, -0.01f, pulley)));
            chain.Add(X(bb + new Vector3(0f, -ring, 0f)));
            Pipe(m, chain, new Vector2(0.0038f, 0.0042f), new Vector2(0.0038f, 0.0042f), 4, GearMesh.Own, ChainGrey, 0.55f, 0.85f, caps: false);

            // The rear derailleur: hanger, body, the cage's outer plate and its two pulleys.
            Color mech = g.Family == FrameFamily.Classic ? Polished : AlloyGrey;
            m.Box(rear + new Vector3(0.066f, -0.022f, -0.012f), new Vector3(0.004f, 0.02f, 0.01f), Quaternion.identity, GearMesh.Own, mech, 0.6f, 0.9f);
            m.Box(rear + new Vector3(x + 0.016f, -0.035f, -0.03f), new Vector3(0.01f, 0.018f, 0.016f), Quaternion.Euler(-25f, 0f, 0f), GearMesh.Own, mech, 0.6f, 0.85f);
            Vector3 plate = (upper + lower) * 0.5f;
            Quaternion plateTurn = Quaternion.FromToRotation(Vector3.up, (upper - lower).normalized);
            m.Box(new Vector3(x + 0.009f, plate.y, plate.z), new Vector3(0.0015f, ((upper - lower).magnitude * 0.5f) + 0.014f, 0.014f), plateTurn, GearMesh.Own, CarbonBlack, 0.5f, 0.85f);
            foreach (Vector3 wheel in new[] { upper, lower })
            {
                Lathe(m, new Vector3(0f, wheel.y, wheel.z), Box(x - 0.004f, x + 0.004f, 0.004f, pulley - 0.002f), 10, false, false, GearMesh.Own, CarbonBlack, 0.4f);
            }

            if (kind == CrankKind.Gravel || kind == CrankKind.Mountain)
            {
                return;
            }

            // The front derailleur over the big ring, clamped on the seat tube.
            Vector3 onTube = bb + (seatAxis * (ring + 0.03f));
            Vector3 tangent = Vector3.Cross(Vector3.right, (onTube - bb).normalized);
            m.Box(new Vector3(0.024f, onTube.y, onTube.z) + (tangent * 0.01f), new Vector3(0.018f, 0.008f, 0.01f), Quaternion.LookRotation(tangent, (onTube - bb).normalized), GearMesh.Own, mech, 0.6f, 0.85f);
            m.Box(new Vector3(x + 0.006f, onTube.y, onTube.z) + (tangent * 0.025f) - ((onTube - bb).normalized * 0.014f), new Vector3(0.002f, 0.012f, 0.032f), Quaternion.LookRotation(tangent, (onTube - bb).normalized), GearMesh.Own, mech, 0.6f, 0.85f);
        }

        /// <summary>Disc callipers at the rear left dropout and on the left fork leg, or rim callipers on the classic.</summary>
        private static void Brakes(GearMesh m, FrameGeometry g, FrameStyle st, Vector3 stayTop, float dropX, float forkX, Vector3 steer)
        {
            Vector3 rear = P(g.RearAxle);
            Vector3 front = P(g.FrontAxle);
            if (g.Family != FrameFamily.Classic)
            {
                Vector3 toBracket = (P(g.BottomBracket) - rear).normalized;
                m.Box(rear + (toBracket * 0.075f) + new Vector3(-dropX + 0.004f, 0.022f, 0f), new Vector3(0.011f, 0.016f, 0.03f), Quaternion.LookRotation(toBracket, Vector3.up), GearMesh.Own, CarbonBlack, 0.5f, 0.85f);
                m.Box(front - (steer * 0.07f) + new Vector3(-forkX - 0.004f, 0f, -0.018f), new Vector3(0.011f, 0.03f, 0.016f), Quaternion.LookRotation(new Vector3(0f, -steer.z, steer.y), -steer), GearMesh.Own, CarbonBlack, 0.5f, 0.85f);
                return;
            }

            float tyre = (float)g.WheelRadiusM;
            Vector3 crownSide = P(g.HeadTubeBottom) + (steer * 0.03f);
            Calliper(m, front, (crownSide - front).normalized, tyre);
            Vector3 toTop = (stayTop - rear).normalized;
            Vector3 bridge = rear + (toTop * (tyre + 0.03f));
            float stayX = Mathf.Lerp(dropX, 0.014f, (tyre + 0.03f) / Vector3.Distance(rear, stayTop));
            Pipe(m, new[] { bridge + new Vector3(-stayX, 0f, 0f), bridge + new Vector3(stayX, 0f, 0f) }, new Vector2(0.006f, 0.006f), new Vector2(0.006f, 0.006f), 6, GearMesh.Shell, Color.white, Gloss, across: Vector3.up);
            Calliper(m, rear, toTop, tyre);
        }

        private static void Calliper(GearMesh m, Vector3 axle, Vector3 towards, float tyre)
        {
            var arch = new List<Vector3>();
            foreach (Vector2 p in new[] { new Vector2(-0.024f, 0.311f), new Vector2(-0.03f, tyre - 0.012f), new Vector2(-0.028f, tyre + 0.006f), new Vector2(-0.014f, tyre + 0.018f), new Vector2(0f, tyre + 0.021f), new Vector2(0.014f, tyre + 0.018f), new Vector2(0.028f, tyre + 0.006f), new Vector2(0.03f, tyre - 0.012f), new Vector2(0.024f, 0.311f) })
            {
                arch.Add(axle + (towards * p.y) + new Vector3(p.x, 0f, 0f));
            }

            Pipe(m, arch, new Vector2(0.004f, 0.006f), new Vector2(0.004f, 0.006f), 6, GearMesh.Own, Polished, 0.9f, across: Vector3.Cross(Vector3.right, towards));
        }

        /// <summary>
        /// The bottle cages: two rails along the tube and a foot, on the down tube and (with two cages) the seat tube, where
        /// core's bottle layout puts them.
        /// </summary>
        private static void Cages(GearMesh m, FrameGeometry g, FrameStyle st)
        {
            BottleLayout layout = g.Bottles(g.Cages);
            (double downDepth, double seatDepth) = FrameGeometry.TubeHalfDepthM(g.Family);
            for (int i = 0; i < g.Cages; i++)
            {
                Vector3 along = P(i == 0 ? layout.DownAxis : layout.SeatAxis);
                Vector3 side = i == 0 ? new Vector3(0f, along.z, -along.y) : new Vector3(0f, -along.z, along.y);
                Vector3 cage = P(i == 0 ? layout.DownTubeCage : layout.SeatTubeCage);
                float depth = (float)(i == 0 ? downDepth : seatDepth);
                Vector3 bottom = cage - (along * 0.072f) + (side * (depth + 0.004f));
                foreach (float s in new[] { -1f, 1f })
                {
                    Vector3 x = new Vector3(s * 0.02f, 0f, 0f);
                    Pipe(m, new[] { cage + (along * 0.06f) + (side * (depth + 0.004f)) + (x * 0.6f), cage + (along * 0.02f) + (side * (depth + 0.012f)) + x, bottom + (side * 0.01f) + x, bottom + (side * 0.04f) + (x * 0.5f) }, new Vector2(0.0025f, 0.0025f), new Vector2(0.0025f, 0.0025f), 4, GearMesh.Own, CarbonBlack, 0.4f, 0.85f);
                }
            }
        }

        private static float BigRingRadius(CrankKind kind)
        {
            switch (kind)
            {
                case CrankKind.Race: return 0.105f;
                case CrankKind.Classic: return 0.105f;
                case CrankKind.TimeTrial: return 0.109f;
                case CrankKind.Gravel: return 0.085f;
                case CrankKind.Mountain: return 0.065f;
                default: return 0.101f;
            }
        }

        private static float SmallRingRadius(CrankKind kind)
        {
            switch (kind)
            {
                case CrankKind.Race: return 0.073f;
                case CrankKind.Classic: return 0.085f;
                case CrankKind.TimeTrial: return 0.089f;
                case CrankKind.Compact: return 0.069f;
                default: return 0f;
            }
        }

        // ---------------------------------------------------------------- the wheels, crank and saddle

        private static Mesh BuildWheel(FrameFamily family, float rimDepth, bool disc, float tyreWidth, TyreTread tread, bool rear)
        {
            var m = new GearMesh();
            bool classic = family == FrameFamily.Classic;
            bool mountain = family == FrameFamily.Mountain;
            const float bead = (float)FrameGeometry.RimBeadRadiusM;
            float tyreHeight = (float)BikeLook.TyreHeightM(tyreWidth);
            float hubHalf = rear ? (mountain ? 0.071f : 0.066f) : (mountain ? 0.055f : 0.05f);

            // The tyre: an elliptic section round the bead, its walls tan on the classic, its tread raised in a pattern.
            float halfWidth = tyreWidth * 0.5f;
            float centre = bead + (tyreHeight * 0.5f) - 0.001f;
            float halfHeight = (tyreHeight * 0.5f) + 0.001f;
            int around = tread == TyreTread.Slick ? 10 : 12;
            var section = new Vector2[around];
            for (int k = 0; k < around; k++)
            {
                float a = -k * Mathf.PI * 2f / around;
                section[k] = new Vector2(Mathf.Cos(a) * halfWidth, centre + (Mathf.Sin(a) * halfHeight));
            }

            Func<int, int, float>? bump = null;
            if (tread == TyreTread.SemiSlick || tread == TyreTread.Gravel)
            {
                float band = tread == TyreTread.Gravel ? 0.25f : 0.55f;
                bump = (i, k) =>
                {
                    float up = (section[k].y - centre) / halfHeight;
                    return up > band && ((i + k) % 2 == 0) ? 0.0014f : 0f;
                };
            }

            Lathe(m, Vector3.zero, section, TyreSegments, true, true, GearMesh.Own, Rubber, 0.22f, 1f, bump: bump,
                colourAt: classic ? k => Mathf.Abs(section[k].x) > halfWidth * 0.6f && section[k].y < centre + (halfHeight * 0.5f) ? GumWall : Rubber : (Func<int, Color>?)null);
            if (tread == TyreTread.Knobby)
            {
                const int knobs = 24;
                for (int i = 0; i < knobs; i++)
                {
                    float angle = i * 360f / knobs;
                    foreach (float tilt in new[] { -42f, 0f, 42f })
                    {
                        float phase = tilt == 0f ? angle : angle + (180f / knobs);
                        Quaternion turn = Quaternion.AngleAxis(phase, Vector3.right) * Quaternion.AngleAxis(-tilt, Vector3.forward);
                        Vector3 onTyre = new Vector3(Mathf.Sin(tilt * Mathf.Deg2Rad) * (halfWidth + 0.0015f), centre + (Mathf.Cos(tilt * Mathf.Deg2Rad) * (halfHeight + 0.0015f)), 0f);
                        Knob(m, Quaternion.AngleAxis(phase, Vector3.right) * onTyre, new Vector3(0.0055f, 0.0035f, 0.0065f), turn);
                    }
                }
            }

            // The rim: deeper sections bulge a little; deep rims carry decals.
            float rimHalf = mountain ? 0.0145f : family == FrameFamily.Gravel ? 0.0128f : classic ? 0.0105f : 0.0118f;
            float depth = disc ? 0.022f : Mathf.Max(rimDepth, 0.02f);
            float bulge = depth >= 0.045f ? rimHalf + 0.0018f : rimHalf;
            var rimSection = new List<Vector2>
            {
                new Vector2(rimHalf, bead + 0.004f), new Vector2(bulge, bead - (depth * 0.4f)), new Vector2(rimHalf * 0.45f, bead - depth),
                new Vector2(-rimHalf * 0.45f, bead - depth), new Vector2(-bulge, bead - (depth * 0.4f)), new Vector2(-rimHalf, bead + 0.004f),
            };
            Color rimColour = classic ? Polished : depth > 0.03f ? CarbonBlack : new Color(0.1f, 0.1f, 0.11f);
            Lathe(m, Vector3.zero, rimSection, TyreSegments, true, true, GearMesh.Own, rimColour, classic ? 0.85f : 0.62f);
            if (depth >= 0.045f)
            {
                foreach (float s in new[] { -1f, 1f })
                {
                    float x = s * (bulge + 0.0006f);
                    Vector2[] strip = s > 0f
                        ? new[] { new Vector2(x, bead - (depth * 0.25f)), new Vector2(x, bead - (depth * 0.68f)) }
                        : new[] { new Vector2(x, bead - (depth * 0.68f)), new Vector2(x, bead - (depth * 0.25f)) };
                    for (int arc = 0; arc < 2; arc++)
                    {
                        float from = 0.4f + (arc * Mathf.PI);
                        Lathe(m, Vector3.zero, strip, 10, false, false, GearMesh.Stripe, Color.white, 0.6f, 1f, from, from + 1.1f);
                    }
                }
            }

            float spokeBed = bead - depth + 0.002f;
            if (disc)
            {
                // A lenticular disc from the hub to the rim, with a decal on each side.
                Lathe(m, Vector3.zero, new[] { new Vector2(-0.03f, 0.03f), new Vector2(-0.011f, spokeBed + 0.004f) }, 32, false, false, GearMesh.Own, CarbonBlack, 0.65f);
                Lathe(m, Vector3.zero, new[] { new Vector2(0.011f, spokeBed + 0.004f), new Vector2(0.03f, 0.03f) }, 32, false, false, GearMesh.Own, CarbonBlack, 0.65f);
                Lathe(m, Vector3.zero, new[] { new Vector2(0.0145f, 0.255f), new Vector2(0.0181f, 0.2f) }, 10, false, false, GearMesh.Stripe, Color.white, 0.6f, 1f, 0.5f, 1.7f);
                Lathe(m, Vector3.zero, new[] { new Vector2(-0.0181f, 0.2f), new Vector2(-0.0145f, 0.255f) }, 10, false, false, GearMesh.Stripe, Color.white, 0.6f, 1f, 0.5f + Mathf.PI, 1.7f + Mathf.PI);
            }
            else
            {
                int spokes = classic ? 32 : (mountain || family == FrameFamily.Gravel) ? 28 : depth >= 0.045f ? (rear ? 24 : 20) : (rear ? 28 : 24);
                bool radial = !rear && depth >= 0.045f;
                for (int j = 0; j < spokes; j++)
                {
                    float rimAngle = j * Mathf.PI * 2f / spokes;
                    float side = j % 2 == 0 ? 1f : -1f;
                    float hubAngle = radial ? rimAngle : rimAngle + ((j % 4 < 2 ? 1f : -1f) * 0.32f);
                    float flange = rear && side > 0f ? 0.02f : 0.03f;
                    var hub = new Vector3(side * flange, Mathf.Cos(hubAngle) * 0.025f, Mathf.Sin(hubAngle) * 0.025f);
                    var rim = new Vector3(side * 0.002f, Mathf.Cos(rimAngle) * spokeBed, Mathf.Sin(rimAngle) * spokeBed);
                    Pipe(m, new[] { hub, rim }, new Vector2(0.0013f, depth >= 0.045f ? 0.0022f : 0.0013f), new Vector2(0.0012f, depth >= 0.045f ? 0.002f : 0.0012f), 3, GearMesh.Own, classic ? Silver : CarbonBlack, 0.5f, 0.9f, caps: false, across: Vector3.right);
                }
            }

            // The hub with its flanges and the axle's ends.
            var hubProfile = new List<Vector2>
            {
                new Vector2(-hubHalf - 0.005f, 0.009f), new Vector2(-hubHalf, 0.017f),
                new Vector2(-0.031f, 0.017f), new Vector2(-0.031f, 0.027f), new Vector2(-0.028f, 0.027f), new Vector2(-0.028f, 0.015f),
                new Vector2(0.018f, 0.015f), new Vector2(0.018f, 0.027f), new Vector2(0.021f, 0.027f), new Vector2(0.021f, 0.017f),
                new Vector2(hubHalf, 0.017f), new Vector2(hubHalf + 0.005f, 0.009f),
            };
            Lathe(m, Vector3.zero, hubProfile, 8, false, false, GearMesh.Own, classic ? Polished : CarbonBlack, 0.6f);

            if (!classic)
            {
                // The brake rotor on the left, on a five-armed spider.
                float rotorX = -hubHalf + 0.017f;
                float outer = mountain ? 0.09f : 0.08f;
                Lathe(m, Vector3.zero, Box(rotorX - 0.001f, rotorX + 0.001f, outer - 0.017f, outer), 20, false, false, GearMesh.Own, Silver, 0.8f);
                for (int k = 0; k < 5; k++)
                {
                    float a = k * 72f;
                    Quaternion turn = Quaternion.AngleAxis(a, Vector3.right);
                    m.Box(turn * new Vector3(rotorX, (outer - 0.017f + 0.018f) * 0.5f, 0f), new Vector3(0.0012f, (outer - 0.017f - 0.018f) * 0.5f, 0.004f), turn, GearMesh.Own, Silver, 0.8f, 0.95f);
                }
            }

            if (rear)
            {
                // The cassette: cogs stepping down from the spokes outwards.
                float largest = mountain ? 0.06f : classic ? 0.036f : 0.05f;
                const int steps = 4;
                var cogs = new List<Vector2> { new Vector2(0.016f, 0.016f) };
                for (int k = 0; k < steps; k++)
                {
                    float r = largest - ((largest - 0.022f) * k / (steps - 1));
                    float x0 = 0.016f + (0.0098f * k);
                    cogs.Add(new Vector2(x0, r));
                    cogs.Add(new Vector2(x0 + 0.0098f, r));
                }

                cogs.Add(new Vector2(0.016f + (0.0098f * steps), 0.016f));
                Lathe(m, Vector3.zero, cogs, 16, false, false, GearMesh.Own, classic ? Polished : Silver, 0.7f, 0.85f);
            }

            return m.ToMesh("Bike wheel " + family + " " + (rear ? "rear " : "front ") + (disc ? "disc" : Mathf.RoundToInt(rimDepth * 1000f) + " mm") + " " + Mathf.RoundToInt(tyreWidth * 1000f) + " mm " + tread);
        }

        private static Mesh BuildCrank(CrankKind kind, float length)
        {
            var m = new GearMesh();
            bool classic = kind == CrankKind.Classic;
            Color arms = kind == CrankKind.Classic ? Polished : kind == CrankKind.Compact || kind == CrankKind.Gravel ? AlloyGrey : CarbonBlack;
            Color rings = classic ? Polished : new Color(0.16f, 0.16f, 0.17f);
            float smooth = classic ? 0.9f : 0.7f;
            float big = BigRingRadius(kind);
            float small = SmallRingRadius(kind);
            float x = ChainLineM;

            // Rings with a toothed edge; the small ring inboard.
            Func<int, int, float> teeth = (i, k) => (k == 1 || k == 2) && i % 2 == 0 ? 0.0022f : 0f;
            Lathe(m, Vector3.zero, Box(x - 0.0015f, x + 0.0015f, big - 0.013f, big), 48, false, false, GearMesh.Own, rings, smooth, 0.9f, bump: teeth);
            float inner = big - 0.013f;
            if (small > 0f)
            {
                Lathe(m, Vector3.zero, Box(x - 0.0085f, x - 0.0055f, small - 0.012f, small), 40, false, false, GearMesh.Own, rings, smooth, 0.85f, bump: teeth);
                inner = small - 0.012f;
            }

            // The spider from the spindle to the rings.
            for (int k = 0; k < 4; k++)
            {
                Quaternion turn = Quaternion.AngleAxis(45f + (k * 90f), Vector3.right);
                m.Box(turn * new Vector3(x - 0.004f, (inner + 0.018f) * 0.5f, 0f), new Vector3(0.003f, (inner - 0.018f) * 0.5f + 0.004f, 0.007f), turn, GearMesh.Own, arms, smooth, 0.9f);
            }

            // The spindle, the arms (right up, left down) and the pedal spindles.
            float armX = kind == CrankKind.Mountain ? 0.075f : 0.07f;
            Pipe(m, new[] { new Vector3(-armX, 0f, 0f), new Vector3(armX, 0f, 0f) }, new Vector2(0.012f, 0.012f), new Vector2(0.012f, 0.012f), 10, GearMesh.Own, CarbonBlack, 0.5f, across: Vector3.up);
            float q = kind == CrankKind.Mountain ? 0.13f : 0.125f;
            foreach (float s in new[] { 1f, -1f })
            {
                Pipe(m, new[] { new Vector3(s * armX, -s * 0.02f, 0f), new Vector3(s * armX, s * length * 0.5f, 0f), new Vector3(s * (armX + 0.002f), s * (length + 0.013f), 0f) }, new Vector2(0.0085f, 0.019f), new Vector2(0.0075f, 0.0115f), 10, GearMesh.Own, arms, smooth);
                Pipe(m, new[] { new Vector3(s * armX, s * length, 0f), new Vector3(s * (q - 0.03f), s * length, 0f) }, new Vector2(0.0055f, 0.0055f), new Vector2(0.0055f, 0.0055f), 8, GearMesh.Own, Polished, 0.8f, across: Vector3.up);
            }

            return m.ToMesh("Bike crank " + kind + " " + (length * 1000f).ToString("0.#") + " mm");
        }

        private static Mesh BuildSaddle(SaddleKind kind)
        {
            var m = new GearMesh();
            bool classic = kind == SaddleKind.Classic;
            Color cover = classic ? Leather : CarbonBlack;
            Color metal = classic ? Polished : CarbonBlack;

            // Stations from the back to the nose: (z, half width, top height).
            Vector3[] stations;
            switch (kind)
            {
                case SaddleKind.TimeTrial:
                    stations = new[] { new Vector3(-0.1f, 0.05f, 0.034f), new Vector3(-0.08f, 0.062f, 0.037f), new Vector3(-0.04f, 0.058f, 0.036f), new Vector3(0f, 0.046f, 0.035f), new Vector3(0.04f, 0.038f, 0.034f), new Vector3(0.08f, 0.034f, 0.033f), new Vector3(0.12f, 0.032f, 0.032f), new Vector3(0.14f, 0.026f, 0.03f) };
                    break;
                case SaddleKind.Classic:
                    stations = new[] { new Vector3(-0.125f, 0.06f, 0.036f), new Vector3(-0.1f, 0.078f, 0.042f), new Vector3(-0.06f, 0.075f, 0.042f), new Vector3(-0.02f, 0.06f, 0.04f), new Vector3(0.03f, 0.036f, 0.038f), new Vector3(0.08f, 0.024f, 0.037f), new Vector3(0.13f, 0.02f, 0.037f), new Vector3(0.16f, 0.012f, 0.034f) };
                    break;
                default:
                    float wide = kind == SaddleKind.Mountain ? 1.06f : 1f;
                    stations = new[] { new Vector3(-0.122f, 0.048f * wide, 0.038f), new Vector3(-0.1f, 0.068f * wide, 0.041f), new Vector3(-0.06f, 0.066f * wide, 0.038f), new Vector3(-0.02f, 0.052f * wide, 0.036f), new Vector3(0.02f, 0.034f, 0.035f), new Vector3(0.06f, 0.022f, 0.035f), new Vector3(0.1f, 0.017f, 0.035f), new Vector3(0.135f, 0.015f, 0.034f), new Vector3(0.15f, 0.009f, 0.031f) };
                    break;
            }

            const int across = 9;
            var grid = new Vector3[stations.Length, across];
            float skirt = classic ? 0.022f : 0.012f;
            for (int u = 0; u < stations.Length; u++)
            {
                for (int t = 0; t < across; t++)
                {
                    float f = (t / (float)(across - 1) * 2f) - 1f;
                    float x = f * stations[u].y;
                    float drop = (0.004f * f * f) + (skirt * Mathf.Pow(Mathf.Abs(f), 6f));
                    grid[u, t] = new Vector3(x, stations[u].z - 0.006f - drop, stations[u].x);
                }
            }

            m.Sheet(grid, p => Vector3.up, 0.012f, GearMesh.Own, cover, classic ? 0.55f : 0.35f, 1f);

            // Rails, the clamp and the post down the seat tube's line.
            foreach (float s in new[] { -1f, 1f })
            {
                Pipe(m, new[] { new Vector3(s * 0.01f, 0.018f, 0.12f), new Vector3(s * 0.02f, 0f, 0.07f), new Vector3(s * 0.021f, 0f, -0.06f), new Vector3(s * 0.032f, 0.018f, -0.1f) }, new Vector2(0.0035f, 0.0035f), new Vector2(0.0035f, 0.0035f), 5, GearMesh.Own, classic ? Polished : Silver, 0.7f, 0.85f);
            }

            m.Box(new Vector3(0f, -0.004f, 0f), new Vector3(0.025f, 0.01f, 0.022f), Quaternion.identity, GearMesh.Own, metal, 0.6f, 0.85f);
            float seat = SeatAngleDeg(kind) * Mathf.Deg2Rad;
            var down = new Vector3(0f, -Mathf.Sin(seat), Mathf.Cos(seat));
            Vector2 post = kind == SaddleKind.TimeTrial ? new Vector2(0.0115f, 0.02f) : new Vector2(0.0136f, 0.0136f);
            Pipe(m, new[] { new Vector3(0f, -0.01f, 0f), down * 0.4f }, post, post, 10, GearMesh.Own, metal, 0.65f);
            return m.ToMesh("Bike saddle " + kind);
        }

        // ---------------------------------------------------------------- geometry helpers

        private static Vector3 P(BikePoint p, float x = 0f) => new Vector3(x, (float)p.Y, (float)p.Z);

        /// <summary>A closed rectangular section (x from x0 to x1, radius from r0 to r1) for <see cref="Lathe"/>.</summary>
        private static Vector2[] Box(float x0, float x1, float r0, float r1)
        {
            return new[] { new Vector2(x0, r0), new Vector2(x0, r1), new Vector2(x1, r1), new Vector2(x1, r0), new Vector2(x0, r0) };
        }

        /// <summary>
        /// An elliptic tube along a path: half sizes (across the side given by <paramref name="across"/>, and through)
        /// going from <paramref name="from"/> to <paramref name="to"/> along it; only the angles a0 to a1 (degrees, 0 on the
        /// side) when that is less than a full turn (a sleeve: a decal), with flat caps on a full tube.
        /// </summary>
        private static void Pipe(GearMesh m, IReadOnlyList<Vector3> path, Vector2 from, Vector2 to, int sides, float paint, Color colour, float smooth, float occlusion = 1f, bool caps = true, Vector3? across = null, float a0 = 0f, float a1 = 360f)
        {
            int count = path.Count;
            var at = new float[count];
            for (int i = 1; i < count; i++)
            {
                at[i] = at[i - 1] + Vector3.Distance(path[i - 1], path[i]);
            }

            float total = Mathf.Max(at[count - 1], 1e-6f);
            bool full = a1 - a0 >= 359.9f;
            int ring = full ? sides : sides + 1;
            var rings = new int[count, ring];
            Vector3 acrossDirection = across ?? Vector3.right;
            Vector3 previousSide = Vector3.right;

            // A round tube's rings follow the path without twisting; an oval one keeps its width across the given side.
            bool round = Mathf.Approximately(from.x, from.y) && Mathf.Approximately(to.x, to.y);
            for (int i = 0; i < count; i++)
            {
                Vector3 tangent = (path[Mathf.Min(i + 1, count - 1)] - path[Mathf.Max(i - 1, 0)]).Unit();
                Vector3 side = Vector3.ProjectOnPlane(round && i > 0 ? previousSide : acrossDirection, tangent);
                if (side.sqrMagnitude < 0.04f)
                {
                    side = Vector3.ProjectOnPlane(i > 0 ? previousSide : (Mathf.Abs(tangent.y) < 0.9f ? Vector3.up : Vector3.forward), tangent);
                }

                side = side.Unit();
                previousSide = side;
                Vector3 up = Vector3.Cross(tangent, side).Unit();
                Vector2 size = Vector2.Lerp(from, to, at[i] / total);
                for (int k = 0; k < ring; k++)
                {
                    float a = (a0 + ((a1 - a0) * k / sides)) * Mathf.Deg2Rad;
                    float c = Mathf.Cos(a);
                    float s = Mathf.Sin(a);
                    Vector3 position = path[i] + (side * (c * size.x)) + (up * (s * size.y));
                    Vector3 normal = (side * (c / size.x)) + (up * (s / size.y));
                    rings[i, k] = m.Vertex(position, normal, paint, colour, smooth, occlusion);
                }
            }

            for (int i = 0; i + 1 < count; i++)
            {
                for (int k = 0; k < sides; k++)
                {
                    int next = full ? (k + 1) % sides : k + 1;
                    Vector3 facing = m.PositionOf(rings[i, k]) + m.PositionOf(rings[i, next]) - (2f * path[i]);
                    m.Quad(rings[i, k], rings[i, next], rings[i + 1, next], rings[i + 1, k], facing);
                }
            }

            if (!full || !caps)
            {
                return;
            }

            for (int end = 0; end < 2; end++)
            {
                int i = end == 0 ? 0 : count - 1;
                Vector3 axis = (end == 0 ? path[0] - path[1] : path[count - 1] - path[count - 2]).Unit();
                var cap = new int[sides];
                for (int k = 0; k < sides; k++)
                {
                    cap[k] = m.Vertex(m.PositionOf(rings[i, k]), axis, paint, colour, smooth, occlusion);
                }

                m.Polygon(cap, axis);
            }
        }

        /// <summary>
        /// A surface of revolution about the x axis through <paramref name="centre"/>: a profile of (x, radius) points,
        /// ordered so the outside lies on the left of the direction of travel (outward normals); with smooth normals one
        /// vertex per point, otherwise each edge with its own (sharp creases). Optionally only the angles from to to
        /// (radians), raised by <paramref name="bump"/> (segment, point) along the radius, coloured per point.
        /// </summary>
        private static void Lathe(GearMesh m, Vector3 centre, IReadOnlyList<Vector2> profile, int segments, bool smoothNormals, bool closedProfile, float paint, Color colour, float smooth, float occlusion = 1f, float from = 0f, float to = Mathf.PI * 2f, Func<int, int, float>? bump = null, Func<int, Color>? colourAt = null)
        {
            int count = profile.Count;
            int edges = closedProfile ? count : count - 1;
            bool full = to - from >= (Mathf.PI * 2f) - 1e-4f;
            int ring = full ? segments : segments + 1;
            var edgeNormal = new Vector2[edges];
            for (int e = 0; e < edges; e++)
            {
                Vector2 d = profile[(e + 1) % count] - profile[e];
                edgeNormal[e] = new Vector2(-d.y, d.x).Unit();
            }

            int Make(int point, Vector2 normal, int i)
            {
                float angle = from + ((to - from) * i / segments);
                float c = Mathf.Cos(angle);
                float s = Mathf.Sin(angle);
                Vector2 p = profile[point];
                float r = p.y + (bump != null ? bump(i, point) : 0f);
                var position = centre + new Vector3(p.x, r * c, r * s);
                var direction = new Vector3(normal.x, normal.y * c, normal.y * s);
                return m.Vertex(position, direction, paint, colourAt != null ? colourAt(point) : colour, smooth, occlusion);
            }

            if (smoothNormals)
            {
                var vertices = new int[count, ring];
                for (int k = 0; k < count; k++)
                {
                    Vector2 before = closedProfile || k > 0 ? edgeNormal[(k + edges - 1) % edges] : edgeNormal[0];
                    Vector2 after = closedProfile || k < count - 1 ? edgeNormal[k % edges] : edgeNormal[edges - 1];
                    Vector2 normal = (before + after).Unit();
                    for (int i = 0; i < ring; i++)
                    {
                        vertices[k, i] = Make(k, normal, i);
                    }
                }

                for (int e = 0; e < edges; e++)
                {
                    int k1 = (e + 1) % count;
                    for (int i = 0; i < segments; i++)
                    {
                        int i1 = full ? (i + 1) % segments : i + 1;
                        m.Quad(vertices[e, i], vertices[e, i1], vertices[k1, i1], vertices[k1, i], Facing(edgeNormal[e], from + ((to - from) * (i + 0.5f) / segments)));
                    }
                }

                return;
            }

            for (int e = 0; e < edges; e++)
            {
                int k1 = (e + 1) % count;
                var a = new int[ring];
                var b = new int[ring];
                for (int i = 0; i < ring; i++)
                {
                    a[i] = Make(e, edgeNormal[e], i);
                    b[i] = Make(k1, edgeNormal[e], i);
                }

                for (int i = 0; i < segments; i++)
                {
                    int i1 = full ? (i + 1) % segments : i + 1;
                    m.Quad(a[i], a[i1], b[i1], b[i], Facing(edgeNormal[e], from + ((to - from) * (i + 0.5f) / segments)));
                }
            }
        }

        /// <summary>A tyre's knob: a box standing on the tyre, without the face it stands on.</summary>
        private static void Knob(GearMesh m, Vector3 centre, Vector3 half, Quaternion rotation)
        {
            Vector3[] axes = { rotation * Vector3.right, rotation * Vector3.up, rotation * Vector3.forward };
            float[] size = { half.x, half.y, half.z };
            for (int axis = 0; axis < 3; axis++)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    if (axis == 1 && sign < 0)
                    {
                        continue;
                    }

                    Vector3 normal = axes[axis] * sign;
                    Vector3 u = axes[(axis + 1) % 3] * size[(axis + 1) % 3];
                    Vector3 v = axes[(axis + 2) % 3] * size[(axis + 2) % 3];
                    Vector3 face = centre + (normal * size[axis]);
                    int a = m.Vertex(face - u - v, normal, GearMesh.Own, Rubber, 0.2f, 0.95f);
                    int b = m.Vertex(face + u - v, normal, GearMesh.Own, Rubber, 0.2f, 0.95f);
                    int c = m.Vertex(face + u + v, normal, GearMesh.Own, Rubber, 0.2f, 0.95f);
                    int d = m.Vertex(face - u + v, normal, GearMesh.Own, Rubber, 0.2f, 0.95f);
                    m.Quad(a, b, c, d, normal);
                }
            }
        }

        private static Vector3 Facing(Vector2 normal, float angle)
        {
            return new Vector3(normal.x, normal.y * Mathf.Cos(angle), normal.y * Mathf.Sin(angle));
        }
    }
}
