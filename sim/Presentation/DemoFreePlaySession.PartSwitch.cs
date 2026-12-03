// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1390: a launched vessel's parts that are set to a part switch subtype (<c>ModuleB9PartSwitch</c>): the tables the session keeps by part name (dry mass, solar panels) are built for the default
/// subtypes, so a part set to another one is filed under its bound name (<see cref="CraftAssemblyPart.BoundName"/>) as well, and a module whose <c>switchInFlight</c> is true can change its subtype on the vessel
/// (<see cref="SwitchB9Subtype"/>).
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>A part switch action's id is this prefix, the module's id, <see cref="PartWindowModel.B9ActionSeparator"/> and the subtype's name.</summary>
    public const string ActionB9Prefix = "b9:";

    private void AddB9SwitchActions(List<PartAction> actions, CraftAssemblyPart part, bool isControlled)
    {
        if (part.PartName is null || _partCatalogueByName is null || !_partCatalogueByName.TryGetValue(part.PartName, out var def) || def.B9Modules.Count == 0)
            return;
        var bound = part.BoundDefinition(def);
        var localization = Periapsis.Data.Localization.LocalizationDictionary.Ambient;
        foreach (var module in def.B9Modules)
        {
            if (!module.SwitchInFlight || module.Subtypes.Count < 2)
                continue;
            var current = bound.B9State is { } state && state.Chosen.TryGetValue(module.ModuleId, out var name) ? name : null;
            foreach (var subtype in module.Subtypes)
            {
                var chosen = string.Equals(subtype.Name, current, StringComparison.Ordinal);
                actions.Add(new PartAction(ActionB9Prefix + module.ModuleId + PartWindowModel.B9ActionSeparator + subtype.Name,
                    PartWindowModel.B9ModuleLabel(module, localization) + ": " + PartWindowModel.B9SubtypeLabel(subtype, localization) + (chosen ? " (set)" : ""),
                    isControlled && !chosen, chosen ? "already set" : isControlled ? null : ActionText.NotControlled));
            }
        }
    }

    private string? ExecuteB9Action(int vesselIndex, string partInstanceId, string actionId)
    {
        if (vesselIndex != PrimaryVesselIndex)
            return "actions only on controlled vessel";
        var rest = actionId.Substring(ActionB9Prefix.Length);
        var at = rest.IndexOf(PartWindowModel.B9ActionSeparator);
        return at < 0 ? "a part switch action names a module and a subtype" : SwitchB9Subtype(partInstanceId, rest.Substring(0, at), rest.Substring(at + 1));
    }

    private Dictionary<string, double>? _dryMassTable;
    private IReadOnlyList<CraftAssemblyPart>? _boundDryMassFor;

    /// <summary>Adds the dry mass of each part of <paramref name="parts"/> that is set to a non-default subtype to the by-name table, under its bound name (a lookup by name then takes it first).</summary>
    private void RegisterBoundDryMass(IReadOnlyList<CraftAssemblyPart>? parts)
    {
        if (parts is null || _dryMassTable is null || _partCatalogueByName is null || ReferenceEquals(_boundDryMassFor, parts))
            return;
        _boundDryMassFor = parts;
        foreach (var part in parts)
        {
            if (part.KeptModules is null || part.PartName is null || !_partCatalogueByName.TryGetValue(part.PartName, out var def) || B9PartSwitch.ChoicesOf(part.KeptModules) is null)
                continue;
            var key = part.BoundName;
            if (!_dryMassTable.ContainsKey(key) && Units.MassUnits.PartMassKg(part.BoundDefinition(def)) is { } kg)
                _dryMassTable[key] = kg;
        }
    }

    private static readonly ConditionalWeakTable<IReadOnlyList<CraftAssemblyPart>, IReadOnlyDictionary<string, SolarPanelEntry>> SolarOverlays = new();

    /// <summary>The by-part-name solar panel table with the panels of the parts' bound subtypes added under their bound names (the table itself when no part is set to a non-default subtype).</summary>
    private IReadOnlyDictionary<string, SolarPanelEntry> SolarFor(IReadOnlyList<CraftAssemblyPart>? parts)
    {
        var baseMap = _solarPanelsByPartName ?? EmptySolarPanelDict;
        if (parts is null || _partCatalogueByName is null)
            return baseMap;
        return SolarOverlays.GetValue(parts, list =>
        {
            Dictionary<string, SolarPanelEntry>? extra = null;
            foreach (var part in list)
            {
                if (part.KeptModules is null || part.PartName is null || !_partCatalogueByName.TryGetValue(part.PartName, out var def) || B9PartSwitch.ChoicesOf(part.KeptModules) is null)
                    continue;
                if (SolarPanelData.TryRead(part.BoundDefinition(def), out var entry))
                    (extra ??= new Dictionary<string, SolarPanelEntry>(baseMap, StringComparer.Ordinal))[part.BoundName] =
                        baseMap.TryGetValue(part.PartName, out var plain) && plain.PanelForwards is not null ? entry with { PanelForwards = plain.PanelForwards } : entry;
            }
            return extra ?? baseMap;
        });
    }

    /// <summary>
    /// Changes switcher module <paramref name="moduleId"/> of one part of the primary vessel to the subtype named <paramref name="subtypeName"/> (plan 1390 <b>[P]</b>, https://github.com/blowfishpro/B9PartSwitch/wiki:
    /// only a module with <c>switchInFlight = True</c>). The part keeps the choice in its kept module node, weighs the new subtype's dry mass, and holds the new subtype's tanks: a resource it held before keeps its
    /// fill fraction, a new one starts at the subtype's amount, one the subtype no longer holds is gone with its mass. Returns null when it ran, else why not.
    /// </summary>
    public string? SwitchB9Subtype(string partInstanceId, string moduleId, string subtypeName)
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return "no vessel";
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.AssemblyParts is not { Count: > 0 } old || entry.Inventory is not ResourceInventory inv || _partCatalogueByName is null)
            return "no vessel parts";
        if (!TryFindPart(entry, partInstanceId, out var part) || part.PartName is null || !_partCatalogueByName.TryGetValue(part.PartName, out var def))
            return "no such part";
        B9SwitchModule? module = null;
        foreach (var candidate in def.B9Modules)
            if (string.Equals(candidate.ModuleId, moduleId, StringComparison.Ordinal))
                module = candidate;
        if (module is null)
            return "the part has no part switch " + moduleId;
        if (!module.SwitchInFlight)
            return "the part switch " + moduleId + " cannot change in flight";
        B9Subtype? wanted = null;
        foreach (var subtype in module.Subtypes)
            if (string.Equals(subtype.Name, subtypeName, StringComparison.Ordinal))
                wanted = subtype;
        if (wanted is null)
            return "the part switch " + moduleId + " has no subtype " + subtypeName;

        var oldBound = part.BoundDefinition(def);
        var newKept = B9PartSwitch.WithChoice(part.KeptModules, moduleId, wanted);
        var newBound = def.WithSavedB9(newKept);
        if (ReferenceEquals(oldBound, newBound))
            return null;

        // The tanks: what the part held of the switcher's resources is replaced by what the new subtype holds.
        var managed = def.B9ManagedResources;
        var specs = CraftResourceBuilder.ParseResourceNodes(newBound.SourceNode);
        var tanks = new List<ResourceTank>(inv.Tanks.Count + specs.Count);
        var before = new Dictionary<string, double>(StringComparer.Ordinal);
        var removedKg = 0.0;
        var insertAt = -1;
        foreach (var tank in inv.Tanks)
        {
            if (string.Equals(tank.OwnerPartInstanceId, partInstanceId, StringComparison.Ordinal) && managed.Contains(tank.Definition.Name))
            {
                if (insertAt < 0)
                    insertAt = tanks.Count;
                before[tank.Definition.Name] = tank.MaxAmount > 0 ? tank.Amount / tank.MaxAmount : 0.0;
                removedKg += tank.ContentsMassKg;
                continue;
            }
            tanks.Add(tank);
        }
        var added = new List<ResourceTank>();
        var addedKg = 0.0;
        foreach (var spec in specs)
        {
            if (!managed.Contains(spec.Name))
                continue;
            var density = _resourceDensities is not null && _resourceDensities.TryGetValue(spec.Name, out var d) ? d : CraftResourceBuilder.DefaultUnknownDensity;
            var amount = before.TryGetValue(spec.Name, out var fraction) ? spec.MaxAmount * fraction : spec.Amount;
            var tank = ResourceTank.Create(ResourceDefinition.Create(spec.Name, density), System.Math.Clamp(amount, 0.0, spec.MaxAmount), spec.MaxAmount, spec.Stage ?? part.Stage ?? 0, spec.FlowMode, ownerPartInstanceId: partInstanceId);
            added.Add(tank);
            addedKg += tank.ContentsMassKg;
        }
        tanks.InsertRange(insertAt < 0 ? tanks.Count : insertAt, added);

        var oldDryKg = Units.MassUnits.PartMassKg(oldBound) ?? 0.0;
        var newDryKg = Units.MassUnits.PartMassKg(newBound) ?? 0.0;
        var deltaKg = (newDryKg - oldDryKg) + (addedKg - removedKg);

        var fresh = new List<CraftAssemblyPart>(old.Count);
        foreach (var p in old)
        {
            if (!string.Equals(p.PartInstanceId, partInstanceId, StringComparison.Ordinal))
            {
                fresh.Add(p);
                continue;
            }
            // The part weighs the new subtype's dry mass, what its tanks hold now and the people seated in it (a part with no tank left is not touched by the live refresh).
            var mass = newDryKg - LiveMassRefresh.ReleasedKg(p, CradleKgByPartName()) + (inv.Tanks.Where(t => string.Equals(t.OwnerPartInstanceId, partInstanceId, StringComparison.Ordinal) && !managed.Contains(t.Definition.Name)).Sum(t => t.ContentsMassKg) + addedKg) + p.CrewMassKg;
            fresh.Add(p with { KeptModules = newKept, B9Key = Periapsis.Data.Parts.PartExtentKey.WithSize(newBound.B9ExtentKey, p.ModelScale), MassKg = mass > 0 ? mass : null });
        }

        var dry = inv.DryMassKg + (newDryKg - oldDryKg);
        World.ReplaceInventory(PrimaryVesselIndex, (dry > 0 ? inv.WithDryMassKg(dry) : inv).WithTanks(tanks));
        if (_flight is { Mode: FlightMode.Physics } && _flight.ActivePhysics is { } phys && phys.Mass + deltaKg > 0)
            _flight = _flight.WithPhysics(phys with { Mass = phys.Mass + deltaKg });
        RegisterBoundDryMass(fresh);
        CommitFreshPrimaryParts(old, fresh);
        RefreshLiveMass(force: true);
        RecomputeThrusterFromActivated();
        return null;
    }
}
