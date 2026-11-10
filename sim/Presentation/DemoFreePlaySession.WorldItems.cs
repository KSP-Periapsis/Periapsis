// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Inventory;
using Periapsis.Sim.Math;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Units;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Inventory step 6: a person outside picks up a cargo item lying on the ground and puts one from their slots down in front of them. A placed item is a free object, not a part of a craft:
/// a one-part vessel of the item's own part, typed Debris and landed on the ground (the way a planted flag is a one-part vessel held there), so it is drawn, saved and loaded with the
/// other vessels, never joins the mass or drag of another craft, and is only loaded near the player like any other vessel. The design is the roadmap's `[H]` (owner observation 4: the
/// install says nothing about the controls, the reach or whether a placed item can be lost); the reach is plan 405's.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The part action of a lying item: take it into the person's inventory.</summary>
    public const string ActionTakeItem = "TakeItem";

    /// <summary>Puts one item of a slot down in front of the person: this prefix, then the vessel index, the person's part id and the slot, separated by colons.</summary>
    public const string ActionInvPlace = "inv.place:";

    /// <summary>Metres in front of the person a placed item lies. <c>[H]</c></summary>
    public const double PlaceDistanceMetres = 1.0;

    /// <summary>The most an item's centre may sit above the ground it rests on, metres: cargo is small. <c>[H]</c></summary>
    public const double MaxItemClearanceMetres = 0.5;

    /// <summary>True when vessel <paramref name="vesselIndex"/> is a free item on the ground: a crewless Debris-typed one-part craft of a storable part.</summary>
    public bool IsWorldItem(int vesselIndex)
    {
        if (vesselIndex <= PrimaryVesselIndex || vesselIndex >= World.Vessels.Count || ItemCatalogue is not { } items)
            return false;
        var entry = World.Vessels[vesselIndex];
        return entry.Kind == VesselKind.Craft && entry.Crew is not { Count: > 0 }
            && string.Equals(VesselTypes.Canonical(entry.TypeName), VesselTypes.Debris, StringComparison.Ordinal)
            && entry.AssemblyParts is { Count: 1 } parts && parts[0].PartName is { } name && items.Get(name) is { IsStorable: true };
    }

    /// <summary>How many free items lie in the world (a count for the harness and the saves).</summary>
    public int WorldItemCount
    {
        get
        {
            var n = 0;
            for (var i = PrimaryVesselIndex + 1; i < World.Vessels.Count; i++)
                if (IsWorldItem(i))
                    n++;
            return n;
        }
    }

    // ── Pick up ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>Null when the person can take item vessel <paramref name="vesselIndex"/> now, else why not: outside, an item, within reach, and room in their slots.</summary>
    public string? TakeItemRefusal(int vesselIndex)
    {
        if (PrimaryKind != VesselKind.Eva)
            return "only a person outside can pick things up";
        if (!IsWorldItem(vesselIndex))
            return "not an item";
        var entry = World.Vessels[vesselIndex];
        var part = entry.AssemblyParts![0];
        if (ReachRefusal(vesselIndex, part.PartInstanceId, DefaultScienceReachMetres) is { } far)
            return far;
        if (ItemCatalogue is not { } items || items.Get(part.PartName!) is not { } spec || PersonPartId() is not { } own
            || HolderOf(PrimaryVesselIndex, own) is not { } holder)
            return "no inventory to put it in";
        // The refusal a take would get, worked out on a copy so nothing changes when it fails.
        var probe = EditorInventory.Open(PartDefinitionByName(EvaPartName)!, holder.ToText(), items);
        var added = probe!.Items.TryAdd(spec);
        return added.Ok ? null : EditorInventory.RefusalText(added.Refusal);
    }

    /// <summary>Takes the lying item into the first fitting slot of the person's inventory and removes it from the world. Returns null, or why not (nothing changes).</summary>
    public string? TakeItem(int vesselIndex)
    {
        if (TakeItemRefusal(vesselIndex) is { } refusal)
            return refusal;
        var part = World.Vessels[vesselIndex].AssemblyParts![0];
        var own = PersonPartId()!;
        var holder = HolderOf(PrimaryVesselIndex, own)!;
        holder.Items.TryAdd(ItemCatalogue!.Get(part.PartName!)!.Value);
        SaveHolder(PrimaryVesselIndex, own, holder);
        var title = DisplayNameOfItem(part.PartName!);
        RemoveVesselAt(vesselIndex);
        PostMessage(MessageCategory.Crew, MessageSeverity.Info, Periapsis.Data.Localization.OwnText.Get("#PERI_msg_item_taken", title), Periapsis.Data.Localization.OwnText.Get("#PERI_msg_item_picked", title));
        return null;
    }

    // ── Place ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Null when the person can put one item of slot <paramref name="slot"/> down now, else why not: standing on the ground, something in the slot, and not an open parachute.</summary>
    public string? PlaceItemRefusal(int slot)
    {
        if (PrimaryKind != VesselKind.Eva)
            return "only a person outside can place things";
        if (EvaHeld)
            return "let go of the ladder first";
        if (!_evaOnGround)
            return "only while standing on the ground";
        if (PersonPartId() is not { } own || HolderOf(PrimaryVesselIndex, own) is not { } holder)
            return "no items carried";
        if (holder.Items[slot] is not { } stack)
            return "nothing there";
        if (string.Equals(stack.PartName, EvaChuteItem, StringComparison.Ordinal) && EvaChuteState is { } chute && (chute.IsOpen || chute.Phase == ParachutePhase.Armed))
            return "the parachute is open";
        if (PartDefinitionByName(stack.PartName) is null)
            return "unknown item";
        return null;
    }

    /// <summary>
    /// Puts one item of slot <paramref name="slot"/> of the person's inventory on the ground in front of them: it becomes a one-part vessel resting where it was put (at the person's feet's level, so on
    /// a deck it lies on the deck). A placed item can be taken again. Returns null, or why not (nothing changes).
    /// </summary>
    public string? PlaceItem(int slot)
    {
        if (PlaceItemRefusal(slot) is { } refusal)
            return refusal;
        if (!TryPrimaryPhys(out var phys, out var body))
            return "no primary";
        var own = PersonPartId()!;
        var holder = HolderOf(PrimaryVesselIndex, own)!;
        var itemName = holder.Items[slot]!.PartName;
        var def = PartDefinitionByName(itemName)!;
        var massKg = MassUnits.PartMassKg(def) ?? 1.0;

        var theta = body.RotationAngleAt(phys.UniversalTime);
        var attitude = EffectiveAttitude;
        var up = phys.Position.Normalized;
        var facing = attitude.Rotate(Vec3.UnitZ);
        facing = (facing - up * Vec3.Dot(facing, up)).Normalized;
        var itemAttitude = FacingAttitude(up, facing);
        var partId = itemName + "_" + World.Vessels.Count.ToString(CultureInfo.InvariantCulture);
        var parts = new[] { new CraftAssemblyPart(partId, itemName, new Pose(Vec3.Zero, Quat.Identity), massKg) };
        // The ground is the person's centre minus their radius; the item's centre sits its own clearance above that.
        // Capped: a part whose model extents are not known falls back to a one-metre sphere, which would float a small item. [H]
        var clearance = System.Math.Min(MaxItemClearanceMetres, PieceClearance(parts, itemAttitude, phys.Position));
        var position = phys.Position + facing * PlaceDistanceMetres - up * (EvaMotion.RadiusMetres - clearance);

        holder.Items.TryRemove(slot, 1, out _);
        SaveHolder(PrimaryVesselIndex, own, holder);
        if (!EvaHasItem(EvaJetpackItem))
            RcsEnabled = false;

        var title = PartDisplayName(def);
        var itemPhys = new PhysicsState(body.Id, position, BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod), phys.UniversalTime, massKg);
        World.AddVessel(new WorldVessel(
            RailsFromPhysics(itemPhys, body, title),
            Inventory: new Periapsis.Sim.Resources.ResourceInventory(massKg),
            PartNames: new[] { itemName },
            Sit: "LANDED",
            AssemblyParts: parts,
            Attitude: itemAttitude,
            OnRails: true,
            Kind: VesselKind.Craft,
            TypeName: VesselTypes.Debris));
        World.SetLandedBodyFixed(World.Vessels.Count - 1, BodyFixedFrame.FromInertial(position, theta));
        PostMessage(MessageCategory.Crew, MessageSeverity.Info, Periapsis.Data.Localization.OwnText.Get("#PERI_msg_item_placed", title), Periapsis.Data.Localization.OwnText.Get("#PERI_msg_item_put", title));
        return null;
    }
}
