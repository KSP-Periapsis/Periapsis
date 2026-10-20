// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Per-part deploy animation binding (plan 074, docs/21 §2.1). Reads the clip name and anchor
/// transform from the part's MODULE nodes. Two shapes:
/// <list type="bullet">
/// <item>Panel/antenna/radiator: <c>ModuleDeployableSolarPanel</c>, <c>ModuleDeployableAntenna</c>,
/// <c>ModuleDeployableRadiator</c> → clip from <c>animationName</c>. The clip is carried by the
/// model's root or by the <c>pivotName</c> transform; the anchor is resolved at presentation time
/// from the clip's owner path.</item>
/// <item>Wheel deployment: <c>ModuleWheelDeployment</c> → clip from <c>animationStateName</c>,
/// anchor from <c>animationTrfName</c>, deployed clip time from <c>deployedPosition</c> (0 or 1).
/// </item>
/// </list>
/// A part with no deploy module, or a static panel whose module has no <c>animationName</c>, is
/// absent from the result. A named clip that does not exist in the model is not an error here —
/// the presenter logs it once and attaches nothing (docs/21 §2.2).
/// </summary>
public static class DeployAnimationData
{
    /// <summary>Module names that carry a deploy animation via <c>animationName</c>.</summary>
    private static readonly HashSet<string> AnimatedDeployModules = new(StringComparer.Ordinal)
    {
        "ModuleDeployableSolarPanel",
        "ModuleDeployableAntenna",
        "ModuleDeployableRadiator",
    };

    /// <summary>Module name for generic open/close animations (bays, shields, ports; plan 193).</summary>
    public const string AnimateGenericModule = "ModuleAnimateGeneric";

    /// <summary>Module name for wheel deployment.</summary>
    public const string WheelDeploymentModule = "ModuleWheelDeployment";

    /// <summary>
    /// Build a part-name-keyed map of deploy animation specs. Parts with no deploy module, or
    /// whose module has no clip name, are absent.
    /// </summary>
    public static IReadOnlyDictionary<string, DeployAnimationSpec> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var dict = new Dictionary<string, DeployAnimationSpec>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (TryParse(part, out var spec) && spec is not null)
                dict[part.JoinKey] = spec.Value;
        }
        return dict;
    }

    /// <summary>
    /// Try to read a deploy animation spec from a part definition. Returns false when the part
    /// has no deploy module or the module has no clip name.
    /// </summary>
    public static bool TryParse(PartDefinition part, out DeployAnimationSpec? spec)
    {
        Guard.ThrowIfNull(part);
        spec = null;

        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;

            var names = node.GetValues("name");
            if (names.Count == 0)
                continue;

            var moduleName = names[0].Trim();

            // Panel / antenna / radiator: animationName → clip.
            if (AnimatedDeployModules.Contains(moduleName))
            {
                var clipVals = node.GetValues("animationName");
                if (clipVals.Count == 0 || string.IsNullOrWhiteSpace(clipVals[0]))
                    continue;

                // Tracking spec (plan 074 Block D): isTracking absent or true → tracks;
                // trackingSpeed > 0 → tracks (radiators).
                var isTracking = true; // default for deployable panels
                var trackVals = node.GetValues("isTracking");
                if (trackVals.Count > 0
                    && string.Equals(trackVals[0].Trim(), "false", StringComparison.OrdinalIgnoreCase))
                    isTracking = false;

                double trackingSpeed = 0;
                var speedVals = node.GetValues("trackingSpeed");
                if (speedVals.Count > 0
                    && double.TryParse(speedVals[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var spd))
                    trackingSpeed = spd;

                // Radiators use trackingSpeed > 0; panels/antennas use isTracking.
                bool tracks = moduleName == "ModuleDeployableRadiator"
                    ? trackingSpeed > 0
                    : isTracking;

                spec = new DeployAnimationSpec(
                    clipVals[0].Trim(),
                    AnchorTransformName: null,
                    DeployedPosition: 1.0,
                    IsWheelDeployment: false,
                    TracksSun: tracks,
                    TrackingSpeed: trackingSpeed,
                    PivotName: node.GetValues("pivotName") is { Count: > 0 } pv && !string.IsNullOrWhiteSpace(pv[0])
                        ? pv[0].Trim()
                        : null);
                return true;
            }

            // Generic animation (plan 193): animationName → clip, clip time = sim fraction (animTime), no sun tracking.
            if (string.Equals(moduleName, AnimateGenericModule, StringComparison.Ordinal))
            {
                var clipVals = node.GetValues("animationName");
                if (clipVals.Count == 0 || string.IsNullOrWhiteSpace(clipVals[0]))
                    continue;
                spec = new DeployAnimationSpec(
                    clipVals[0].Trim(),
                    AnchorTransformName: null,
                    DeployedPosition: 1.0,
                    IsWheelDeployment: false,
                    TracksSun: false,
                    TrackingSpeed: 0);
                return true;
            }

            // Plan 412: a boom-style deployable (the magnetometer) names its clip the same way; clip time is the sim fraction.
            if (string.Equals(moduleName, "ModuleDeployablePart", StringComparison.Ordinal))
            {
                var clipVals = node.GetValues("animationName");
                if (clipVals.Count == 0 || string.IsNullOrWhiteSpace(clipVals[0]))
                    continue;
                spec = new DeployAnimationSpec(
                    clipVals[0].Trim(),
                    AnchorTransformName: null,
                    DeployedPosition: 1.0,
                    IsWheelDeployment: false,
                    TracksSun: false,
                    TrackingSpeed: 0);
                return true;
            }

            // Telescopic ladder (plan 214): the module's clip is named for retracting, so clip time 0 is the extended
            // pose [P] (docs/28 §5) and the deployed position is 0, like a wheel clip named for stowing.
            if (string.Equals(moduleName, LadderData.RetractableModuleName, StringComparison.Ordinal))
            {
                var clipVals = node.GetValues(LadderData.ClipNameKey);
                if (clipVals.Count == 0 || string.IsNullOrWhiteSpace(clipVals[0]))
                    continue;
                spec = new DeployAnimationSpec(
                    clipVals[0].Trim(),
                    AnchorTransformName: null,
                    DeployedPosition: 0.0,
                    IsWheelDeployment: false,
                    TracksSun: false,
                    TrackingSpeed: 0);
                return true;
            }

            // Wheel deployment: animationStateName → clip, animationTrfName → anchor,
            // deployedPosition → clip time of deployed state.
            if (string.Equals(moduleName, WheelDeploymentModule, StringComparison.Ordinal))
            {
                var clipVals = node.GetValues("animationStateName");
                var anchorVals = node.GetValues("animationTrfName");
                if (clipVals.Count == 0 || string.IsNullOrWhiteSpace(clipVals[0]))
                    continue;

                double deployedPosition = 1.0;
                var posVals = node.GetValues("deployedPosition");
                if (posVals.Count > 0
                    && double.TryParse(posVals[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var dp))
                    deployedPosition = dp;

                spec = new DeployAnimationSpec(
                    clipVals[0].Trim(),
                    AnchorTransformName: anchorVals.Count > 0 ? anchorVals[0].Trim() : null,
                    DeployedPosition: deployedPosition,
                    IsWheelDeployment: true,
                    TracksSun: false,
                    TrackingSpeed: 0);
                return true;
            }
        }

        // Surface drill (plan 208): the animation group's deploy clip; clip time = sim fraction (deployed = 1) [H].
        if (AnimationGroupData.ReadPart(part) is { IsDrillDeploy: true } group)
        {
            spec = new DeployAnimationSpec(
                group.DeployAnimationName!,
                AnchorTransformName: null,
                DeployedPosition: 1.0,
                IsWheelDeployment: false,
                TracksSun: false,
                TrackingSpeed: 0);
            return true;
        }

        return false;
    }
}

/// <summary>
/// Per-part deploy animation specification (plan 074). Immutable value type.
/// </summary>
/// <param name="ClipName">The clip name to look up in the model's animation chunks.</param>
/// <param name="AnchorTransformName">
/// For wheel deployment: the transform that carries the clip (docs/21 §2.1, <c>animationTrfName</c>).
/// For panel/antenna/radiator: null — the clip's owner path from the model determines the anchor.
/// </param>
/// <param name="DeployedPosition">
/// Clip time of the deployed state. 1 when the clip is named as deploying, 0 when named as stowing
/// (docs/21 §3.3). Clip time for a deploy fraction <c>f</c> is <c>f</c> when this is 1, and
/// <c>1 − f</c> when this is 0.
/// </param>
/// <param name="IsWheelDeployment">True when this spec came from <c>ModuleWheelDeployment</c>.</param>
/// <param name="TracksSun">
/// True when the part tracks the sun while fully extended (plan 074 Block D). Panels track when
/// <c>isTracking</c> is not false; radiators track when <c>trackingSpeed</c> &gt; 0; antennas never.
/// </param>
/// <param name="TrackingSpeed">
/// Tracking rotation rate in rad/s (radiators: from cfg; panels: our choice, [H]).
/// </param>
/// <param name="PivotName">
/// The module's <c>pivotName</c>, the transform sun tracking turns (docs/21 §3.2), or null. None of the
/// stock deployable panels names one (docs/21 §6.1).
/// </param>
public readonly record struct DeployAnimationSpec(
    string ClipName,
    string? AnchorTransformName,
    double DeployedPosition,
    bool IsWheelDeployment,
    bool TracksSun,
    double TrackingSpeed,
    string? PivotName = null);
