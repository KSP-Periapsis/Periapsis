// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Crew;

/// <summary>The roster a launch seats its crew from, plus the message to log when the game's roster could not be read.</summary>
/// <param name="Roster">A copy: the caller may mutate it.</param>
/// <param name="Warning">Null when nothing went wrong; otherwise the warning to log (the roster is then the default).</param>
public readonly record struct LaunchRosterChoice(CrewRoster Roster, string? Warning);

/// <summary>
/// Launch-crew rules that do not need a session (plan 071a/071c, moved out of the Unity host in plan 260): the editor's
/// manifest by part index mapped onto the launched craft's part ids, which roster a launch seats from, and when the
/// roster is applied at all.
/// </summary>
public static class LaunchCrew
{
    /// <summary>
    /// The editor's manifest (part index → names) as craft part instance ids of the launched vessel. An index outside the
    /// assembly is dropped. Null when either input is missing, so "no manifest" stays distinguishable from "empty".
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>>? ManifestByPartId(
        IReadOnlyDictionary<int, IReadOnlyList<string>>? byIndex,
        IReadOnlyList<CraftAssemblyPart>? parts)
    {
        if (byIndex is null || parts is null)
            return null;
        var manifest = new Dictionary<string, IReadOnlyList<string>>();
        foreach (var kv in byIndex)
        {
            if (kv.Key >= 0 && kv.Key < parts.Count)
                manifest[parts[kv.Key].PartInstanceId] = kv.Value;
        }
        return manifest;
    }

    /// <summary>
    /// The roster for a launch: the active game's persistent save when there is one, else a copy of
    /// <paramref name="defaultRoster"/>. A save that does not parse yields the default plus a warning for the host to log.
    /// </summary>
    /// <param name="defaultRoster">The session's own roster; copied, never returned as is.</param>
    /// <param name="persistentSaveText">The game's persistent save text, or null/empty when it has none.</param>
    /// <param name="bodies">The session's bodies, needed to parse the save.</param>
    /// <param name="bodyPositions">The session's body positions.</param>
    /// <param name="bodyVelocities">The session's body velocities.</param>
    public static LaunchRosterChoice ChooseRoster(
        CrewRoster defaultRoster,
        string? persistentSaveText,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3>? bodyPositions,
        IReadOnlyDictionary<int, Vec3>? bodyVelocities)
    {
        Guard.ThrowIfNull(defaultRoster);
        var roster = defaultRoster.Clone();
        string? warning = null;
        try
        {
            if (!string.IsNullOrEmpty(persistentSaveText))
                roster = SimWorld.FromFlightSave(persistentSaveText!, bodies, bodyPositions, bodyVelocities).Roster.Clone();
        }
        catch (Exception e)
        {
            roster = defaultRoster.Clone();
            warning = "[Periapsis] Launch crew: could not read the game's roster, using the default: " + e.Message;
        }
        return new LaunchRosterChoice(roster, warning);
    }

    /// <summary>The roster is applied only when the editor chose a manifest or there is an active game (plan 071a).</summary>
    public static bool ShouldApply(IReadOnlyDictionary<string, IReadOnlyList<string>>? manifest, string? activeGameSlug) =>
        manifest is not null || !string.IsNullOrEmpty(activeGameSlug);
}
