// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Craft;

/// <summary>
/// Where a craft's thumbnail picture is (plan 649). The install keeps one beside its <c>Ships</c> folders at
/// <c>Ships/@thumbs/&lt;VAB|SPH&gt;/&lt;craft file name&gt;.png</c> (observed in the shipped folder tree: <c>Ships/@thumbs/VAB/Agena 1.png</c> for
/// <c>Ships/VAB/Agena 1.craft</c>), so a game's own craft follows the same rule and the install's pictures are found by the same function.
/// </summary>
public static class CraftThumbnails
{
    /// <summary>The folder that holds the building folders' pictures, next to them under <c>Ships</c>.</summary>
    public const string FolderName = "@thumbs";

    /// <summary>The thumbnail file of a craft file: <c>&lt;Ships&gt;/@thumbs/&lt;building folder&gt;/&lt;name&gt;.png</c>. Null when the craft sits at a root and has no building folder.</summary>
    public static string? PathFor(string craftPath)
    {
        if (string.IsNullOrEmpty(craftPath))
            return null;
        var full = Path.GetFullPath(craftPath);
        var building = Path.GetDirectoryName(full);
        var ships = string.IsNullOrEmpty(building) ? null : Path.GetDirectoryName(building);
        if (string.IsNullOrEmpty(building) || string.IsNullOrEmpty(ships))
            return null;
        return Path.Combine(ships, FolderName, Path.GetFileName(building), Path.GetFileNameWithoutExtension(full) + ".png");
    }
}
