// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration.Tools
{
    /// <summary>
    /// Transfer tool (plan 077 Block C): Hohmann transfer planner.
    /// Moved from FlightHud's Hohmann panel unchanged in behaviour.
    /// </summary>
    public static class TransferTool
    {
        public const string Id = "transfer";

        public static UiToolDefinition Create(DemoFreePlayHost host)
        {
            int selectedTargetId = -1;
            bool listOpen = false;
            float statusFadeTimer = 0f;

            TextMeshProUGUI dropdownText = null;
            TextMeshProUGUI emptyText = null;
            TextMeshProUGUI resultText = null;
            TextMeshProUGUI statusText = null;
            Transform listContainer = null;
            int lastTargetCount = -1;

            return new UiToolDefinition
            {
                Id = Id,
                Label = "xfr",
                Glyph = ">",
                BuildContent = container =>
                {
                    // Fresh content (docked again, or popped out): the target list is empty and
                    // closed. The chosen target carries over, so the label shows it.
                    lastTargetCount = -1;
                    listOpen = false;

                    // Dropdown button (shows selected target, toggles list)
                    var dropdownBtn = new GameObject("DropdownBtn");
                    dropdownBtn.transform.SetParent(container, false);
                    var ddRect = dropdownBtn.AddComponent<RectTransform>();
                    ddRect.sizeDelta = new Vector2(0f, 30f);
                    var ddLe = dropdownBtn.AddComponent<LayoutElement>();
                    ddLe.preferredHeight = 30f;
                    ddLe.minHeight = 30f;
                    var ddImg = dropdownBtn.AddComponent<Image>();
                    ddImg.color = UiTheme.ButtonIdle;
                    var ddButton = dropdownBtn.AddComponent<Button>();
                    ddButton.targetGraphic = ddImg;
                    ddButton.onClick.AddListener(() =>
                    {
                        listOpen = !listOpen;
                        if (listContainer != null)
                            listContainer.gameObject.SetActive(listOpen);
                    });
                    dropdownText = UiKit.Label(dropdownBtn.transform, "Label", selectedTargetId >= 0 ? GetBodyRoleName(selectedTargetId) : "select target",
                        UiTheme.FontSmall, UiTheme.Text);
                    dropdownText.alignment = TextAlignmentOptions.Center;
                    var ddTextRect = dropdownText.GetComponent<RectTransform>();
                    ddTextRect.anchorMin = Vector2.zero;
                    ddTextRect.anchorMax = Vector2.one;
                    ddTextRect.offsetMin = Vector2.zero;
                    ddTextRect.offsetMax = Vector2.zero;
                    dropdownText.raycastTarget = false;

                    // Target list container (hidden by default)
                    var listGo = new GameObject("TargetList");
                    listGo.transform.SetParent(container, false);
                    var listRect = listGo.AddComponent<RectTransform>();
                    listRect.sizeDelta = new Vector2(0f, 0f);
                    var llg = listGo.AddComponent<VerticalLayoutGroup>();
                    llg.spacing = 4.5f;
                    llg.childForceExpandWidth = true;
                    llg.childForceExpandHeight = false;
                    var csf = listGo.AddComponent<ContentSizeFitter>();
                    csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                    listContainer = listGo.transform;
                    listGo.SetActive(false);

                    // Empty list message
                    emptyText = UiKit.Label(container, "EmptyText", "",
                        UiTheme.FontSmall, UiTheme.TextDim);
                    emptyText.alignment = TextAlignmentOptions.Center;

                    // Plan transfer button
                    var planBtn = new GameObject("PlanTransferBtn");
                    planBtn.transform.SetParent(container, false);
                    var planRect = planBtn.AddComponent<RectTransform>();
                    planRect.sizeDelta = new Vector2(0f, 30f);
                    var planLe = planBtn.AddComponent<LayoutElement>();
                    planLe.preferredHeight = 30f;
                    planLe.minHeight = 30f;
                    var planImg = planBtn.AddComponent<Image>();
                    planImg.color = UiTheme.ButtonIdle;
                    var planButton = planBtn.AddComponent<Button>();
                    planButton.targetGraphic = planImg;
                    planButton.onClick.AddListener(() =>
                    {
                        var session = host != null ? host.Session : null;
                        if (session == null) return;

                        if (selectedTargetId < 0)
                        {
                            ShowStatus("select a target first");
                            return;
                        }

                        if (session.TryPlanHohmannTo(selectedTargetId, out var reason,
                            out var waitTime, out var totalDeltaV))
                        {
                            var targetName = GetBodyRoleName(selectedTargetId);
                            var waitStr = FormatWaitTime(waitTime);
                            ShowResult($"transfer to {targetName}\nwait: {waitStr}  Dv: {totalDeltaV:F1} m/s");
                        }
                        else
                        {
                            ShowStatus(reason ?? "transfer failed");
                        }
                    });
                    var planText = UiKit.Label(planBtn.transform, "Label", "plan transfer",
                        UiTheme.FontSmall, UiTheme.Text);
                    planText.alignment = TextAlignmentOptions.Center;
                    var planTextRect = planText.GetComponent<RectTransform>();
                    planTextRect.anchorMin = Vector2.zero;
                    planTextRect.anchorMax = Vector2.one;
                    planTextRect.offsetMin = Vector2.zero;
                    planTextRect.offsetMax = Vector2.zero;
                    planText.raycastTarget = false;

                    // Result text
                    resultText = UiKit.Label(container, "ResultText", "",
                        UiTheme.FontSmall, UiTheme.Text);
                    resultText.alignment = TextAlignmentOptions.Left;

                    // Status message
                    statusText = UiKit.Label(container, "StatusText", "",
                        UiTheme.FontSmall, UiTheme.Warning);
                    statusText.alignment = TextAlignmentOptions.Center;
                },
                Refresh = container =>
                {
                    var session = host != null ? host.Session : null;
                    if (session == null) return;

                    // Fade status text
                    if (statusFadeTimer > 0f)
                    {
                        statusFadeTimer -= UiToolRail.ToolRefreshInterval;
                        if (statusFadeTimer <= 0f && statusText != null)
                            statusText.text = "";
                    }

                    var targets = session.GetEligibleHohmannTargets();

                    // Show/hide empty text
                    if (emptyText != null)
                        emptyText.text = targets.Count > 0 ? "" : "no sibling bodies";

                    // Rebuild target list if count changed
                    if (targets.Count != lastTargetCount)
                    {
                        lastTargetCount = targets.Count;
                        if (listContainer != null)
                        {
                            foreach (Transform child in listContainer)
                                UnityEngine.Object.Destroy(child.gameObject);

                            for (int i = 0; i < targets.Count; i++)
                            {
                                var body = targets[i];
                                var roleLabel = GetBodyRoleName(body.Id);
                                AddTargetButton(listContainer, roleLabel, body.Id, id =>
                                {
                                    selectedTargetId = id;
                                    if (dropdownText != null)
                                        dropdownText.text = GetBodyRoleName(id);
                                    listOpen = false;
                                    if (listContainer != null)
                                        listContainer.gameObject.SetActive(false);
                                });
                            }
                        }
                    }
                },
                GetBadge = () =>
                {
                    // Counts down to the departure burn of the last planned transfer, while it is
                    // still in the plan.
                    var session = host != null ? host.Session : null;
                    var departure = session?.PlannedTransferDepartureUt;
                    if (departure == null) return "";
                    return FlightToolFormat.Countdown(departure.Value - session.UniversalTime);
                },
                GetBadgeColor = () => null,
            };

            void ShowResult(string message)
            {
                if (resultText != null)
                    resultText.text = message + "\ncoplanar approximation, circular at SMA \u2014 trim the node";
            }

            void ShowStatus(string message)
            {
                if (statusText != null)
                {
                    statusText.text = message;
                    statusFadeTimer = 2.0f;
                }
            }
        }

        private static void AddTargetButton(Transform parent, string label, int bodyId, Action<int> onClick)
        {
            var go = new GameObject("Target_" + bodyId);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(0f, 30f);

            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = 30f;
            le.minHeight = 30f;

            var img = go.AddComponent<Image>();
            img.color = UiTheme.ButtonIdle;

            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            button.onClick.AddListener(() => onClick(bodyId));

            var text = UiKit.Label(go.transform, "Label", label, UiTheme.FontSmall, UiTheme.Text);
            text.alignment = TextAlignmentOptions.Center;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            text.raycastTarget = false;
        }

        private static string FormatWaitTime(double seconds)
        {
            if (seconds < 60) return $"{seconds:F0}s";
            if (seconds < 3600) return $"{(int)(seconds / 60)}m {(int)(seconds % 60)}s";
            if (seconds < 86400) return $"{(int)(seconds / 3600)}h {(int)((seconds % 3600) / 60)}m";
            return $"{(int)(seconds / 86400)}d {(int)((seconds % 86400) / 3600)}h";
        }

        /// <summary>
        /// Map body id to its role name from docs/06-terminology.md §3.
        /// </summary>
        internal static string GetBodyRoleName(int bodyId)
        {
            switch (bodyId)
            {
                case 1: return "the star";
                case 2: return "the inner scorched world";
                case 3: return "the veiled world";
                case 4: return "the veiled world's captured moon";
                case 5: return "the home body";
                case 6: return "the home body's major moon";
                case 7: return "the home body's minor moon";
                case 8: return "the rust world";
                case 9: return "the rust world's moon";
                case 10: return "the lone belt world";
                case 11: return "the ocean moon";
                case 12: return "the ice moon";
                case 13: return "the great moon";
                case 14: return "the tumbling moon";
                case 15: return "the polar moon";
                default: return "body " + bodyId;
            }
        }
    }
}
