// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration.Tools
{
    /// <summary>
    /// Crew tool (plan 077 Block C): shows crew aboard the primary vessel with EVA buttons.
    /// Moved from the always-on CrewPanel; each row keeps an empty portrait slot for the future crew camera.
    /// </summary>
    public static class CrewTool
    {
        public const string Id = "crew";

        /// <summary>Portrait slot edge in canvas units. [H] our choice.</summary>
        public static float PortraitSize = 32f;

        /// <summary>EVA button width, as the old crew panel. [H] our choice.</summary>
        public static float EvaButtonWidth = 72f;

        public static UiToolDefinition Create(DemoFreePlayHost host)
        {
            var crewRows = new List<CrewRowUI>();
            string shownSignature = null;
            TextMeshProUGUI headerLabel = null;

            return new UiToolDefinition
            {
                Id = Id,
                Label = "crew",
                Glyph = "@",
                BuildContent = container =>
                {
                    // Fresh content (docked again, or popped out): nothing is shown in it yet.
                    shownSignature = null;
                    crewRows.Clear();

                    // Header / hint
                    headerLabel = UiKit.Label(container, "Header", "",
                        UiTheme.FontSmall, UiTheme.TextDim, TextAlignmentOptions.MidlineLeft);
                    headerLabel.enableWordWrapping = true;

                    // Crew rows container
                    var rowsContainer = new GameObject("Rows");
                    rowsContainer.transform.SetParent(container, false);
                    var layout = rowsContainer.AddComponent<VerticalLayoutGroup>();
                    layout.spacing = UiTheme.Pad;
                    layout.childControlWidth = true;
                    layout.childControlHeight = true;
                    layout.childForceExpandWidth = true;
                    layout.childForceExpandHeight = false;
                },
                Refresh = container =>
                {
                    var session = host != null ? host.Session : null;
                    if (session == null) return;

                    var signature = BuildSignature(session);
                    if (signature == null)
                    {
                        if (headerLabel != null)
                            headerLabel.text = "no crew";
                        shownSignature = null;
                        return;
                    }

                    // Find rows container
                    Transform rowsContainer = null;
                    foreach (Transform child in container)
                    {
                        if (child.name == "Rows")
                        {
                            rowsContainer = child;
                            break;
                        }
                    }
                    if (rowsContainer == null) return;

                    // EVA: who is outside, and how they move. Rebuilt only when that changes.
                    if (session.PrimaryKind == Periapsis.Sim.World.VesselKind.Eva)
                    {
                        if (signature == shownSignature) return;
                        shownSignature = signature;
                        if (headerLabel != null)
                            headerLabel.text = "Outside: " + GetEvaName(session);
                        foreach (Transform child in rowsContainer)
                            UnityEngine.Object.Destroy(child.gameObject);
                        crewRows.Clear();
                        var hintLabel = UiKit.Label(rowsContainer, "Hint",
                            session.EvaOnGround ? "On the ground" : "Jetpack",
                            UiTheme.FontSmall, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
                        hintLabel.enableWordWrapping = true;
                        return;
                    }

                    // Normal mode: show crew list
                    if (headerLabel != null)
                        headerLabel.text = InputBindings.GetKeyDisplayName("crew.go_outside") + ": first one outside";

                    // Rebuild rows if signature changed
                    if (signature != shownSignature)
                    {
                        shownSignature = signature;

                        // Clear existing rows
                        foreach (Transform child in rowsContainer)
                            UnityEngine.Object.Destroy(child.gameObject);
                        crewRows.Clear();

                        // Build crew rows
                        foreach (var names in session.PrimaryCrew.Values)
                        {
                            foreach (var crewName in names)
                            {
                                var ui = CreateCrewRow(rowsContainer, host, session, crewName);
                                crewRows.Add(ui);
                            }
                        }
                    }
                },
                GetBadge = () =>
                {
                    var session = host != null ? host.Session : null;
                    if (session == null) return "";

                    // EVA: the name of the person outside
                    if (session.PrimaryKind == Periapsis.Sim.World.VesselKind.Eva)
                    {
                        // First name only: the badge is one rail-button wide.
                        var name = GetEvaName(session);
                        var space = name.IndexOf(' ');
                        return space > 0 ? name.Substring(0, space) : name;
                    }

                    // Normal mode: show crew count
                    int count = 0;
                    foreach (var names in session.PrimaryCrew.Values)
                        count += names.Count;
                    return count > 0 ? $"{count} crew" : "";
                },
                GetBadgeColor = () => null,
            };
        }

        private static CrewRowUI CreateCrewRow(Transform parent, DemoFreePlayHost host, DemoFreePlaySession session, string crewName)
        {
            var rowGo = new GameObject("CrewRow_" + crewName);
            rowGo.transform.SetParent(parent, false);
            rowGo.AddComponent<RectTransform>();
            var h = rowGo.AddComponent<HorizontalLayoutGroup>();
            h.spacing = UiTheme.Pad;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;

            // Portrait slot, empty until the crew camera exists (plan 077 future enhancement 1).
            var portraitGo = new GameObject("Portrait");
            portraitGo.transform.SetParent(rowGo.transform, false);
            var portraitImg = portraitGo.AddComponent<Image>();
            portraitImg.color = UiTheme.ButtonIdle;
            var portraitLe = portraitGo.AddComponent<LayoutElement>();
            portraitLe.preferredWidth = PortraitSize;
            portraitLe.preferredHeight = PortraitSize;
            portraitLe.minWidth = PortraitSize;
            portraitLe.minHeight = PortraitSize;

            // Name
            var nameLabel = UiKit.Label(rowGo.transform, "Name", crewName,
                UiTheme.FontBody, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
            nameLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            // One line each: the tool panel is narrower than the old crew panel was.
            nameLabel.enableWordWrapping = false;
            nameLabel.overflowMode = TextOverflowModes.Ellipsis;

            // Role
            var member = session.Roster.Find(crewName);
            TextMeshProUGUI roleLabel = null;
            if (member != null)
            {
                roleLabel = UiKit.Label(rowGo.transform, "Role", member.Role.ToString(),
                    UiTheme.FontSmall, UiTheme.TextDim, TextAlignmentOptions.MidlineRight);
                roleLabel.enableWordWrapping = false;
            }

            // EVA button
            var evaBtn = UiKit.Button(rowGo.transform, "EVA", "EVA");
            var le = evaBtn.GetComponent<LayoutElement>();
            le.flexibleWidth = 0f;
            le.preferredWidth = EvaButtonWidth;
            le.minHeight = UiTheme.ButtonHeight * 0.75f;
            evaBtn.onClick.AddListener(() =>
            {
                // Read the session at click time: a quickload replaces it under unchanged rows.
                var live = host != null ? host.Session : null;
                if (live == null) return;
                var failed = live.GoEva(crewName);
                if (failed != null)
                    FlightMessage.Show("Cannot go outside: " + failed);
            });

            return new CrewRowUI
            {
                NameLabel = nameLabel,
                RoleLabel = roleLabel,
            };
        }

        private static string BuildSignature(DemoFreePlaySession session)
        {
            if (session.PrimaryKind == Periapsis.Sim.World.VesselKind.Eva)
            {
                return "eva|" + GetEvaName(session) + "|" + session.EvaOnGround;
            }

            var sb = new StringBuilder();
            foreach (var names in session.PrimaryCrew.Values)
            {
                foreach (var n in names)
                    sb.Append(n).Append('|');
            }
            return sb.Length == 0 ? null : sb.ToString();
        }

        private static string GetEvaName(DemoFreePlaySession session)
        {
            if (session.World.Vessels.Count == 0) return "?";
            var crew = session.World.Vessels[0].Crew;
            if (crew != null)
            {
                foreach (var names in crew.Values)
                {
                    if (names.Count > 0)
                        return names[0];
                }
            }
            return "?";
        }

        private class CrewRowUI
        {
            public TextMeshProUGUI NameLabel;
            public TextMeshProUGUI RoleLabel;
        }
    }
}
