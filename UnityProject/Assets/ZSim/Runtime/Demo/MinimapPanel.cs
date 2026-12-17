#nullable enable
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ZSim.Core.Npc;
using ZSim.Core.Profiles;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Core.Routes.Worlds;
using ZSim.Unity.App;
using U = ZSim.Unity.App.UiRuntime;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// The minimap, in the left column under the Power card (under the route
    /// profile in Data-rich, since the right column is full). Heading-up:
    /// a 260 x 200 panel with the rider fixed low in the middle, 500 m of road ahead and
    /// 100 m behind, the map turned with the road (<see cref="MinimapProjection.Ahead"/>, smoothed) and a north arrow
    /// that turns with it. The route is white 42 %, the ridden part red, the active segment
    /// white; on a network the other roads are dimmer, with a diamond at each fork. The rider is a red disc with a white
    /// arrow and a view cone, other riders white dots, a pace partner blue. Shown in Standard and Data-rich when the
    /// map setting is on (Settings, <see cref="HudPresets.MapShown"/>); hidden in Minimal and split screen.
    /// The lines are meshes built once per route and size (again when the rider turns onto another road); the map moves
    /// and turns them under a clip mask, the markers move each frame, and the ridden line is redrawn when the rider has moved
    /// a pixel or two. Nothing is allocated per frame.
    /// </summary>
    public sealed class MinimapPanel : MonoBehaviour
    {
        public const float Width = 260f;
        public const float FullHeight = 200f;
        public const float MinHeight = 160f;
        public const float Left = 24f;
        public const float Gap = 12f;

        /// <summary>Kept free above the bottom edge for the Zycle mark and the demo line, px.</summary>
        public const float BottomReserve = 110f;

        private const float Inset = 4f;
        private const float Margin = 22f;
        private const float RouteWidth = 4f;
        private const float RiddenWidth = 4.5f;
        private const float SegmentWidth = 7f;
        private const float RoadWidth = 3f;
        private const float ThinPx = 0.6f;
        private const float RedrawPx = 1.5f;
        private const float ScaleMaxPx = 80f;

        /// <summary>How quickly the map turns to the road's heading: the time constant, s.</summary>
        private const float HeadingSmoothS = 0.35f;

        private static readonly Color RouteColour = new Color(1f, 1f, 1f, 0.42f);
        private static readonly Color RoadColour = new Color(1f, 1f, 1f, 0.16f);
        private static readonly Color RiddenColour = new Color32(0xE0, 0x1B, 0x3C, 0xFF);
        private static readonly Color SegmentColour = new Color(1f, 1f, 1f, 0.9f);
        private static readonly Color DotColour = new Color(1f, 1f, 1f, 0.9f);
        private static readonly Color TrafficColour = new Color(1f, 1f, 1f, 0.55f);
        private static readonly Color PacerColour = new Color32(0x3B, 0x82, 0xF6, 0xFF);
        private static readonly Color Ink = new Color32(0x0B, 0x0B, 0x0D, 0xFF);
        private static readonly Color ConeColour = ZSim.Unity.App.UiRuntime.Red(0.28f);
        private static readonly Color LabelColour = new Color(1f, 1f, 1f, 0.78f);
        private static readonly Color LandColour = new Color(0.09f, 0.094f, 0.114f, 0.62f);

        private readonly List<Vector2> points = new List<Vector2>(1024);
        private readonly List<double> pointS = new List<double>(1024);
        private readonly List<Vector2> scratch = new List<Vector2>(1024);
        private readonly List<int> keep = new List<int>(1024);
        private readonly List<double> xs = new List<double>(4096);
        private readonly List<double> zs = new List<double>(4096);
        private readonly List<RectTransform> dots = new List<RectTransform>();

        private DemoRideController ride = null!;
        private DemoHud? hud;
        private Canvas? canvas;
        private RectTransform? panel;
        private RectTransform? viewport;
        private RectTransform? content;
        private RectTransform? markers;
        private MinimapLines? roads;
        private MinimapLines? route;
        private MinimapLines? segment;
        private MinimapLines? ridden;
        private MinimapLines? junctions;
        private RectTransform? rider;
        private RectTransform? scaleBar;
        private RectTransform? north;
        private RectTransform? northLabel;
        private double viewHeading;
        private bool headingSet;
        private TMP_Text? scaleLabel;
        private RectTransform? powerCard;
        private GameObject? routeProfile;
        private WorldNetwork? network;
        private MinimapProjection? projection;
        private RouteTrack? shownTrack;
        private RouteSegment? shownSegment;
        private Vector2 shownSize;
        private int riddenPassed = -1;
        private Vector2 riddenTip = new Vector2(float.NaN, float.NaN);
        private UnitSystem units = UnitSystem.Metric;

        /// <summary>True while the map is on screen.</summary>
        public bool Shown => panel != null && panel.gameObject.activeSelf;

        /// <summary>How the map frames the ride (null before the first draw).</summary>
        public MinimapFraming? Framing => projection?.Framing;

        /// <summary>The panel's rectangle in canvas units, top-left anchored: x, top, width, height.</summary>
        public Rect PanelRect => panel != null ? new Rect(panel.anchoredPosition.x, -panel.anchoredPosition.y, panel.sizeDelta.x, panel.sizeDelta.y) : default;

        /// <summary>The rider's marker in the map's viewport, px from its bottom-left corner.</summary>
        public Vector2 RiderMarker => rider != null ? rider.anchoredPosition : Vector2.zero;

        /// <summary>The size of the map's viewport, px.</summary>
        public Vector2 ViewportSize => shownSize;

        /// <summary>Where the rider is held in the viewport, px from its bottom-left corner.</summary>
        public Vector2 RiderAnchor => projection != null ? new Vector2((float)projection.AnchorX, (float)projection.AnchorY) : Vector2.zero;

        /// <summary>The map's turn, degrees counter-clockwise (the heading it shows up).</summary>
        public float MapRotationDeg => projection != null ? (float)(projection.Rotation * Mathf.Rad2Deg) : 0f;

        /// <summary>Vertices of the network's roads (0 off a network).</summary>
        public int RoadVertices => roads != null ? roads.VertexCount : 0;

        /// <summary>Rider dots on the map now.</summary>
        public int DotsShown { get; private set; }

        /// <summary>Where the rider's marker belongs now: the ride's position projected into the viewport.</summary>
        public Vector2 ExpectedRiderMarker()
        {
            RouteTrack? track = ride != null ? ride.Track : null;
            if (projection == null || track == null)
            {
                return Vector2.zero;
            }

            track.LaneToWorld(ride.DistanceM, 0.0, out double x, out _, out double z);
            projection.ToPanel(x, z, out double px, out double py);
            return new Vector2((float)px, (float)py);
        }

        private void Start()
        {
            ride = GetComponent<DemoRideController>();
            hud = FindFirstObjectByType<DemoHud>();
            units = Riders.Units;
            GameObject? card = GameObject.Find("PowerCard");
            powerCard = card != null ? card.transform as RectTransform : null;
            Transform? profile = powerCard != null && powerCard.parent != null ? powerCard.parent.Find("RouteProfile") : null;
            routeProfile = profile != null ? profile.gameObject : null;
            if (ride.StartTrack != null && HeroWorlds.TryGetWorldOf(ride.StartTrack, out HeroWorld? world))
            {
                network = world.Network;
            }

            Build();
            ride.Finished += Hide;
            ride.RouteChanged += OnRouteChanged;
        }

        private void OnDestroy()
        {
            if (ride != null)
            {
                ride.Finished -= Hide;
                ride.RouteChanged -= OnRouteChanged;
            }

            if (canvas != null)
            {
                Destroy(canvas.gameObject);
            }
        }

        private void Hide()
        {
            canvas?.gameObject.SetActive(false);
            enabled = false;
        }

        private void OnRouteChanged()
        {
            shownTrack = null;
        }

        private void LateUpdate()
        {
            Refresh();
        }

        /// <summary>Places, draws and moves everything at once (tests and the UI tour).</summary>
        public void RefreshNow()
        {
            if (panel != null)
            {
                Refresh();
            }
        }

        private void Refresh()
        {
            if (panel == null || ride == null)
            {
                return;
            }

            HudPreset preset = hud != null ? hud.Preset : HudPresets.Current;
            RouteTrack? track = ride.Track;
            bool wanted = track != null && !ride.IsSplit && preset != HudPreset.Minimal && HudPresets.MapShown;
            if (panel.gameObject.activeSelf != wanted)
            {
                panel.gameObject.SetActive(wanted);
            }

            if (!wanted)
            {
                return;
            }

            Place();
            Vector2 size = viewport!.rect.size;
            if (size != shownSize || projection == null)
            {
                shownSize = size;
                projection = MinimapProjection.Ahead(size.x, size.y);
                DrawRoads();
                shownTrack = null;
                ShowScale();
            }

            double s = ride.DistanceM;
            track!.LaneToWorld(s, 0.0, out double x, out _, out double z);
            TurnTo(MinimapProjection.ViewHeading(track, s));

            // On a fork's turn-in (a short track) the line drawn is the road it hands over to.
            RouteTrack line = HandOver(track, s, out double lineS);
            if (!ReferenceEquals(line, shownTrack))
            {
                shownTrack = line;
                DrawRoute(line);
                shownSegment = null;
                riddenPassed = -1;
                DrawSegment(line, null);
            }

            projection.Follow(x, z, viewHeading);
            content!.anchoredPosition = new Vector2((float)projection.OffsetX, (float)projection.OffsetY);
            float turn = (float)(projection.Rotation * Mathf.Rad2Deg);
            content.localEulerAngles = new Vector3(0f, 0f, turn);
            north!.localEulerAngles = new Vector3(0f, 0f, turn);
            northLabel!.localEulerAngles = new Vector3(0f, 0f, -turn);

            RouteSegment? active = ActiveSegment(line, lineS);
            if (!ReferenceEquals(active, shownSegment))
            {
                DrawSegment(line, active);
            }

            DrawRidden(line, lineS, x, z);
            MoveRider(track, s, x, z);
            MoveDots();
        }

        /// <summary>Eases the map's heading towards the road's (the shorter way round); the first one is taken at once.</summary>
        private void TurnTo(double target)
        {
            const double TwoPi = 2.0 * System.Math.PI;
            if (!headingSet)
            {
                viewHeading = target;
                headingSet = true;
                return;
            }

            double delta = System.Math.IEEERemainder(target - viewHeading, TwoPi);
            double k = 1.0 - System.Math.Exp(-Time.deltaTime / HeadingSmoothS);
            viewHeading += delta * k;
            viewHeading -= TwoPi * System.Math.Floor(viewHeading / TwoPi);
        }

        /// <summary>Under the Power card, or under the route profile when it shows, above the reserve at the bottom.</summary>
        private void Place()
        {
            float top = 24f + DemoHud.PowerCardStandard.y;
            if (powerCard != null)
            {
                top = -powerCard.anchoredPosition.y + powerCard.sizeDelta.y;
            }

            if (routeProfile != null && routeProfile.activeInHierarchy)
            {
                var profile = (RectTransform)routeProfile.transform;
                top = Mathf.Max(top, -profile.anchoredPosition.y + profile.sizeDelta.y);
            }

            top += Gap;
            float canvasHeight = canvas != null ? ((RectTransform)canvas.transform).rect.height : 1080f;
            float height = Mathf.Clamp(canvasHeight - BottomReserve - top, MinHeight, FullHeight);
            var position = new Vector2(Left, -top);
            if (panel!.anchoredPosition != position)
            {
                panel.anchoredPosition = position;
            }

            var sizeDelta = new Vector2(Width, height);
            if (panel.sizeDelta != sizeDelta)
            {
                panel.sizeDelta = sizeDelta;
            }
        }

        private static RouteSegment? ActiveSegment(RouteTrack track, double s)
        {
            IReadOnlyList<RouteSegment> segments = track.Segments;
            for (int i = 0; i < segments.Count; i++)
            {
                RouteSegment candidate = segments[i];
                if (candidate.Type != SegmentType.Lap && candidate.Contains(s))
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>The network's other roads and the forks, once per size (none off a network).</summary>
        private void DrawRoads()
        {
            roads!.Clear();
            junctions!.Clear();
            if (network != null)
            {
                foreach (LinkGeometry link in network.Links)
                {
                    xs.Clear();
                    zs.Clear();
                    for (int i = 0; i < link.Count; i++)
                    {
                        xs.Add(link.X[i]);
                        zs.Add(link.Z[i]);
                    }

                    keep.Clear();
                    projection!.Thin(xs, zs, ThinPx, keep);
                    scratch.Clear();
                    foreach (int k in keep)
                    {
                        scratch.Add(Map(xs[k], zs[k]));
                    }

                    roads.AddLine(scratch, scratch.Count, RoadWidth, RoadColour);
                }

                // A fork: a place where three or more link ends meet.
                var ends = new Dictionary<string, int>();
                foreach (WorldLink link in network.Map.Links)
                {
                    ends[link.From] = (ends.TryGetValue(link.From, out int a) ? a : 0) + 1;
                    ends[link.To] = (ends.TryGetValue(link.To, out int b) ? b : 0) + 1;
                }

                foreach (WorldPlace place in network.Map.Places)
                {
                    if (ends.TryGetValue(place.Id, out int count) && count >= 3)
                    {
                        Diamond(Map(place.X, place.Z));
                    }
                }

                if (roads.Overflowed)
                {
                    ZSimRuntime.Log.Warning("Minimap", "the network has more road points than one mesh holds; some roads are left out");
                }

                ZSimRuntime.Log.Info("Minimap", "network roads " + roads.VertexCount + " vertices, " + junctions.VertexCount / 12 + " forks");
            }

            roads.Apply();
        }

        private void Diamond(Vector2 at)
        {
            junctions!.AddDiamond(at, 6.5f, Color.white);
            junctions.AddDiamond(at, 4f, Ink);
        }

        /// <summary>The route (the road being ridden on a network), thinned to the scale, and its junctions off a network.</summary>
        /// <summary>
        /// The track whose line the map draws for a rider at <paramref name="s"/> on <paramref name="track"/>: the road a
        /// turn-in hands over to (its only junction is single-way), with the rider's distance on it, or the track itself.
        /// </summary>
        private RouteTrack HandOver(RouteTrack track, double s, out double lineS)
        {
            lineS = s;
            if (ride == null || track.Junctions.Count != 1)
            {
                return track;
            }

            RouteJunction junction = track.Junctions[0];
            if (!junction.IsSingleWay || junction.Branches.Count != 1)
            {
                return track;
            }

            RouteBranch branch = junction.Branches[0];
            RouteTrack? target = ride.TrackFor(branch.Route);
            if (target == null || ReferenceEquals(target, track))
            {
                return track;
            }

            lineS = System.Math.Max(0.0, branch.ToS + (s - junction.S));
            return target;
        }

        private void DrawRoute(RouteTrack track)
        {
            IReadOnlyList<RouteSample> samples = track.Samples;
            xs.Clear();
            zs.Clear();
            for (int i = 0; i < samples.Count; i++)
            {
                xs.Add(samples[i].X);
                zs.Add(samples[i].Z);
            }

            keep.Clear();
            projection!.Thin(xs, zs, ThinPx, keep);
            points.Clear();
            pointS.Clear();
            foreach (int k in keep)
            {
                points.Add(Map(xs[k], zs[k]));
                pointS.Add(samples[k].S);
            }

            route!.Clear();
            route.AddLine(points, points.Count, RouteWidth, RouteColour);
            route.Apply();

            if (network == null)
            {
                junctions!.Clear();
                foreach (RouteJunction junction in track.Junctions)
                {
                    track.LaneToWorld(junction.S, 0.0, out double jx, out _, out double jz);
                    Diamond(Map(jx, jz));
                }

                junctions.Apply();
            }
            else
            {
                junctions!.Apply();
            }
        }

        /// <summary>The active segment in white; nothing between segments.</summary>
        private void DrawSegment(RouteTrack track, RouteSegment? active)
        {
            shownSegment = active;
            segment!.Clear();
            if (active != null)
            {
                scratch.Clear();
                scratch.Add(MapAt(track, active.StartS));
                for (int i = 0; i < points.Count; i++)
                {
                    if (pointS[i] > active.StartS && pointS[i] < active.EndS)
                    {
                        scratch.Add(points[i]);
                    }
                }

                scratch.Add(MapAt(track, active.EndS));
                segment.AddLine(scratch, scratch.Count, SegmentWidth, SegmentColour);
            }

            segment.Apply();
        }

        /// <summary>The ridden part, redrawn when the rider passes a point of the line or has moved a pixel or two.</summary>
        private void DrawRidden(RouteTrack track, double s, double x, double z)
        {
            int passed = 0;
            while (passed < pointS.Count && pointS[passed] <= s)
            {
                passed++;
            }

            Vector2 tip = Map(x, z);
            if (passed == riddenPassed && (tip - riddenTip).sqrMagnitude < RedrawPx * RedrawPx)
            {
                return;
            }

            riddenPassed = passed;
            riddenTip = tip;
            scratch.Clear();
            for (int i = 0; i < passed; i++)
            {
                scratch.Add(points[i]);
            }

            scratch.Add(tip);
            ridden!.Clear();
            ridden.AddLine(scratch, scratch.Count, RiddenWidth, RiddenColour);
            ridden.Apply();
        }

        private void MoveRider(RouteTrack track, double s, double x, double z)
        {
            projection!.ToPanel(x, z, out double px, out double py);
            rider!.anchoredPosition = new Vector2((float)px, (float)py);
            // The rider's own heading against the map's (which is smoothed and follows the chord of the bend).
            float heading = (float)((track.HeadingAt(s) - projection.Rotation) * Mathf.Rad2Deg);
            rider.localEulerAngles = new Vector3(0f, 0f, -heading);
        }

        private void MoveDots()
        {
            RideEngine? engine = ride.Engine;
            IReadOnlyList<RideNpc> npcs = engine != null ? engine.Npcs : System.Array.Empty<RideNpc>();
            while (dots.Count < npcs.Count)
            {
                dots.Add(BuildDot(markers!, npcs[dots.Count]));
                rider!.SetAsLastSibling();
            }

            int shown = 0;
            for (int i = 0; i < dots.Count; i++)
            {
                RectTransform dot = dots[i];
                bool on = false;
                if (i < npcs.Count)
                {
                    RideNpc npc = npcs[i];
                    RouteTrack? track = ride.TrackFor(npc.RouteId);
                    if (track != null)
                    {
                        track.LaneToWorld(npc.PositionS, npc.LaneM, out double x, out _, out double z);
                        projection!.ToPanel(x, z, out double px, out double py);
                        on = projection.OnPanel(px, py, 6.0);
                        if (on)
                        {
                            dot.anchoredPosition = new Vector2((float)px, (float)py);
                        }
                    }
                }

                if (dot.gameObject.activeSelf != on)
                {
                    dot.gameObject.SetActive(on);
                }

                shown += on ? 1 : 0;
            }

            DotsShown = shown;
        }

        private void ShowScale()
        {
            MinimapScale bar = projection!.ScaleBar(ScaleMaxPx, units == UnitSystem.Imperial);
            scaleBar!.sizeDelta = new Vector2((float)bar.Pixels, 2.2f);
            string text = bar.Imperial || bar.Value >= 1.0
                ? bar.Value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " " + Units.DistanceUnit(units)
                : (bar.Value * 1000.0).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " " + Units.HeightUnit(UnitSystem.Metric);
            scaleLabel!.SetText(text);
            scaleLabel.rectTransform.anchoredPosition = new Vector2(14f + (float)bar.Pixels + 8f, 8f);
        }

        private Vector2 Map(double x, double z)
        {
            projection!.ToMap(x, z, out double mx, out double my);
            return new Vector2((float)mx, (float)my);
        }

        private Vector2 MapAt(RouteTrack track, double s)
        {
            track.LaneToWorld(s, 0.0, out double x, out _, out double z);
            return Map(x, z);
        }

        private void Build()
        {
            canvas = U.Canvas("Minimap", -2);
            panel = U.Panel(canvas.transform, "MinimapPanel", U.TopLeft, new Vector2(Left, -381f), new Vector2(Width, FullHeight));
            viewport = U.Fill(panel, "MapViewport", Inset, Inset, Inset, Inset);
            viewport.gameObject.AddComponent<RectMask2D>();

            // The dark map style of the mockup, so the lines read over a bright scene.
            Image land = U.Fill(viewport, "MapLand", 0f, 0f, 0f, 0f).gameObject.AddComponent<Image>();
            land.color = LandColour;
            land.raycastTarget = false;
            content = U.Empty(viewport, "MapContent", U.BottomLeft, Vector2.zero, Vector2.zero);
            roads = Layer(content, "MapRoads");
            route = Layer(content, "MapRoute");
            segment = Layer(content, "MapSegment");
            ridden = Layer(content, "MapRidden");
            junctions = Layer(content, "MapJunctions");
            markers = U.Empty(viewport, "MapMarkers", U.BottomLeft, Vector2.zero, Vector2.zero);
            rider = BuildRider(markers);

            north = BuildNorth(panel);
            northLabel = U.Text(north, "NorthLabel", Loc.T("ride.map.north"), UiType.Notes, LabelColour, FontStyles.Bold, TextAlignmentOptions.Center, U.Middle, new Vector2(0f, -26f), new Vector2(28f, 28f)).rectTransform;
            scaleBar = U.Bar(panel, "ScaleBar", LabelColour, U.BottomLeft, new Vector2(14f, 14f), new Vector2(60f, 2.2f)).rectTransform;
            scaleLabel = U.Text(panel, "Scale", string.Empty, UiType.Notes, LabelColour, FontStyles.Bold, TextAlignmentOptions.Left, U.BottomLeft, new Vector2(82f, 4f), new Vector2(120f, 28f));
            panel.gameObject.SetActive(false);
        }

        private static MinimapLines Layer(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            MinimapLines lines = go.AddComponent<MinimapLines>();
            lines.raycastTarget = false;
            return lines;
        }

        /// <summary>The north arrow in the top-right corner: a red head and a white tail, turned with the map.</summary>
        private static RectTransform BuildNorth(Transform parent)
        {
            RectTransform root = U.Empty(parent, "North", U.TopRight, new Vector2(-24f, -30f), new Vector2(2f, 2f));
            root.pivot = new Vector2(0.5f, 0.5f);
            MinimapLines shape = root.gameObject.AddComponent<MinimapLines>();
            shape.raycastTarget = false;
            shape.AddDisc(Vector2.zero, 11f, Ink * new Color(1f, 1f, 1f, 0.55f));
            shape.AddTriangle(new Vector2(0f, 9f), new Vector2(4.5f, 0f), new Vector2(-4.5f, 0f), U.ZycleRed);
            shape.AddTriangle(new Vector2(4.5f, 0f), new Vector2(0f, -8f), new Vector2(-4.5f, 0f), LabelColour);
            shape.Apply(false);
            return root;
        }

        /// <summary>The rider: a view cone, a red disc with a white rim and a white arrow, pointing up before turning.</summary>
        private static RectTransform BuildRider(Transform parent)
        {
            RectTransform root = U.Empty(parent, "MapRider", U.BottomLeft, Vector2.zero, new Vector2(2f, 2f));
            root.pivot = new Vector2(0.5f, 0.5f);
            MinimapLines shape = root.gameObject.AddComponent<MinimapLines>();
            shape.raycastTarget = false;
            const int Steps = 8;
            const float ConeLength = 36f;
            const float ConeHalfDeg = 30f;
            for (int i = 0; i < Steps; i++)
            {
                float a0 = Mathf.Deg2Rad * (90f + ConeHalfDeg - (2f * ConeHalfDeg * i / Steps));
                float a1 = Mathf.Deg2Rad * (90f + ConeHalfDeg - (2f * ConeHalfDeg * (i + 1) / Steps));
                shape.AddTriangle(Vector2.zero, new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * ConeLength, new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * ConeLength, ConeColour);
            }

            shape.AddDisc(Vector2.zero, 9.6f, Color.white);
            shape.AddDisc(Vector2.zero, 7.4f, U.ZycleRed);
            shape.AddTriangle(new Vector2(0f, 5.4f), new Vector2(3.8f, -3.7f), new Vector2(-3.8f, -3.7f), Color.white);
            shape.Apply(false);
            return root;
        }

        private static RectTransform BuildDot(Transform parent, RideNpc npc)
        {
            bool pacer = npc.Personality.Role == NpcRole.Pacer;
            Color fill = pacer ? PacerColour : npc.IsTraffic ? TrafficColour : DotColour;
            float radius = pacer ? 6f : npc.IsTraffic ? 3.6f : 4.6f;
            RectTransform root = U.Empty(parent, "MapDot", U.BottomLeft, Vector2.zero, new Vector2(2f, 2f));
            root.pivot = new Vector2(0.5f, 0.5f);
            MinimapLines shape = root.gameObject.AddComponent<MinimapLines>();
            shape.raycastTarget = false;
            shape.AddDisc(Vector2.zero, radius + 1.6f, Ink, 14);
            shape.AddDisc(Vector2.zero, radius, fill, 14);
            shape.Apply(false);
            if (pacer)
            {
                root.SetAsLastSibling();
            }

            root.gameObject.SetActive(false);
            return root;
        }
    }
}
