// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Presentation;

/// <summary>Where a load puts the player (plan 1511).</summary>
public enum LoadScene
{
    /// <summary>The space-centre hub; whatever vessels the save holds are kept behind it.</summary>
    SpaceCentre,

    /// <summary>The flight, with the vessel that was active when the save was written.</summary>
    Flight,
}

/// <summary>
/// Plan 1511, the original game's rule: loading the running game (the persistent save and the autosaves, which the start menu and the load list open) goes to the space centre; only a quicksave
/// or a save the player named resumes the flight it was written in. A save written in the space centre, or one with no vessel the player can fly (<see cref="FlightResumeResult.HoldsNoVessel"/>:
/// the active one is gone, a rescue target, debris), goes to the space centre whatever its name.
/// </summary>
public static class LoadDestination
{
    /// <summary>True for the running game's own save points: the persistent save and the autosaves.</summary>
    public static bool IsAutosave(string? savePointName) =>
        savePointName is not null && GameFolder.AutosaveNames.Contains(savePointName, StringComparer.OrdinalIgnoreCase);

    /// <summary>The scene a load of <paramref name="savePointName"/> enters.</summary>
    /// <param name="savePointName">The save point being loaded.</param>
    /// <param name="savedInSpaceCentre">The save was written in the space centre.</param>
    /// <param name="holdsNoFlyableVessel">The resume left no vessel the player can control as the active one.</param>
    public static LoadScene Decide(string? savePointName, bool savedInSpaceCentre, bool holdsNoFlyableVessel)
    {
        if (holdsNoFlyableVessel)
            return LoadScene.SpaceCentre;
        // Plan 2150: a quicksave goes to the flight of its active vessel even when it was written in the space centre (the original game's quickload).
        if (string.Equals(savePointName, GameFolder.QuicksaveName, StringComparison.OrdinalIgnoreCase))
            return LoadScene.Flight;
        if (savedInSpaceCentre || IsAutosave(savePointName))
            return LoadScene.SpaceCentre;
        return LoadScene.Flight;
    }
}
