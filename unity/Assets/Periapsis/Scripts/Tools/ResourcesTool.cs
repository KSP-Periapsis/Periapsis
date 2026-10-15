// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration.Tools
{
    /// <summary>
    /// Resources tool (plan 077 Block C): one row per resource with a bar, amount/capacity and
    /// mass, for this stage or the whole vessel; a resource that is changing shows its rate on its line
    /// (drain amber with "-", gain green with "+").
    /// Badge: a mini EC bar, amber/red when EC or a this-stage propellant is low.
    /// </summary>
    public static class ResourcesTool
    {
        public const string Id = "resources";

        public static UiToolDefinition Create(DemoFreePlayHost host)
        {
            var showThisStage = false;
            TextMeshProUGUI toggleLabel = null;
            RectTransform rowsContainer = null;
            var rows = new List<RowUi>();
            string shownNames = null;

            return new UiToolDefinition
            {
                Id = Id,
                Label = "res",
                Glyph = "%",
                BuildContent = container =>
                {
                    rows.Clear();
                    shownNames = null;

                    var toggleBtn = UiKit.Button(container, "ScopeToggle", "Whole vessel");
                    toggleLabel = toggleBtn.GetComponentInChildren<TextMeshProUGUI>();
                    toggleBtn.onClick.AddListener(() => showThisStage = !showThisStage);

                    rowsContainer = UiKit.Column(container, "Rows", 0f, UiTheme.Pad);
                },
                Refresh = container =>
                {
                    var session = host != null ? host.Session : null;
                    if (session == null || rowsContainer == null) return;
                    var summary = session.BuildResourceSummary();

                    // The stage label names which stage it is (the rule is [H], decision 6).
                    toggleLabel.text = showThisStage ? "This stage (" + summary.ThisStage + ")" : "Whole vessel";

                    // Rebuild only when the set of resources changes (staging drops one); values
                    // update in place otherwise.
                    var names = string.Join("|", NamesOf(summary));
                    if (names != shownNames)
                    {
                        shownNames = names;
                        for (var i = rowsContainer.childCount - 1; i >= 0; i--)
                            Object.Destroy(rowsContainer.GetChild(i).gameObject);
                        rows.Clear();
                        foreach (var row in summary.Rows)
                            rows.Add(CreateRow(rowsContainer, row.Name));
                    }

                    for (var i = 0; i < rows.Count && i < summary.Rows.Count; i++)
                        UpdateRow(rows[i], summary.Rows[i], showThisStage, summary, session.UniversalTime);
                },
                GetBadge = () =>
                {
                    var ec = host != null && host.Session != null ? host.Session.BuildResourceSummary().ElectricCharge : null;
                    return ec == null ? "" : (ec.WholeFraction * 100.0).ToString("F0") + "%";
                },
                GetBadgeFill = () =>
                {
                    var ec = host != null && host.Session != null ? host.Session.BuildResourceSummary().ElectricCharge : null;
                    return ec == null ? (float?)null : (float)ec.WholeFraction;
                },
                GetBadgeColor = () =>
                {
                    if (host == null || host.Session == null) return null;
                    return ColourOf(host.Session.BuildResourceSummary().BadgeLevel);
                },
            };
        }

        /// <summary>Badge colour for a low level, or null for the default look.</summary>
        public static Color? ColourOf(LowLevel level) =>
            level == LowLevel.Red ? UiTheme.BadgeRed
            : level == LowLevel.Amber ? (Color?)UiTheme.BadgeAmber
            : null;

        private static IEnumerable<string> NamesOf(ResourceSummary summary)
        {
            foreach (var r in summary.Rows) yield return r.Name;
        }

        private static RowUi CreateRow(Transform parent, string name)
        {
            var column = UiKit.Column(parent, "Row_" + name, 0f, 2f);
            var header = UiKit.ButtonRow(column, "Header");
            header.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>().childForceExpandWidth = false;
            var headerLe = header.GetComponent<UnityEngine.UI.LayoutElement>();
            headerLe.minHeight = UiTheme.FontSmall + UiTheme.Pad;
            headerLe.preferredHeight = headerLe.minHeight;
            var nameLabel = UiKit.Label(header, "Name", name,
                UiTheme.FontSmall, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
            nameLabel.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            var drainLabel = UiKit.Label(header, "Drain", "",
                UiTheme.FontSmall, UiTheme.Warning, TextAlignmentOptions.MidlineRight);
            drainLabel.enableWordWrapping = false;
            var massLabel = UiKit.Label(header, "Mass", "",
                UiTheme.FontSmall, UiTheme.TextDim, TextAlignmentOptions.MidlineRight);
            var (bar, fill, _) = UiKit.Bar(column, "Bar", 0f, "");
            return new RowUi { Root = column.gameObject, Bar = bar.transform, Fill = fill, Drain = drainLabel, Mass = massLabel };
        }

        private static void UpdateRow(RowUi ui, ResourceRow row, bool thisStage, ResourceSummary summary, double ut)
        {
            var amount = thisStage ? row.StageAmount : row.WholeAmount;
            var capacity = thisStage ? row.StageCapacity : row.WholeCapacity;
            var massKg = thisStage ? row.StageMassKg : row.WholeMassKg;
            var level = thisStage ? row.StageLevel : row.WholeLevel;
            var fraction = capacity > 0 ? amount / capacity : 0.0;

            // The stage view lists only what this stage holds.
            var show = capacity > 0;
            if (ui.Root.activeSelf != show) ui.Root.SetActive(show);
            if (!show) return;

            UiKit.SetBar(ui.Bar, (float)fraction, ResourceRows.FormatAmount(amount, capacity));
            ui.Fill.color = level == LowLevel.Red ? UiTheme.Danger
                : level == LowLevel.Amber ? UiTheme.Warning
                : UiTheme.Good;
            ui.Mass.text = massKg > 0 ? ResourceRows.FormatMass(massKg) : "";

            // Rate (positive = draining): the shared rule (ResourceRows.RateTracker), shown only when it reads above zero.
            var drain = ui.Rate.Update(row, thisStage, summary, ut);
            var text = ResourceRows.RateText(drain);
            ui.Drain.text = text;
            if (text.Length > 0)
                ui.Drain.color = text[0] == '+' ? UiTheme.Good : UiTheme.Warning;
        }

        private class RowUi
        {
            public GameObject Root;
            public Transform Bar;
            public UnityEngine.UI.Image Fill;
            public TextMeshProUGUI Drain;
            public TextMeshProUGUI Mass;
            public readonly ResourceRows.RateTracker Rate = new ResourceRows.RateTracker();
        }
    }
}
