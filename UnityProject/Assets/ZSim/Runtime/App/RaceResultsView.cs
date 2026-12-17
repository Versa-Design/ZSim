#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ZSim.Core.RideSummary;
using U = ZSim.Unity.App.UiRuntime;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The results board at a race's finish: the podium, the jersey winners and the
    /// board around the rider's place (the first ten, then the rider and its neighbours, and the last rider), from the race
    /// in summary.json. DONE / LISTO goes on to the ride summary.
    /// </summary>
    public sealed class RaceResultsView : MonoBehaviour
    {
        private const float Width = 1180f;
        private const float RowHeight = 44f;
        private static readonly Color SprintGreen = new Color32(0x22, 0xC5, 0x5E, 0xFF);
        private static readonly Color KomRed = new Color32(0xE1, 0x1D, 0x2E, 0xFF);
        private static readonly Color ChipGrey = new Color(1f, 1f, 1f, 0.16f);

        private RideSummaryDto summary = null!;
        private Action onDone = () => { };

        /// <summary>The board on screen, if any (tests and the UI tour).</summary>
        public static RaceResultsView? Current { get; private set; }

        /// <summary>Shows the board of a race summary; <paramref name="onDone"/> runs after DONE.</summary>
        public static RaceResultsView Show(RideSummaryDto summary, Action onDone)
        {
            if (Current != null)
            {
                Current.Close();
            }

            Canvas canvas = U.Canvas("RaceResults", 40);
            RaceResultsView view = canvas.gameObject.AddComponent<RaceResultsView>();
            view.summary = summary;
            view.onDone = onDone;
            view.Build(canvas.transform);
            Current = view;
            return view;
        }

        /// <summary>Closes the board without going on (tests).</summary>
        public void Close()
        {
            if (Current == this)
            {
                Current = null;
            }

            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            // A scene change destroys the board without Close: never keep a destroyed one as the current board.
            if (Current == this)
            {
                Current = null;
            }
        }

        private void Done()
        {
            Close();
            onDone();
        }

        private void Build(Transform root)
        {
            RaceSummaryDto race = summary.Race!;
            RectTransform backdrop = U.Fill(root, "RaceResultsPanel", 0f, 0f, 0f, 0f);
            Image dim = backdrop.gameObject.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.55f);
            RectTransform card = U.Empty(backdrop, "ResultsCard", U.TopCentre, new Vector2(0f, -56f), new Vector2(Width, 0f));
            card.anchorMin = new Vector2(0.5f, 0f);
            card.anchorMax = new Vector2(0.5f, 1f);
            card.offsetMin = new Vector2(-Width / 2f, 48f);
            card.offsetMax = new Vector2(Width / 2f, -56f);
            Image cardImage = card.gameObject.AddComponent<Image>();
            cardImage.sprite = U.Solid;
            cardImage.type = Image.Type.Sliced;
            cardImage.color = new Color(0.07f, 0.07f, 0.09f, 0.97f);

            string route = summary.RouteName != null ? Loc.Text(summary.RouteName) : string.Empty;
            U.Bar(card, "Tab", U.ZycleRed, U.TopLeft, new Vector2(36f, 0f), new Vector2(56f, 4f));
            TMP_Text title = U.Text(card, "Title", Loc.T("race.results.title", route).ToUpper(Loc.Culture), 40f, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(36f, -20f), new Vector2(Width - 72f, 48f));
            title.overflowMode = TextOverflowModes.Ellipsis;
            string sub = Loc.T("race.results.sub", race.Category, Riders.Distance(summary.DistanceM), race.Riders, Loc.Ordinal(race.Position));
            TMP_Text subText = U.Text(card, "Sub", sub, UiType.Body, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(38f, -70f), new Vector2(Width - 76f, 32f));
            DemoShrink(subText, UiType.Floor);

            // The podium and the jerseys.
            float boxWidth = 250f;
            for (int i = 0; i < 3 && i < race.Standings.Count; i++)
            {
                RaceStandingDto row = race.Standings[i];
                RectTransform box = U.Panel(card, "Podium" + (i + 1), U.TopLeft, new Vector2(36f + i * (boxWidth + 12f), -110f), new Vector2(boxWidth, 116f));
                U.Text(box, "Place", (i + 1).ToString(CultureInfo.InvariantCulture), 38f, i == 0 ? new Color32(0xF5, 0xC5, 0x42, 0xFF) : Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(16f, -8f), new Vector2(60f, 44f));
                TMP_Text name = U.Text(box, "Name", NameOf(row), UiType.Body, Color.white, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(16f, -52f), new Vector2(boxWidth - 86f, 30f));
                DemoShrink(name, UiType.Floor);
                Chip(box, row, new Vector2(boxWidth - 64f, -53f));
                U.Text(box, "Time", i == 0 ? Clock(row.TimeS) : Gap(row), UiType.Label, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(16f, -84f), new Vector2(boxWidth - 32f, 26f));
            }

            RectTransform jerseys = U.Panel(card, "Jerseys", U.TopLeft, new Vector2(36f + 3 * (boxWidth + 12f), -110f), new Vector2(Width - 72f - 3 * (boxWidth + 12f), 116f));
            JerseyLine(jerseys, "Sprint", Loc.T("race.card.sprint"), SprintGreen, race.SprintJersey, -20f);
            JerseyLine(jerseys, "Kom", Loc.T("race.card.kom"), KomRed, race.KomJersey, -66f);

            // The board under the podium.
            float y = -244f;
            BoardRow(card, "Header", y, "#", null, Loc.T("race.results.rider"), Loc.T("race.results.time"), Loc.T("race.results.gap"), header: true);
            y -= 34f;
            foreach (RaceStandingDto? row in BoardRows(race))
            {
                if (row == null)
                {
                    U.Text(card, "Ellipsis", "· · ·", UiType.Label, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(50f, y - 2f), new Vector2(80f, 26f));
                    y -= 28f;
                    continue;
                }

                string time = row.Finished ? Clock(row.TimeS) : "—";
                string gap = row.Finished ? Gap(row) : Riders.Distance(row.DistanceM);
                BoardRow(card, "Row" + row.Position, y, row.Position.ToString(CultureInfo.InvariantCulture), row, NameOf(row), time, gap, header: false);
                y -= RowHeight;
            }

            Button done = U.Cta(card, "Done", Loc.T("race.results.done"), U.BottomRight, new Vector2(-36f, 24f), new Vector2(240f, 56f), 22f);
            done.onClick.AddListener(Done);
        }

        /// <summary>
        /// The rows under the podium: places 4 to 10; when the rider is further back, a gap and the rider with one place
        /// either side; and the last rider when not shown yet. Null marks a gap.
        /// </summary>
        public static List<RaceStandingDto?> BoardRows(RaceSummaryDto race)
        {
            var rows = new List<RaceStandingDto?>();
            List<RaceStandingDto> all = race.Standings;
            int me = all.FindIndex(r => r.IsPlayer);
            int top = Math.Min(all.Count, me >= 0 && me < 11 ? 11 : 9);
            for (int i = 3; i < top; i++)
            {
                rows.Add(all[i]);
            }

            int shownTo = top - 1;
            if (me >= top)
            {
                int from = Math.Max(top, me - 1);
                if (from > top)
                {
                    rows.Add(null);
                }

                for (int i = from; i <= Math.Min(all.Count - 1, me + 1); i++)
                {
                    rows.Add(all[i]);
                }

                shownTo = Math.Min(all.Count - 1, me + 1);
            }

            if (all.Count - 1 > shownTo)
            {
                if (all.Count - 1 > shownTo + 1)
                {
                    rows.Add(null);
                }

                rows.Add(all[all.Count - 1]);
            }

            return rows;
        }

        private void BoardRow(RectTransform card, string name, float y, string place, RaceStandingDto? row, string rider, string time, string gap, bool header)
        {
            RectTransform line = U.Empty(card, name, U.TopLeft, new Vector2(36f, y), new Vector2(Width - 72f, header ? 30f : RowHeight - 4f));
            float size = header ? UiType.Label : UiType.Body;
            Color colour = header ? U.TextFaint : Color.white;
            FontStyles style = header || (row != null && row.IsPlayer) ? FontStyles.Bold : FontStyles.Normal;
            if (row != null && row.IsPlayer)
            {
                U.Bar(line, "Tint", new Color(1f, 1f, 1f, 0.06f), U.TopLeft, Vector2.zero, new Vector2(Width - 72f, RowHeight - 4f));
                U.Bar(line, "Tab", U.ZycleRed, U.TopLeft, Vector2.zero, new Vector2(4f, RowHeight - 4f));
            }

            float textY = header ? -2f : -4f;
            U.Text(line, "Place", place, size, colour, style, TextAlignmentOptions.Left, U.TopLeft, new Vector2(14f, textY), new Vector2(50f, 32f));
            if (row != null)
            {
                Chip(line, row, new Vector2(66f, -6f));
            }

            TMP_Text riderText = U.Text(line, "Rider", rider, size, colour, style, TextAlignmentOptions.Left, U.TopLeft, new Vector2(126f, textY), new Vector2(552f, 32f));
            DemoShrink(riderText, UiType.Floor);
            U.Text(line, "Time", time, size, header ? colour : U.TextDim, style, TextAlignmentOptions.Right, U.TopRight, new Vector2(-200f, textY), new Vector2(180f, 32f));
            U.Text(line, "Gap", gap, size, header ? colour : U.TextDim, style, TextAlignmentOptions.Right, U.TopRight, new Vector2(-16f, textY), new Vector2(170f, 32f));
        }

        private static void Chip(Transform parent, RaceStandingDto row, Vector2 at)
        {
            U.Chip(parent, "Country", row.IsPlayer ? string.Empty : row.Country, row.IsPlayer ? Color.white : ChipGrey, U.TextDim, UiType.Caption, U.TopLeft, at, new Vector2(48f, 28f));
        }

        private static void JerseyLine(RectTransform box, string id, string label, Color colour, RaceJerseyDto? jersey, float y)
        {
            TMP_Text chip = U.Chip(box, id + "Chip", label, colour, Color.white, UiType.Caption, U.TopLeft, new Vector2(16f, y), new Vector2(110f, 30f));
            DemoShrink(chip, UiType.Floor);
            string who = jersey == null ? "—" : (jersey.IsPlayer ? Loc.T("ride.nearby.you") : jersey.Name) + " · " + Loc.T("race.results.points", jersey.Points);
            TMP_Text text = U.Text(box, id + "Holder", who, UiType.Label, Color.white, jersey != null && jersey.IsPlayer ? FontStyles.Bold : FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(138f, y + 1f), new Vector2(box.sizeDelta.x - 154f, 28f));
            DemoShrink(text, UiType.Floor);
        }

        private static string NameOf(RaceStandingDto row)
        {
            return row.IsPlayer ? Loc.T("ride.nearby.you") : row.Name;
        }

        /// <summary>A race time with tenths: "11:52.4" (or "1:02:03.4").</summary>
        public static string Clock(double? seconds)
        {
            if (!(seconds is double s) || double.IsNaN(s))
            {
                return "—";
            }

            int tenths = (int)Math.Round(s * 10.0);
            int whole = tenths / 10;
            string head = whole >= 3600
                ? (whole / 3600) + ":" + ((whole / 60) % 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (whole % 60).ToString("00", CultureInfo.InvariantCulture)
                : (whole / 60) + ":" + (whole % 60).ToString("00", CultureInfo.InvariantCulture);
            return head + Loc.Culture.NumberFormat.NumberDecimalSeparator + (tenths % 10).ToString(CultureInfo.InvariantCulture);
        }

        private static string Gap(RaceStandingDto row)
        {
            if (!(row.GapS is double gap) || gap < 0.05)
            {
                return row.Position == 1 ? string.Empty : "+0" + Loc.Culture.NumberFormat.NumberDecimalSeparator + "0 s";
            }

            return gap < 60.0 ? "+" + gap.ToString("0.0", Loc.Culture) + " s" : "+" + Clock(gap);
        }

        private static void DemoShrink(TMP_Text text, float min)
        {
            ZSim.Unity.Demo.DemoHud.ShrinkToFit(text, min);
        }

        /// <summary>A sample race for the UI tour and the layout test: 41 riders, the rider 14th.</summary>
        public static RideSummaryDto Sample()
        {
            RideSummaryDto dto = RideSummaryView.Sample();
            dto.Mode = "race";
            dto.RouteName = "Vila Criterium";
            dto.DistanceM = 7672.0;
            var race = new RaceSummaryDto { Category = "B", Riders = 41, Position = 14 };
            string[] names = { "Pieter D.", "Ana L.", "Luc M.", "Paola G.", "Felix W.", "Javi T.", "Daan V.", "Rui S.", "Tom H.", "Megan S.", "Diego A.", "Chloe L.", "Lukas L." };
            string[] countries = { "BE", "ES", "FR", "IT", "DE", "ES", "NL", "PT", "GB", "GB", "ES", "FR", "DE" };
            for (int i = 1; i <= 41; i++)
            {
                bool player = i == 14;
                bool finished = i <= 36;
                race.Standings.Add(new RaceStandingDto
                {
                    Position = i,
                    Name = player ? string.Empty : i <= names.Length ? names[i - 1] : "Rider " + i,
                    Country = player ? string.Empty : i <= countries.Length ? countries[i - 1] : "ES",
                    IsPlayer = player,
                    Finished = finished,
                    TimeS = finished ? 712.4 + (i * 0.9) : (double?)null,
                    GapS = finished ? (i - 1) * 0.9 : (double?)null,
                    DistanceM = finished ? 7672.0 : 7400.0 - (i * 20.0),
                    SprintPoints = i == 1 ? 14 : 0,
                    KomPoints = player ? 8 : 0,
                });
            }

            race.SprintJersey = new RaceJerseyDto { Name = "Pieter D.", Country = "BE", Points = 14 };
            race.KomJersey = new RaceJerseyDto { IsPlayer = true, Points = 8 };
            dto.Race = race;
            return dto;
        }
    }
}
