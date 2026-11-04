// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Units;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1460, the part graph of EVA construction: a part joins a vessel or leaves it. This file is only the vessel mutation (what the roadmap's step 9 calls the vessel mutation): the rules of the
/// graph (<see cref="PartAttach"/>), the dry mass and tanks, the per-part records and the centre-of-mass shift (<see cref="Periapsis.Sim.World.World.ReplaceParts"/>). The person's gates (an engineer,
/// reach, the mass limit) and where the part comes from are in <c>DemoFreePlaySession.EvaConstructionGates.cs</c>. The part list is replaced, never edited: every list-keyed cache of the
/// vessel is keyed by the new list and builds again on its next use; a vessel that is in physics nearby (<c>_unpacked</c>) is re-read from its rails record, which the call has updated.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>How many parts have joined a vessel by hand this session (harness).</summary>
    public int ConstructionAttachCount { get; private set; }

    /// <summary>How many parts have been taken off a vessel by hand this session (harness).</summary>
    public int ConstructionDetachCount { get; private set; }

    private string? PartGraphTargetRefusal(int vesselIndex)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return "no such vessel";
        if (vesselIndex == PrimaryVesselIndex)
            return "not another craft";
        var entry = World.Vessels[vesselIndex];
        if (entry.Kind != VesselKind.Craft || entry.AssemblyParts is not { Count: > 0 })
            return "not a craft with parts";
        return null;
    }

    private string NewPartInstanceId(IReadOnlyList<CraftAssemblyPart> parts, string partName)
    {
        for (var n = parts.Count; ; n++)
        {
            var id = partName + "_" + n.ToString(CultureInfo.InvariantCulture);
            if (PartAttach.IndexOf(parts, id) < 0)
                return id;
        }
    }

    /// <summary>The tanks a new part of <paramref name="def"/> brings, full as its config says (a stored part keeps no contents in this build, <c>[H]</c>).</summary>
    private List<ResourceTank> TanksOfNewPart(PartDefinition def, string partId)
    {
        var tanks = new List<ResourceTank>();
        foreach (var spec in CraftResourceBuilder.ParseResourceNodes(def.SourceNode))
        {
            var density = _resourceDensities is not null && _resourceDensities.TryGetValue(spec.Name, out var d) ? d : CraftResourceBuilder.DefaultUnknownDensity;
            tanks.Add(ResourceTank.Create(ResourceDefinition.Create(spec.Name, density), spec.Amount, spec.MaxAmount, spec.Stage ?? 0, spec.FlowMode, ownerPartInstanceId: partId));
        }
        return tanks;
    }

    /// <summary>
    /// Joins a part of <paramref name="partName"/> to vessel <paramref name="vesselIndex"/> with its mating node on <paramref name="parentNodeKey"/> of part <paramref name="parentPartId"/>, by the
    /// editor's mate rules. The part's pose is where the nodes meet, turned from <paramref name="rotation"/> by the smallest turn that faces them. Returns null and the new part's id in
    /// <paramref name="newPartId"/>, or why not (nothing changes). No gate of a person is applied here (see <see cref="ConstructionPlaceFromInventory"/>).
    /// </summary>
    public string? AttachPart(int vesselIndex, string partName, string parentPartId, string parentNodeKey, Quat? rotation, out string newPartId)
    {
        newPartId = "";
        if (PartGraphTargetRefusal(vesselIndex) is { } bad)
            return bad;
        var parts = World.Vessels[vesselIndex].AssemblyParts!;
        if (PartDefinitionByName(partName) is not { } held)
            return "unknown part";
        if (!TryFindPart(World.Vessels[vesselIndex], parentPartId, out var parent) || PartDefinitionByName(parent.PartName) is not { } parentBase)
            return "no such part";
        var parentDef = parent.BoundDefinition(parentBase);
        if (parentNodeKey == ConstructionSurfaceKey)
        {
            // Plan 1463: the surface mount of the part window: the point on the part facing the person (see SurfaceHitTowardPerson).
            if (SurfaceHitTowardPerson(vesselIndex, parentPartId, out var facing) is { } noHit)
                return noHit;
            return AttachPartToSurface(vesselIndex, partName, parentPartId, facing, 0.0, out newPartId);
        }
        var why = PartAttach.PlanStack(parts, parentPartId, parentDef, parentNodeKey, held, rotation ?? Quat.Identity, out var pose, out var childNode);
        return why ?? JoinPart(vesselIndex, held, partName, pose, parentPartId, parentNodeKey, childNode, surface: false, out newPartId);
    }

    /// <summary>The node key a construction action uses for "on the surface" instead of a stack node (plan 1463).</summary>
    public const string ConstructionSurfaceKey = "surface";

    /// <summary>
    /// Plan 1463, the surface mount's attach point. The original aims with the cursor; a part window has none, so the point is where a straight line from the person to the part's centre first meets
    /// the part's box, with the face's outward normal squared to the part's axis (<see cref="EditorSurfaceAttach.SquareNormalToAxis"/>), in the assembly frame. <c>[H]</c> our choice. Null on success.
    /// </summary>
    public string? SurfaceHitTowardPerson(int vesselIndex, string partId, out EditorSurfaceHit hit)
    {
        hit = default;
        if (PartGraphTargetRefusal(vesselIndex) is { } bad)
            return bad;
        if (!TryPrimaryPhys(out var phys, out var body) || PositionOf(vesselIndex, body) is not { } state)
            return "no position";
        var entry = World.Vessels[vesselIndex];
        var parts = entry.AssemblyParts!;
        var attitude = entry.Attitude ?? Quat.Identity;
        var box = VesselCollisionShape.PartBoxes(parts, _partExtentsByPartName, Quat.Identity).FirstOrDefault(b => b.PartInstanceId == partId);
        if (box.PartInstanceId is null)
            return "no shape for that part";
        // The person in the craft's body frame (origin at its centre of mass), then in the box's own axes.
        var personBody = attitude.Inverse.Rotate(phys.Position - state.Position);
        var b = box.Box;
        var rel = personBody - b.Centre;
        var local = new Vec3(Vec3.Dot(rel, b.AxisX), Vec3.Dot(rel, b.AxisY), Vec3.Dot(rel, b.AxisZ));
        if (local.Magnitude < 1e-6)
            return "no side to mount on";
        var toCentre = (local * -1.0).Normalized;
        if (!EditorSurfaceAttach.RayBox(local, toCentre, new Vec3(0, 0, 0), b.HalfExtents * 2.0, out var t, out var localNormal))
            return "no side to mount on";
        var p = local + toCentre * t;
        Vec3 ToBody(Vec3 v) => b.AxisX * v.X + b.AxisY * v.Y + b.AxisZ * v.Z;
        var com = CraftAssembly.ComputeCom(parts);
        var point = com + CraftAssembly.BodyToAssemblyPosition(b.Centre + ToBody(p));
        var normal = CraftAssembly.BodyToAssemblyPosition(ToBody(localNormal)).Normalized;
        if (!TryFindPart(entry, partId, out var parent))
            return "no such part";
        normal = EditorSurfaceAttach.SquareNormalToAxis(parent.LocalPose, point, normal);
        hit = new EditorSurfaceHit(point, normal);
        return null;
    }

    /// <summary>Joins a part of <paramref name="partName"/> to the surface of part <paramref name="parentPartId"/> at <paramref name="hit"/> (the point and normal in the assembly frame), turned <paramref name="rollDegrees"/> about the normal. Null on success.</summary>
    public string? AttachPartToSurface(int vesselIndex, string partName, string parentPartId, EditorSurfaceHit hit, double rollDegrees, out string newPartId)
    {
        newPartId = "";
        if (PartGraphTargetRefusal(vesselIndex) is { } bad)
            return bad;
        var parts = World.Vessels[vesselIndex].AssemblyParts!;
        if (PartDefinitionByName(partName) is not { } held)
            return "unknown part";
        if (!TryFindPart(World.Vessels[vesselIndex], parentPartId, out var parent) || PartDefinitionByName(parent.PartName) is not { } parentBase)
            return "no such part";
        var why = PartAttach.PlanSurface(parts, parentPartId, parent.BoundDefinition(parentBase), held, hit, rollDegrees, out var pose, out var childNode);
        return why ?? JoinPart(vesselIndex, held, partName, pose, parentPartId, "node_attach", childNode, surface: true, out newPartId);
    }

    private string? JoinPart(int vesselIndex, PartDefinition held, string partName, Pose pose, string parentPartId, string parentNodeKey, string childNode, bool surface, out string newPartId,
        CraftAssemblyPart? carried = null, IReadOnlyList<ResourceTank>? carriedTanks = null)
    {
        var parts = World.Vessels[vesselIndex].AssemblyParts!;
        newPartId = NewPartInstanceId(parts, partName);
        var dryKg = MassUnits.PartMassKg(held) ?? 0.0;
        // A part that comes from another craft brings its own contents (the tanks it owned, re-owned under its new id) and its own settings; a new one is full as its config says.
        var ownerId = newPartId;
        var tanks = carriedTanks is null ? TanksOfNewPart(held, ownerId) : carriedTanks.Select(t => t with { OwnerPartInstanceId = ownerId }).ToList();
        var massKg = dryKg;
        foreach (var t in tanks)
            massKg += t.ContentsMassKg;
        var child = carried is { } c
            ? c with { PartInstanceId = newPartId, LocalPose = pose, MassKg = massKg }
            : new CraftAssemblyPart(newPartId, partName, pose, massKg, CoMOffset: CraftAssemblyPart.CoMOffsetOf(held));
        var fresh = PartAttach.Attach(parts, child, parentPartId, parentNodeKey, childNode, surface);
        if (fresh is null)
            return "cannot attach";
        CommitPartChange(vesselIndex, fresh, dryKg, null, partName, tanks);
        ConstructionAttachCount++;
        return null;
    }

    /// <summary>
    /// Takes part <paramref name="partId"/> off vessel <paramref name="vesselIndex"/> (<see cref="PartAttach.DetachRefusal"/>: not the root, holding no other part). The part comes back in
    /// <paramref name="removed"/> with the tanks it owned in <paramref name="tanks"/>. Returns null, or why not (nothing changes). A person's gates are not applied here.
    /// </summary>
    public string? DetachPart(int vesselIndex, string partId, out CraftAssemblyPart removed, out IReadOnlyList<ResourceTank> tanks)
    {
        removed = default;
        tanks = Array.Empty<ResourceTank>();
        if (PartGraphTargetRefusal(vesselIndex) is { } bad)
            return bad;
        var entry = World.Vessels[vesselIndex];
        if (entry.Crew is { } crew && crew.TryGetValue(partId, out var seated) && seated.Count > 0)
            return "someone is inside it";
        var fresh = PartAttach.Detach(entry.AssemblyParts!, partId, out removed);
        if (fresh is null)
            return PartAttach.DetachRefusal(entry.AssemblyParts!, partId) ?? "cannot detach";
        var owned = entry.Inventory is { } inventory
            ? inventory.Tanks.Where(t => string.Equals(t.OwnerPartInstanceId, partId, StringComparison.Ordinal)).ToList()
            : new List<ResourceTank>();
        tanks = owned;
        var dryKg = PartDefinitionByName(removed.PartName) is { } def ? MassUnits.PartMassKg(def) ?? 0.0 : removed.MassKg ?? 0.0;
        CommitPartChange(vesselIndex, fresh, -dryKg, partId, null, null);
        ConstructionDetachCount++;
        return null;
    }

    /// <summary>Puts the new list on the vessel (record, mass, tanks, per-part records, rails origin) and keeps the ground point under it where it was.</summary>
    private void CommitPartChange(int vesselIndex, IReadOnlyList<CraftAssemblyPart> fresh, double dryMassDeltaKg, string? removedId, string? addedName, IReadOnlyList<ResourceTank>? addedTanks)
    {
        var delta = World.ReplaceParts(vesselIndex, fresh, dryMassDeltaKg, removedId, addedName, addedTanks);
        var entry = World.Vessels[vesselIndex];
        if (delta.SqrMagnitude > 1e-18 && entry.LandedBodyFixed is not null)
        {
            var body = FindBody(World, entry.Vessel.DominantBodyId);
            // The craft stands on the ground at a body-fixed point that is its centre of mass: when that moves the point moves with it, or the whole craft would slide by the shift.
            var (position, attitude) = HeldPieceAt(vesselIndex, body, UniversalTime);
            var moved = position + attitude.Rotate(CraftAssembly.AssemblyToBodyPosition(delta));
            World.SetLandedBodyFixed(vesselIndex, BodyFixedFrame.FromInertial(moved, body.RotationAngleAt(UniversalTime)));
        }
        // A copy of the vessel in physics was made from the old record: it is made again from the new one.
        _unpacked.Remove(vesselIndex);
    }
}
