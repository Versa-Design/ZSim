#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using ZSim.Core.Profiles;
using ZSim.Unity.Demo;
using U = ZSim.Unity.App.UiRuntime;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The Profile panel of Home: which rider is riding (switch,
    /// add, delete), and the active rider's name, FTP, weight, units and power zones (automatic from the FTP, or custom
    /// limits in percent of FTP). Built by code inside a copy of a generated Home panel; every change is saved at once
    /// through <see cref="Riders"/>. Sized for the 20:9 phone canvas (a 544 px tall panel).
    /// </summary>
    public sealed class ProfilePanel : MonoBehaviour
    {
        private static readonly Color Selected = UiRuntime.ZycleRed;
        private static readonly Color Unselected = new Color(1f, 1f, 1f, 0.12f);

        private TMP_Text? riderLabel;
        private Button? addButton;
        private Button? deleteButton;
        private TMP_InputField? nameField;
        private TMP_InputField? ftpField;
        private TMP_InputField? weightField;
        private TMP_Text? weightUnit;
        private Button? metricButton;
        private Button? imperialButton;
        private Button? automaticButton;
        private Button? customButton;
        private TMP_Text? status;
        private readonly List<TMP_Text> zoneWatts = new List<TMP_Text>();
        private readonly List<TMP_InputField> zoneFields = new List<TMP_InputField>();
        private readonly List<TMP_Text> zoneFixed = new List<TMP_Text>();

        /// <summary>Fills the panel (its title, body and BACK come from the generated panel it was copied from).</summary>
        public void Build()
        {
            Transform panel = transform;
            if (panel.Find("Title") is RectTransform title && title.TryGetComponent(out TMP_Text titleText))
            {
                titleText.text = Loc.T("profile.title");
            }

            panel.Find("Body")?.gameObject.SetActive(false);

            // The rider: < name >, NEW, DELETE.
            Button previous = U.Secondary(panel, "RiderPrevious", "<", U.TopLeft, new Vector2(32f, -90f), new Vector2(48f, 48f), UiType.AtLeast(UiType.Label, 20f));
            riderLabel = U.Text(panel, "Rider", string.Empty, UiType.Body, Color.white, FontStyles.Bold, TextAlignmentOptions.Center, U.TopLeft, new Vector2(88f, -98f), new Vector2(256f, 32f));
            DemoHud.ShrinkToFit(riderLabel, UiType.Floor);
            Button next = U.Secondary(panel, "RiderNext", ">", U.TopLeft, new Vector2(352f, -90f), new Vector2(48f, 48f), UiType.AtLeast(UiType.Label, 20f));
            addButton = U.Secondary(panel, "RiderAdd", Loc.T("profile.rider.new"), U.TopLeft, new Vector2(420f, -90f), new Vector2(200f, 48f), UiType.Label);
            deleteButton = U.Secondary(panel, "RiderDelete", Loc.T("profile.rider.delete"), U.TopLeft, new Vector2(636f, -90f), new Vector2(200f, 48f), UiType.Label);
            previous.onClick.AddListener(() => Step(-1));
            next.onClick.AddListener(() => Step(+1));
            addButton.onClick.AddListener(AddRider);
            deleteButton.onClick.AddListener(DeleteRider);

            // Left column: name, FTP and weight, units.
            Caption(panel, "NameLabel", Loc.T("profile.name"), 32f, -156f);
            nameField = U.TextField(panel, "Name", string.Empty, RiderProfile.MaxNameLength, U.TopLeft, new Vector2(32f, -184f), new Vector2(352f, 48f));
            nameField.onEndEdit.AddListener(value => Edit(p => p.Name = value));

            Caption(panel, "FtpLabel", Loc.T("profile.ftp"), 32f, -246f);
            ftpField = U.NumberField(panel, "Ftp", string.Empty, false, 3, U.TopLeft, new Vector2(32f, -274f), new Vector2(160f, 48f), UiType.Body);
            ftpField.onEndEdit.AddListener(value => Edit(p =>
            {
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int watts))
                {
                    p.FtpW = watts;
                }
            }));

            weightUnit = Caption(panel, "WeightLabel", Loc.T("profile.weight", "KG"), 224f, -246f);
            weightField = U.NumberField(panel, "Weight", string.Empty, true, 5, U.TopLeft, new Vector2(224f, -274f), new Vector2(160f, 48f), UiType.Body);
            weightField.onEndEdit.AddListener(value => Edit(p =>
            {
                if (double.TryParse(value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double typed))
                {
                    p.WeightKg = Units.WeightToKilograms(typed, p.Units);
                }
            }));

            Caption(panel, "UnitsLabel", Loc.T("profile.units"), 32f, -336f);
            metricButton = U.Secondary(panel, "Metric", Loc.T("profile.units.metric"), U.TopLeft, new Vector2(32f, -364f), new Vector2(168f, 48f), UiType.Label);
            imperialButton = U.Secondary(panel, "Imperial", Loc.T("profile.units.imperial"), U.TopLeft, new Vector2(216f, -364f), new Vector2(168f, 48f), UiType.Label);
            metricButton.onClick.AddListener(() => Edit(p => p.Units = UnitSystem.Metric));
            imperialButton.onClick.AddListener(() => Edit(p => p.Units = UnitSystem.Imperial));

            status = U.Text(panel, "Status", string.Empty, UiType.Caption, U.TextDim, FontStyles.Normal, TextAlignmentOptions.TopLeft, U.TopLeft, new Vector2(32f, -428f), new Vector2(352f, 70f), true);
            DemoHud.ShrinkToFit(status, UiType.Floor);

            // Right column: power zones.
            const float x = 420f;
            Caption(panel, "ZonesLabel", Loc.T("profile.zones"), x, -156f);
            automaticButton = U.Secondary(panel, "ZonesAutomatic", Loc.T("profile.zones.automatic"), U.TopLeft, new Vector2(x, -184f), new Vector2(200f, 44f), UiType.Label);
            customButton = U.Secondary(panel, "ZonesCustom", Loc.T("profile.zones.custom"), U.TopLeft, new Vector2(x + 216f, -184f), new Vector2(200f, 44f), UiType.Label);
            automaticButton.onClick.AddListener(() => Edit(p => p.UseAutomaticZones()));
            customButton.onClick.AddListener(() => Edit(p =>
            {
                if (!p.HasCustomZones)
                {
                    p.SetCustomZones(p.Zones.UpperPercent);
                }
            }));

            zoneWatts.Clear();
            zoneFields.Clear();
            zoneFixed.Clear();
            for (int zone = 1; zone <= ZoneScheme.Count; zone++)
            {
                float y = -240f - (zone - 1) * 36f;
                U.Chip(panel, "Zone" + zone, "Z" + zone, DemoHud.ZoneColours[zone - 1], zone == 4 ? U.Ink : Color.white, UiType.Caption, U.TopLeft, new Vector2(x, y), new Vector2(48f, 30f));
                TMP_Text zoneName = U.Text(panel, "Zone" + zone + "Name", Loc.T("zones.name." + zone), UiType.Label, Color.white, FontStyles.Normal, TextAlignmentOptions.Left, U.TopLeft, new Vector2(x + 58f, y - 1f), new Vector2(172f, 28f));
                DemoHud.ShrinkToFit(zoneName, UiType.Floor);
                zoneWatts.Add(U.Text(panel, "Zone" + zone + "Watts", string.Empty, UiType.Label, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopLeft, new Vector2(x + 234f, y - 1f), new Vector2(110f, 28f)));
                if (zone < ZoneScheme.Count)
                {
                    int index = zone - 1;
                    TMP_InputField field = U.NumberField(panel, "Zone" + zone + "Limit", string.Empty, false, 3, U.TopLeft, new Vector2(x + 354f, y + 1f), new Vector2(62f, 32f), UiType.Label);
                    field.onEndEdit.AddListener(value => EditZone(index, value));
                    zoneFields.Add(field);
                    zoneFixed.Add(U.Text(panel, "Zone" + zone + "Percent", string.Empty, UiType.Label, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopLeft, new Vector2(x + 340f, y - 1f), new Vector2(76f, 28f)));
                }
                else
                {
                    zoneFixed.Add(U.Text(panel, "Zone" + zone + "Percent", string.Empty, UiType.Label, U.TextDim, FontStyles.Normal, TextAlignmentOptions.Right, U.TopLeft, new Vector2(x + 340f, y - 1f), new Vector2(76f, 28f)));
                }
            }

            Riders.Changed += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            Detach();
        }

        /// <summary>
        /// Drops the <see cref="Riders.Changed"/> handler. Home calls it when it goes: built on a panel that is hidden at
        /// once, this component may never get OnDestroy, and the handler kept every old Home's panel alive.
        /// </summary>
        public void Detach()
        {
            Riders.Changed -= Refresh;
        }

        private static TMP_Text Caption(Transform panel, string name, string text, float x, float y)
        {
            TMP_Text caption = U.Text(panel, name, text, UiType.Label, U.TextFaint, FontStyles.Bold, TextAlignmentOptions.Left, U.TopLeft, new Vector2(x, y), new Vector2(x < 200f ? 180f : x < 400f ? 160f : 240f, 26f));
            DemoHud.ShrinkToFit(caption, UiType.Floor);
            return caption;
        }

        private void Step(int direction)
        {
            ProfileStore store = Riders.Store;
            int count = store.Profiles.Count;
            int index = 0;
            for (int i = 0; i < count; i++)
            {
                if (store.Profiles[i].Id == store.Active.Id)
                {
                    index = i;
                }
            }

            store.Select(store.Profiles[((index + direction) % count + count) % count].Id);
            Say(string.Empty);
            Riders.Save();
        }

        private void AddRider()
        {
            if (Riders.Store.Add() == null)
            {
                Say(Loc.T("profile.status.full", ProfileStore.MaxProfiles));
                return;
            }

            Say(Loc.T("profile.status.added"));
            Riders.Save();
        }

        private void DeleteRider()
        {
            string name = Riders.DisplayName(Riders.Active);
            string id = Riders.Active.Id;
            if (!Riders.Store.Remove(id))
            {
                Say(Loc.T("profile.status.last"));
                return;
            }

            PersonalBests.Forget(id);
            Ghosts.Forget(id);

            Say(Loc.T("profile.status.deleted", name));
            Riders.Save();
        }

        private void Edit(Action<RiderProfile> change)
        {
            change(Riders.Active);
            Riders.Save();
        }

        private void EditZone(int index, string value)
        {
            RiderProfile rider = Riders.Active;
            if (!rider.HasCustomZones || !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int percent))
            {
                Refresh();
                return;
            }

            var limits = new List<int>(rider.Zones.UpperPercent);
            limits[index] = percent;
            ZoneProblem problem = ZoneScheme.Check(limits);
            if (!problem.IsNone)
            {
                Say(Describe(problem));
                Refresh();
                return;
            }

            rider.SetCustomZones(limits);
            Say(string.Empty);
            Riders.Save();
        }

        private static string Describe(ZoneProblem problem)
        {
            switch (problem.Kind)
            {
                case ZoneProblemKind.OutOfRange: return Loc.T("profile.zones.error.range", problem.Zone, ZoneScheme.MinPercent, ZoneScheme.MaxPercent);
                case ZoneProblemKind.NotRising: return Loc.T("profile.zones.error.order", problem.Zone, problem.Zone - 1);
                default: return Loc.T("profile.zones.error.count");
            }
        }

        private void Say(string text)
        {
            if (status != null)
            {
                status.text = text;
            }
        }

        /// <summary>Shows the active rider (after any change, a switch, or another screen's edit such as the FTP on Workouts).</summary>
        public void Refresh()
        {
            // Built on an inactive panel, the component may never get OnDestroy: drop the handler once Home is gone.
            if (this == null)
            {
                Riders.Changed -= Refresh;
                return;
            }

            ProfileStore store = Riders.Store;
            RiderProfile rider = store.Active;
            int index = 0;
            for (int i = 0; i < store.Profiles.Count; i++)
            {
                if (store.Profiles[i].Id == rider.Id)
                {
                    index = i;
                }
            }

            riderLabel?.SetText(Riders.DisplayName(rider) + "  <color=#FFFFFF7A>" + (index + 1) + "/" + store.Profiles.Count + "</color>");
            if (addButton != null)
            {
                addButton.interactable = store.CanAdd;
            }

            if (deleteButton != null)
            {
                deleteButton.interactable = store.CanRemove;
            }

            nameField?.SetTextWithoutNotify(Riders.DisplayName(rider));
            ftpField?.SetTextWithoutNotify(rider.FtpW.ToString(CultureInfo.InvariantCulture));
            weightField?.SetTextWithoutNotify(Units.Weight(rider.WeightKg, rider.Units).ToString("0.#"));
            weightUnit?.SetText(Loc.T("profile.weight", Units.WeightUnit(rider.Units).ToUpperInvariant()));
            Tint(metricButton, rider.Units == UnitSystem.Metric);
            Tint(imperialButton, rider.Units == UnitSystem.Imperial);
            Tint(automaticButton, !rider.HasCustomZones);
            Tint(customButton, rider.HasCustomZones);

            ZoneScheme zones = rider.Zones;
            for (int zone = 1; zone <= ZoneScheme.Count; zone++)
            {
                int low = zones.LowerBoundW(zone, rider.FtpW);
                zoneWatts[zone - 1].text = zone == ZoneScheme.Count ? low + "+ W" : low + "-" + zones.UpperBoundW(zone, rider.FtpW) + " W";
                bool editable = rider.HasCustomZones && zone < ZoneScheme.Count;
                if (zone < ZoneScheme.Count)
                {
                    zoneFields[zone - 1].gameObject.SetActive(editable);
                    zoneFields[zone - 1].SetTextWithoutNotify(zones.UpperPercent[zone - 1].ToString(CultureInfo.InvariantCulture));
                }

                zoneFixed[zone - 1].gameObject.SetActive(!editable);
                zoneFixed[zone - 1].text = zone == ZoneScheme.Count ? ">" + zones.UpperPercent[zone - 2] + " %" : zones.UpperPercent[zone - 1] + " %";
            }
        }

        private static void Tint(Button? button, bool selected)
        {
            if (button != null && button.targetGraphic != null)
            {
                button.targetGraphic.color = selected ? Selected : Unselected;
            }
        }
    }
}
