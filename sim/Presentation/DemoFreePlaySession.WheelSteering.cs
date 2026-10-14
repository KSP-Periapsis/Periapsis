// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 227: per-wheel steering direction. The setting lives on <see cref="WorldVessel.WheelSteerModes"/> (sparse,
/// part id to <see cref="WheelSteerMode"/> name, Auto absent); <see cref="RebuildContactElements"/> reads it every
/// step, so a change takes effect on the next step.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>Cycle a steerable wheel's steering mode: Auto, Normal, Inverted, Off (plan 227).</summary>
    public const string ActionCycleWheelSteering = "CycleWheelSteering";

    /// <summary>Whether a part is a wheel that can steer, so it has a steering setting (plan 227).</summary>
    public bool IsSteerableWheel(int vesselIndex, string partInstanceId) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count
        && _wheelsByPartName is not null
        && TryFindPart(World.Vessels[vesselIndex], partInstanceId, out var part)
        && part.PartName is { } name
        && _wheelsByPartName.TryGetValue(name, out var spec)
        && WheelSteering.IsSteerable(spec);

    /// <summary>A wheel's steering mode (Auto when unset or not a wheel).</summary>
    public WheelSteerMode WheelSteerModeOf(int vesselIndex, string partInstanceId) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count
            ? WheelSteering.Lookup(World.Vessels[vesselIndex].WheelSteerModes, partInstanceId)
            : WheelSteerMode.Auto;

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
                    return Vec3.Dot(e.AnchorVesselFrame, ControlFrame.Rotate(Vec3.UnitZ));
        }
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count
            || World.Vessels[vesselIndex].AssemblyParts is not { Count: > 0 } parts
            || !TryFindPart(World.Vessels[vesselIndex], partInstanceId, out var part))
            return 0.0;
        var com = CraftAssembly.ComputeCom(parts);
        return WheelSteering.FootAlongNose(part.LocalPose.Position, com, ControlFrame.Rotate(Vec3.UnitZ));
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

    /// <summary>The sign a wheel applies to the steering command now (-1, 0 or +1; plan 227).</summary>
    public double ResolvedWheelSteerSign(int vesselIndex, string partInstanceId) =>
        WheelSteering.Resolve(WheelSteerModeOf(vesselIndex, partInstanceId), WheelFootAlongNose(vesselIndex, partInstanceId),
            _wheelsByPartName is not null && TryFindPart(World.Vessels[vesselIndex], partInstanceId, out var part)
            && part.PartName is { } name && _wheelsByPartName.TryGetValue(name, out var spec) && spec.AutoSteeringAdjust,
            WheelSteerReference(vesselIndex));

    /// <summary>The button label: Auto shows what it resolves to, e.g. <c>Steering: Auto (inverted)</c>.</summary>
    public string WheelSteeringLabel(int vesselIndex, string partInstanceId)
    {
        var mode = WheelSteerModeOf(vesselIndex, partInstanceId);
        return mode == WheelSteerMode.Auto
            ? $"Steering: Auto ({WheelSteering.SignWord(ResolvedWheelSteerSign(vesselIndex, partInstanceId))})"
            : $"Steering: {mode}";
    }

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

    /// <summary>Set a wheel's steering mode. Null on success, or why not.</summary>
    public string? SetWheelSteerMode(int vesselIndex, string partInstanceId, WheelSteerMode mode)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return "invalid vessel";
        if (!IsSteerableWheel(vesselIndex, partInstanceId))
            return "not a steerable wheel";
        var entry = World.Vessels[vesselIndex];
        var dict = entry.WheelSteerModes is { } existing
            ? new Dictionary<string, string>(existing, StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
        if (mode == WheelSteerMode.Auto)
            dict.Remove(partInstanceId);
        else
            dict[partInstanceId] = mode.ToString();
        World.SetWheelSteerModes(vesselIndex, dict.Count > 0 ? dict : null);
        return null;
    }

    /// <summary>Move a wheel to the next steering mode (Auto, Normal, Inverted, Off, Auto). Null on success.</summary>
    public string? CycleWheelSteerMode(int vesselIndex, string partInstanceId) =>
        SetWheelSteerMode(vesselIndex, partInstanceId, WheelSteering.Next(WheelSteerModeOf(vesselIndex, partInstanceId)));
}
