// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Math;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>A part that can receive a person: its id, its title, the seats free now and its capacity (plan 758).</summary>
public readonly record struct CrewTransferTarget(string PartId, string Title, int FreeSeats, int Capacity);

/// <summary>A part a resource can be moved to or from: the amounts it holds of that resource and the reason the rules refuse a transfer with it (null: allowed) (plan 758).</summary>
public readonly record struct ResourceTransferPartner(string PartId, string Title, double Amount, double Capacity, string? Refusal);

/// <summary>
/// Plan 758: crew transfer and resource transfer on the controlled craft. A person moves to another part with a free seat of the same vessel (a docked vessel is one vessel: the dock merge
/// joins the part lists and seat maps); a resource moves between two parts' tanks at a rate, subject to the game's "obeys crossfeed rules" option and, in a career game, the research
/// building's level. The rules themselves are <see cref="CrewTransfer"/> and <see cref="ResourceTransferRules"/>; this file asks them with the session's facts.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>Opens the crew transfer window of a person: this prefix, then the name. The session only checks the vessel is controlled; the head draws the window.</summary>
    public const string ActionTransferCrewPrefix = "TransferCrew:";

    /// <summary>Opens the resource transfer window of a part.</summary>
    public const string ActionTransferResources = "TransferResources";

    private readonly List<ActiveResourceTransfer> _resourceTransfers = new();
    private int _resourceTransferVessel = -1;

    private static bool IsTransferActionId(string actionId) =>
        actionId.StartsWith(ActionTransferCrewPrefix, StringComparison.Ordinal) || string.Equals(actionId, ActionTransferResources, StringComparison.Ordinal);

    private string? TransferWindowRefusal(int vesselIndex) =>
        vesselIndex != PrimaryVesselIndex ? ActionText.NotControlled : PrimaryKind != VesselKind.Craft ? Periapsis.Data.Localization.OwnText.Get("#PERI_xf_only_craft") : null;

    private string TitleOfPart(int vesselIndex, string partId) => GetPartInfo(vesselIndex, partId)?.DisplayName ?? partId;

    // ── Crew ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The seat map of a vessel (part id to the names seated), or null for none.</summary>
    private IReadOnlyDictionary<string, IReadOnlyList<string>>? CrewOf(int vesselIndex) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count ? World.Vessels[vesselIndex].Crew : null;

    /// <summary>
    /// Plan 758: true when the hatch of <paramref name="partId"/> is blocked: the point just outside it (where <see cref="GoEva"/> would put a person) lies inside another part's box <c>[H]</c>.
    /// A part with no hatch (or a session with no hatch table) is never blocked.
    /// </summary>
    public bool HatchBlocked(int vesselIndex, string partId) => HatchBlocker(vesselIndex, partId) is not null;

    /// <summary>The part whose box holds the point outside the hatch of <paramref name="partId"/> (the part that blocks it), or null.</summary>
    public string? HatchBlocker(int vesselIndex, string partId) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count && World.Vessels[vesselIndex].AssemblyParts is { Count: > 0 } parts
            ? HatchBlocker(vesselIndex, partId, VesselCollisionShape.PartBoxes(parts, _partExtentsByPartName, Quat.Identity, CompoundPartIds(parts)))
            : null;

    /// <summary><see cref="HatchBlocked(int, string)"/> against given part boxes (centre-relative, at the identity attitude), the form the tests use.</summary>
    public bool HatchBlocked(int vesselIndex, string partId, IReadOnlyList<PartBox> boxes) => HatchBlocker(vesselIndex, partId, boxes) is not null;

    /// <summary><see cref="HatchBlocker(int, string)"/> against given part boxes.</summary>
    public string? HatchBlocker(int vesselIndex, string partId, IReadOnlyList<PartBox> boxes)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return null;
        return HatchBlockerAt(World.Vessels[vesselIndex], partId, Quat.Identity, boxes);
    }

    /// <summary>
    /// Plan 2170: the part whose box holds the point just outside the hatch of <paramref name="partId"/> (where a person's sphere would stand against the hull), or null. The hatch is carried by
    /// <paramref name="attitude"/> and <paramref name="boxes"/> are centre-relative at that attitude. Both Go EVA and the crew transfer ask this: the point is the hatch's own, never the place
    /// <see cref="AirlockExit"/> slides a person out to past the parts in the way (that slide is what hid a blocked hatch from the plan 1488 rule).
    /// </summary>
    private string? HatchBlockerAt(WorldVessel entry, string partId, Quat attitude, IReadOnlyList<PartBox> boxes)
    {
        if (HatchPoint(entry, partId, attitude, Vec3.Zero) is not { } hatch)
            return null;
        return CrewTransfer.HatchBlocker(hatch.Position + hatch.Outward * (EvaMotion.RadiusMetres + AirlockClearanceMetres), boxes, partId, HatchProbeMarginMetres);
    }

    /// <summary>Plan 2170: how far past a part's box the probe outside a hatch still counts as inside it, metres (the box is a drag-cube extent, a coarse stand-in for the colliders).</summary>
    public const double HatchProbeMarginMetres = 0.0;

    /// <summary>Why <paramref name="crewName"/> cannot move to <paramref name="destinationPartId"/> now, or null (<see cref="CrewTransfer.Refusal"/> with this session's capacities and hatches).</summary>
    public string? CrewTransferRefusal(int vesselIndex, string crewName, string destinationPartId)
    {
        if (TransferWindowRefusal(vesselIndex) is { } why)
            return why;
        return CrewTransfer.Refusal(CrewOf(vesselIndex), id => CrewCapacityOfPart(vesselIndex, id), crewName, destinationPartId, id => HatchBlocked(vesselIndex, id));
    }

    private int CrewCapacityOfPart(int vesselIndex, string partId) =>
        TryFindPart(World.Vessels[vesselIndex], partId, out var part) ? CrewCapacityOf(part.PartName) : 0;

    /// <summary>
    /// The parts of the vessel with a free seat other than the person's own, in assembly order (hatches are not asked: the refusal says it). With <paramref name="includeFull"/> the parts with seats
    /// and none free are listed too (the window shows them greyed out).
    /// </summary>
    public IReadOnlyList<CrewTransferTarget> CrewTransferTargets(int vesselIndex, string crewName, bool includeFull = false)
    {
        var list = new List<CrewTransferTarget>();
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { } parts)
            return list;
        var crew = CrewOf(vesselIndex);
        var own = CrewTransfer.PartOf(crew, crewName);
        foreach (var part in parts)
        {
            var capacity = CrewCapacityOf(part.PartName);
            if (capacity <= 0 || string.Equals(part.PartInstanceId, own, StringComparison.Ordinal))
                continue;
            var free = CrewTransfer.FreeSeats(crew, id => id == part.PartInstanceId ? capacity : 0, part.PartInstanceId);
            if (free > 0 || includeFull)
                list.Add(new CrewTransferTarget(part.PartInstanceId, TitleOfPart(vesselIndex, part.PartInstanceId), free, capacity));
        }
        return list;
    }

    /// <summary>Moves a person to another part of the controlled craft. Returns null, or why not.</summary>
    public string? TransferCrew(int vesselIndex, string crewName, string destinationPartId)
    {
        if (CrewTransferRefusal(vesselIndex, crewName, destinationPartId) is { } refusal)
            return refusal;
        var from = CrewTransfer.PartOf(CrewOf(vesselIndex), crewName);
        World.SetCrew(vesselIndex, CrewTransfer.Move(CrewOf(vesselIndex), crewName, destinationPartId));
        SyncCrewMass(); // the person's mass moves with them (plan 471)
        PostMessage(MessageCategory.Crew, MessageSeverity.Info,
            Periapsis.Data.Localization.OwnText.Get("#PERI_xf_moved", crewName, TitleOfPart(vesselIndex, destinationPartId)), Periapsis.Data.Localization.OwnText.Get("#PERI_xf_moved_from", from is null ? "" : TitleOfPart(vesselIndex, from)));
        return null;
    }

    // ── Resources ────────────────────────────────────────────────────────────────────────────────

    /// <summary>True when the game obeys crossfeed rules for a manual transfer (the difficulty option, plan 758).</summary>
    public bool ResourceTransferObeysCrossfeed => _difficulty.ResourceTransferObeysCrossfeed;

    /// <summary>True when the research building does not allow transfers between stages or vessels yet (a career game below the level that allows it).</summary>
    public bool ResourceTransferGateClosed => LimitsOf(FacilityBuildings.ResearchAndDevelopment).ResourceTransfer == false;

    /// <summary>The resources a part holds that can be moved (empty for a part with none).</summary>
    public IReadOnlyList<string> TransferableResourcesOf(int vesselIndex, string partId) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count && World.Vessels[vesselIndex].Inventory is { } inv
            ? ResourceTransfer.MovableResources(inv, partId)
            : Array.Empty<string>();

    /// <summary>The path between two parts of a vessel (what the transfer rules read).</summary>
    public TransferPath TransferPathBetween(int vesselIndex, string partA, string partB) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count && World.Vessels[vesselIndex].AssemblyParts is { } parts
            ? TransferPath.Between(parts, partA, partB, _decouplerPartNames, DockingMagnet.IsDockingPort)
            : TransferPath.Local;

    /// <summary>Why the rules refuse a transfer between two parts, or null: no crossfeed between them (the option is on) or the research building's level.</summary>
    public string? ResourceTransferRulesRefusal(int vesselIndex, string partA, string partB) =>
        ResourceTransferRules.Verdict(TransferPathBetween(vesselIndex, partA, partB), ResourceTransferObeysCrossfeed, ResourceTransferGateClosed) switch
        {
            TransferVerdict.NoCrossfeed => Periapsis.Data.Localization.OwnText.Get("#PERI_xf_no_crossfeed"),
            TransferVerdict.NeedsUpgrade => NeedsUpgrade(FacilityBuildings.ResearchAndDevelopment, Periapsis.Data.Localization.OwnText.Get("#PERI_xf_needs_upgrade")),
            _ => null,
        };

    /// <summary>Why a transfer of <paramref name="resource"/> from one part to another cannot start, or null.</summary>
    public string? ResourceTransferRefusal(int vesselIndex, string resource, string fromPartId, string toPartId)
    {
        if (TransferWindowRefusal(vesselIndex) is { } why)
            return why;
        if (string.Equals(fromPartId, toPartId, StringComparison.Ordinal))
            return Periapsis.Data.Localization.OwnText.Get("#PERI_xf_is_source");
        if (World.Vessels[vesselIndex].Inventory is not { } inv)
            return Periapsis.Data.Localization.OwnText.Get("#PERI_xf_no_resources");
        var (have, _) = ResourceTransfer.Held(inv, resource, fromPartId);
        var (held, capacity) = ResourceTransfer.Held(inv, resource, toPartId);
        if (capacity <= 0)
            return Periapsis.Data.Localization.OwnText.Get("#PERI_xf_not_hold", resource);
        if (ResourceTransferRulesRefusal(vesselIndex, fromPartId, toPartId) is { } rule)
            return rule;
        if (have <= 1e-9)
            return Periapsis.Data.Localization.OwnText.Get("#PERI_xf_nothing");
        if (string.Equals(resource, ResourceTransfer.Combined, StringComparison.Ordinal))
            return ResourceTransfer.CombinedLimit(inv, fromPartId, toPartId) <= 1e-9 ? Periapsis.Data.Localization.OwnText.Get("#PERI_xf_dest_full") : null;
        return capacity - held <= 1e-9 ? "The destination is full." : null;
    }

    /// <summary>The other parts of the vessel that hold <paramref name="resource"/>, with the amounts and the reason (or null) a transfer with <paramref name="partId"/> is refused.</summary>
    public IReadOnlyList<ResourceTransferPartner> ResourceTransferPartners(int vesselIndex, string partId, string resource)
    {
        var list = new List<ResourceTransferPartner>();
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { } parts || World.Vessels[vesselIndex].Inventory is not { } inv)
            return list;
        foreach (var part in parts)
        {
            if (string.Equals(part.PartInstanceId, partId, StringComparison.Ordinal))
                continue;
            var (amount, capacity) = ResourceTransfer.Held(inv, resource, part.PartInstanceId);
            if (capacity <= 0 || (string.Equals(resource, ResourceTransfer.Combined, StringComparison.Ordinal) && !ResourceTransfer.MovableResources(inv, part.PartInstanceId).Contains(resource)))
                continue;
            list.Add(new ResourceTransferPartner(part.PartInstanceId, TitleOfPart(vesselIndex, part.PartInstanceId), amount, capacity,
                ResourceTransferRulesRefusal(vesselIndex, partId, part.PartInstanceId)));
        }
        return list;
    }

    /// <summary>The transfers running now (on the controlled craft).</summary>
    public IReadOnlyList<ActiveResourceTransfer> ActiveResourceTransfers => _resourceTransfers;

    /// <summary>
    /// Starts moving <paramref name="resource"/> from one part to another at <paramref name="rateFraction"/> of <see cref="ResourceTransfer.RateUnitsPerSecond"/>; a transfer of the same resource
    /// already running is replaced. Returns null, or why not.
    /// </summary>
    public string? StartResourceTransfer(int vesselIndex, string resource, string fromPartId, string toPartId, double rateFraction = 1.0)
    {
        if (ResourceTransferRefusal(vesselIndex, resource, fromPartId, toPartId) is { } refusal)
            return refusal;
        _resourceTransfers.RemoveAll(t => string.Equals(t.Resource, resource, StringComparison.Ordinal) || ConflictsWithCombined(t.Resource, resource));
        _resourceTransfers.Add(new ActiveResourceTransfer(resource, fromPartId, toPartId, System.Math.Clamp(rateFraction, ResourceTransfer.MinRateFraction, 1.0)));
        _resourceTransferVessel = vesselIndex;
        return null;
    }

    /// <summary>True when one of the two names is the combined choice and the other is one of its propellants (they would move the same tanks twice).</summary>
    private static bool ConflictsWithCombined(string a, string b)
    {
        static bool Part(string n) => n == ResourceTransfer.LiquidFuel || n == ResourceTransfer.Oxidizer;
        return (a == ResourceTransfer.Combined && Part(b)) || (b == ResourceTransfer.Combined && Part(a));
    }

    /// <summary>Stops the running transfer of a resource (or every one when null). True when something stopped.</summary>
    public bool StopResourceTransfer(string? resource = null) =>
        _resourceTransfers.RemoveAll(t => resource is null || string.Equals(t.Resource, resource, StringComparison.Ordinal)) > 0;

    /// <summary>
    /// Advances the running transfers by <paramref name="deltaSeconds"/> (once a step). A transfer ends when its source is empty or its destination full, when a part left the vessel, or when
    /// another vessel is controlled.
    /// </summary>
    private void TickResourceTransfers(double deltaSeconds)
    {
        if (_resourceTransfers.Count == 0)
            return;
        if (_resourceTransferVessel != PrimaryVesselIndex || PrimaryVesselIndex >= World.Vessels.Count || World.Vessels[PrimaryVesselIndex].Inventory is not { } inventory
            || World.Vessels[PrimaryVesselIndex].AssemblyParts is not { } parts)
        {
            _resourceTransfers.Clear();
            return;
        }
        var changed = false;
        for (var i = _resourceTransfers.Count - 1; i >= 0; i--)
        {
            var transfer = _resourceTransfers[i];
            if (!parts.Any(p => p.PartInstanceId == transfer.FromPartId) || !parts.Any(p => p.PartInstanceId == transfer.ToPartId))
            {
                _resourceTransfers.RemoveAt(i);
                continue;
            }
            var (after, moved, done) = ResourceTransfer.Step(inventory, transfer, deltaSeconds);
            if (moved > 0)
            {
                inventory = after;
                changed = true;
            }
            if (done)
                _resourceTransfers.RemoveAt(i);
        }
        if (changed)
            World.ReplaceInventory(PrimaryVesselIndex, inventory); // the next step's live-mass refresh moves the centre of mass (plan 232)
    }

    // ── Part window actions ──────────────────────────────────────────────────────────────────────

    private void AddTransferCrewAction(List<PartAction> actions, int vesselIndex, string crewName, bool isControlled)
    {
        var why = isControlled ? TransferWindowRefusal(vesselIndex) : ActionText.NotControlled;
        if (why is null && CrewTransferTargets(vesselIndex, crewName).Count == 0)
            why = Periapsis.Data.Localization.OwnText.Get("#PERI_act_no_free_seat");
        actions.Add(new PartAction(ActionTransferCrewPrefix + crewName, Periapsis.Data.Localization.OwnText.Get("#PERI_act_transfer_crew", crewName), why is null, why));
    }

    private void AddTransferResourcesAction(List<PartAction> actions, int vesselIndex, string partInstanceId, bool isControlled)
    {
        if (TransferableResourcesOf(vesselIndex, partInstanceId).Count == 0)
            return;
        var why = isControlled ? TransferWindowRefusal(vesselIndex) : ActionText.NotControlled;
        actions.Add(new PartAction(ActionTransferResources, Periapsis.Data.Localization.OwnText.Get("#PERI_act_transfer_resources"), why is null, why));
    }
}
