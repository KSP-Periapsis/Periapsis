// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 1582: the tracking station's "clear all debris": which vessels it takes and the removal, through the same remover as Terminate.</summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// The indices (ascending) of the vessels "clear all debris" removes: a craft typed Debris, with nobody aboard and no command part (pod, probe core), that
    /// Terminate offers and that is not a stranded rescue vessel. A part the catalogue does not know counts as a possible command part, so the vessel is kept.
    /// </summary>
    public IReadOnlyList<int> DebrisToClear()
    {
        var result = new List<int>();
        foreach (var row in VesselList())
        {
            if (row.Kind != VesselKind.Craft || row.Stranded || TrackingStationRules.Terminate(row) is not null)
                continue;
            if (row.Index < 0 || row.Index >= World.Vessels.Count)
                continue;
            var entry = World.Vessels[row.Index];
            if (!string.Equals(VesselTypes.Canonical(entry.TypeName), VesselTypes.Debris, StringComparison.Ordinal))
                continue;
            if (HasCrewOrCommandPart(entry))
                continue;
            result.Add(row.Index);
        }
        return result;
    }

    private bool HasCrewOrCommandPart(WorldVessel entry)
    {
        if (entry.Crew is { } crew)
        {
            foreach (var seated in crew.Values)
                if (seated.Count > 0)
                    return true;
        }
        var catalogue = _partCatalogueByName;
        if (catalogue is null || entry.AssemblyParts is not { } parts || !CatalogueModelsCommandParts())
            return false; // no part knowledge: the type and the crew decide
        foreach (var part in parts)
        {
            if (part.CradleOnly is true || part.JettisonOnly is not null)
                continue; // released objects are never a command part
            if (part.PartName is not { } name || !catalogue.TryGetValue(name, out var def))
                return true;
            if (CommandModuleData.HasCommandModule(def))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Removes every vessel <see cref="DebrisToClear"/> names, one <see cref="RemoveVessel"/> Terminate each (each found again by its pid, since a controlled vessel that goes reorders the first slots), and
    /// returns how many went. A removal the remover refuses is skipped.
    /// </summary>
    public int ClearDebris()
    {
        var targets = DebrisToClear();
        var removed = 0;
        // The vessels' pids name them across the removals (a controlled vessel that goes moves control, which can reorder the first slots).
        var pids = targets.Select(i => World.Vessels[i].Pid).ToList();
        foreach (var pid in pids)
        {
            var index = -1;
            for (var i = 0; i < World.Vessels.Count; i++)
            {
                if (string.Equals(World.Vessels[i].Pid, pid, StringComparison.Ordinal))
                {
                    index = i;
                    break;
                }
            }
            if (index >= 0 && RemoveVessel(index, VesselRemoval.Terminate) is null)
                removed++;
        }
        return removed;
    }
}
