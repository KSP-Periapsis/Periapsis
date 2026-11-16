// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 228 (reworking plan 227): per-wheel steering from the craft's own fields. They live on
/// <see cref="WorldVessel.WheelSteerEnabled"/>, <see cref="WorldVessel.WheelSteerInvert"/> and
/// <see cref="WorldVessel.WheelSteerAutoAdjust"/> (sparse, part id to bool; absent is the default);
/// <see cref="RebuildContactElements"/> reads them every step, so a change takes effect on the next step.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>Toggle a steerable wheel's <c>steeringEnabled</c> (plan 228).</summary>
    public const string ActionToggleWheelSteering = "ToggleWheelSteering";

    /// <summary>Toggle a steerable wheel's <c>steeringInvert</c> (plan 228).</summary>
    public const string ActionToggleWheelSteerDirection = "ToggleWheelSteerDirection";

    /// <summary>Whether a part is a wheel that can steer, so it has steering settings (plan 228).</summary>
    public bool IsSteerableWheel(int vesselIndex, string partInstanceId) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count
        && _wheelsByPartName is not null
        && TryFindPart(World.Vessels[vesselIndex], partInstanceId, out var part)
        && part.PartName is { } name
        && _wheelsByPartName.TryGetValue(name, out var spec)
        && WheelSteering.IsSteerable(spec);

    /// <summary>A wheel's <c>steeringEnabled</c>; when unset, True for a wheel ahead of the wheelbase midpoint and False behind it (<see cref="WheelSteering.DefaultEnabled"/>).</summary>
    public bool WheelSteeringEnabled(int vesselIndex, string partInstanceId) =>
        vesselIndex < 0 || vesselIndex >= World.Vessels.Count
        || WheelSteering.Flag(World.Vessels[vesselIndex].WheelSteerEnabled, partInstanceId, WheelSteeringDefaultEnabled(vesselIndex, partInstanceId));

    private bool WheelSteeringDefaultEnabled(int vesselIndex, string partInstanceId) =>
        WheelSteering.DefaultEnabled(WheelFootAlongNose(vesselIndex, partInstanceId), WheelSteerReference(vesselIndex));

    /// <summary>A wheel's <c>steeringInvert</c> (False when unset).</summary>
    public bool WheelSteeringInverted(int vesselIndex, string partInstanceId) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count
        && WheelSteering.Flag(World.Vessels[vesselIndex].WheelSteerInvert, partInstanceId, false);

    /// <summary>A wheel's <c>autoSteeringAdjust</c>: the craft's value, else the part config's, else True.</summary>
    public bool WheelAutoSteeringAdjust(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return true;
        var fallback = true;
        if (_wheelsByPartName is not null && TryFindPart(World.Vessels[vesselIndex], partInstanceId, out var part)
            && part.PartName is { } name && _wheelsByPartName.TryGetValue(name, out var spec))
            fallback = spec.AutoSteeringAdjust;
        return WheelSteering.Flag(World.Vessels[vesselIndex].WheelSteerAutoAdjust, partInstanceId, fallback);
    }

    /// <summary>
    /// The ahead/behind axis of a vessel in its body frame (plan 1732): the control nose when the steerable wheels spread along it, else body +Z
    /// (<see cref="WheelSteering.SteerAxis"/>). The positions are the non-leg wheels' parts relative to the centre of mass.
    /// </summary>
    public Vec3 WheelSteerAxis(int vesselIndex)
    {
        var nose = ControlFrame.Rotate(Vec3.UnitZ);
        var wheels = new List<Vec3>();
        if (vesselIndex >= 0 && vesselIndex < World.Vessels.Count && _wheelsByPartName is not null
            && World.Vessels[vesselIndex].AssemblyParts is { } parts)
        {
            var com = CraftAssembly.ComputeCom(parts);
            foreach (var p in parts)
                if (p.PartName is { } name && _wheelsByPartName.TryGetValue(name, out var spec) && spec.Kind != Periapsis.Data.Parts.WheelKind.Leg)
                    wheels.Add(CraftAssembly.AssemblyToBodyPosition(p.LocalPose.Position - com));
        }
        // Plan 1738: the controlled vessel's ahead axis starts from the controlling part's facing (the drive direction), the same one W drives along.
        return vesselIndex == PrimaryVesselIndex
            ? WheelSteering.AheadAxis(ControlDriveFacing, nose, wheels)
            : WheelSteering.SteerAxis(nose, wheels);
    }

    /// <summary>
    /// The steerable wheels that share a symmetry set with a wheel (plan 1732), the wheel itself first. A wheel with no set, or one whose set
    /// holds no other steerable wheel, is alone.
    /// </summary>
    private List<string> SteeringCounterparts(int vesselIndex, string partInstanceId)
    {
        var result = new List<string> { partInstanceId };
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { } parts
            || !TryFindPart(World.Vessels[vesselIndex], partInstanceId, out var self) || self.SymmetryGroupId is not { Length: > 0 } group)
            return result;
        foreach (var p in parts)
            if (!string.Equals(p.PartInstanceId, partInstanceId, StringComparison.Ordinal) && string.Equals(p.SymmetryGroupId, group, StringComparison.Ordinal)
                && IsSteerableWheel(vesselIndex, p.PartInstanceId))
                result.Add(p.PartInstanceId);
        return result;
    }

    /// <summary>
    /// The wheel's foot position along the nose (the control frame's +Z), relative to the centre of mass, in metres. The
    /// controlled vessel's value is the contact element's own anchor; otherwise the part origin stands in.
    /// </summary>
    public double WheelFootAlongNose(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex == PrimaryVesselIndex && _contactElements is { } elements)
        {
            foreach (var e in elements)
                if (string.Equals(e.PartId, partInstanceId, StringComparison.Ordinal))
                    return Vec3.Dot(e.AnchorVesselFrame, WheelSteerAxis(vesselIndex));
        }
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count
            || World.Vessels[vesselIndex].AssemblyParts is not { Count: > 0 } parts
            || !TryFindPart(World.Vessels[vesselIndex], partInstanceId, out var part))
            return 0.0;
        var com = CraftAssembly.ComputeCom(parts);
        return WheelSteering.FootAlongNose(part.LocalPose.Position, com, WheelSteerAxis(vesselIndex));
    }

    /// <summary>
    /// The ahead/behind reference along the nose, relative to the centre of mass: the midpoint of the wheelbase of every
    /// wheel on the vessel that is not a leg (see <see cref="WheelSteering.Reference"/>).
    /// </summary>
    public double WheelSteerReference(int vesselIndex)
    {
        var feet = new List<double>();
        if (vesselIndex >= 0 && vesselIndex < World.Vessels.Count && _wheelsByPartName is not null
            && World.Vessels[vesselIndex].AssemblyParts is { } parts)
            foreach (var p in parts)
                if (p.PartName is { } name && _wheelsByPartName.TryGetValue(name, out var spec)
                    && spec.Kind != Periapsis.Data.Parts.WheelKind.Leg)
                    feet.Add(WheelFootAlongNose(vesselIndex, p.PartInstanceId));
        return WheelSteering.Reference(feet);
    }

    /// <summary>The sign a wheel applies to the steering command now (-1, 0 or +1; plan 228).</summary>
    public double ResolvedWheelSteerSign(int vesselIndex, string partInstanceId) =>
        WheelSteering.Resolve(WheelSteeringEnabled(vesselIndex, partInstanceId), WheelSteeringInverted(vesselIndex, partInstanceId),
            WheelFootAlongNose(vesselIndex, partInstanceId), WheelAutoSteeringAdjust(vesselIndex, partInstanceId),
            WheelSteerReference(vesselIndex));

    /// <summary>The first button's label: <c>Steering: Enabled</c> or <c>Steering: Disabled</c>.</summary>
    public string WheelSteeringEnabledLabel(int vesselIndex, string partInstanceId) =>
        WheelSteeringEnabled(vesselIndex, partInstanceId) ? "Steering: Enabled" : "Steering: Disabled";

    /// <summary>The second button's label: <c>Direction: Normal</c> or <c>Direction: Inverted</c>.</summary>
    public string WheelSteeringDirectionLabel(int vesselIndex, string partInstanceId) =>
        WheelSteeringInverted(vesselIndex, partInstanceId) ? "Direction: Inverted" : "Direction: Normal";

    /// <summary>The part ids of every steerable wheel on a vessel, in assembly order.</summary>
    public IReadOnlyList<string> SteerableWheelIds(int vesselIndex)
    {
        var result = new List<string>();
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { } parts)
            return result;
        foreach (var p in parts)
            if (IsSteerableWheel(vesselIndex, p.PartInstanceId))
                result.Add(p.PartInstanceId);
        return result;
    }

    /// <summary>Set a wheel's <c>steeringEnabled</c> and <c>steeringInvert</c>. Null on success, or why not.</summary>
    public string? SetWheelSteering(int vesselIndex, string partInstanceId, bool enabled, bool inverted)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return "invalid vessel";
        if (!IsSteerableWheel(vesselIndex, partInstanceId))
            return "not a steerable wheel";
        var entry = World.Vessels[vesselIndex];
        // Plan 1732: the setting goes to the wheel's symmetry counterparts too (the original game's symmetry tweakables).
        IReadOnlyDictionary<string, bool>? enabledMap = entry.WheelSteerEnabled;
        IReadOnlyDictionary<string, bool>? invertMap = entry.WheelSteerInvert;
        foreach (var id in SteeringCounterparts(vesselIndex, partInstanceId))
        {
            enabledMap = WithExplicitFlag(enabledMap, id, enabled);
            invertMap = WithFlag(invertMap, id, inverted, false);
        }
        World.SetWheelSteering(vesselIndex, enabledMap, invertMap, entry.WheelSteerAutoAdjust);
        return null;
    }

    /// <summary>Flip a wheel's <c>steeringEnabled</c>. Null on success.</summary>
    public string? ToggleWheelSteeringEnabled(int vesselIndex, string partInstanceId) =>
        SetWheelSteering(vesselIndex, partInstanceId, !WheelSteeringEnabled(vesselIndex, partInstanceId),
            WheelSteeringInverted(vesselIndex, partInstanceId));

    /// <summary>Flip a wheel's <c>steeringInvert</c>. Null on success.</summary>
    public string? ToggleWheelSteerDirection(int vesselIndex, string partInstanceId) =>
        SetWheelSteering(vesselIndex, partInstanceId, WheelSteeringEnabled(vesselIndex, partInstanceId),
            !WheelSteeringInverted(vesselIndex, partInstanceId));

    /// <summary>A map with one flag set as stated, kept even when it equals the position default (plan 808: the player's choice stays when the wheelbase changes).</summary>
    private static IReadOnlyDictionary<string, bool> WithExplicitFlag(IReadOnlyDictionary<string, bool>? map, string id, bool value)
    {
        var dict = map is not null
            ? new Dictionary<string, bool>(map, StringComparer.Ordinal)
            : new Dictionary<string, bool>(StringComparer.Ordinal);
        dict[id] = value;
        return dict;
    }

    /// <summary>A sparse map with one flag set: removed when it equals the default, so a default wheel is absent.</summary>
    private static IReadOnlyDictionary<string, bool>? WithFlag(IReadOnlyDictionary<string, bool>? map, string id, bool value, bool fallback)
    {
        var dict = map is not null
            ? new Dictionary<string, bool>(map, StringComparer.Ordinal)
            : new Dictionary<string, bool>(StringComparer.Ordinal);
        if (value == fallback)
            dict.Remove(id);
        else
            dict[id] = value;
        return dict.Count > 0 ? dict : null;
    }
}
