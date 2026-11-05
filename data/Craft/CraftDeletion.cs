// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Craft;

/// <summary>Plan 1488: removing a saved craft from the load list.</summary>
public static class CraftDeletion
{
    /// <summary>True when the player may delete this craft: the game's own, never the install's stock craft.</summary>
    public static bool CanDelete(CraftListEntry entry) => entry.Source == CraftSource.Game;

    /// <summary>Deletes the craft file and its thumbnail. False (and nothing touched) for a stock craft or a file that is gone.</summary>
    public static bool Delete(CraftListEntry entry)
    {
        if (!CanDelete(entry) || !File.Exists(entry.Path))
            return false;
        File.Delete(entry.Path);
        if (entry.ThumbnailPath is { } thumb && File.Exists(thumb))
            File.Delete(thumb);
        return true;
    }
}
