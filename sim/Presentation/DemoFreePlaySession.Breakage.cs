// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Messages;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 430: landing legs, wheels and solar panels can be broken (a flag per part on the vessel, saved with it), and an engineer outside repairs them
/// at the level plan 408 gates (legs 2, wheels 3). A broken leg or wheel gives no suspension, contact or drive and is not drawn; a broken
/// panel is retracted, makes no power, cannot be deployed and is not drawn. Repair clears the flag (a panel comes back retracted).
/// Plan 433 (owner design choices): deployable antennas and radiators break the same way (retracted, broken, stay on the craft: no antenna power, no radiator draw),
/// and the repair levels become antennas 4, radiators 4, solar panels 5.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The action id of repairing a broken leg, wheel or panel (a person outside, within reach, at the level of the part's kind).</summary>
    public const string ActionRepairPart = "RepairPart";

    private readonly Dictionary<string, double> _wheelOverloadSeconds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _wheelContactSeconds = new(StringComparer.Ordinal);

    /// <summary>How many legs, wheels and panels have broken this session (the harness reads it).</summary>
    public int PartBreakCount { get; private set; }

    /// <summary>True when the part is broken.</summary>
    public bool IsPartBroken(int vesselIndex, string partInstanceId) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count && IsBroken(World.Vessels[vesselIndex], partInstanceId);

    private static bool IsBroken(WorldVessel entry, string partInstanceId) =>
        entry.BrokenParts is { } broken && broken.TryGetValue(partInstanceId, out var b) && b;

    /// <summary>What kind of breakable part this is, by its part name.</summary>
    public BreakableKind BreakableKindOf(string? partName)
    {
        if (partName is null)
            return BreakableKind.None;
        if (_wheelsByPartName is not null && _wheelsByPartName.TryGetValue(partName, out var wheel))
            return wheel.Kind == WheelKind.Leg ? BreakableKind.Leg : BreakableKind.Wheel;
        if (IsDeployablePanelName(partName))
            return BreakableKind.Panel;
        if (IsAntennaName(partName))
            return BreakableKind.Antenna;
        return IsRadiatorName(partName) ? BreakableKind.Radiator : BreakableKind.None;
    }

    private string PartTitleOf(string partName) =>
        _partCatalogueByName is not null && _partCatalogueByName.TryGetValue(partName, out var def) && !string.IsNullOrWhiteSpace(def.Title) ? def.Title! : partName;

    /// <summary>
    /// Breaks a part of a vessel (a leg, wheel or panel) and says so. Returns null, or why not (not a breakable part, already broken). A panel is retracted
    /// by it; a leg or wheel leaves the contact elements from the next step.
    /// </summary>
    public string? BreakPart(int vesselIndex, string partInstanceId, string cause)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return "invalid vessel";
        var entry = World.Vessels[vesselIndex];
        if (!HasPart(entry, partInstanceId))
            return "part not found";
        var partName = PartNameOf(entry, partInstanceId);
        var kind = BreakableKindOf(partName);
        if (kind == BreakableKind.None)
            return "not a part that breaks";
        if (IsBroken(entry, partInstanceId))
            return "already broken";
        var next = new Dictionary<string, bool>(entry.BrokenParts ?? new Dictionary<string, bool>(StringComparer.Ordinal), StringComparer.Ordinal)
        {
            [partInstanceId] = true,
        };
        World.SetBrokenParts(vesselIndex, next);
        if (kind is BreakableKind.Panel or BreakableKind.Antenna or BreakableKind.Radiator)
        {
            var states = new Dictionary<string, DeployState>(entry.DeployStates ?? new Dictionary<string, DeployState>(StringComparer.Ordinal), StringComparer.Ordinal)
            {
                [partInstanceId] = new DeployState(DeployPhase.Retracted, 0.0),
            };
            World.SetDeployStates(vesselIndex, states);
        }
        _wheelOverloadSeconds.Remove(partInstanceId);
        PartBreakCount++;
        // Plan 433: a broken radiator draws nothing (the EC snapshot skips it); a broken antenna is retracted above, so the comm network counts it as unextended.
        if (kind == BreakableKind.Radiator && vesselIndex == PrimaryVesselIndex)
            RebuildEcSnapshot();
        PostMessage(MessageCategory.Vessel, MessageSeverity.Warning, Txt.Get("#PERI_msg_broke_title", PartTitleOf(partName)), cause);
        return null;
    }

    /// <summary>
    /// Feeds one leg or wheel of the primary vessel its load for a step: the stress and impact rules (<see cref="PartBreakage"/>) decide whether it breaks.
    /// Returns true when it did. The ground-contact step calls it for every element; it is public as the seam the tests and the harness use.
    /// </summary>
    /// <param name="loadKilonewtons">The load on this wheel, kilonewtons.</param>
    /// <param name="inContact">Whether the wheel is on the ground; a wheel in the air carries nothing and its touchdown clock restarts.</param>
    public bool ApplyWheelLoad(string partInstanceId, double loadKilonewtons, bool inContact, double dt)
    {
        if (World.Vessels.Count <= PrimaryVesselIndex || _wheelsByPartName is null)
            return false;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (IsBroken(entry, partInstanceId) || !_wheelsByPartName.TryGetValue(PartNameOf(entry, partInstanceId), out var spec))
            return false;
        if (!inContact)
        {
            _wheelContactSeconds.Remove(partInstanceId);
            _wheelOverloadSeconds.Remove(partInstanceId);
            return false;
        }
        _wheelContactSeconds.TryGetValue(partInstanceId, out var contactSeconds);
        _wheelContactSeconds[partInstanceId] = contactSeconds + dt;
        _wheelOverloadSeconds.TryGetValue(partInstanceId, out var overload);
        var broke = PartBreakage.Advance(spec, loadKilonewtons, contactSeconds, dt, ref overload);
        _wheelOverloadSeconds[partInstanceId] = overload;
        if (!broke)
            return false;
        var cause = (spec.Kind == WheelKind.Leg ? "Landing leg" : "Wheel") + " overloaded at " + loadKilonewtons.ToString("F0", CultureInfo.InvariantCulture) + " kN.";
        return BreakPart(PrimaryVesselIndex, partInstanceId, cause) is null;
    }

    private void CheckWheelBreakage(double dt)
    {
        if (_contactElements is not { } elements || _contactStates is not { } states || states.Length != elements.Length)
            return;
        for (var i = 0; i < elements.Length; i++)
            ApplyWheelLoad(elements[i].PartId, states[i].LoadNewtons / 1000.0, states[i].InContact, dt);
    }

    // ---- repair -----------------------------------------------------------------------------------------------------------------------

    private void AddRepairActions(List<PartAction> actions, int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || !IsBroken(World.Vessels[vesselIndex], partInstanceId))
            return;
        var why = RepairRefusal(vesselIndex, partInstanceId);
        actions.Add(new PartAction(ActionRepairPart, Periapsis.Data.Localization.OwnText.Get("#PERI_act_repair"), why is null, why));
    }

    /// <summary>
    /// Why the controlled person cannot repair the part now, or null when they can: they are outside and an engineer of the level the part's kind needs
    /// (<see cref="CrewTraits.LegRepairRefusal"/>, <see cref="CrewTraits.WheelRepairRefusal"/>, <see cref="CrewTraits.SolarRepairRefusal"/>), the part is broken, and it is within reach.
    /// </summary>
    public string? RepairRefusal(int vesselIndex, string partInstanceId)
    {
        if (ActingPerson() is not { } who)
            return Txt.Get("#PERI_rep_only_outside");
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || vesselIndex == PrimaryVesselIndex)
            return "not a part of another craft";
        var entry = World.Vessels[vesselIndex];
        if (!HasPart(entry, partInstanceId) || !IsBroken(entry, partInstanceId))
            return Txt.Get("#PERI_rep_not_broken");
        var gate = BreakableKindOf(PartNameOf(entry, partInstanceId)) switch
        {
            BreakableKind.Leg => CrewTraits.LegRepairRefusal(who.Member.Role, who.Level),
            BreakableKind.Wheel => CrewTraits.WheelRepairRefusal(who.Member.Role, who.Level),
            BreakableKind.Panel => CrewTraits.SolarRepairRefusal(who.Member.Role, who.Level),
            BreakableKind.Antenna => CrewTraits.AntennaRepairRefusal(who.Member.Role, who.Level),
            BreakableKind.Radiator => CrewTraits.RadiatorRepairRefusal(who.Member.Role, who.Level),
            _ => "not a part that breaks",
        };
        return gate ?? ReachRefusal(vesselIndex, partInstanceId, DefaultScienceReachMetres) ?? RepairKitRefusal(PartNameOf(entry, partInstanceId));
    }

    // ---- repair kits (inventory step 8) ---------------------------------------------------------------------------------------------------

    /// <summary>The cargo item a repair uses up (the install's <c>evaRepairKit</c>; its description says a repair uses kits up).</summary>
    public const string EvaRepairKitItem = "evaRepairKit";

    /// <summary>False lets a repair go ahead with no kits (<c>[H]</c>: a game with no way to get kits; the owner decides whether this becomes a setting). Default true.</summary>
    public bool RepairKitsRequired { get; set; } = true;

    /// <summary>
    /// Replaces <see cref="RepairKitsNeeded"/> (tests, and the owner's rule once given): the kits one repair of the named part uses. Null keeps the first cut.
    /// </summary>
    public Func<string, int>? RepairKitCost { get; set; }

    /// <summary>
    /// How many kits repairing a part uses up. <c>[H]</c> (owner observation 5): the install's text says kits are used up and "more than one repair kit may be required for especially large parts" without
    /// a number, so the first cut is one kit for every part until the owner gives the size rule. This is the only place that rule lives.
    /// </summary>
    public int RepairKitsNeeded(string partName) => System.Math.Max(1, RepairKitCost?.Invoke(partName) ?? 1);

    /// <summary>The repair sound the last kit repair played (<c>repair1</c> and <c>repair2</c> alternate; the install's effect names), empty before any; the head plays it.</summary>
    public string LastRepairEffect { get; private set; } = "";

    /// <summary>Repairs done with kits so far (the effect alternates with it).</summary>
    public int RepairsDone { get; private set; }

    /// <summary>"needs 2 repair kits, carrying 1" when the person does not carry enough, else null. Not asked for when kits are not required or the person has no inventory data (no part catalogue).</summary>
    private string? RepairKitRefusal(string partName)
    {
        if (!RepairKitsRequired || CarriedCount(EvaRepairKitItem) is not { } held)
            return null;
        var need = RepairKitsNeeded(partName);
        if (held >= need)
            return null;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        return Txt.Get("#PERI_rep_need_kits", need.ToString(ci), held.ToString(ci));
    }

    private string? ExecuteRepair(int vesselIndex, string partInstanceId)
    {
        if (RepairRefusal(vesselIndex, partInstanceId) is { } refusal)
            return refusal;
        var entry = World.Vessels[vesselIndex];
        var partName = PartNameOf(entry, partInstanceId);
        // Inventory step 8: the kits are used up with the repair (the refusal above already checked there are enough).
        if (RepairKitsRequired && CarriedCount(EvaRepairKitItem) is not null)
        {
            RemoveCarried(EvaRepairKitItem, RepairKitsNeeded(partName));
            LastRepairEffect = RepairsDone % 2 == 0 ? "repair1" : "repair2";
            RepairsDone++;
        }
        var next = new Dictionary<string, bool>(entry.BrokenParts!, StringComparer.Ordinal);
        next.Remove(partInstanceId);
        World.SetBrokenParts(vesselIndex, next.Count > 0 ? next : null);
        PostMessage(MessageCategory.Vessel, MessageSeverity.Good, Txt.Get("#PERI_rep_title", PartTitleOf(partName)),
            ActingPerson()?.Member.Name is { } repairer ? Txt.Get("#PERI_rep_by", repairer) : Txt.Get("#PERI_rep_by_engineer"));
        return null;
    }
}
