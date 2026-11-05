// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// The display-resolution rules every head shares (plan 313; they lived in the Unity applier and settings pane): how a list of reported sizes becomes the picker's list
/// and how a size reads. The keep-or-revert countdown was removed by plan 1493: a resolution is chosen and applied with the Apply button like the other display options.
/// </summary>
public static class ResolutionRules
{
    /// <summary>
    /// The picker's list from the sizes a display reports: non-positive sizes dropped, duplicates (one per refresh rate) collapsed, sorted width descending then
    /// height descending, so the list reads top-down from the display's native size.
    /// </summary>
    public static IReadOnlyList<(int Width, int Height)> Available(IEnumerable<(int Width, int Height)> reported)
    {
        var seen = new HashSet<(int, int)>();
        var list = new List<(int Width, int Height)>();
        foreach (var size in reported)
        {
            if (size.Width > 0 && size.Height > 0 && seen.Add(size))
                list.Add(size);
        }
        list.Sort((a, b) => a.Width != b.Width ? b.Width.CompareTo(a.Width) : b.Height.CompareTo(a.Height));
        return list;
    }

    /// <summary>The picker label of a size, e.g. <c>1920x1080</c>.</summary>
    public static string Format(int width, int height) => $"{width}x{height}";
}
