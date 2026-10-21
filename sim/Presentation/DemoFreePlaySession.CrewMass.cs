// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 471: a person seated in a part weighs what <c>Physics.cfg</c> says (<c>kerbalCrewMass</c>, 45 kg in the install) and the part carries it: the vessel's mass, its
/// centre of mass and its moment of inertia (all weighted by the part masses) include the crew. [C] for the key and its comment ("not used on EVA"); [H] that the original
/// also takes <c>perSeatReduction</c> off a crewable part's config mass (a full crew would then weigh what the config says): applied since plan 475 (the owner's Munsplorer
/// reading), so <c>CraftAssemblyPart.CrewMassKg</c> is signed: people x unit minus seats x the reduction, [P]; every seat takes <c>perSeatReduction</c>, <c>perCommandSeatReduction</c> is not used on parts.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private IReadOnlyList<CraftAssemblyPart>? _crewMassParts;
    private IReadOnlyDictionary<string, IReadOnlyList<string>>? _crewMassCrew;
    private int _crewMassVessel = -1;

    /// <summary>What one seated person weighs, kg: the config's <c>kerbalCrewMass</c>; 0 when the session has no physics config.</summary>
    public double CrewMemberMassKg =>
        _physicsConfig is { KerbalCrewMassTonnes: > 0 } config ? Units.MassUnits.TonnesToKg(config.KerbalCrewMassTonnes) : 0.0;

    /// <summary>
    /// Makes each part of the primary vessel carry the mass of the people seated in it (<see cref="CraftAssemblyPart.CrewMassKg"/>): when somebody boarded, left or was lost, the
    /// parts, the inventory's dry mass and the physics state's mass change by the same amount, and the vessel keeps its place when the centre of mass moves. Cheap when nothing
    /// changed (the part list and the crew are the same objects as at the last look). An EVA person is not seated in a part and is left alone. True when something changed.
    /// </summary>
    internal bool SyncCrewMass()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return false;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.Kind == VesselKind.Eva || entry.AssemblyParts is not { Count: > 0 } old || entry.Inventory is not ResourceInventory inv)
            return false;
        var crew = entry.Crew;
        if (_crewMassVessel == PrimaryVesselIndex && ReferenceEquals(_crewMassParts, old) && ReferenceEquals(_crewMassCrew, crew))
            return false;

        var unit = CrewMemberMassKg;
        var perSeat = _physicsConfig?.PerSeatReductionTonnes ?? 0.0;
        var reduces = _partCatalogueByName is not null && perSeat > 0;
        List<CraftAssemblyPart>? fresh = null;
        var deltaKg = 0.0;
        for (var i = 0; i < old.Count; i++)
        {
            var part = old[i];
            var want = crew is not null && crew.TryGetValue(part.PartInstanceId, out var names) ? names.Count * unit : 0.0;
            if (reduces && _partCatalogueByName!.TryGetValue(part.PartName, out var def))
                want -= Units.MassUnits.TonnesToKg(PartCrewCapacity.SeatReductionTonnes(def, perSeat)); // plan 475: each seat takes its reduction off the config mass, filled or not
            var diff = want - part.CrewMassKg;
            if (System.Math.Abs(diff) < 1e-9)
            {
                fresh?.Add(part);
                continue;
            }
            if (fresh is null)
            {
                fresh = new List<CraftAssemblyPart>(old.Count);
                for (var j = 0; j < i; j++)
                    fresh.Add(old[j]);
            }
            var mass = (part.MassKg ?? 0.0) + diff;
            fresh.Add(part with { MassKg = mass > 0 ? mass : null, CrewMassKg = want });
            deltaKg += diff;
        }

        _crewMassVessel = PrimaryVesselIndex;
        _crewMassCrew = crew;
        if (fresh is null)
        {
            _crewMassParts = old;
            return false;
        }

        PartListLineage.DerivedByMass(fresh, old);
        var dry = inv.DryMassKg + deltaKg;
        if (dry > 0)
            World.ReplaceInventory(PrimaryVesselIndex, inv.WithDryMassKg(dry));
        if (_flight is { Mode: FlightMode.Physics } && _flight.ActivePhysics is { } phys && phys.Mass + deltaKg > 0)
            _flight = _flight.WithPhysics(phys with { Mass = phys.Mass + deltaKg });
        _crewMassParts = fresh;
        CommitFreshPrimaryParts(old, fresh);
        return true;
    }
}
