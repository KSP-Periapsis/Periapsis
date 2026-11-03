// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Parts.Modules;
using Periapsis.Sim.Craft;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1403: module state positions in the session (the generic animation-state hook of the module layer). A part whose registered module holds its engines until an animation has
/// played (<see cref="ModuleBehaviourRegistry.EngineHoldOf"/>, a deployable engine's shroud) has a position 0..1 here, integrated by <see cref="ModuleEngineDeploy"/>: toward 1 while the
/// engine is activated, toward 0 otherwise. An activated engine whose position is below the hold is left out of the activated set the thruster is built from (<see cref="WithoutHeldEngines"/>), so it burns nothing, shows no
/// plume and fires once the position reaches the hold. The positions go to the heads in <see cref="RenderPartSnapshot.ModuleState"/>.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private readonly Dictionary<string, double> _moduleStates = new(StringComparer.Ordinal);
    private readonly HashSet<string> _engineHeld = new(StringComparer.Ordinal);

    /// <summary>The module state position (0..1) of each part of the primary vessel that has one, by part instance id; read-only (snapshot, harness and tests).</summary>
    public IReadOnlyDictionary<string, double> ModuleStates => _moduleStates;

    /// <summary>The engines the primary vessel holds off now because their module's animation has not reached its wait position, by part instance id.</summary>
    public IReadOnlyCollection<string> EnginesHeldByAnimation => _engineHeld;

    // The activated set the thruster is built from: the engines held by their module's animation take no part (the set itself when nothing is held, no allocation).
    private HashSet<string>? WithoutHeldEngines(HashSet<string>? activated)
    {
        if (activated is null || _engineHeld.Count == 0)
            return activated;
        var rest = new HashSet<string>(activated, StringComparer.Ordinal);
        rest.ExceptWith(_engineHeld);
        return rest;
    }

    /// <summary>Plan 1447: the length in seconds of a model animation clip of a part (<c>partName</c>, clip name), or null when the model is not known; the head sets it from the models it has built. A deployable engine's shroud runs that long.</summary>
    public Func<string, string, double?>? ClipLengthSeconds { get; set; }

    private readonly Dictionary<string, double> _deploySeconds = new(StringComparer.Ordinal);

    // The seconds a full run of the part's deploy clip takes: the clip's length once the head knows it (kept), else the default.
    private double DeploySecondsOf(string partName, Periapsis.Data.Parts.PartDefinition definition)
    {
        if (_deploySeconds.TryGetValue(partName, out var known))
            return known;
        foreach (var spec in ModuleBehaviourRegistry.GlowDriversOf(definition))
        {
            if (spec.Kind != Periapsis.Data.Parts.GlowDriverKind.ModuleState)
                continue;
            if (ClipLengthSeconds?.Invoke(partName, spec.ClipName) is { } length && length > 1e-6)
            {
                _deploySeconds[partName] = length;
                return length;
            }
            break;
        }
        return ModuleEngineDeploy.Seconds;
    }

    private IReadOnlyDictionary<string, double>? ModuleStatesOfVessel(int vesselIndex) =>
        vesselIndex == PrimaryVesselIndex && _moduleStates.Count > 0 ? _moduleStates : null;

    private void StepModuleStates(IReadOnlyList<CraftAssemblyPart> assemblyParts, WorldVessel entry, double deltaTime)
    {
        if (_partCatalogueByName is null)
            return;
        var activated = entry.ActivatedPartIds;
        var changed = false;
        HashSet<string>? seen = null;
        foreach (var part in assemblyParts)
        {
            if (part.PartName is null || !_partCatalogueByName.TryGetValue(part.PartName, out var def) || ModuleBehaviourRegistry.EngineHoldOf(def) is not { } hold)
                continue;
            (seen ??= new HashSet<string>(StringComparer.Ordinal)).Add(part.PartInstanceId);
            var on = activated is not null && activated.Contains(part.PartInstanceId);
            // First sight of a part: an engine already running (a loaded flight) is open, the rest closed.
            var was = _moduleStates.TryGetValue(part.PartInstanceId, out var p) ? p : (on ? 1.0 : 0.0);
            var now = ModuleEngineDeploy.Step(was, on, deltaTime, DeploySecondsOf(part.PartName, def));
            _moduleStates[part.PartInstanceId] = now;
            var held = on && ModuleEngineDeploy.Holds(now, hold);
            if (held ? _engineHeld.Add(part.PartInstanceId) : _engineHeld.Remove(part.PartInstanceId))
                changed = true;
        }
        if (_moduleStates.Count > 0)
        {
            List<string>? gone = null;
            foreach (var id in _moduleStates.Keys)
                if (seen is null || !seen.Contains(id))
                    (gone ??= new List<string>()).Add(id);
            if (gone is not null)
                foreach (var id in gone)
                {
                    _moduleStates.Remove(id);
                    if (_engineHeld.Remove(id))
                        changed = true;
                }
        }
        if (changed)
            RecomputeThrusterFromActivated();
    }
}
