// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Parts.Modules;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1464: the vertical-speed hold of a hover-assist module in the session (<see cref="ClimbHoldSpec"/>, plan 1525: the module is the mod's, found by <see cref="ModuleBehaviourRegistry.ClimbHoldOf"/>). A part whose hover switch is on has its engine driven by the hold instead of the main
/// throttle: <see cref="StampEngineSpool"/> asks <see cref="HoverTargetsOf"/> which parts hold, and gives each one's engine the throttle <see cref="ClimbHoldSpec.Throttle"/> of the vessel's climb rate
/// against its target (the engine's own spool rates smooth the on and off). The target lives in <see cref="_runtimeValues"/> (set by the part window's actions, not saved), the switch in the vessel's switch map.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The hover target (m/s) of each part of <paramref name="parts"/> whose hover switch is on, by part instance id; null when none is (no allocation then).</summary>
    private Dictionary<string, (double Target, ClimbHoldSpec Spec)>? HoverTargetsOf(IReadOnlyList<CraftAssemblyPart> parts, WorldVessel entry)
    {
        if (entry.ConverterStates is not { Count: > 0 } flags)
            return null;
        Dictionary<string, (double Target, ClimbHoldSpec Spec)>? found = null;
        foreach (var carrier in ModulePartsOf(parts))
            foreach (var behaviour in carrier.Behaviours)
            {
                if (ModuleBehaviourRegistry.ClimbHoldOf(behaviour.ModuleName) is not { } hold
                    || !flags.TryGetValue(ConverterKey.ModuleFlag(carrier.PartInstanceId, hold.ModuleName, hold.SwitchFlag), out var on) || !on)
                    continue;
                (found ??= new Dictionary<string, (double Target, ClimbHoldSpec Spec)>(StringComparer.Ordinal))[carrier.PartInstanceId] =
                    (_runtimeValues.TryGetValue((carrier.PartInstanceId, hold.ModuleName, hold.TargetKey), out var target) ? target : 0.0, hold);
            }
        return found;
    }

    /// <summary>The target climb rate (m/s) of a part's hover hold, or null when the part has no hold or it is off (harness and tests).</summary>
    public double? HoverTargetOf(string partInstanceId)
    {
        if (World.Vessels.Count <= PrimaryVesselIndex || World.Vessels[PrimaryVesselIndex] is not { AssemblyParts: { } parts } entry)
            return null;
        return HoverTargetsOf(parts, entry) is { } targets && targets.TryGetValue(partInstanceId, out var hold) ? hold.Target : null;
    }

    /// <summary>True while a part of the primary vessel holds hover with its engine activated: the step runs the powered path even at zero throttle, as for a throttle-locked engine.</summary>
    private bool HoverEngineActive()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return false;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.ConverterStates is not { Count: > 0 } || entry.ActivatedPartIds is not { Count: > 0 } activated || entry.AssemblyParts is not { } parts)
            return false;
        if (HoverTargetsOf(parts, entry) is not { } targets)
            return false;
        foreach (var id in targets.Keys)
            if (activated.Contains(id))
                return true;
        return false;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<CraftAssemblyPart>, string[]> SpinnerPartTables = new();
    private readonly List<string> _spinScalarParts = new();

    /// <summary>
    /// Plan 1464: writes the scalars a rotor spinner reads (<see cref="Periapsis.Data.Parts.ModuleScalarIds.EngineRunning"/>, <see cref="Periapsis.Data.Parts.ModuleScalarIds.EngineThrust"/>) for each part of the primary vessel that
    /// has a <see cref="PropSpinSpec"/>: running while the part's engine is activated and not held, thrust the engine's output while it burns. The heads turn the rotors from them.
    /// </summary>
    private void RefreshSpinScalars()
    {
        foreach (var stale in _spinScalarParts)
            if (_moduleScalars.TryGetValue(stale, out var old) && old is Dictionary<string, double> own)
            {
                own.Remove(Periapsis.Data.Parts.ModuleScalarIds.EngineRunning);
                own.Remove(Periapsis.Data.Parts.ModuleScalarIds.EngineThrust);
                own.Remove(Periapsis.Data.Parts.ModuleScalarIds.EngineRpm);
            }
        _spinScalarParts.Clear();
        if (_partCatalogueByName is not { } catalogue || World.Vessels.Count <= PrimaryVesselIndex || World.Vessels[PrimaryVesselIndex] is not { AssemblyParts: { Count: > 0 } parts } entry)
            return;
        var spinners = SpinnerPartTables.GetValue(parts, list =>
        {
            List<string>? found = null;
            foreach (var part in list)
                if (part.PartName is { } name && catalogue.TryGetValue(name, out var def) && ModuleBehaviourRegistry.PropSpinsOf(part.BoundDefinition(def)).Count > 0)
                    (found ??= new List<string>()).Add(part.PartInstanceId);
            return found is null ? Array.Empty<string>() : found.ToArray();
        });
        if (spinners.Length == 0)
            return;
        var activated = entry.ActivatedPartIds;
        foreach (var id in spinners)
        {
            var running = activated is not null && activated.Contains(id) && !_engineHeld.Contains(id);
            var thrust = 0.0;
            if (running && _burningEnginePartIds.Contains(id))
            {
                var limit = entry.ThrustLimits is { } limits && limits.TryGetValue(id, out var l) ? System.Math.Clamp(l, 0.0, 1.0) : 1.0;
                thrust = EngineOutputFraction(id) ?? System.Math.Clamp(_controls.Throttle, 0.0, 1.0) * limit;
            }
            if (!_moduleScalars.TryGetValue(id, out var existing) || existing is not Dictionary<string, double> own)
                _moduleScalars[id] = own = new Dictionary<string, double>(StringComparer.Ordinal);
            own[Periapsis.Data.Parts.ModuleScalarIds.EngineRunning] = running ? 1.0 : 0.0;
            own[Periapsis.Data.Parts.ModuleScalarIds.EngineThrust] = thrust;
            if (_engineRpm.TryGetValue(id, out var rotorSpeed))
                own[Periapsis.Data.Parts.ModuleScalarIds.EngineRpm] = rotorSpeed; // plan 1484
            else
                own.Remove(Periapsis.Data.Parts.ModuleScalarIds.EngineRpm);
            _spinScalarParts.Add(id);
        }
    }

    /// <summary>The primary vessel's climb rate over the ground (m/s, positive up): the radial part of its velocity relative to the surface (the flight data's vertical speed).</summary>
    private double PrimaryClimbRate()
    {
        if (!TryGetPrimaryRelativeState(out var state, out var body))
            return 0.0;
        var relative = body.RotationPeriod.HasValue ? state.Velocity - BodyFixedFrame.SurfaceVelocity(state.Position, body.RotationPeriod.Value) : state.Velocity;
        var distance = state.Position.Magnitude;
        return distance > 0.0 ? Periapsis.Sim.Math.Vec3.Dot(relative, state.Position) / distance : 0.0;
    }
}
