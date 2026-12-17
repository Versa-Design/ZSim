#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Garage;
using ZSim.Core.Quality;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Unity.World;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// Shows the ride engine's NPC riders. A pool of avatars, cloned once at ride start from the scene's
    /// dressed template, is handed every frame to the riders nearest the camera, at most the quality tier's
    /// <see cref="QualityTierSettings.VisibleNpcCrowd"/> of them; riders further away, beyond <see cref="DrawDistanceM"/> or
    /// past their finish line are not drawn. Each rider wears its own look (<see cref="NpcLooks"/>: jersey from its kit,
    /// helmet and skin from its id, a lower position on a TT bike), pedals at a cadence that follows its power (legs still
    /// while it coasts), and beyond <see cref="FullDetailM"/> only its wheels, crank and legs move. The snapshot interpolation of
    /// Remote riders, when they arrive, replace the direct read of the engine.
    /// </summary>
    public sealed class DemoNpcRiders : MonoBehaviour
    {
        /// <summary>Riders beyond this distance from the camera are never drawn, m.</summary>
        public const float DrawDistanceM = 400f;

        /// <summary>Riders within this distance from the camera move their body and arms too; further away only wheels, crank and legs, m.</summary>
        public const float FullDetailM = 120f;

        /// <summary>
        /// A rider whose chest is this close to the camera is not drawn: the camera is inside its body and would show the
        /// inside of the meshes, m. Otherwise riders stay solid while in the picture, also between the camera and the player
        /// (the usual behaviour of cycling simulators; a corridor that switched them off made them pop in
        /// and out). Unity's culling hides them once out of
        /// the picture.
        /// </summary>
        public const float CameraInsideM = 0.8f;

        /// <summary>A drawn rider keeps its avatar until another is this much nearer (no flicker at the edge of the crowd).</summary>
        private const float KeepFactor = 0.85f;

        /// <summary>Time constant of the cadence following the power, s.</summary>
        private const float CadenceLagS = 1.2f;

        [SerializeField] private DemoRideController? ride;
        [SerializeField] private GameObject? template;
        [SerializeField] private Material? playerJersey;

        private readonly List<Slot> slots = new List<Slot>();
        private readonly Dictionary<string, RiderState> states = new Dictionary<string, RiderState>();
        private readonly Dictionary<Color, Material> gear = new Dictionary<Color, Material>();
        private float[] keys = Array.Empty<float>();
        private int[] order = Array.Empty<int>();
        private RiderState?[] riderStates = Array.Empty<RiderState?>();
        private Transform? pacerMarker;
        private Material? templateGear;
        private int cap = -1;

        /// <summary>Avatars in the pool (made once; never more than the tier's crowd).</summary>
        public int Count => slots.Count;

        /// <summary>Avatars drawn in the last frame.</summary>
        public int Drawn { get; private set; }

        /// <summary>Traffic riders that waved at the player in this ride (tests).</summary>
        public int WavesStarted { get; private set; }

        /// <summary>Times the player came past a traffic rider in this ride, with or without a wave (tests).</summary>
        public int PassesSeen { get; private set; }

        /// <summary>The most riders drawn at once in this ride.</summary>
        public int MostDrawn { get; private set; }

        /// <summary>
        /// The cap of the quality tier in use, halved in a split-screen ride of 3 or 4 panes on Low (8 → 4); overridable for tests and scripted runs.
        /// </summary>
        public int Cap
        {
            get { return cap >= 0 ? cap : RideCulling.Trim(LevelTier()).Crowd(TierCrowd()); }
            set { cap = value; }
        }

        /// <summary>The visible NPC crowd of the quality level in use (Ultra 60, High 40, Medium 15, Low 8).</summary>
        public static int TierCrowd()
        {
            return QualityTierCatalog.Get(LevelTier()).VisibleNpcCrowd;
        }

        /// <summary>The tier of the quality level in use.</summary>
        public static QualityTier LevelTier()
        {
            string name = QualitySettings.names.Length > 0 ? QualitySettings.names[QualitySettings.GetQualityLevel()] : string.Empty;
            return Enum.TryParse(name, out QualityTier parsed) ? parsed : QualityTier.High;
        }

        private sealed class Slot
        {
            public Slot(Transform root, DemoRiderAvatar? avatar, Avatars.RiderKit? kit, MaterialSlot[] gear, Transform? helmet, Transform? head)
            {
                Root = root;
                Avatar = avatar;
                Kit = kit;
                Gear = gear;
                Helmet = helmet;
                Head = head;
            }

            public Transform Root { get; }

            public DemoRiderAvatar? Avatar { get; }

            /// <summary>The kit on body, head, socks and shoes.</summary>
            public Avatars.RiderKit? Kit { get; }

            /// <summary>The bottle, in the helmet's shell colour.</summary>
            public MaterialSlot[] Gear { get; }

            /// <summary>The helmet: its mesh and colourway change with the rider.</summary>
            public Transform? Helmet { get; }

            /// <summary>The head: its mesh changes with the rider's hair, face, cap and glasses.</summary>
            public Transform? Head { get; }

            /// <summary>The rider wearing this avatar, or null while it is free.</summary>
            public RiderState? Owner { get; set; }
        }

        /// <summary>One material of a renderer: the skinned body has three (jersey, bib, skin).</summary>
        private readonly struct MaterialSlot
        {
            public MaterialSlot(Renderer renderer, int index)
            {
                Renderer = renderer;
                Index = index;
            }

            public Renderer Renderer { get; }

            public int Index { get; }
        }

        private sealed class RiderState
        {
            public RiderState(RideNpc npc)
            {
                Id = npc.Id;
                NpcAvatar avatar = NpcAvatars.For(npc.Personality, ItemCatalog.BuiltIn);
                Body = BodyMeasures.For(avatar);
                HeadLook = HeadLook.For(avatar.Config, avatar.Sex, ItemCatalog.BuiltIn);
                Kit = Avatars.RiderKit.Look.From(KitLook.For(avatar.Config, ItemCatalog.BuiltIn), HeadLook);
                HelmetColourway = NpcLooks.HelmetColourway(npc.Id);
                Gear = Avatars.HelmetPaints.Shell(HelmetColourway);
                Helmet = NpcLooks.HelmetStyle(npc.Personality);

                // Built here, at the first engine step of the ride, rather than when the rider first comes into view.
                Avatars.HelmetBuilder.Build(Helmet);
                Avatars.HeadBuilder.Build(HeadLook);
                Bike = BikeLook.For(avatar.Config, ItemCatalog.BuiltIn, Body.HeightM);
                Avatars.BikeBuilder.Prebuild(Bike);
                CadenceOffsetRpm = NpcLooks.CadenceOffsetRpm(npc.Id);
                WaveSeed = NpcLooks.Hash(npc.Id);
                FtpW = (float)Math.Max(50.0, npc.Personality.FtpW);
                IsPacer = npc.Personality.Role == ZSim.Core.Npc.NpcRole.Pacer;
                IsTraffic = npc.IsTraffic;
            }

            public string Id { get; }

            /// <summary>The rider's body: its height, a sex and a build from its weight.</summary>
            public BodyMeasures Body { get; }

            /// <summary>What the rider wears: its kit id's jersey and the rest of its <see cref="NpcAvatars.For"/> look.</summary>
            public Avatars.RiderKit.Look Kit { get; }

            /// <summary>The rider's hair, face, glasses and cap.</summary>
            public HeadLook HeadLook { get; }

            public Avatars.HelmetStyle Helmet { get; }

            public int HelmetColourway { get; }

            public Color Gear { get; }

            /// <summary>The rider's bike: its <see cref="NpcAvatars.For"/> frame, colour, wheels and tyres at its height.</summary>
            public BikeLook Bike { get; }

            /// <summary>The pace partner: a blue marker floats over it while it is drawn.</summary>
            public bool IsPacer { get; }

            public float CadenceOffsetRpm { get; }

            public float FtpW { get; }

            public float Lean { get; set; }

            public float CadenceRpm { get; set; }

            /// <summary>Traffic: the rider's gap to the player in the last frame on the same road, m (NaN: none).</summary>
            public double LastGapM { get; set; } = double.NaN;

            /// <summary>Time (unscaled) the wave started; NaN while not waving.</summary>
            public float WaveFrom { get; set; } = float.NaN;

            /// <summary>The rider's own hash, which with <see cref="Passes"/> decides whether a pass gets a wave.</summary>
            public uint WaveSeed { get; }

            /// <summary>Times the player came past this rider.</summary>
            public int Passes { get; set; }

            public bool IsTraffic { get; set; }

            public Slot? Slot { get; set; }

            public SmoothPose Pose { get; set; }

            /// <summary>The rider's place after the last two engine steps (a field: the struct is changed in place).</summary>
            public DemoRideController.StepPosition Steps;
        }

        private void Start()
        {
            if (ride != null)
            {
                ride.Stepped += OnEngineStepped;
            }
        }

        private void OnDestroy()
        {
            if (ride != null)
            {
                ride.Stepped -= OnEngineStepped;
            }
        }

        /// <summary>After every engine step: each rider's new place, so the frames until the next step draw it in between.</summary>
        private void OnEngineStepped()
        {
            if (ride == null || ride.Engine == null || ride.Track == null)
            {
                return;
            }

            IReadOnlyList<RideNpc> npcs = ride.Engine.Npcs;
            EnsureCapacity(npcs.Count);
            for (int i = 0; i < npcs.Count; i++)
            {
                RideNpc npc = npcs[i];
                RiderState state = StateOf(npc, i);
                RouteTrack track = ride.TrackFor(npc.RouteId) ?? ride.Track;
                state.Steps.Push(track, npc.PositionS, npc.LaneM);
            }
        }

        private void LateUpdate()
        {
            if (ride == null || ride.Engine == null || ride.Track == null || template == null)
            {
                return;
            }

            IReadOnlyList<RideNpc> npcs = ride.Engine.Npcs;
            int limit = Math.Min(Cap, npcs.Count);
            while (slots.Count < limit)
            {
                slots.Add(Spawn());
            }

            EnsureCapacity(npcs.Count);
            Camera? view = Camera.main;
            Vector3 eye = view != null ? view.transform.position : transform.position;
            bool single = !ride.IsSplit && view != null;
            float dt = Time.deltaTime;

            // While paused, and once the ride has finished, the riders stand still as the player does: no pedalling, no lean
            // change, no new waves.
            bool paused = ride.IsStill;
            float alpha = ride.StepAlpha;
            int candidates = 0;
            for (int i = 0; i < npcs.Count; i++)
            {
                RideNpc npc = npcs[i];
                RiderState state = StateOf(npc, i);

                // Each rider on its own route: after the player turns at a junction the others stay on theirs. Drawn between
                // its last two engine steps, or where the engine has it before the first.
                RouteTrack track;
                double s;
                double lane;
                if (state.Steps.Track != null)
                {
                    track = state.Steps.Track;
                    s = state.Steps.PositionS(alpha);
                    lane = state.Steps.LaneM(alpha);
                }
                else
                {
                    track = ride.TrackFor(npc.RouteId) ?? ride.Track;
                    s = npc.PositionS;
                    lane = npc.LaneM;
                }

                SmoothPose pose = RouteSmoothing.PoseAt(track, s, lane);
                state.Pose = pose;
                state.Lean = DemoRideController.LeanTowards(state.Lean, track, s, lane, paused ? 0f : (float)npc.SpeedMps, paused ? 0f : dt);
                float target = paused || npc.PowerW < 10.0 || npc.SpeedMps < 0.5 ? 0f
                    : Mathf.Clamp(70f + (30f * (float)npc.PowerW / state.FtpW), 70f, 112f) + state.CadenceOffsetRpm;
                state.CadenceRpm += (target - state.CadenceRpm) * Mathf.Clamp01(dt / CadenceLagS);

                if (!paused)
                {
                    WatchForOvertake(state, npc);
                }

                float distance = (pose.Position - eye).sqrMagnitude;
                if (npc.HasFinished || distance > DrawDistanceM * DrawDistanceM || (single && CameraInside(eye, pose.Position)))
                {
                    Release(state);
                    continue;
                }

                keys[candidates] = state.Slot != null ? distance * KeepFactor * KeepFactor : distance;
                order[candidates] = i;
                candidates++;
            }

            Array.Sort(keys, order, 0, candidates);
            int drawn = Math.Min(candidates, Math.Min(slots.Count, Cap));

            // Riders who lost their place give their avatar back first, then the nearest ones take one.
            for (int k = drawn; k < candidates; k++)
            {
                Release(riderStates[order[k]]!);
            }

            for (int k = 0; k < drawn; k++)
            {
                int i = order[k];
                RiderState state = riderStates[i]!;
                RideNpc npc = npcs[i];
                Slot slot = state.Slot ?? Take(state);
                float pitchDeg = -Mathf.Atan(state.Pose.GradePercent / 100f) * Mathf.Rad2Deg;
                slot.Root.SetPositionAndRotation(state.Pose.Position, Quaternion.LookRotation(state.Pose.Forward) * Quaternion.Euler(pitchDeg, 0f, -state.Lean));
                bool near = keys[k] < FullDetailM * FullDetailM;
                if (slot.Avatar != null)
                {
                    slot.Avatar.Wave = WaveOf(state);
                    slot.Avatar.SetMotion(paused ? 0f : (float)npc.SpeedMps, paused ? 0f : state.CadenceRpm, dt, near);
                }
            }

            Drawn = drawn;
            MostDrawn = Math.Max(MostDrawn, drawn);
            PlacePacerMarker(drawn);
        }

        /// <summary>True when the camera is inside the rider's body: within <see cref="CameraInsideM"/> of its chest, 1 m above the road.</summary>
        public static bool CameraInside(Vector3 eye, Vector3 riderRoot)
        {
            Vector3 chest = riderRoot + (Vector3.up * ZSim.Unity.World.OccluderFade.FocusHeightM);
            return (chest - eye).sqrMagnitude < CameraInsideM * CameraInsideM;
        }

        /// <summary>How long a wave lasts: up, two swings, down, s.</summary>
        public const float WaveS = 1.6f;

        /// <summary>The wave starts when the player draws to within this distance behind the traffic rider, m.</summary>
        public const double WaveAtGapM = 1.5;

        /// <summary>A traffic rider within this distance beside the line waves when the player comes past, m.</summary>
        public const double WaveRangeM = 4.0;

        /// <summary>About one pass in this many gets a wave (a wave at every pass looked odd).</summary>
        public const uint WaveOneIn = 5;

        /// <summary>
        /// Whether pass <paramref name="pass"/> (0, 1, ...) of the rider with <paramref name="seed"/> gets a wave: about one
        /// in <see cref="WaveOneIn"/>, the same passes on every ride, and no allocation.
        /// </summary>
        public static bool WavesAtPass(uint seed, int pass)
        {
            uint h = seed ^ unchecked((uint)pass * 0x9E3779B1u);
            h ^= h >> 16;
            h = unchecked(h * 0x85EBCA6Bu);
            h ^= h >> 13;
            h = unchecked(h * 0xC2B2AE35u);
            h ^= h >> 16;
            return h % WaveOneIn == 0;
        }

        /// <summary>
        /// A traffic rider may wave when the player overtakes it: its gap to the player on the same road changes
        /// sign from ahead to behind while it rides within <see cref="WaveRangeM"/> sideways. About one pass in
        /// <see cref="WaveOneIn"/> gets the wave (<see cref="WavesAtPass"/>).
        /// </summary>
        private void WatchForOvertake(RiderState state, RideNpc npc)
        {
            if (!state.IsTraffic || ride == null || ride.Engine == null)
            {
                return;
            }

            RideEngine engine = ride.Engine;
            if (npc.RouteId != engine.CurrentRoute.Id)
            {
                state.LastGapM = double.NaN;
                return;
            }

            double gap = npc.RouteDistanceM - engine.Player.RouteDistanceM;
            // It waves the rider through as the rider draws level, 1.5 m before the pass, while the camera sees its hand beside
            // the player. Within 20 m: the traffic window moving a rider from far ahead to far behind is not an overtake.
            if (state.LastGapM > WaveAtGapM && state.LastGapM < 20.0 && gap <= WaveAtGapM && Math.Abs(npc.LaneM - engine.Player.LaneM) <= WaveRangeM && float.IsNaN(state.WaveFrom))
            {
                PassesSeen++;
                if (WavesAtPass(state.WaveSeed, state.Passes++))
                {
                    state.WaveFrom = Time.time;
                    WavesStarted++;
                }
            }

            state.LastGapM = gap;
        }

        /// <summary>
        /// Makes the drawn rider nearest the camera in front of it, within <paramref name="withinM"/>, wave (the UI tour); false
        /// when there is none.
        /// </summary>
        public bool PreviewWave(float withinM = 40f)
        {
            Camera? view = Camera.main;
            if (view == null)
            {
                return false;
            }

            Vector3 eye = view.transform.position;
            Vector3 forward = view.transform.forward;
            RiderState? nearest = null;
            float best = withinM * withinM;
            foreach (Slot slot in slots)
            {
                if (slot.Owner == null)
                {
                    continue;
                }

                Vector3 to = slot.Owner.Pose.Position - eye;
                float d = to.sqrMagnitude;
                if (Vector3.Dot(to, forward) > 0f && d < best)
                {
                    best = d;
                    nearest = slot.Owner;
                }
            }

            if (nearest == null)
            {
                return false;
            }

            nearest.WaveFrom = Time.time;
            return true;
        }

        /// <summary>The wave's height now: up in a quarter of a second, held, down again.</summary>
        private static float WaveOf(RiderState state)
        {
            if (float.IsNaN(state.WaveFrom))
            {
                return 0f;
            }

            float t = Time.time - state.WaveFrom;
            if (t >= WaveS)
            {
                state.WaveFrom = float.NaN;
                return 0f;
            }

            return Mathf.Clamp01(Mathf.Min(t, WaveS - t) / 0.25f);
        }

        /// <summary>A blue diamond turning 2.2 m above the pace partner while the pacer is drawn.</summary>
        private void PlacePacerMarker(int drawn)
        {
            RiderState? pacer = null;
            for (int k = 0; k < drawn; k++)
            {
                RiderState state = riderStates[order[k]]!;
                if (state.IsPacer)
                {
                    pacer = state;
                    break;
                }
            }

            if (pacer == null)
            {
                if (pacerMarker != null && pacerMarker.gameObject.activeSelf)
                {
                    pacerMarker.gameObject.SetActive(false);
                }

                return;
            }

            if (pacerMarker == null)
            {
                pacerMarker = MakePacerMarker();
            }

            pacerMarker.gameObject.SetActive(true);
            Vector3 up = Vector3.up;
            pacerMarker.SetPositionAndRotation(pacer.Pose.Position + (up * 2.2f), Quaternion.Euler(0f, Time.time * 90f, 0f) * Quaternion.Euler(45f, 0f, 45f));
        }

        private Transform MakePacerMarker()
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            marker.name = "PacerMarker";
            Destroy(marker.GetComponent<Collider>());
            marker.transform.SetParent(transform, false);
            marker.transform.localScale = new Vector3(0.22f, 0.22f, 0.22f);
            if (playerJersey != null)
            {
                var blue = new Material(playerJersey) { name = "Pacer marker" };
                blue.SetColor("_BaseColor", new Color(0.23f, 0.51f, 0.96f));
                marker.GetComponent<MeshRenderer>().sharedMaterial = blue;
            }

            return marker.transform;
        }

        private RiderState StateOf(RideNpc npc, int index)
        {
            RiderState? state = riderStates[index];
            if (state != null && ReferenceEquals(state.Id, npc.Id))
            {
                return state;
            }

            if (!states.TryGetValue(npc.Id, out state))
            {
                state = new RiderState(npc);
                states.Add(npc.Id, state);
            }

            riderStates[index] = state;
            return state;
        }

        private void EnsureCapacity(int count)
        {
            if (keys.Length < count)
            {
                Array.Resize(ref keys, count);
                Array.Resize(ref order, count);
                Array.Resize(ref riderStates, count);
            }
        }

        /// <summary>Gives a free avatar to the rider and dresses it in the rider's look.</summary>
        private Slot Take(RiderState state)
        {
            Slot slot = slots.Find(s => s.Owner == null)!;
            slot.Owner = state;
            state.Slot = slot;
            if (slot.Kit != null)
            {
                slot.Kit.Wear(state.Kit);
            }

            Paint(slot.Gear, gear, templateGear, state.Gear);
            if (slot.Helmet != null)
            {
                RiderDresser.WearHelmet(slot.Helmet, state.Helmet, state.HelmetColourway);
            }

            if (slot.Head != null)
            {
                RiderDresser.WearHead(slot.Head, state.HeadLook);
            }

            Avatars.BikeBuilder.Wear(slot.Root, state.Bike);
            Avatars.RiderBody.Apply(slot.Root, state.Body);

            slot.Root.gameObject.SetActive(true);
            return slot;
        }

        private static void Release(RiderState state)
        {
            Slot? slot = state.Slot;
            if (slot == null)
            {
                return;
            }

            slot.Owner = null;
            state.Slot = null;
            slot.Root.gameObject.SetActive(false);
        }

        /// <summary>One material per colour and part, shared by every rider wearing it.</summary>
        private static void Paint(MaterialSlot[] slots, Dictionary<Color, Material> cache, Material? source, Color colour)
        {
            if (source == null || slots.Length == 0)
            {
                return;
            }

            if (!cache.TryGetValue(colour, out Material material))
            {
                material = new Material(source) { name = source.name + " " + ColorUtility.ToHtmlStringRGB(colour) };
                material.SetColor("_BaseColor", colour);
                cache.Add(colour, material);
            }

            for (int i = 0; i < slots.Length; i++)
            {
                Renderer renderer = slots[i].Renderer;
                Material[] materials = renderer.sharedMaterials;
                materials[slots[i].Index] = material;
                renderer.sharedMaterials = materials;
            }
        }

        private Slot Spawn()
        {
            GameObject clone = Instantiate(template!, transform);
            clone.name = "NPC " + slots.Count;
            Transform? body = clone.transform.Find("Body");
            templateGear ??= MaterialOf(clone.transform.Find("Bike"), "Bottle");
            var gearRenderers = new List<MaterialSlot>();
            foreach (Renderer renderer in clone.GetComponentsInChildren<Renderer>(true))
            {
                if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))
                {
                    continue;
                }

                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    Material shared = materials[i];
                    if (shared == null)
                    {
                        continue;
                    }

                    if (shared == templateGear)
                    {
                        gearRenderers.Add(new MaterialSlot(renderer, i));
                    }
                }
            }

            clone.SetActive(false);
            return new Slot(clone.transform, clone.GetComponent<DemoRiderAvatar>(), clone.GetComponent<Avatars.RiderKit>(), gearRenderers.ToArray(), body != null ? body.Find("Helmet") : null, body != null ? body.Find("Head") : null);
        }

        private static Material? MaterialOf(Transform? body, string part)
        {
            Transform? target = body != null ? body.Find(part) : null;
            return target != null && target.TryGetComponent(out MeshRenderer renderer) ? renderer.sharedMaterial : null;
        }
    }
}
