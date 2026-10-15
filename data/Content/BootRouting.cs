// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Content;

/// <summary>What a head was asked to enter at start-up: nothing (show the menu), a flight, or the space centre.</summary>
public enum BootEntry
{
    /// <summary>No request: the player picks from the start menu.</summary>
    None,

    /// <summary>A craft launch or a saved flight (a resume).</summary>
    Flight,

    /// <summary>The space-centre hub.</summary>
    SpaceCentre,
}

/// <summary>Where start-up goes next.</summary>
public enum BootDestination
{
    /// <summary>The install folder is missing or not valid: ask for it.</summary>
    PathPicker,

    /// <summary>A valid install and no request: the start menu.</summary>
    StartMenu,

    /// <summary>A valid install and a flight request.</summary>
    Flight,

    /// <summary>A valid install and a space-centre request.</summary>
    SpaceCentre,
}

/// <summary>
/// The boot routing decision both heads share (plan 272): no valid install goes to the folder picker whatever else was asked, because
/// nothing else can run without one; with an install, a request is honoured and no request shows the menu.
/// </summary>
public static class BootRouting
{
    /// <param name="installPath">The remembered or passed install folder; null or empty when none.</param>
    /// <param name="entry">What was asked for at start-up.</param>
    public static BootDestination Decide(string? installPath, BootEntry entry)
    {
        if (!InstallValidator.Validate(installPath).IsValid)
            return BootDestination.PathPicker;
        return entry switch
        {
            BootEntry.Flight => BootDestination.Flight,
            BootEntry.SpaceCentre => BootDestination.SpaceCentre,
            _ => BootDestination.StartMenu,
        };
    }
}
