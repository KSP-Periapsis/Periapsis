// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// Plan 474(test and harness diagnostic): measures the primary vessel's pose-reading caches from scratch and lists every difference from what the session holds. A servo that moves a few parts brings the caches along by
    /// changing only the entries of those parts; this is the check that what it holds is what a full rebuild gives, to the bit. Empty when the caches agree (a cache that is not built, or stands for another part list, is not compared).
    /// Compared: the drag occlusion (face area reductions, labels, static cubes, disabled lifting surfaces, fairing and bay enclosures), the hull points, the electrical snapshot's panel axes.
    /// </summary>
    public IReadOnlyList<string> VerifyPoseCaches() => VerifyPoseCaches(out _);

    /// <inheritdoc cref="VerifyPoseCaches()"/>
    /// <param name="compared">How many of the three caches (occlusion, hull, panels) were built for the current part list and compared: a check that compared nothing proves nothing.</param>
    public IReadOnlyList<string> VerifyPoseCaches(out int compared)
    {
        var problems = new List<string>();
        compared = 0;
        if (World.Vessels.Count <= PrimaryVesselIndex || World.Vessels[PrimaryVesselIndex].AssemblyParts is not { Count: > 0 } parts)
            return problems;
        var entry = World.Vessels[PrimaryVesselIndex];

        if (_dragOcclusion is { } held && ReferenceEquals(_dragOcclusionParts, parts) && _partCatalogueByName is not null && _dragCubesByPartName is not null)
        {
            compared++;
            var fresh = DragOcclusion.Compute(parts, _partCatalogueByName, _dragCubesByPartName, VesselAeroSampler.DefaultDragCubeLabel, _liftingSurfacesByPartName, entry.SelectedVariants, ServoFractions(entry, ServoParts));
            CompareOcclusion(held, fresh, problems);
        }

        if (_hullPoints is { } hull && ReferenceEquals(_hullBuiltFrom, parts) && _partExtentsByPartName is { Count: > 0 })
        {
            compared++;
            var excluded = new HashSet<string>(StringComparer.Ordinal);
            if (_launchClampPartNames is not null)
                excluded.UnionWith(_launchClampPartNames);
            foreach (var part in parts)
                if (part.PartName is not null && _wheelsByPartName is not null && _wheelsByPartName.ContainsKey(part.PartName))
                    excluded.Add(part.PartName);
            var fresh = VesselCollisionShape.SupportPoints(parts, _partExtentsByPartName, excluded, _partHullPoints);
            if (fresh.Count != hull.Length)
                problems.Add($"hull points: {hull.Length} held, {fresh.Count} from scratch");
            else
                for (var i = 0; i < hull.Length; i++)
                    if (!hull[i].Equals(fresh[i]))
                        problems.Add($"hull point {i}: held {hull[i]}, from scratch {fresh[i]}");
        }

        // Plan 476: the held centre of mass and inertia against the sums from scratch.
        if (_massBlocks is { } blocks && ReferenceEquals(blocks.Source, parts))
        {
            compared++;
            var com = CraftAssembly.ComputeCom(parts);
            var inertia = MomentOfInertia.Compute(parts, com, _partExtentsByPartName);
            if (!_massCom.Equals(com))
                problems.Add($"centre of mass: held {_massCom}, from scratch {com}");
            if (BitConverter.DoubleToInt64Bits(_massInertia) != BitConverter.DoubleToInt64Bits(inertia))
                problems.Add($"inertia: held {_massInertia:R}, from scratch {inertia:R}");
        }

        if (_ecSnapshot is { } snapshot && ReferenceEquals(_ecSnapshotParts, parts) && entry.Inventory is ResourceInventory inv)
        {
            compared++;
            var fresh = ElectricalSystem.BuildSnapshot(
                parts, inv, _solarPanelsByPartName ?? EmptySolarPanelDict, _generatorsByPartName ?? EmptyGeneratorDict, _commandModulesByPartName ?? EmptyCommandModuleDict,
                _reactionWheelEcByPartName ?? EmptyReactionWheelEcDict, _alternatorsByPartName, _sasModulesByPartName, _activeRadiatorsByPartName, WheelMotorEcByPartName,
                ElectricEngineRatesByPartName, entry.BrokenParts);
            if (fresh.VariableGenerators.Count != snapshot.VariableGenerators.Count)
                problems.Add($"solar panels: {snapshot.VariableGenerators.Count} held, {fresh.VariableGenerators.Count} from scratch");
            else
                for (var i = 0; i < fresh.VariableGenerators.Count; i++)
                    if (!fresh.VariableGenerators[i].Equals(snapshot.VariableGenerators[i]))
                        problems.Add($"solar panel {fresh.VariableGenerators[i].PartInstanceId}: held {snapshot.VariableGenerators[i]}, from scratch {fresh.VariableGenerators[i]}");
        }
        return problems;
    }

    // ── Plan 476: the primary vessel's centre of mass and inertia, kept per part list and brought along block by block ─────────────────────────

    private MassBlocks? _massBlocks;
    private Vec3 _massCom;
    private double _massInertia;

    /// <summary>
    /// The centre of mass and scalar inertia of the primary vessel's part list <paramref name="parts"/>, held for the list (a list is replaced, never edited, when a pose or a mass changes), so a step that changed nothing
    /// sums nothing. They are the values <see cref="CraftAssembly.ComputeCom"/> and <see cref="MomentOfInertia.Compute(IReadOnlyList{CraftAssemblyPart}, Vec3)"/> give, to the bit. For the primary vessel's lists only: another vessel's list would replace the held one.
    /// </summary>
    private (Vec3 Com, double Inertia) MassOf(IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (_massBlocks is not { } held || !ReferenceEquals(held.Source, parts) || !ReferenceEquals(held.Extents, _partExtentsByPartName))
            AdoptMass(MassBlocks.Build(parts, _partExtentsByPartName));
        return (_massCom, _massInertia);
    }

    private void AdoptMass(MassBlocks blocks)
    {
        _massBlocks = blocks;
        _massCom = blocks.CentreOfMass();
        _massInertia = blocks.Inertia(_massCom);
    }

    /// <summary>The sums of <paramref name="fresh"/> from the held sums of <paramref name="old"/> when only the parts at <paramref name="changed"/> differ, else from scratch.</summary>
    private void AdoptMassOf(IReadOnlyList<CraftAssemblyPart> old, IReadOnlyList<CraftAssemblyPart> fresh, IReadOnlyList<int>? changed)
    {
        if (changed is not null && _massBlocks is { } held && ReferenceEquals(held.Source, old) && ReferenceEquals(held.Extents, _partExtentsByPartName))
            AdoptMass(held.Derive(fresh, changed));
        else
            AdoptMass(MassBlocks.Build(fresh, _partExtentsByPartName));
    }

    private static bool CubesEqual(DragCube? a, DragCube? b)
    {
        if (ReferenceEquals(a, b))
            return true;
        if (a is null || b is null || !string.Equals(a.Label, b.Label, StringComparison.Ordinal) || !a.Centre.Equals(b.Centre) || !a.Extent.Equals(b.Extent))
            return false;
        for (var i = 0; i < 6; i++)
            if (!a.Faces[i].Equals(b.Faces[i]))
                return false;
        return true;
    }

    private static void CompareOcclusion(VesselDragOcclusion held, VesselDragOcclusion fresh, List<string> problems)
    {
        if (held.FaceAreaReductions.Count != fresh.FaceAreaReductions.Count)
            problems.Add($"occlusion reductions: {held.FaceAreaReductions.Count} parts held, {fresh.FaceAreaReductions.Count} from scratch");
        foreach (var (id, reduction) in fresh.FaceAreaReductions)
        {
            if (!held.FaceAreaReductions.TryGetValue(id, out var was))
            {
                problems.Add($"occlusion reductions: {id} missing");
                continue;
            }
            for (var f = 0; f < 6; f++)
                if (!was[f].Equals(reduction[f]))
                    problems.Add($"occlusion reductions: {id} face {f} held {was[f]:R}, from scratch {reduction[f]:R}");
        }
        if (held.CubeLabels.Count != fresh.CubeLabels.Count)
            problems.Add($"cube labels: {held.CubeLabels.Count} held, {fresh.CubeLabels.Count} from scratch");
        foreach (var (id, label) in fresh.CubeLabels)
            if (!held.CubeLabels.TryGetValue(id, out var was) || !string.Equals(was, label, StringComparison.Ordinal))
                problems.Add($"cube label of {id}: held {(held.CubeLabels.TryGetValue(id, out var w) ? w : "none")}, from scratch {label}");
        var heldStatic = held.StaticCubes?.Count ?? 0;
        var freshStatic = fresh.StaticCubes?.Count ?? 0;
        if (heldStatic != freshStatic)
            problems.Add($"static cubes: {heldStatic} held, {freshStatic} from scratch");
        if (fresh.StaticCubes is not null)
            foreach (var (id, cube) in fresh.StaticCubes)
                if (held.StaticCubes is null || !held.StaticCubes.TryGetValue(id, out var was) || !CubesEqual(was, cube))
                    problems.Add($"static cube of {id} differs");
        var heldOff = held.DisabledLiftingSurfaces ?? Array.Empty<string>();
        var freshOff = fresh.DisabledLiftingSurfaces ?? Array.Empty<string>();
        if (heldOff.Count != freshOff.Count || freshOff.Any(id => !heldOff.Contains(id)))
            problems.Add($"disabled lifting surfaces: {heldOff.Count} held, {freshOff.Count} from scratch");
        if ((held.Fairings?.Count ?? 0) != (fresh.Fairings?.Count ?? 0) || (held.Bays?.Count ?? 0) != (fresh.Bays?.Count ?? 0))
            problems.Add("fairing or bay enclosures differ in count");
        else
        {
            for (var i = 0; i < (fresh.Fairings?.Count ?? 0); i++)
                if (!fresh.Fairings![i].EnclosedPartIds.SequenceEqual(held.Fairings![i].EnclosedPartIds))
                    problems.Add($"fairing {fresh.Fairings[i].FairingInstanceId} encloses other parts");
            for (var i = 0; i < (fresh.Bays?.Count ?? 0); i++)
                if (!fresh.Bays![i].EnclosedPartIds.SequenceEqual(held.Bays![i].EnclosedPartIds))
                    problems.Add($"bay {fresh.Bays[i].BayInstanceId} encloses other parts");
        }
        if (!ReferenceEquals(held.CentreOfPressureOffsets, null) != !ReferenceEquals(fresh.CentreOfPressureOffsets, null)
            || (held.NoBodyLift?.Count ?? 0) != (fresh.NoBodyLift?.Count ?? 0) || (held.CentreOfLiftOffsets?.Count ?? 0) != (fresh.CentreOfLiftOffsets?.Count ?? 0))
            problems.Add("offsets or no-body-lift set differ");
    }
}
