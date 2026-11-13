// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Content;

/// <summary>
/// Where an install keeps its player data folder (the <c>.assets</c> files, <c>Managed/</c>, <c>Resources/</c>), per edition (plan 1637).
/// Every reader that opens that folder asks <see cref="ResolveDataDirectory"/> or <see cref="DataDirectoryOf"/> instead of joining a fixed name.
/// </summary>
/// <remarks>
/// Order tried, first existing folder wins:
/// <list type="number">
/// <item><c>KSP_x64_Data</c>: the Windows edition (and the 64-bit Linux player).</item>
/// <item><c>KSP_Data</c>: the Linux edition's other player name <b>[P]</b> (not seen on a real install by us).</item>
/// <item><c>KSP.app/Contents/Resources/Data</c>: the macOS edition (owner's directory listing, 2026-11-13). The launcher bundle
/// (<c>KSPLauncher.app</c>) has a <c>Contents/Resources/Data</c> of its own; it is the launcher's and is never picked.</item>
/// </list>
/// These names are loader literals (the folders the install ships), not project-chosen text.
/// </remarks>
public static class InstallLayout
{
    /// <summary>The Windows edition's data folder name.</summary>
    public const string WindowsDataFolderName = "KSP_x64_Data";

    /// <summary>The data folders tried in order, as path segments relative to the install root.</summary>
    public static readonly IReadOnlyList<string[]> DataFolderCandidates = new[]
    {
        new[] { WindowsDataFolderName },
        new[] { "KSP_Data" },
        new[] { "KSP.app", "Contents", "Resources", "Data" },
    };

    /// <summary>The install's data folder (full path), or null when none of <see cref="DataFolderCandidates"/> exists.</summary>
    public static string? ResolveDataDirectory(string? installRoot)
    {
        if (string.IsNullOrWhiteSpace(installRoot))
            return null;
        foreach (var segments in DataFolderCandidates)
        {
            var path = Path.Combine(installRoot, Path.Combine(segments));
            if (Directory.Exists(path))
                return Path.GetFullPath(path);
        }
        return null;
    }

    /// <summary>
    /// The install's data folder: the resolved one, or <c>&lt;root&gt;/KSP_x64_Data</c> when none exists (so a reader that
    /// reports a missing folder names the Windows one, as it did before plan 1637). Null only for an empty root.
    /// </summary>
    public static string? DataDirectoryOf(string? installRoot)
    {
        if (string.IsNullOrWhiteSpace(installRoot))
            return null;
        return ResolveDataDirectory(installRoot) ?? Path.Combine(installRoot, WindowsDataFolderName);
    }

    /// <summary><see cref="DataDirectoryOf"/> for a non-null root (never null).</summary>
    public static string DataDirectory(string installRoot) =>
        DataDirectoryOf(installRoot) ?? throw new ArgumentException("An install root is required.", nameof(installRoot));

    /// <summary>The install root for a data folder given directly (any of <see cref="DataFolderCandidates"/>), or null when the path is not one.</summary>
    public static string? InstallRootOfDataDirectory(string dataDirectory)
    {
        var full = Path.GetFullPath(dataDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (var segments in DataFolderCandidates)
        {
            var dir = full;
            var match = true;
            for (var i = segments.Length - 1; i >= 0 && match; i--)
            {
                if (!string.Equals(Path.GetFileName(dir), segments[i], StringComparison.OrdinalIgnoreCase))
                    match = false;
                else
                    dir = Path.GetDirectoryName(dir) ?? "";
            }
            if (match && dir.Length > 0)
                return dir;
        }
        return null;
    }
}
