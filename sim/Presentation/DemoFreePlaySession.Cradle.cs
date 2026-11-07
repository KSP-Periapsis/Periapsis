// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>How fast, m/s relative to the capsule, a released cradle drifts down the stack (the decoupler's push on a part of about its mass, <c>[H]</c>: the config's <c>ejectionForce</c> acts on the stage below).</summary>
    public const double CradleDriftMetresPerSecond = 1.5;

    /// <summary>
    /// Plan 1534 (the generic debris spawn): every part of <paramref name="partIds"/> whose module names objects to let go of
    /// (<see cref="Periapsis.Data.Parts.Modules.ModuleBehaviourDefinition.ObjectJettison"/>) and has not let them go yet sheds them as a debris vessel
    /// (<c>World.AddObjectDebris</c>); the part gets the lighter mass and <c>JettisonedObjects</c>, the vessel's dry mass goes down by the same, and the centre of mass moves with it.
    /// Returns how many parts released.
    /// </summary>
    private int ReleaseObjects(int vesselIndex, IEnumerable<string> partIds)
    {
        var released = 0;
        if (_partCatalogueByName is null)
            return 0;
        foreach (var partId in partIds)
        {
            if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { Count: > 0 } old)
                return released;
            var at = -1;
            for (var i = 0; i < old.Count; i++)
                if (string.Equals(old[i].PartInstanceId, partId, StringComparison.Ordinal)) { at = i; break; }
            if (at < 0 || old[at].JettisonedObjects is not null || old[at].JettisonOnly is not null
                || !_partCatalogueByName.TryGetValue(old[at].PartName, out var def)
                || Periapsis.Data.Parts.Modules.ModuleBehaviourRegistry.ObjectJettisonOf(def) is not { } spec)
                continue;
            var kg = Units.MassUnits.TonnesToKg(spec.MassTonnesFor(def.MassTonnes ?? 0.0));
            var made = World.AddObjectDebris(vesselIndex, partId, spec.JoinedNames, kg,
                new Periapsis.Sim.Math.Vec3(spec.DirectionX, spec.DirectionY, spec.DirectionZ), spec.SpeedMetresPerSecond);
            if (made < 0)
                continue;
            var fresh = new List<CraftAssemblyPart>(old);
            fresh[at] = old[at] with { MassKg = old[at].MassKg - kg, JettisonedObjects = spec.JoinedNames };
            if (World.Vessels[vesselIndex].Inventory is ResourceInventory inv && inv.DryMassKg > kg)
                World.ReplaceInventory(vesselIndex, inv.WithDryMassKg(inv.DryMassKg - kg));
            if (vesselIndex == PrimaryVesselIndex)
                CommitFreshPrimaryParts(old, fresh);
            else
                World.ReplaceAssemblyParts(vesselIndex, fresh);
            ClassifyNewPieces(made); // no pod or core: Debris
            if (vesselIndex == PrimaryVesselIndex)
                RecordSeparatingPieces(made);
            released++;
        }
        return released;
    }

    private IReadOnlyDictionary<string, double>? _cradleKgByName;
    private IReadOnlyDictionary<string, PartDefinition>? _cradleKgFor;

    /// <summary>Plan 1070: the mass, kg, of the cradle each part of the catalogue that has one sheds, by part name (null: no catalogue).</summary>
    private IReadOnlyDictionary<string, double>? CradleKgByPartName()
    {
        var catalogue = _partCatalogueByName;
        if (catalogue is null)
            return null;
        if (!ReferenceEquals(catalogue, _cradleKgFor))
        {
            var map = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var (name, def) in catalogue)
            {
                if (PartCradle.MassTonnes(def) is > 0 and var tonnes)
                    map[name] = Units.MassUnits.TonnesToKg(tonnes);
                else if (Periapsis.Data.Parts.Modules.ModuleBehaviourRegistry.ObjectJettisonOf(def) is { } spec && spec.MassTonnesFor(def.MassTonnes ?? 0.0) is > 0 and var jettisonTonnes)
                    map[name] = Units.MassUnits.TonnesToKg(jettisonTonnes); // plan 1534: what a part's jettisoned objects weigh
            }
            _cradleKgByName = map;
            _cradleKgFor = catalogue;
        }
        return _cradleKgByName;
    }

    /// <summary>
    /// Plan 1070: for every capsule among the decouplers that fire (<paramref name="cuts"/> names the ones that let go of something) whose part has a cradle it has not shed:
    /// the cradle becomes a debris vessel (<c>World.AddCradleDebris</c>), and the capsule's part gets the lighter mass and <c>CradleReleased</c>. The vessel's
    /// dry mass goes down by the same, and the centre of mass moves with it. Returns the index of the first debris vessel made, or -1 when none.
    /// </summary>
    private int ReleaseCradles(int vesselIndex, IReadOnlyDictionary<string, DecouplerCut> cuts)
    {
        var kgByName = CradleKgByPartName();
        if (kgByName is null || kgByName.Count == 0 || vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return -1;
        var first = -1;
        foreach (var (decouplerId, cut) in cuts)
        {
            if (cut.ChildIds.Count == 0 || World.Vessels[vesselIndex].AssemblyParts is not { Count: > 0 } old)
                continue;
            var at = -1;
            for (var i = 0; i < old.Count; i++)
                if (string.Equals(old[i].PartInstanceId, decouplerId, StringComparison.Ordinal)) { at = i; break; }
            if (at < 0 || !kgByName.TryGetValue(old[at].PartName, out var kg) || old[at].CradleReleased is true)
                continue;
            var made = World.AddCradleDebris(vesselIndex, decouplerId, kg, CradleDriftMetresPerSecond);
            if (made < 0)
                continue;
            if (first < 0)
                first = made;
            var fresh = new List<CraftAssemblyPart>(old);
            fresh[at] = old[at] with { MassKg = old[at].MassKg - kg, CradleReleased = true };
            if (World.Vessels[vesselIndex].Inventory is ResourceInventory inv && inv.DryMassKg > kg)
                World.ReplaceInventory(vesselIndex, inv.WithDryMassKg(inv.DryMassKg - kg));
            if (vesselIndex == PrimaryVesselIndex)
                CommitFreshPrimaryParts(old, fresh);
            else
                World.ReplaceAssemblyParts(vesselIndex, fresh);
            ClassifyNewPieces(made); // plan 626: the cradle has no pod or core, so it is Debris
        }
        return first;
    }
}
