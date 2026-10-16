// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>Where a revert puts the craft back, and which craft file it launches.</summary>
/// <param name="CraftPath">The craft file of the flight being reverted.</param>
/// <param name="Site">The site it launches from again.</param>
public readonly record struct RevertTarget(string CraftPath, SpawnSite Site);

/// <summary>
/// Which site a revert returns to and which craft it launches (plan 310, moved out of the Unity host's <c>RevertToPad</c> / <c>CurrentLaunchSite</c> and the
/// Godot <c>RevertToLaunch</c> / <c>FromRunway</c>): the site saved with the flight when there is one (so a loaded save remembers it), otherwise the last site a
/// craft was launched from; the craft file the flight recorded.
/// </summary>
public static class RevertRule
{
    /// <summary>The line for a revert with no craft file to launch.</summary>
    public const string NoCraftMessage = "Cannot revert: the craft file is not known";

    /// <summary>
    /// The site to revert to: <paramref name="savedSite"/> (the session's <c>PrimaryLaunchSite</c> text, case-insensitive) when it names a site,
    /// otherwise <paramref name="lastSite"/>.
    /// </summary>
    public static SpawnSite ResolveSite(string? savedSite, SpawnSite lastSite) =>
        Enum.TryParse<SpawnSite>(savedSite, true, out var saved) && Enum.IsDefined(typeof(SpawnSite), saved) ? saved : lastSite;

    /// <summary>True when the revert returns to the runway (the flight report then says "Revert to runway" and "Revert to SPH").</summary>
    public static bool FromRunway(string? savedSite, SpawnSite lastSite) => ResolveSite(savedSite, lastSite) == SpawnSite.Runway;

    /// <summary>The revert target, or false with the reason when there is nothing to revert to.</summary>
    /// <param name="craftPath">The craft file the flight recorded, or null.</param>
    /// <param name="savedSite">The session's saved launch site text, or null.</param>
    /// <param name="lastSite">The last site a craft was launched from.</param>
    /// <param name="fileExists">Says whether the craft file is still there; null skips the check.</param>
    /// <param name="target">The craft and site when true.</param>
    /// <param name="reason">The line for the player when false.</param>
    public static bool TryResolve(string? craftPath, string? savedSite, SpawnSite lastSite, Func<string, bool>? fileExists, out RevertTarget target, out string? reason)
    {
        if (string.IsNullOrEmpty(craftPath) || (fileExists is not null && !fileExists(craftPath)))
        {
            target = default;
            reason = NoCraftMessage;
            return false;
        }
        target = new RevertTarget(craftPath, ResolveSite(savedSite, lastSite));
        reason = null;
        return true;
    }
}
