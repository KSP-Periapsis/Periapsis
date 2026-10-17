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
}
