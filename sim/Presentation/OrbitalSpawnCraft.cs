// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;

namespace Periapsis.Sim.Presentation;

/// <summary>Which craft an orbital spawn (docking pair, single orbital craft) uses. Plan 034/060, moved out of the host in plan 260.</summary>
public static class OrbitalSpawnCraft
{
    /// <summary>The docking-test craft's file name in a game's <c>Ships/VAB</c> folder.</summary>
    public const string DockCraftFileName = "dock.craft";

    /// <summary>
    /// The active game's <c>dock.craft</c> when it exists, else the selected craft when that file exists, else null.
    /// </summary>
    /// <param name="gameVabFolder">The active game's <c>Ships/VAB</c> folder, or null when there is no active game.</param>
    /// <param name="selectedCraftPath">The last selected craft file, or null.</param>
    public static string? Resolve(string? gameVabFolder, string? selectedCraftPath)
    {
        if (!string.IsNullOrEmpty(gameVabFolder))
        {
            var gameDock = Path.Combine(gameVabFolder!, DockCraftFileName);
            if (File.Exists(gameDock))
                return gameDock;
        }

        if (!string.IsNullOrEmpty(selectedCraftPath) && File.Exists(selectedCraftPath))
            return selectedCraftPath;
        return null;
    }
}
