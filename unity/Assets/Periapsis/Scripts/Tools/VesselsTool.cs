// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration.Tools
{
    /// <summary>
    /// Vessels tool (plan 123): every vessel of the flight with its kind, body, situation and distance, and one-click
    /// "Switch" (control) and "Target" / "Untarget". The rows come from <c>DemoFreePlaySession.VesselList</c>; the
    /// switch goes through <c>DemoFreePlayHost.SwitchControlFromTool</c>, the path the take-control key uses.
    /// Buttons are named "SwitchBtn" and "TargetBtn" on every row (a disabled one stays), so the n-th button of a
    /// name is the n-th row in display order (controlled vessel first, then by distance).
    /// </summary>
    public static class VesselsTool
    {
        public const string Id = "vessels";

        /// <summary>Button width, as the crew tool's EVA button but wider for the longer words. [H] our choice.</summary>
        public static float ButtonWidth = 84f;

        /// <summary>Tallest the list grows before it scrolls, in canvas units. [H] our choice.</summary>
        public static float MaxListHeight = 420f;

        /// <summary>Height reserved per row when sizing the list. [H] our choice.</summary>
        public static float RowHeightEstimate = 120f;

        public static UiToolDefinition Create(DemoFreePlayHost host)
        {
            string shownSignature = null;
            TextMeshProUGUI headerLabel = null;
            Transform listContent = null;
            LayoutElement listSizing = null;
            var distanceLabels = new Dictionary<int, TextMeshProUGUI>();
            var infoPrefix = new Dictionary<int, string>();

            return new UiToolDefinition
            {
                Id = Id,
                Label = "ves",
                Glyph = "=",
                BuildContent = container =>
                {
                    // Fresh content (docked again, or popped out): nothing is shown in it yet.
                    shownSignature = null;
                    distanceLabels.Clear();
                    infoPrefix.Clear();

                    headerLabel = UiKit.Label(container, "Header", "",
                        UiTheme.FontSmall, UiTheme.TextDim, TextAlignmentOptions.MidlineLeft);
                    headerLabel.enableWordWrapping = true;

                    var (scrollRoot, content) = UiKit.ScrollList(container, "List", UiTheme.Pad);
                    listContent = content;
                    listSizing = scrollRoot.AddComponent<LayoutElement>();
                    listSizing.flexibleWidth = 1f;
                    listSizing.minHeight = RowHeightEstimate;
                    listSizing.preferredHeight = RowHeightEstimate;
                    scrollRoot.GetComponent<ScrollRect>().scrollSensitivity =
                        Mathf.Max(scrollRoot.GetComponent<ScrollRect>().scrollSensitivity, UiTheme.ScrollStep);
                },
                Refresh = container =>
                {
                    var session = host != null ? host.Session : null;
                    if (session == null || listContent == null) return;

                    var rows = session.VesselList();
                    var signature = BuildSignature(rows);
                    if (headerLabel != null)
                        headerLabel.text = rows.Count + (rows.Count == 1 ? " vessel" : " vessels");

                    if (signature != shownSignature)
                    {
                        shownSignature = signature;
                        foreach (Transform child in listContent)
                            Object.Destroy(child.gameObject);
                        distanceLabels.Clear();
                        infoPrefix.Clear();
                        foreach (var row in rows)
                            CreateRow(listContent, host, row, distanceLabels, infoPrefix);
                        if (listSizing != null)
                        {
                            var height = Mathf.Min(MaxListHeight, rows.Count * (RowHeightEstimate + UiTheme.Pad));
                            listSizing.minHeight = height;
                            listSizing.preferredHeight = height;
                        }
                    }

                    // Distances change every refresh; the rows around them only when the signature does.
                    foreach (var row in rows)
                    {
                        if (distanceLabels.TryGetValue(row.Index, out var label) && infoPrefix.TryGetValue(row.Index, out var prefix))
                            label.text = prefix + DistanceText(row);
                    }
                },
                GetBadge = () =>
                {
                    var session = host != null ? host.Session : null;
                    if (session == null) return "";
                    var count = session.World.Vessels.Count;
                    return count > 1 ? count + " ves" : "";
                },
                GetBadgeColor = () => null,
            };
        }

        private static void CreateRow(Transform parent, DemoFreePlayHost host, VesselListEntry row,
            Dictionary<int, TextMeshProUGUI> distanceLabels, Dictionary<int, string> infoPrefix)
        {
            var rowGo = new GameObject("VesselRow_" + row.Index);
            rowGo.transform.SetParent(parent, false);
            rowGo.AddComponent<RectTransform>();
            var bg = rowGo.AddComponent<Image>();
            bg.color = row.IsControlled ? UiTheme.EditorStageRowActive : UiTheme.EditorStageRowBg;
            bg.raycastTarget = false;
            var v = rowGo.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset((int)UiTheme.Pad, (int)UiTheme.Pad, (int)(UiTheme.Pad * 0.5f), (int)(UiTheme.Pad * 0.5f));
            v.spacing = 2f;
            v.childControlWidth = true;
            v.childControlHeight = true;
            v.childForceExpandWidth = true;
            v.childForceExpandHeight = false;

            // Text lines stack at full width: the docked panel is narrow, so nothing shares a line with the buttons.
            var name = UiKit.Label(rowGo.transform, "Name", row.Name, UiTheme.FontBody,
                row.IsControlled ? UiTheme.Accent : UiTheme.Text, TextAlignmentOptions.MidlineLeft);
            name.fontStyle = row.IsControlled ? FontStyles.Bold : FontStyles.Normal;
            name.enableWordWrapping = true;

            var prefix = KindText(row.Kind) + "  " + row.BodyName + "  " + SituationText(row.Situation) + "  "
                + (string.IsNullOrEmpty(row.Biome) ? "" : row.Biome + "  ");
            var info = UiKit.Label(rowGo.transform, "Info", prefix + DistanceText(row), UiTheme.FontSmall, UiTheme.TextDim,
                TextAlignmentOptions.MidlineLeft);
            info.enableWordWrapping = true;
            distanceLabels[row.Index] = info;
            infoPrefix[row.Index] = prefix;

            if (row.SwitchRefusal != null)
            {
                var reason = UiKit.Label(rowGo.transform, "Reason", row.SwitchRefusal, UiTheme.FontTiny, UiTheme.Warning,
                    TextAlignmentOptions.MidlineLeft);
                reason.enableWordWrapping = true;
            }

            // Buttons underneath, aligned right as the crew tool's EVA button is.
            var buttons = new GameObject("Buttons");
            buttons.transform.SetParent(rowGo.transform, false);
            buttons.AddComponent<RectTransform>();
            var bh = buttons.AddComponent<HorizontalLayoutGroup>();
            bh.spacing = UiTheme.Pad;
            bh.childAlignment = TextAnchor.MiddleRight;
            bh.childControlWidth = true;
            bh.childControlHeight = true;
            bh.childForceExpandWidth = false;
            bh.childForceExpandHeight = false;
            var spacer = new GameObject("Spacer");
            spacer.transform.SetParent(buttons.transform, false);
            spacer.AddComponent<RectTransform>();
            spacer.AddComponent<LayoutElement>().flexibleWidth = 1f;

            var index = row.Index;
            var switchBtn = UiKit.Button(buttons.transform, "SwitchBtn", "Switch");
            SizeButton(switchBtn);
            switchBtn.interactable = row.CanSwitch;
            switchBtn.onClick.AddListener(() =>
            {
                if (host != null) host.SwitchControlFromTool(index);
            });

            var targetBtn = UiKit.Button(buttons.transform, "TargetBtn", row.IsTarget ? "Untarget" : "Target");
            SizeButton(targetBtn);
            targetBtn.interactable = row.CanTarget;
            var wasTarget = row.IsTarget;
            targetBtn.onClick.AddListener(() =>
            {
                // Read the session at click time: a quickload replaces it under unchanged rows.
                var live = host != null ? host.Session : null;
                if (live == null) return;
                if (wasTarget)
                {
                    live.ClearTarget();
                    return;
                }
                var failed = live.SetTarget(index);
                if (failed != null)
                    FlightMessage.Show("Cannot target: " + failed);
            });
        }

        private static void SizeButton(Button button)
        {
            var le = button.GetComponent<LayoutElement>();
            le.flexibleWidth = 0f;
            le.preferredWidth = ButtonWidth;
            le.minWidth = ButtonWidth;
            le.minHeight = UiTheme.ButtonHeight * 0.75f;
            le.preferredHeight = le.minHeight;
        }

        private static string BuildSignature(IReadOnlyList<VesselListEntry> rows)
        {
            var sb = new StringBuilder();
            foreach (var r in rows)
            {
                sb.Append(r.Index).Append('|').Append(r.Name).Append('|').Append(r.Kind).Append('|')
                    .Append(r.BodyName).Append('|').Append(r.Situation).Append('|').Append(r.Biome).Append('|')
                    .Append(r.IsControlled ? 'c' : '-').Append(r.IsTarget ? 't' : '-').Append(r.CanSwitch ? 's' : '-')
                    .Append('|').Append(r.SwitchRefusal).Append(';');
            }
            return sb.ToString();
        }

        private static string DistanceText(VesselListEntry row) =>
            row.IsControlled ? "controlled"
            : row.DistanceMetres.HasValue ? FlightToolFormat.Distance(row.DistanceMetres.Value)
            : "other body";

        private static string KindText(VesselKind kind)
        {
            switch (kind)
            {
                case VesselKind.Eva: return "person";
                case VesselKind.Flag: return "flag";
                case VesselKind.GroundFixture: return "clamp";
                default: return "craft";
            }
        }

        private static string SituationText(VesselSituation situation)
        {
            switch (situation)
            {
                case VesselSituation.Landed: return "landed";
                case VesselSituation.Flying: return "flying";
                case VesselSituation.SubOrbital: return "sub-orbital";
                case VesselSituation.Orbiting: return "orbiting";
                default: return "escaping";
            }
        }
    }
}
