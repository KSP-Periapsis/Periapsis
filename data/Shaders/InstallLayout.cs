// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Shaders;

/// <summary>
/// Where the pieces docs/27 §5 needs sit in an install, found by shape rather than by a fixed name (ADR-015: the
/// Windows, Linux and macOS players lay their data out differently). Plan 216.
/// </summary>
public static class InstallLayout
{
    // File kinds that are never UnityFS bundles; skipping them keeps the template search from opening every texture.
    private static readonly HashSet<string> NonBundleExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".cfg", ".mu", ".dds", ".png", ".tga", ".jpg", ".mbm", ".truecolor", ".wav", ".ogg", ".craft", ".loadmeta",
        ".txt", ".dll", ".mission", ".version", ".xml", ".json", ".csv", "._cfg", ".pdb", ".md",
    };

    /// <summary>
    /// The player's data folder: a <c>*_Data</c> folder holding <c>globalgamemanagers</c> (Windows and Linux players),
    /// or <c>*.app/Contents/Resources/Data</c> (macOS). Null when none is found.
    /// </summary>
    public static string? PlayerDataDirectory(string installRoot)
    {
        if (!Directory.Exists(installRoot)) return null;
        foreach (var d in Directory.GetDirectories(installRoot).OrderBy(x => x, StringComparer.Ordinal))
        {
            if (d.EndsWith("_Data", StringComparison.Ordinal) && File.Exists(Path.Combine(d, "globalgamemanagers")))
                return d;
        }
        foreach (var app in Directory.GetDirectories(installRoot, "*.app").OrderBy(x => x, StringComparer.Ordinal))
        {
            var d = Path.Combine(app, "Contents", "Resources", "Data");
            if (File.Exists(Path.Combine(d, "globalgamemanagers")))
                return d;
        }
        return null;
    }

    /// <summary>The player's SerializedFiles that can carry objects: <c>*.assets</c>, <c>level*</c>, <c>globalgamemanagers</c>.</summary>
    public static IReadOnlyList<string> PlayerFiles(string dataDirectory) =>
        Directory.EnumerateFiles(dataDirectory)
            .Where(f =>
            {
                var n = Path.GetFileName(f);
                return n.EndsWith(".assets", StringComparison.Ordinal)
                    || (n.StartsWith("level", StringComparison.Ordinal) && n.IndexOf('.') < 0)
                    || n == "globalgamemanagers";
            })
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

    /// <summary>Engine binaries that may hold the shared type-tree string table (docs/27 §3.3), per OS layout.</summary>
    public static IEnumerable<string> EngineBinaryCandidates(string installRoot)
    {
        yield return Path.Combine(installRoot, "UnityPlayer.dll");
        yield return Path.Combine(installRoot, "UnityPlayer.so");
        if (!Directory.Exists(installRoot)) yield break;
        foreach (var app in Directory.GetDirectories(installRoot, "*.app").OrderBy(x => x, StringComparer.Ordinal))
            yield return Path.Combine(app, "Contents", "Frameworks", "UnityPlayer.dylib");
    }

    /// <summary>Load the shared string table from the first engine binary that carries it; null when none does.</summary>
    public static CommonStringTable? LoadCommonStrings(string installRoot)
    {
        foreach (var candidate in EngineBinaryCandidates(installRoot))
        {
            if (!File.Exists(candidate)) continue;
            var table = CommonStringTable.FromEngineBinary(File.ReadAllBytes(candidate));
            if (table != null && table.Count > 0) return table;
        }
        return null;
    }

    /// <summary>The install's build identity file bytes (<c>buildID64.txt</c>, else <c>buildID.txt</c>); empty when neither exists.</summary>
    public static byte[] BuildIdBytes(string installRoot)
    {
        foreach (var name in new[] { "buildID64.txt", "buildID.txt" })
        {
            var p = Path.Combine(installRoot, name);
            if (File.Exists(p)) return File.ReadAllBytes(p);
        }
        return Array.Empty<byte>();
    }

    /// <summary>Candidate bundle files under <c>GameData</c>, smallest first (docs/27 §5 step 1).</summary>
    public static IEnumerable<string> BundleCandidatesSmallestFirst(string installRoot)
    {
        var gameData = Path.Combine(installRoot, "GameData");
        if (!Directory.Exists(gameData)) return Array.Empty<string>();
        return Directory.EnumerateFiles(gameData, "*", SearchOption.AllDirectories)
            .Where(f => !NonBundleExtensions.Contains(Path.GetExtension(f)))
            .Select(f => new FileInfo(f))
            .Where(fi => fi.Length > 64)
            .OrderBy(fi => fi.Length)
            .ThenBy(fi => fi.FullName, StringComparer.Ordinal)
            .Select(fi => fi.FullName)
            .Where(UnityFs.IsUnityFs);
    }
}
