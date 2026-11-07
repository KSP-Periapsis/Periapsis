// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 626: what can be flown. A craft with no command part (pod, probe core) and nobody aboard is plain debris, whatever it is
/// named: it gets the Debris type and a <c>-debris</c> name when it is made, and neither resume nor the vessel switcher
/// ever makes it the controlled vessel.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>True when <paramref name="entry"/> is a craft nobody can fly: typed Debris, or (judged by its parts when the catalogue is known, else by its name) without a command part and crew.</summary>
    public bool IsUncontrollableEntry(WorldVessel entry)
    {
        if (entry.Kind != VesselKind.Craft)
            return false;
        if (string.Equals(VesselTypes.Canonical(entry.TypeName), VesselTypes.Debris, StringComparison.Ordinal))
            return true;
        if (LacksCommandAndCrew(entry) is { } byParts)
            return byParts;
        return entry.TypeName is null && IsDebrisName(entry.Vessel.Name);
    }

    /// <summary>True when vessel <paramref name="index"/> cannot be controlled because it is debris (see <see cref="IsUncontrollableEntry"/>).</summary>
    public bool IsUncontrollableVessel(int index) =>
        index >= 0 && index < World.Vessels.Count && IsUncontrollableEntry(World.Vessels[index]);

    private IReadOnlyDictionary<string, PartDefinition>? _commandModelledFor;
    private bool _commandModelled;

    /// <summary>True when the part catalogue has at least one command part. A toy catalogue with none cannot say which craft is flyable, so parts are not judged then (the name and type decide).</summary>
    private bool CatalogueModelsCommandParts()
    {
        var catalogue = _partCatalogueByName;
        if (catalogue is null)
            return false;
        if (!ReferenceEquals(catalogue, _commandModelledFor))
        {
            _commandModelled = catalogue.Values.Any(CommandModuleData.HasCommandModule);
            _commandModelledFor = catalogue;
        }
        return _commandModelled;
    }

    /// <summary>Null when the parts are not known (no catalogue or part list), else whether there is neither a command part nor a person aboard.</summary>
    private bool? LacksCommandAndCrew(WorldVessel entry)
    {
        var parts = entry.AssemblyParts;
        if (_partCatalogueByName is null || parts is null || parts.Count == 0 || !CatalogueModelsCommandParts())
            return null;
        if (entry.Crew is { Count: > 0 } crew)
        {
            foreach (var seated in crew.Values)
                if (seated.Count > 0)
                    return false;
        }
        var allKnown = true;
        foreach (var part in parts)
        {
            if (part.CradleOnly is true || part.JettisonOnly is not null) // plan 1534: released objects are debris, not a command part
                continue; // plan 1070: a released cradle is a piece of the capsule's shell, not a command part
            if (part.PartName is not { } name || !_partCatalogueByName.TryGetValue(name, out var def))
            {
                allKnown = false; // a part the catalogue does not know: cannot say it is not a command part
                continue;
            }
            if (CommandModuleData.HasCommandModule(def))
                return false;
        }
        return allKnown ? true : null;
    }

    /// <summary>
    /// Classifies the vessels from <paramref name="firstIndex"/> on that a split, a break-off or an undock just made (never the controlled one):
    /// no command part and nobody aboard gives type Debris and a <c>-debris</c> name; a piece that kept a pod or core and was named
    /// <c>-debris</c> by the split loses the suffix and is an ordinary craft.
    /// </summary>
    internal void ClassifyNewPieces(int firstIndex)
    {
        for (var i = System.Math.Max(firstIndex, PrimaryVesselIndex + 1); i < World.Vessels.Count; i++)
        {
            var entry = World.Vessels[i];
            if (entry.Kind != VesselKind.Craft || LacksCommandAndCrew(entry) is not { } lacks)
                continue;
            var name = entry.Vessel.Name ?? "Vessel";
            if (lacks)
            {
                if (!string.Equals(VesselTypes.Canonical(entry.TypeName), VesselTypes.Debris, StringComparison.Ordinal))
                    World.SetVesselType(i, VesselTypes.Debris);
                if (!IsDebrisName(name))
                    World.RenameVessel(i, name + DebrisSuffix);
            }
            else if (entry.TypeName is null && IsDebrisName(name))
            {
                var stem = name.Substring(0, name.Length - DebrisSuffix.Length);
                if (stem.Length > 0)
                    World.RenameVessel(i, stem);
            }
        }
    }
}
