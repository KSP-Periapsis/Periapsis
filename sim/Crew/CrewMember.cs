// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Sim.Crew;

/// <summary>What a crew member does aboard (plan 071a). Our vocabulary; the save literal is mapped in <see cref="CrewRosterConfig"/>.</summary>
public enum CrewRole
{
    Pilot,
    Engineer,
    Scientist,
    Tourist,
}

/// <summary>Where a crew member is (plan 071a).</summary>
public enum CrewStatus
{
    /// <summary>In the roster, not aboard anything.</summary>
    Available,

    /// <summary>In a seat of some vessel.</summary>
    Assigned,

    /// <summary>Outside, as an EVA vessel of their own (071b).</summary>
    Eva,

    /// <summary>Killed: their part was destroyed with them in it.</summary>
    Lost,

    /// <summary>Missing: their vessel was terminated in the tracking station (plan 334), or a save says so. Not assignable until <see cref="CrewMember.RespawnAtUt"/>, if one is set.</summary>
    Missing,
}

/// <summary>
/// One person in the roster (plan 071a). <see cref="Name"/> is the identity: saves name occupants by it
/// (<c>docs/01</c> §12.4.1, 87 of 87 <c>crew =</c> values resolve to a roster name). Only members whose
/// <see cref="SaveType"/> is <c>Crew</c> or <c>Tourist</c> belong to the player; others (e.g. the 1,359
/// <c>Unowned</c> entries in the reference saves) are carried through a load/save unread.
/// </summary>
/// <param name="Name">Display name and identity.</param>
/// <param name="Role">Pilot, engineer, scientist or tourist.</param>
/// <param name="Status">Available, assigned, on EVA, lost or missing.</param>
/// <param name="Female">The save's <c>gender</c>, kept so a round trip is faithful.</param>
/// <param name="SaveType">The save's <c>type</c> literal (<c>Crew</c>, <c>Tourist</c>, <c>Applicant</c>, <c>Unowned</c>).</param>
/// <param name="RespawnAtUt">Plan 334: for a missing member, the universal time they return to the roster (the save's <c>inactiveTimeEnd</c>); null when they do not come back by themselves.</param>
/// <param name="Preserved">Every pair and child node of the save's entry this model does not interpret, in order, re-emitted verbatim.</param>
public sealed record CrewMember(
    string Name,
    CrewRole Role,
    CrewStatus Status,
    bool Female = false,
    string SaveType = CrewMember.CrewType,
    IReadOnlyList<ConfigElement>? Preserved = null,
    double? RespawnAtUt = null)
{
    /// <summary>The save <c>type</c> of player crew.</summary>
    public const string CrewType = "Crew";

    /// <summary>A player's crew member (crew or tourist), as opposed to an entry carried through unread.</summary>
    public bool IsPlayerCrew => SaveType is CrewType or "Tourist";

    /// <summary>Can be put in a seat now.</summary>
    public bool IsAssignable => IsPlayerCrew && Status == CrewStatus.Available;

    // ── Plan 395: what the save's pairs say about the person, read from the pairs preserved verbatim (so a round trip is byte-identical) ──

    /// <summary>The save's <c>brave</c> (courage), 0 to 1; null when the entry has none.</summary>
    public double? Courage => ReadNumber("brave");

    /// <summary>The save's <c>dumb</c> (stupidity), 0 to 1; null when the entry has none.</summary>
    public double? Stupidity => ReadNumber("dumb");

    /// <summary>The save's <c>badS</c>: true when set.</summary>
    public bool IsBadass => ReadFlag("badS") == true;

    /// <summary>The save's <c>veteran</c>: true when set.</summary>
    public bool IsVeteran => ReadFlag("veteran") == true;

    /// <summary>The save's <c>hasHelmetOn</c>; true when the entry has none (a person made by this game wears it).</summary>
    public bool HelmetOn => ReadFlag("hasHelmetOn") ?? true;

    /// <summary>The colour of the person's headlamp, red, green and blue in 0 to 1: the save's <c>lightR</c>, <c>lightG</c>, <c>lightB</c>; white when the entry has none.</summary>
    public (double R, double G, double B) LampColour =>
        (ReadNumber("lightR") ?? 1.0, ReadNumber("lightG") ?? 1.0, ReadNumber("lightB") ?? 1.0);

    /// <summary>A copy with the pair <paramref name="key"/> set to <paramref name="value"/>: the preserved pair is replaced in place, else added after the last pair and before the first child node.</summary>
    public CrewMember WithPair(string key, string value)
    {
        var list = Preserved is null ? new List<ConfigElement>() : new List<ConfigElement>(Preserved);
        var at = list.FindIndex(e => e is ConfigPair p && string.Equals(p.Key, key, StringComparison.Ordinal));
        if (at >= 0)
        {
            list[at] = new ConfigPair(key, value);
            return this with { Preserved = list };
        }
        var firstNode = list.FindIndex(e => e is ConfigNode);
        list.Insert(firstNode >= 0 ? firstNode : list.Count, new ConfigPair(key, value));
        return this with { Preserved = list };
    }

    /// <summary>A copy with the helmet on or off (the save's <c>hasHelmetOn</c>, written the way the saves write a boolean).</summary>
    public CrewMember WithHelmet(bool on) => WithPair("hasHelmetOn", on ? "True" : "False");

    // ── Plan 408: the flight log and the experience, kept as the save's own nodes and pairs (FLIGHT_LOG, CAREER_LOG, extraXP) so a round trip keeps them ──

    /// <summary>The save's <c>extraXP</c> (points added outside the log, such as a lab's level-up); 0 when the entry has none.</summary>
    public double ExtraPoints => ReadNumber("extraXP") ?? 0.0;

    /// <summary>The preserved child node called <paramref name="name"/>, or null.</summary>
    public ConfigNode? NodeOf(string name)
    {
        if (Preserved is null)
            return null;
        foreach (var e in Preserved)
        {
            if (e is ConfigNode n && string.Equals(n.Name, name, StringComparison.Ordinal))
                return n;
        }
        return null;
    }

    /// <summary>A copy with the child node <paramref name="node"/> in place of the one of that name, or added at the end.</summary>
    public CrewMember WithNode(ConfigNode node)
    {
        var list = Preserved is null ? new List<ConfigElement>() : new List<ConfigElement>(Preserved);
        var at = list.FindIndex(e => e is ConfigNode n && string.Equals(n.Name, node.Name, StringComparison.Ordinal));
        if (at >= 0)
            list[at] = node;
        else
            list.Add(node);
        return this with { Preserved = list };
    }

    // ── Plan 447 (inventory step 5): what the person carries, the save's own INVENTORY node kept as read ──

    /// <summary>The person's own items: the save's <c>INVENTORY</c> child with its <c>STOREDPARTS</c>, or null when the entry has none (a person made by this game carries their start items when they go outside).</summary>
    public Periapsis.Data.Inventory.InventoryModuleState? Inventory =>
        NodeOf(Periapsis.Sim.Inventory.RosterInventory.NodeName) is { } node && Periapsis.Sim.Inventory.RosterInventory.IsPersonInventory(node)
            ? Periapsis.Data.Inventory.InventoryModuleState.TryRead(node) : null;

    /// <summary>The save's <c>suit</c> (<c>Default</c> in all 1,866 entries of the reference saves; <c>Slim</c> names the slim-suit figure), <c>Default</c> when the entry has none (plan 1454).</summary>
    public string SuitName => PairValue("suit") ?? "Default";

    /// <summary>True when the save's <c>suit</c> is <c>Slim</c>: the in-cockpit figure is the slim-suit rig (plan 1454).</summary>
    public bool IsSlimSuit => string.Equals(SuitName, "Slim", StringComparison.OrdinalIgnoreCase);

    /// <summary>The preserved pair <paramref name="key"/> read as a number, or null (plan 668: <c>gExperienced</c>).</summary>
    public double? PairNumber(string key) => ReadNumber(key);

    /// <summary>The preserved pair <paramref name="key"/> read as True or False, or null (plan 668: <c>outDueToG</c>).</summary>
    public bool? PairFlag(string key) => ReadFlag(key);

    private string? PairValue(string key)
    {
        if (Preserved is null)
            return null;
        foreach (var e in Preserved)
        {
            if (e is ConfigPair p && string.Equals(p.Key, key, StringComparison.Ordinal))
                return p.Value;
        }
        return null;
    }

    private double? ReadNumber(string key) =>
        double.TryParse(PairValue(key), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;

    private bool? ReadFlag(string key) => PairValue(key) switch
    {
        null => null,
        var v when string.Equals(v, "True", StringComparison.OrdinalIgnoreCase) => true,
        var v when string.Equals(v, "False", StringComparison.OrdinalIgnoreCase) => false,
        _ => null,
    };
}
