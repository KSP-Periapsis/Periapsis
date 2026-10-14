// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration.Tools
{
    /// <summary>
    /// Manoeuvre tool (plan 077 Block C): the plan's nodes in order with time to burn start, dv
    /// and burn duration. Clicking a row selects that node (the selection the dv gizmo edits);
    /// × deletes it. Below the list, fine tuning for the selected node: a spring-loaded rate slider
    /// per dv axis and one for the node time, fine near the centre and coarse at the ends (owner,
    /// 2026-10-08: rough shaping belongs on the node itself, fine tuning here). Badge: time to the
    /// next burn start.
    /// </summary>
    public static class ManoeuvreTool
    {
        public const string Id = "manoeuvre";

        /// <summary>Height of a node row (two text lines). [H] our choice.</summary>
        public static float RowHeight = 44f;

        /// <summary>dv change per second at a slider's full deflection, m/s per s. [H] our choice.</summary>
        public static double MaxDeltaVRate = 50.0;

        /// <summary>Node time change per second at full deflection, s per s. [H] our choice.</summary>
        public static double MaxTimeRate = 600.0;

        private static readonly string[] AxisNames = { "prograde", "normal", "radial" };

        public static UiToolDefinition Create(DemoFreePlayHost host)
        {
            TextMeshProUGUI emptyLabel = null;
            RectTransform rowsContainer = null;
            var rows = new List<RowUi>();
            TuneUi tune = null;

            return new UiToolDefinition
            {
                Id = Id,
                Label = "node",
                Glyph = "^",
                BuildContent = container =>
                {
                    // Forget the previous content first: if this build fails part-way, Refresh must not
                    // keep reaching into the content that was just cleared.
                    rows.Clear();
                    emptyLabel = null;
                    rowsContainer = null;
                    tune = null;
                    emptyLabel = UiKit.Label(container, "Empty", "no manoeuvre nodes",
                        UiTheme.FontSmall, UiTheme.TextDim, TextAlignmentOptions.MidlineLeft);
                    rowsContainer = UiKit.Column(container, "Rows", 0f, UiTheme.Pad);
                    tune = BuildTuning(container, host);
                },
                Refresh = container =>
                {
                    var session = host != null ? host.Session : null;
                    if (session == null || rowsContainer == null || emptyLabel == null) return;
                    var plan = session.ManoeuvrePlan;

                    emptyLabel.gameObject.SetActive(plan.Count == 0);

                    if (rows.Count != plan.Count)
                    {
                        for (var i = rowsContainer.childCount - 1; i >= 0; i--)
                            UnityEngine.Object.Destroy(rowsContainer.GetChild(i).gameObject);
                        rows.Clear();
                        for (var i = 0; i < plan.Count; i++)
                            rows.Add(CreateRow(rowsContainer, host, i));
                    }

                    var now = session.UniversalTime;
                    for (var i = 0; i < rows.Count; i++)
                    {
                        var node = plan.Nodes[i];
                        var dv = DeltaV(node);
                        var duration = session.EstimateBurnDurationSeconds(dv);
                        var toStart = BurnStart(node, duration) - now;
                        // Two lines, the burn bar's own form: "T-<to burn start> (<burn length>)".
                        rows[i].Text.text = (i + 1) + ".  " + dv.ToString("F2") + " m/s"
                            + "\n" + (toStart > 0 ? "T-" + FlightToolFormat.Duration(toStart) : "burn now")
                            + (duration.HasValue ? "  (" + FlightToolFormat.Duration(duration.Value) + ")" : "");
                        SetSelected(rows[i].Select, i == plan.SelectedIndex);
                    }

                    RefreshTuning(tune, plan, now);
                },
                GetBadge = () =>
                {
                    var session = host != null ? host.Session : null;
                    if (session == null || session.ManoeuvrePlan.Count == 0) return "";
                    var now = session.UniversalTime;
                    double? next = null;
                    foreach (var node in session.ManoeuvrePlan.Nodes)
                    {
                        var start = BurnStart(node, session.EstimateBurnDurationSeconds(DeltaV(node)));
                        if (start > now && (next == null || start < next.Value)) next = start;
                    }
                    return next.HasValue ? FlightToolFormat.Countdown(next.Value - now) : "burn";
                },
            };
        }

        private static double DeltaV(ManoeuvreNode node) => Math.Sqrt(
            node.DeltaVPrograde * node.DeltaVPrograde
            + node.DeltaVNormal * node.DeltaVNormal
            + node.DeltaVRadial * node.DeltaVRadial);

        /// <summary>Burn start: the node time less half the burn (as the burn bar counts down).</summary>
        private static double BurnStart(ManoeuvreNode node, double? duration) =>
            BurnEstimate.BurnStartUniversalTime(node.UniversalTime, duration ?? 0.0);

        private static TuneUi BuildTuning(Transform container, DemoFreePlayHost host)
        {
            var ui = new TuneUi();
            ui.Root = UiKit.Column(container, "Tune", 0f, UiTheme.Pad).gameObject;
            UiKit.Divider(ui.Root.transform);
            ui.Title = UiKit.Label(ui.Root.transform, "TuneTitle", "", UiTheme.FontSmall, UiTheme.Text,
                TextAlignmentOptions.MidlineLeft);

            var colours = new[] { UiTheme.DeltaVPrograde, UiTheme.DeltaVNormal, UiTheme.DeltaVRadial };
            for (var axis = 0; axis < 3; axis++)
            {
                var a = axis;
                ui.Axis[a] = UiKit.Label(ui.Root.transform, "Axis_" + AxisNames[a], "", UiTheme.FontSmall, colours[a],
                    TextAlignmentOptions.MidlineLeft);
                UiKit.SpringSlider(ui.Root.transform, "Slider_" + AxisNames[a], MaxDeltaVRate, (rate, dt) =>
                {
                    var session = host != null ? host.Session : null;
                    if (session == null || session.ManoeuvrePlan.SelectedNode == null) return;
                    var step = rate * dt;
                    session.AdjustManoeuvreNodeDeltaV(a == 0 ? step : 0, a == 1 ? step : 0, a == 2 ? step : 0);
                });
            }

            ui.Time = UiKit.Label(ui.Root.transform, "Time", "", UiTheme.FontSmall, UiTheme.Text,
                TextAlignmentOptions.MidlineLeft);
            UiKit.SpringSlider(ui.Root.transform, "Slider_time", MaxTimeRate, (rate, dt) =>
            {
                var session = host != null ? host.Session : null;
                if (session == null || session.ManoeuvrePlan.SelectedNode == null) return;
                session.AdjustManoeuvreNodeTime(rate * dt);
            });
            return ui;
        }

        private static void RefreshTuning(TuneUi ui, ManoeuvrePlan plan, double now)
        {
            if (ui == null || ui.Root == null) return;
            var selected = plan.SelectedNode;
            if (ui.Root.activeSelf != selected.HasValue) ui.Root.SetActive(selected.HasValue);
            if (!selected.HasValue) return;
            var node = selected.Value;
            ui.Title.text = "node " + (plan.SelectedIndex + 1) + " fine tuning";
            ui.Axis[0].text = AxisNames[0] + "  " + node.DeltaVPrograde.ToString("F2") + " m/s";
            ui.Axis[1].text = AxisNames[1] + "  " + node.DeltaVNormal.ToString("F2") + " m/s";
            ui.Axis[2].text = AxisNames[2] + "  " + node.DeltaVRadial.ToString("F2") + " m/s";
            ui.Time.text = "node in " + FlightToolFormat.Duration(node.UniversalTime - now);
        }

        private class TuneUi
        {
            public GameObject Root;
            public TextMeshProUGUI Title;
            public readonly TextMeshProUGUI[] Axis = new TextMeshProUGUI[3];
            public TextMeshProUGUI Time;
        }

        private static RowUi CreateRow(Transform parent, DemoFreePlayHost host, int index)
        {
            var row = UiKit.ButtonRow(parent, "Node_" + index);
            row.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = false;
            var rowLe = row.GetComponent<LayoutElement>();
            rowLe.minHeight = RowHeight;
            rowLe.preferredHeight = RowHeight;

            var select = UiKit.Button(row, "Select", "", RowHeight);
            select.gameObject.GetComponent<LayoutElement>().flexibleWidth = 1f;
            var text = select.GetComponentInChildren<TextMeshProUGUI>();
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.fontSize = UiTheme.FontSmall;
            text.margin = new Vector4(UiTheme.Pad2, 0f, UiTheme.Pad2, 0f);
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Ellipsis;
            select.onClick.AddListener(() =>
            {
                var plan = host != null && host.Session != null ? host.Session.ManoeuvrePlan : null;
                if (plan != null && index < plan.Count) plan.SelectIndex(index);
            });

            var delete = UiKit.Button(row, "Delete", "×", RowHeight);
            UiKit.Danger(delete);
            var le = delete.gameObject.GetComponent<LayoutElement>();
            le.preferredWidth = UiTheme.TitleBarHeight;
            le.flexibleWidth = 0f;
            delete.onClick.AddListener(() =>
            {
                var session = host != null ? host.Session : null;
                if (session == null || index >= session.ManoeuvrePlan.Count) return;
                session.ManoeuvrePlan.SelectIndex(index);
                session.RemoveSelectedManoeuvre();
            });

            return new RowUi { Text = text, Select = select };
        }

        /// <summary>Selected rows use the rail's lit tint, through the colour block like any kit button.</summary>
        private static void SetSelected(Button button, bool selected)
        {
            var c = button.colors;
            var face = selected ? UiTheme.RailButtonLit : UiTheme.ButtonIdle;
            if (c.normalColor == face) return;
            c.normalColor = face;
            c.selectedColor = face;
            button.colors = c;
        }

        private class RowUi
        {
            public TextMeshProUGUI Text;
            public Button Select;
        }
    }
}
