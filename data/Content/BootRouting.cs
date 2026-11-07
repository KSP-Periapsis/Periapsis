// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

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
    /// <summary>
    /// Plan 1541: <c>-harness</c> given before the <c>--</c> separator is an engine argument the engine ignores, and the head then showed its start menu on the owner's desktop.
    /// Returns true when a harness request sits among the engine's own arguments and not among the user arguments: the launch is refused (no window, an error, exit 2).
    /// </summary>
    public static bool HarnessBeforeSeparator(string[] engineArgs, string[] userArgs) =>
        Array.Exists(engineArgs, a => IsHarnessFlag(a)) && !Array.Exists(userArgs, a => IsHarnessFlag(a));

    private static bool IsHarnessFlag(string a) => string.Equals(a, "-harness", StringComparison.OrdinalIgnoreCase);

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
