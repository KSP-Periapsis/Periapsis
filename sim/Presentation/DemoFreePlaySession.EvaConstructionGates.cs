// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Inventory;
using Periapsis.Sim.Math;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Units;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1460, EVA construction as the person experiences it: the mode, who may build, how far they reach, how much they may lift, and placing a part from an inventory onto a craft or taking one off
/// into it. The rules are the public wiki's "EVA Construction Mode" page (version 1.11), not the install's: the install has no key for any of them, so each number is <c>[P]</c> and a public setting.
/// <list type="bullet">
/// <item>Only an engineer builds (any level). Another crew member has the inventory window and cannot build.</item>
/// <item>The reach is about 10 m, to the part worked on and to any container the part comes from.</item>
/// <item>The limit on a part's mass follows gravity: 60 kg on the home world's surface, more where gravity is weaker (Mun 380 kg, Minmus 1.2 t on the wiki: the limit is 60 kg times 9.81 over the local gravity), and every other person outside within reach adds 60 kg (scaled alike). In space there is no limit.</item>
/// <item>The root part cannot be moved or removed, and neither can a part that holds another (single parts only).</item>
/// </list>
/// Order of the gates (so the refusal a player sees is the first thing to fix): mode, engineer, reach, mass, then the part graph's own rule (<see cref="PartAttach"/>). Nothing changes on a refusal.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>How far the person reaches to build, metres (wiki: about 10 m). <c>[P]</c></summary>
    public double ConstructionReachMetres { get; set; } = 10.0;

    /// <summary>What a lone engineer may lift on the home world's surface, kilograms (wiki: 60 kg on Kerbin). <c>[P]</c></summary>
    public double ConstructionLiftKgAtHomeGravity { get; set; } = 60.0;

    /// <summary>The surface gravity the 60 kg is given for, m/s2 (the home world's, 9.81). <c>[P]</c></summary>
    public const double ConstructionHomeGravity = 9.81;

    private bool _constructionMode;

    /// <summary>True while the person is in construction mode (the crane button). Ends by itself when the person is not outside, or not an engineer, any more.</summary>
    public bool ConstructionMode => _constructionMode && PrimaryKind == VesselKind.Eva && ConstructionRefusal() is null;

    /// <summary>One line for the head: what the person may lift, who helps and what is in hand.</summary>
    public string ConstructionStatusText()
    {
        var limit = ConstructionMassLimitKg() is { } kg ? Txt.Get("#PERI_con_lift_up_to", kg.ToString("0.#", CultureInfo.InvariantCulture)) : Txt.Get("#PERI_con_no_limit");
        var helpers = ConstructionHelpers();
        var hand = ConstructionHeld is { } h && TryFindPart(World.Vessels[h.Vessel], h.PartId, out var p) ? Txt.Get("#PERI_con_holding", DisplayNameOfItem(p.PartName)) : Txt.Get("#PERI_con_nothing_in_hand");
        return Txt.Get("#PERI_con_status", limit, helpers.ToString(CultureInfo.InvariantCulture), hand);
    }

    /// <summary>Null when the person can build at all: outside, and an engineer. Else why not.</summary>
    public string? ConstructionRefusal()
    {
        if (ActingPerson() is not { } who)
            return Txt.Get("#PERI_con_only_outside");
        if (PersonUsesExternalInventory)
            return Txt.Get("#PERI_con_mod_tools"); // plan 2119 (slice 8): the mod's own inventory and tools do the building
        return who.Member.Role == CrewRole.Engineer ? null : Txt.Get("#PERI_con_only_engineer");
    }

    /// <summary>Turns construction mode on or off. On is refused with <see cref="ConstructionRefusal"/>; off always works. Leaving the person's EVA (boarding, a switch) ends the mode.</summary>
    public string? SetConstructionMode(bool on)
    {
        if (!on)
        {
            _constructionMode = false;
            ConstructionHeld = null;
            ConstructionSelectedSlot = null;
            return null;
        }
        if (ConstructionRefusal() is { } why)
            return why;
        _constructionMode = true;
        return null;
    }

    /// <summary>How many other people outside are within reach of the person: each adds to the limit.</summary>
    public int ConstructionHelpers()
    {
        if (PrimaryKind != VesselKind.Eva || !TryPrimaryPhys(out var phys, out var body))
            return 0;
        var n = 0;
        for (var i = PrimaryVesselIndex + 1; i < World.Vessels.Count; i++)
        {
            if (World.Vessels[i].Kind != VesselKind.Eva || PositionOf(i, body) is not { } p)
                continue;
            if ((p.Position - phys.Position).Magnitude - 2.0 * EvaMotion.RadiusMetres <= ConstructionReachMetres)
                n++;
        }
        return n;
    }

    /// <summary>
    /// The heaviest part the person may handle now, kilograms, or null for no limit (in space). On a surface it is the lift of one engineer plus one for each helper, times the home gravity over the local gravity.
    /// <paramref name="vesselIndex"/> is the craft worked on (a person hanging on a landed craft's ladder is under gravity too).
    /// </summary>
    public double? ConstructionMassLimitKg(int vesselIndex = -1)
    {
        if (PrimaryKind != VesselKind.Eva || !TryPrimaryPhys(out var phys, out var body))
            return null;
        var underGravity = _evaOnGround || (EvaHeld && vesselIndex > PrimaryVesselIndex && vesselIndex < World.Vessels.Count && IsVesselLanded(vesselIndex));
        if (!underGravity)
            return null;
        var g = body.Mu / System.Math.Max(phys.Position.SqrMagnitude, 1.0);
        return ConstructionLiftKgAtHomeGravity * (1 + ConstructionHelpers()) * ConstructionHomeGravity / g;
    }

    private string? ConstructionMassRefusal(double massKg, int vesselIndex)
    {
        if (ConstructionMassLimitKg(vesselIndex) is not { } limit || massKg <= limit + 1e-9)
            return null;
        return $"too heavy to handle here: {massKg.ToString("0.#", CultureInfo.InvariantCulture)} kg, up to {limit.ToString("0.#", CultureInfo.InvariantCulture)} kg";
    }

    /// <summary>What a new part of <paramref name="def"/> weighs: its dry mass and what its config fills it with.</summary>
    private double NewPartMassKg(PartDefinition def)
    {
        var kg = MassUnits.PartMassKg(def) ?? 0.0;
        foreach (var t in TanksOfNewPart(def, ""))
            kg += t.ContentsMassKg;
        return kg;
    }

    /// <summary>The gates every construction step shares: the person builds at all, and the craft worked on is another craft within reach of the part (<paramref name="partId"/>) or, for a placement, of its parent.</summary>
    private string? ConstructionGate(int vesselIndex, string partId)
    {
        if (ConstructionRefusal() is { } who)
            return who;
        if (PartGraphTargetRefusal(vesselIndex) is { } bad)
            return bad;
        return ReachRefusal(vesselIndex, partId, ConstructionReachMetres);
    }

    // ---- placing from an inventory ----------------------------------------------------------------------------------------------

    /// <summary>
    /// Null when the item in slot <paramref name="slot"/> of the container <paramref name="holderPart"/> (of vessel <paramref name="holderVessel"/>; the person's own slots are the primary's) can be
    /// joined with its mating node on <paramref name="parentNodeKey"/> of <paramref name="parentPartId"/> of <paramref name="vesselIndex"/> now, else why not.
    /// </summary>
    public string? ConstructionPlaceRefusal(int holderVessel, string holderPart, int slot, int vesselIndex, string parentPartId, string parentNodeKey, Quat? rotation = null) =>
        PlaceChecks(holderVessel, holderPart, slot, vesselIndex, parentPartId, parentNodeKey, rotation, out _);

    private string? PlaceChecks(int holderVessel, string holderPart, int slot, int vesselIndex, string parentPartId, string parentNodeKey, Quat? rotation, out PartDefinition? def)
    {
        def = null;
        if (ConstructionGate(vesselIndex, parentPartId) is { } gate)
            return gate;
        if (ReachTo(holderVessel, holderPart) is { } far)
            return far;
        if (HolderOf(holderVessel, holderPart) is not { } holder || holder.Items[slot] is not { } stack)
            return "nothing there";
        if (PartDefinitionByName(stack.PartName) is not { } held)
            return "unknown item";
        def = held;
        if (ConstructionMassRefusal(NewPartMassKg(held), vesselIndex) is { } heavy)
            return heavy;
        // The graph's own rule: judged on the list as it stands, nothing is changed.
        var parts = World.Vessels[vesselIndex].AssemblyParts!;
        if (!TryFindPart(World.Vessels[vesselIndex], parentPartId, out var parent) || PartDefinitionByName(parent.PartName) is not { } parentBase)
            return "no such part";
        return PlanJoin(vesselIndex, parts, parentPartId, parent.BoundDefinition(parentBase), parentNodeKey, held, rotation ?? Quat.Identity, out _, out _);
    }

    /// <summary>The graph's plan for a part of <paramref name="held"/> onto <paramref name="nodeKey"/> of the parent, a stack node or (<see cref="ConstructionSurfaceKey"/>) the surface facing the person (plan 1463).</summary>
    private string? PlanJoin(int vesselIndex, IReadOnlyList<CraftAssemblyPart> parts, string parentId, PartDefinition parentDef, string nodeKey, PartDefinition held, Quat rotation, out Pose pose, out string childNode)
    {
        if (nodeKey != ConstructionSurfaceKey)
            return PartAttach.PlanStack(parts, parentId, parentDef, nodeKey, held, rotation, out pose, out childNode);
        pose = default;
        childNode = "";
        return SurfaceHitTowardPerson(vesselIndex, parentId, out var hit) ?? PartAttach.PlanSurface(parts, parentId, parentDef, held, hit, 0.0, out pose, out childNode);
    }

    /// <summary>
    /// Takes one item out of slot <paramref name="slot"/> of a container within reach (or the person's own) and joins it to the craft at <paramref name="parentNodeKey"/> of <paramref name="parentPartId"/>.
    /// Returns null and the new part's id, or why not (nothing changes).
    /// </summary>
    public string? ConstructionPlaceFromInventory(int holderVessel, string holderPart, int slot, int vesselIndex, string parentPartId, string parentNodeKey, Quat? rotation, out string newPartId)
    {
        newPartId = "";
        if (PlaceChecks(holderVessel, holderPart, slot, vesselIndex, parentPartId, parentNodeKey, rotation, out var def) is { } refusal)
            return refusal;
        var holder = HolderOf(holderVessel, holderPart)!;
        var name = holder.Items[slot]!.PartName;
        if (AttachPart(vesselIndex, name, parentPartId, parentNodeKey, rotation, out newPartId) is { } failed)
            return failed;
        holder.Items.TryRemove(slot, 1, out _);
        SaveHolder(holderVessel, holderPart, holder);
        if (holderVessel == PrimaryVesselIndex && !EvaHasItem(EvaJetpackItem))
            RcsEnabled = false;
        var title = PartDisplayName(def!);
        PostMessage(MessageCategory.Crew, MessageSeverity.Info, Txt.Get("#PERI_msg_item_attached", title), Txt.Get("#PERI_msg_item_attached_text", title));
        return null;
    }

    // ---- moving a part --------------------------------------------------------------------------------------------------------------

    /// <summary>How many parts have been moved by hand this session (harness).</summary>
    public int ConstructionMoveCount { get; private set; }

    /// <summary>
    /// Null when part <paramref name="partId"/> of craft <paramref name="fromVessel"/> can be moved onto <paramref name="newNodeKey"/> of <paramref name="newParentId"/> of craft <paramref name="toVessel"/> now
    /// (the same craft or another within reach: wiki "on and between active craft"), else why not. The gates are the same as placing, with the part's own graph rule (not the root, holding nothing) and
    /// the mass limit read on the part as it stands (its contents included). The node the part leaves counts as free: it may go back to where it was.
    /// </summary>
    public string? ConstructionMoveRefusal(int fromVessel, string partId, int toVessel, string newParentId, string newNodeKey, Quat? rotation = null) =>
        MoveChecks(fromVessel, partId, toVessel, newParentId, newNodeKey, rotation, out _, out _, out _);

    private string? MoveChecks(int fromVessel, string partId, int toVessel, string parentId, string nodeKey, Quat? rotation, out CraftAssemblyPart part, out Pose pose, out string childNode)
    {
        part = default;
        pose = default;
        childNode = "";
        if (ConstructionGate(fromVessel, partId) is { } gate)
            return gate;
        if (ConstructionGate(toVessel, parentId) is { } gateTo)
            return gateTo;
        var entry = World.Vessels[fromVessel];
        if (PartAttach.DetachRefusal(entry.AssemblyParts!, partId) is { } graph)
            return graph;
        if (entry.Crew is { } crew && crew.TryGetValue(partId, out var seated) && seated.Count > 0)
            return Txt.Get("#PERI_con_someone_inside");
        if (!TryFindPart(entry, partId, out part) || PartDefinitionByName(part.PartName) is not { } held)
            return "unknown part";
        if (ConstructionMassRefusal(part.MassKg ?? 0.0, fromVessel) is { } heavy)
            return heavy;
        if (string.Equals(parentId, partId, StringComparison.Ordinal) && fromVessel == toVessel)
            return Txt.Get("#PERI_con_join_itself");
        var detached = PartAttach.Detach(entry.AssemblyParts!, partId, out _)!;
        var targetParts = fromVessel == toVessel ? detached : World.Vessels[toVessel].AssemblyParts!;
        if (!TryFindPart(World.Vessels[toVessel], parentId, out var parent) || PartDefinitionByName(parent.PartName) is not { } parentBase)
            return "no such part";
        return PlanJoin(toVessel, targetParts, parentId, parent.BoundDefinition(parentBase), nodeKey, held, rotation ?? part.LocalPose.Rotation, out pose, out childNode);
    }

    /// <summary>
    /// Moves part <paramref name="partId"/> of craft <paramref name="fromVessel"/> onto <paramref name="newNodeKey"/> of <paramref name="newParentId"/> of craft <paramref name="toVessel"/>: one step, the part
    /// leaves one node and joins the other, or nothing changes. Within one craft the part keeps its id and every record kept for it; onto another craft it keeps its contents and gets a new id there (what
    /// the old craft kept per part, a light's state or a deployed state, stays behind, <c>[H]</c>). A stack node, or <see cref="ConstructionSurfaceKey"/> for the surface facing the person (plan 1463). Returns null, or why not.
    /// </summary>
    public string? ConstructionMove(int fromVessel, string partId, int toVessel, string newParentId, string newNodeKey, Quat? rotation, out string movedPartId)
    {
        movedPartId = partId;
        if (MoveChecks(fromVessel, partId, toVessel, newParentId, newNodeKey, rotation, out var part, out var pose, out var childNode) is { } refusal)
            return refusal;
        if (fromVessel == toVessel)
        {
            var parts = World.Vessels[fromVessel].AssemblyParts!;
            var detached = PartAttach.Detach(parts, partId, out _)!;
            var onSurface = newNodeKey == ConstructionSurfaceKey;
            var fresh = PartAttach.Attach(detached, part with { LocalPose = pose }, newParentId, onSurface ? "node_attach" : newNodeKey, childNode, onSurface);
            if (fresh is null)
                return "cannot attach";
            // Same parts, same masses: only a pose and two links changed, so the dry mass, the tanks and every record stay.
            CommitPartChange(fromVessel, fresh, 0.0, null, null, null);
        }
        else
        {
            if (DetachPart(fromVessel, partId, out var removed, out var tanks) is { } failed)
                return failed;
            var onSurface = newNodeKey == ConstructionSurfaceKey;
            if (JoinPart(toVessel, PartDefinitionByName(removed.PartName)!, removed.PartName, pose, newParentId, onSurface ? "node_attach" : newNodeKey, childNode, onSurface, out movedPartId, removed, tanks) is { } lost)
                return lost;
        }
        ConstructionMoveCount++;
        var title = DisplayNameOfItem(part.PartName);
        PostMessage(MessageCategory.Crew, MessageSeverity.Info, Txt.Get("#PERI_msg_item_moved", title), Txt.Get("#PERI_msg_item_moved_text", title));
        return null;
    }

    // ---- the part menu in construction mode -------------------------------------------------------------------------------------

    /// <summary>The prefix of every construction part action: <c>construct.takeoff</c>, <c>construct.pick</c>, <c>construct.moveto:&lt;node&gt;</c>, <c>construct.attach:&lt;slot&gt;:&lt;node&gt;</c>.</summary>
    public const string ActionConstructPrefix = "construct.";

    /// <summary>The slot of the person's inventory the player chose to build with (the head's grid), or null: every carried part is offered.</summary>
    public int? ConstructionSelectedSlot { get; private set; }

    /// <summary>The filled slots of the person's own inventory (slot index and the part's title), for the head's grid of what can be built with.</summary>
    public IReadOnlyList<(int Slot, string Title)> ConstructionCarried()
    {
        var list = new List<(int, string)>();
        if (PersonPartId() is not { } own || HolderOf(PrimaryVesselIndex, own) is not { } holder)
            return list;
        for (var i = 0; i < holder.Items.SlotCount; i++)
            if (holder.Items[i] is { } stack)
                list.Add((i, DisplayNameOfItem(stack.PartName) + (stack.Quantity > 1 ? " x" + stack.Quantity.ToString(CultureInfo.InvariantCulture) : "")));
        return list;
    }

    /// <summary>Chooses the slot to build with, or null for all of them.</summary>
    public void SelectConstructionSlot(int? slot) => ConstructionSelectedSlot = slot;

    /// <summary>The part the person has picked up to move (craft index and part id), or null. Picking up changes nothing on the craft: the part moves when it is put down on a node (<see cref="ConstructionMove"/>).</summary>
    public (int Vessel, string PartId)? ConstructionHeld { get; private set; }

    /// <summary>Null when the person can pick part <paramref name="partId"/> of craft <paramref name="vesselIndex"/> up to move it, else why not (the gates, the graph's rule, the mass limit).</summary>
    public string? ConstructionPickRefusal(int vesselIndex, string partId)
    {
        if (ConstructionGate(vesselIndex, partId) is { } gate)
            return gate;
        var entry = World.Vessels[vesselIndex];
        if (PartAttach.DetachRefusal(entry.AssemblyParts!, partId) is { } graph)
            return graph;
        if (!TryFindPart(entry, partId, out var part))
            return "no such part";
        return ConstructionMassRefusal(part.MassKg ?? 0.0, vesselIndex);
    }

    /// <summary>Picks part <paramref name="partId"/> up to move it (one part at a time). Null, or why not.</summary>
    public string? ConstructionPick(int vesselIndex, string partId)
    {
        if (ConstructionPickRefusal(vesselIndex, partId) is { } why)
            return why;
        ConstructionHeld = (vesselIndex, partId);
        return null;
    }

    /// <summary>Lets the picked part be: it was never taken off, so nothing moves.</summary>
    public void ConstructionDrop() => ConstructionHeld = null;

    private static string NodeLabel(string nodeKey) => nodeKey.StartsWith("node_stack_", StringComparison.Ordinal) ? nodeKey.Substring("node_stack_".Length) : nodeKey;

    private void AddConstructionActions(List<PartAction> actions, int vesselIndex, string partId)
    {
        if (!ConstructionMode || PartGraphTargetRefusal(vesselIndex) is not null || !TryFindPart(World.Vessels[vesselIndex], partId, out var part)
            || PartDefinitionByName(part.PartName) is not { } baseDef)
            return;
        var parts = World.Vessels[vesselIndex].AssemblyParts!;
        var parentDef = part.BoundDefinition(baseDef);
        // The part in hand goes onto a free node here; else the person's parts are offered, one action for each node one could mate with.
        if (ConstructionHeld is { } held && TryFindPart(World.Vessels[held.Vessel], held.PartId, out var heldPart) && PartDefinitionByName(heldPart.PartName) is { } heldDef)
        {
            var heldTitle = PartDisplayName(heldDef);
            var nodes = PartAttach.FreeStackNodes(held.Vessel == vesselIndex ? PartAttach.Detach(parts, held.PartId, out _) ?? parts : parts, partId, parentDef, heldDef, heldPart.LocalPose.Rotation);
            foreach (var node in nodes)
            {
                var why = ConstructionMoveRefusal(held.Vessel, held.PartId, vesselIndex, partId, node);
                actions.Add(new PartAction(ActionConstructPrefix + "moveto:" + node, Txt.Get("#PERI_con_put_here", heldTitle, NodeLabel(node)), why is null, why));
            }
            // Plan 1463: the surface, when the part is one that mounts on a surface and this one accepts it.
            var surfaceOffered = EditorSurfaceAttach.EvaluateMount(heldDef, parentDef, out _, out _, out _);
            if (surfaceOffered)
            {
                var why = ConstructionMoveRefusal(held.Vessel, held.PartId, vesselIndex, partId, ConstructionSurfaceKey);
                actions.Add(new PartAction(ActionConstructPrefix + "moveto:" + ConstructionSurfaceKey, Txt.Get("#PERI_con_put_surface", heldTitle), why is null, why));
            }
            if (nodes.Count == 0 && !surfaceOffered)
                actions.Add(new PartAction(ActionConstructPrefix + "moveto:", Txt.Get("#PERI_con_no_free_node"), false, Txt.Get("#PERI_con_no_free_node_why")));
            return;
        }
        var takeWhy = ConstructionTakeOffRefusal(vesselIndex, partId);
        actions.Add(new PartAction(ActionConstructPrefix + "takeoff", Txt.Get("#PERI_con_take_off"), takeWhy is null, takeWhy));
        var pickWhy = ConstructionPickRefusal(vesselIndex, partId);
        actions.Add(new PartAction(ActionConstructPrefix + "pick", Txt.Get("#PERI_con_pick_up"), pickWhy is null, pickWhy));
        if (PersonPartId() is not { } own || HolderOf(PrimaryVesselIndex, own) is not { } holder)
            return;
        for (var slot = 0; slot < holder.Items.SlotCount; slot++)
        {
            if (ConstructionSelectedSlot is { } chosen && chosen != slot)
                continue;
            if (holder.Items[slot] is not { } stack || PartDefinitionByName(stack.PartName) is not { } itemDef)
                continue;
            var title = PartDisplayName(itemDef);
            foreach (var node in PartAttach.FreeStackNodes(parts, partId, parentDef, itemDef, Quat.Identity))
            {
                var why = ConstructionPlaceRefusal(PrimaryVesselIndex, own, slot, vesselIndex, partId, node);
                actions.Add(new PartAction(ActionConstructPrefix + "attach:" + slot.ToString(CultureInfo.InvariantCulture) + ":" + node, Txt.Get("#PERI_con_attach", title, NodeLabel(node)), why is null, why));
            }
            if (EditorSurfaceAttach.EvaluateMount(itemDef, parentDef, out _, out _, out _))
            {
                var why = ConstructionPlaceRefusal(PrimaryVesselIndex, own, slot, vesselIndex, partId, ConstructionSurfaceKey);
                actions.Add(new PartAction(ActionConstructPrefix + "attach:" + slot.ToString(CultureInfo.InvariantCulture) + ":" + ConstructionSurfaceKey, Txt.Get("#PERI_con_attach_surface", title), why is null, why));
            }
        }
    }

    private string? ExecuteConstructionAction(int vesselIndex, string partId, string actionId)
    {
        var verb = actionId.Substring(ActionConstructPrefix.Length);
        if (verb == "takeoff")
            return ConstructionTakeOff(vesselIndex, partId);
        if (verb == "pick")
            return ConstructionPick(vesselIndex, partId);
        if (verb.StartsWith("moveto:", StringComparison.Ordinal) && ConstructionHeld is { } held)
        {
            var why = ConstructionMove(held.Vessel, held.PartId, vesselIndex, partId, verb.Substring("moveto:".Length), null, out _);
            if (why is null)
                ConstructionHeld = null;
            return why;
        }
        if (verb.StartsWith("attach:", StringComparison.Ordinal))
        {
            var bits = verb.Substring("attach:".Length).Split(':');
            if (bits.Length == 2 && int.TryParse(bits[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var slot) && PersonPartId() is { } own)
                return ConstructionPlaceFromInventory(PrimaryVesselIndex, own, slot, vesselIndex, partId, bits[1], null, out _);
        }
        return "unknown action";
    }

    // ---- taking a part off into an inventory --------------------------------------------------------------------------------------

    /// <summary>
    /// Null when part <paramref name="partId"/> of craft <paramref name="vesselIndex"/> can be taken off into the person's own slots now, else why not: the gates, the part graph's rule (not the root, holding
    /// nothing), the part can be carried at all (a storable item, <c>[P]</c>: a part that is not one is moved, not carried), and the slots have room.
    /// </summary>
    public string? ConstructionTakeOffRefusal(int vesselIndex, string partId)
    {
        if (ConstructionGate(vesselIndex, partId) is { } gate)
            return gate;
        var entry = World.Vessels[vesselIndex];
        if (PartAttach.DetachRefusal(entry.AssemblyParts!, partId) is { } graph)
            return graph;
        if (!TryFindPart(entry, partId, out var part))
            return "no such part";
        if (ConstructionMassRefusal(part.MassKg ?? 0.0, vesselIndex) is { } heavy)
            return heavy;
        if (ItemCatalogue is not { } items || items.Get(part.PartName) is not { IsStorable: true } spec)
            return Txt.Get("#PERI_con_cannot_carry");
        if (PersonPartId() is not { } own || HolderOf(PrimaryVesselIndex, own) is not { } holder)
            return Txt.Get("#PERI_con_no_inventory");
        var probe = EditorInventory.Open(PartDefinitionByName(EvaPartName)!, holder.ToText(), items);
        var added = probe!.Items.TryAdd(spec);
        return added.Ok ? null : EditorInventory.RefusalText(added.Refusal);
    }

    /// <summary>Takes part <paramref name="partId"/> off craft <paramref name="vesselIndex"/> into the first fitting slot of the person's inventory. Null, or why not (nothing changes).</summary>
    public string? ConstructionTakeOff(int vesselIndex, string partId)
    {
        if (ConstructionTakeOffRefusal(vesselIndex, partId) is { } refusal)
            return refusal;
        var own = PersonPartId()!;
        var holder = HolderOf(PrimaryVesselIndex, own)!;
        TryFindPart(World.Vessels[vesselIndex], partId, out var part);
        var title = DisplayNameOfItem(part.PartName);
        if (DetachPart(vesselIndex, partId, out var removed, out _) is { } failed)
            return failed;
        holder.Items.TryAdd(ItemCatalogue!.Get(removed.PartName)!.Value);
        SaveHolder(PrimaryVesselIndex, own, holder);
        PostMessage(MessageCategory.Crew, MessageSeverity.Info, Txt.Get("#PERI_msg_item_removed", title), Txt.Get("#PERI_msg_item_removed_text", title));
        return null;
    }
}
