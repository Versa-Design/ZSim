#nullable enable
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using ZSim.Core.Ride;
using ZSim.Core.Routes;
using ZSim.Unity.App;
using U = ZSim.Unity.App.UiRuntime;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// The junction card of a free ride or Watt Lock ride:
    /// 150 m before a fork with more than one way on, a card under the road panel shows one tile per way (arrow, the place it
    /// leads to, the road), ordered left, straight, right, the default highlighted (YOUR ROUTE on a listed route), the metres
    /// counting down. Left / Right move the choice, a click or tap picks a tile; nothing chosen is the default. After a turn a
    /// toast says which road the rider is on and where it leads. Presentation only: the choice goes to RideEngine.ChooseJunction.
    /// </summary>
    public sealed class JunctionPrompt : MonoBehaviour
    {
        private const float CardWidth = 720f;
        private const float TileHeight = 112f;
        private const int MaxWays = 3;

        private DemoRideController ride = null!;
        private RideBanners? banners;
        private Canvas? canvas;
        private RectTransform? card;
        private TMP_Text? distance;
        private Image? bar;
        private TMP_Text? hint;
        private readonly Tile[] tiles = new Tile[MaxWays];
        private readonly List<Way> ways = new List<Way>(MaxWays);
        private RouteJunction? shown;
        private RouteJunction? lastAhead;
        private bool previewing;

        /// <summary>True while the card is on screen (tests and the UI tour).</summary>
        public bool CardShown => card != null && card.gameObject.activeSelf;

        /// <summary>The ways of the card on screen, in tile order (tests).</summary>
        public IReadOnlyList<string> WayIds
        {
            get
            {
                var ids = new List<string>(ways.Count);
                foreach (Way way in ways)
                {
                    ids.Add(way.Id);
                }

                return ids;
            }
        }

        private void Start()
        {
            ride = GetComponent<DemoRideController>();
            banners = GetComponent<RideBanners>();
            if (ride.Engine == null)
            {
                enabled = false;
                return;
            }

            Build();
            ride.RouteChanged += AnnounceRoad;
            ride.Finished += Hide;
        }

        private void OnDestroy()
        {
            if (ride != null)
            {
                ride.RouteChanged -= AnnounceRoad;
                ride.Finished -= Hide;
            }

            if (canvas != null)
            {
                Destroy(canvas.gameObject);
            }
        }

        private void Update()
        {
            RideEngine? engine = ride.Engine;
            if (engine == null || card == null || previewing)
            {
                return;
            }

            RouteJunction? ahead = ride.TurnsAllowed && engine.State != RideState.Finished ? engine.UpcomingJunction : null;
            if (ahead != null)
            {
                lastAhead = ahead;
            }

            if (!ReferenceEquals(ahead, shown))
            {
                shown = ahead;
                Fill(ahead);
            }

            if (!CardShown)
            {
                return;
            }

            float metres = (float)engine.UpcomingJunctionDistanceM;
            distance?.SetText(Riders.ShortDistance(metres));
            if (bar != null)
            {
                bar.rectTransform.sizeDelta = new Vector2((CardWidth - 36f) * Mathf.Clamp01(metres / (float)RouteJunction.PromptDistanceM), bar.rectTransform.sizeDelta.y);
            }

            Keyboard? keyboard = Keyboard.current;
            if (!AppFlow.IsScripted && keyboard != null && !ride.IsPaused)
            {
                if (keyboard.leftArrowKey.wasPressedThisFrame)
                {
                    Step(-1);
                }
                else if (keyboard.rightArrowKey.wasPressedThisFrame)
                {
                    Step(+1);
                }
            }

            // Under the segment timer or a toast when one is up (they share the top-centre column).
            bool below = banners != null && (banners.SegmentShown || banners.ToastShown);
            card.anchoredPosition = new Vector2(0f, below ? -342f : -226f);
            Highlight();
        }

        /// <summary>Picks a way by its id (a tile's click, and the tests): <see cref="RouteJunction.ContinueId"/> or a branch's route.</summary>
        public void Choose(string id)
        {
            ride.Engine?.ChooseJunction(id);
            Highlight();
        }

        /// <summary>Shows the card with sample ways for the UI tour and the layout test (Creu de l'Horta on the Horta Loop).</summary>
        public void Preview(bool otherWayPicked = false)
        {
            previewing = true;
            ways.Clear();
            ways.Add(new Way("w1_link_climb", RouteTurn.Straight, "Alt de la Serra", "Carretera del Coll", false));
            ways.Add(new Way(RouteJunction.ContinueId, RouteTurn.Right, "Cap Blanc", Loc.Text("Horta Loop"), true));
            ShowWays(Loc.T("ride.junction.your_route"));
            distance?.SetText(Riders.ShortDistance(otherWayPicked ? 40.0 : 120.0));
            if (bar != null)
            {
                bar.rectTransform.sizeDelta = new Vector2((CardWidth - 36f) * (otherWayPicked ? 0.27f : 0.8f), bar.rectTransform.sizeDelta.y);
            }

            Paint(otherWayPicked ? 0 : 1);
        }

        /// <summary>Ends a preview: the card follows the ride again.</summary>
        public void EndPreview()
        {
            previewing = false;
            shown = null;
            Hide();
        }

        // ---- the card ---------------------------------------------------------------------------------------------------

        private void Fill(RouteJunction? junction)
        {
            ways.Clear();
            RouteTrack? track = ride.Track;
            if (junction == null || track == null)
            {
                Hide();
                return;
            }

            // Staying on the road is a way on unless the junction is at the very end of a road that does not go round.
            bool roadEnds = !track.IsClosedLoop && junction.S >= track.LastS - 0.5;
            if (!roadEnds)
            {
                ways.Add(new Way(RouteJunction.ContinueId, junction.ContinueTurn, Loc.Text(junction.ContinueLabel ?? track.Name), Loc.Text(track.Name), junction.Default == RouteJunction.ContinueId));
            }

            foreach (RouteBranch branch in junction.Branches)
            {
                RouteTrack? target = ride.TrackFor(branch.Route);
                string road = target != null && target.Id == branch.Route ? Loc.Text(target.Name) : string.Empty;
                ways.Add(new Way(branch.Route, branch.Turn, Loc.Text(branch.Label ?? road), road, junction.Default == branch.Route));
            }

            if (ways.Count < 2 || ways.Count > MaxWays)
            {
                // One way on is the road carrying on: no card.
                ways.Clear();
                Hide();
                return;
            }

            ways.Sort((a, b) => Order(a.Turn).CompareTo(Order(b.Turn)));
            bool listed = AppRoutes.Catalog.TryGetDescriptor(track.Id, out _);
            ShowWays(junction.Default == RouteJunction.ContinueId && listed ? Loc.T("ride.junction.your_route") : Loc.T("ride.junction.default"));
            Highlight();
        }

        private void ShowWays(string defaultTag)
        {
            if (card == null)
            {
                return;
            }

            float gap = 12f;
            float width = (CardWidth - 36f - gap * (ways.Count - 1)) / ways.Count;
            for (int i = 0; i < MaxWays; i++)
            {
                Tile tile = tiles[i];
                bool used = i < ways.Count;
                tile.Root.gameObject.SetActive(used);
                if (!used)
                {
                    continue;
                }

                Way way = ways[i];
                tile.Root.anchoredPosition = new Vector2(18f + i * (width + gap), -66f);
                tile.Root.sizeDelta = new Vector2(width, TileHeight);
                tile.Arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, way.Turn == RouteTurn.Left ? 90f : way.Turn == RouteTurn.Right ? -90f : 0f);
                tile.Place.SetText(way.Place);
                tile.Place.rectTransform.sizeDelta = new Vector2(width - 100f, 40f);
                tile.Road.SetText(way.Road);
                tile.Road.rectTransform.sizeDelta = new Vector2(width - 100f, 30f);
                tile.Tag.transform.parent.gameObject.SetActive(way.IsDefault);
                tile.Tag.SetText(defaultTag);
                string id = way.Id;
                tile.Button.onClick.RemoveAllListeners();
                tile.Button.onClick.AddListener(() => Choose(id));
            }

            card.gameObject.SetActive(true);
        }

        private void Highlight()
        {
            RideEngine? engine = ride.Engine;
            if (engine == null || shown == null || previewing)
            {
                return;
            }

            string choice = engine.PendingJunctionChoice ?? shown.Default;
            int selected = ways.FindIndex(w => w.Id == choice);
            Paint(selected < 0 ? ways.FindIndex(w => w.IsDefault) : selected);
        }

        private void Paint(int selected)
        {
            for (int i = 0; i < ways.Count; i++)
            {
                Tile tile = tiles[i];
                bool on = i == selected;
                tile.Background.color = on ? new Color(U.ZycleRed.r, U.ZycleRed.g, U.ZycleRed.b, 0.32f) : new Color(1f, 1f, 1f, 0.07f);
                tile.Disc.color = on ? U.ZycleRed : new Color(1f, 1f, 1f, 0.14f);
                tile.Frame.enabled = on;
            }
        }

        private void Step(int direction)
        {
            RideEngine? engine = ride.Engine;
            if (engine == null || shown == null || ways.Count == 0)
            {
                return;
            }

            string choice = engine.PendingJunctionChoice ?? shown.Default;
            int index = Mathf.Max(0, ways.FindIndex(w => w.Id == choice));
            index = Mathf.Clamp(index + direction, 0, ways.Count - 1);
            Choose(ways[index].Id);
        }

        private void Hide()
        {
            if (card != null && card.gameObject.activeSelf)
            {
                card.gameObject.SetActive(false);
            }
        }

        /// <summary>The real road a turn-in hands over to, while the rider is on that turn-in.</summary>
        private string? handOverTo;

        /// <summary>After a turn: which road the rider is on now, where it leads, and whether it left the listed route.</summary>
        private void AnnounceRoad()
        {
            RouteTrack? track = ride.Track;
            if (banners == null || track == null)
            {
                return;
            }

            // A branch taken at a world fork runs first on its turn-in (the rounded turn) and then hands over
            // to the real road where the two are one line. The banner speaks at the turn-in, for the real road; the
            // hand-over says nothing.
            if (handOverTo != null && track.Id == handOverTo)
            {
                handOverTo = null;
                return;
            }

            handOverTo = null;
            string place = string.Empty;
            string targetId = track.Id;
            if (lastAhead != null)
            {
                foreach (RouteBranch branch in lastAhead.Branches)
                {
                    bool turnIn = branch.TurnIn != null && ReferenceEquals(branch.TurnIn, track);
                    if (branch.Route == track.Id || turnIn)
                    {
                        targetId = branch.Route;
                        handOverTo = turnIn ? branch.Route : null;
                        if (branch.Label != null)
                        {
                            place = Loc.Text(branch.Label);
                        }
                    }
                }
            }

            bool backOnRoute = ride.StartTrack != null && targetId == ride.StartTrack.Id;
            string body = place.Length > 0 ? Loc.T("ride.junction.towards", place) : string.Empty;
            string route = backOnRoute ? Loc.T("ride.junction.on_route") : ride.StartTrack != null && AppRoutes.Catalog.TryGetDescriptor(ride.StartTrack.Id, out _) ? Loc.T("ride.junction.off_route") : string.Empty;
            if (route.Length > 0)
            {
                body = body.Length > 0 ? body + "  ·  " + route : route;
            }

            banners.Notify(Loc.T("ride.junction.now_on", Loc.Text(track.Name)), body);
            lastAhead = null;
        }

        private static int Order(RouteTurn turn)
        {
            return turn == RouteTurn.Left ? 0 : turn == RouteTurn.Right ? 2 : 1;
        }

        // ---- building -----------------------------------------------------------------------------------------------

        private void Build()
        {
            canvas = U.Canvas("JunctionPrompt", 0);
            card = U.Panel(canvas.transform, "JunctionCard", U.TopCentre, new Vector2(0f, -236f), new Vector2(CardWidth, 252f));
            U.Text(card, "Title", Loc.T("ride.junction.title"), UiType.Secondary, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(20f, -12f), new Vector2(460f, 44f));
            distance = U.Text(card, "Distance", string.Empty, UiType.Secondary, Color.white, FontStyles.Bold, TextAlignmentOptions.Right, U.TopRight, new Vector2(-20f, -12f), new Vector2(200f, 44f));
            for (int i = 0; i < MaxWays; i++)
            {
                tiles[i] = MakeTile(card, i);
            }

            U.Bar(card, "BarTrack", new Color(1f, 1f, 1f, 0.14f), U.TopLeft, new Vector2(18f, -192f), new Vector2(CardWidth - 36f, 6f));
            bar = U.Bar(card, "Bar", Color.white, U.TopLeft, new Vector2(18f, -192f), new Vector2(CardWidth - 36f, 6f));
            bool touch = Application.isMobilePlatform || Keyboard.current == null;
            hint = U.Text(card, "Hint", touch ? Loc.T("ride.junction.hint_touch") : Loc.T("ride.junction.hint_keys"), UiType.Notes, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Center, U.TopCentre, new Vector2(0f, -206f), new Vector2(CardWidth - 40f, 32f));
            DemoHud.ShrinkToFit(hint, UiType.Floor);
            card.gameObject.SetActive(false);
        }

        private static Tile MakeTile(RectTransform parent, int index)
        {
            RectTransform root = U.Empty(parent, "Way" + index, U.TopLeft, new Vector2(18f, -66f), new Vector2(190f, TileHeight));
            Image background = root.gameObject.AddComponent<Image>();
            background.sprite = U.Solid;
            background.type = Image.Type.Sliced;
            background.color = new Color(1f, 1f, 1f, 0.07f);
            background.raycastTarget = true;
            Button button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            ColorBlock colours = button.colors;
            colours.highlightedColor = new Color(1.2f, 1.2f, 1.2f);
            colours.pressedColor = new Color(0.85f, 0.85f, 0.85f);
            button.colors = colours;

            RectTransform frameRect = U.Empty(root, "Frame", U.Middle, Vector2.zero, Vector2.zero);
            frameRect.anchorMin = Vector2.zero;
            frameRect.anchorMax = Vector2.one;
            frameRect.sizeDelta = Vector2.zero;
            Image frame = frameRect.gameObject.AddComponent<Image>();
            frame.sprite = U.Outline;
            frame.type = Image.Type.Sliced;
            frame.color = U.ZycleRed;
            frame.raycastTarget = false;
            frame.enabled = false;

            RectTransform discRect = U.Empty(root, "Disc", new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(64f, 64f));
            discRect.pivot = new Vector2(0f, 0.5f);
            Image disc = discRect.gameObject.AddComponent<Image>();
            disc.sprite = U.Solid;
            disc.type = Image.Type.Sliced;
            disc.color = new Color(1f, 1f, 1f, 0.14f);
            disc.raycastTarget = false;
            // The arrow: the chevron line icon turned to the way (up straight on, left, right); the triangle glyph without the icon.
            Graphic arrow;
            if (U.Icon("chev-up") is { } chevron)
            {
                RectTransform arrowRect = U.Empty(discRect, "Arrow", U.Middle, Vector2.zero, new Vector2(40f, 40f));
                Image arrowImage = arrowRect.gameObject.AddComponent<Image>();
                arrowImage.sprite = chevron;
                arrowImage.raycastTarget = false;
                arrow = arrowImage;
            }
            else
            {
                arrow = U.Text(discRect, "Arrow", "▲", 30f, Color.white, FontStyles.Normal, TextAlignmentOptions.Center, U.Middle, Vector2.zero, new Vector2(64f, 64f));
            }

            TMP_Text place = U.Text(root, "Place", string.Empty, UiType.Secondary, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(90f, -32f), new Vector2(100f, 40f));
            DemoHud.ShrinkToFit(place, 16f);
            TMP_Text road = U.Text(root, "Road", string.Empty, UiType.Notes, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(90f, -74f), new Vector2(100f, 30f));
            DemoHud.ShrinkToFit(road, UiType.Floor);
            TMP_Text tag = U.Chip(root, "Tag", string.Empty, Color.white, new Color(0.04f, 0.04f, 0.05f), UiType.Caption, U.TopRight, new Vector2(-6f, -4f), new Vector2(130f, 24f));
            tag.transform.parent.gameObject.SetActive(false);
            return new Tile(root, background, frame, disc, arrow, place, road, tag, button);
        }

        private readonly struct Way
        {
            public Way(string id, RouteTurn turn, string place, string road, bool isDefault)
            {
                Id = id;
                Turn = turn == RouteTurn.None ? RouteTurn.Straight : turn;
                Place = place;
                Road = road;
                IsDefault = isDefault;
            }

            public string Id { get; }

            public RouteTurn Turn { get; }

            public string Place { get; }

            public string Road { get; }

            public bool IsDefault { get; }
        }

        private readonly struct Tile
        {
            public Tile(RectTransform root, Image background, Image frame, Image disc, Graphic arrow, TMP_Text place, TMP_Text road, TMP_Text tag, Button button)
            {
                Root = root;
                Background = background;
                Frame = frame;
                Disc = disc;
                Arrow = arrow;
                Place = place;
                Road = road;
                Tag = tag;
                Button = button;
            }

            public RectTransform Root { get; }

            public Image Background { get; }

            public Image Frame { get; }

            public Image Disc { get; }

            public Graphic Arrow { get; }

            public TMP_Text Place { get; }

            public TMP_Text Road { get; }

            public TMP_Text Tag { get; }

            public Button Button { get; }
        }
    }
}
