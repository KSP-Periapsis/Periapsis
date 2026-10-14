// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using TMPro;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration.Tools
{
    /// <summary>
    /// Docking tool (plan 077 Block C): the "orbit pair", "place target" and "dock" actions that
    /// used to sit over the instrument panel, plus the target, its distance and closing speed, and
    /// the last failure reason. Badge: distance to the target when one is set.
    /// </summary>
    public static class DockingTool
    {
        public const string Id = "docking";

        public static UiToolDefinition Create(DemoFreePlayHost host)
        {
            TextMeshProUGUI targetLabel = null;
            TextMeshProUGUI failureLabel = null;

            return new UiToolDefinition
            {
                Id = Id,
                Label = "dock",
                Glyph = "+",
                BuildContent = container =>
                {
                    var row = UiKit.ButtonRow(container, "Actions");
                    UiKit.Button(row, "OrbitPairBtn", "orbit pair").onClick.AddListener(() =>
                    {
                        if (host != null) host.SpawnOrbitalDockingPair();
                    });
                    UiKit.Button(row, "PlaceTargetBtn", "place target").onClick.AddListener(() =>
                    {
                        if (host != null && host.Session != null) host.Session.SpawnDockingTarget();
                    });
                    UiKit.Button(container, "DockBtn", "dock").onClick.AddListener(() =>
                    {
                        if (host != null && host.Session != null) host.Session.TryDockWithTarget();
                    });

                    UiKit.Divider(container);
                    targetLabel = UiKit.Label(container, "Target", "no target",
                        UiTheme.FontSmall, UiTheme.Text, TextAlignmentOptions.MidlineLeft);
                    failureLabel = UiKit.Label(container, "Failure", "",
                        UiTheme.FontSmall, UiTheme.Warning, TextAlignmentOptions.MidlineLeft);
                },
                Refresh = container =>
                {
                    var session = host != null ? host.Session : null;
                    if (session == null || targetLabel == null) return;

                    if (session.TargetVesselIndex is int target)
                    {
                        var snapshot = session.BuildFlightHudSnapshot();
                        var dist = snapshot?.TargetDistanceMetres;
                        var speed = snapshot?.TargetRelativeSpeedMetresPerSecond;
                        targetLabel.text = "target: vessel " + target
                            + (dist.HasValue ? "  " + FlightToolFormat.Distance(dist.Value) : "")
                            + (speed.HasValue ? "  " + speed.Value.ToString("F1") + " m/s" : "");
                    }
                    else
                    {
                        targetLabel.text = "no target";
                    }

                    var reason = session.LastDockFailureReason;
                    failureLabel.text = string.IsNullOrEmpty(reason) ? "" : reason;
                },
                GetBadge = () =>
                {
                    var session = host != null ? host.Session : null;
                    if (session == null || session.TargetVesselIndex == null) return "";
                    var dist = session.BuildFlightHudSnapshot()?.TargetDistanceMetres;
                    return dist.HasValue ? FlightToolFormat.Distance(dist.Value) : "";
                },
            };
        }
    }
}
