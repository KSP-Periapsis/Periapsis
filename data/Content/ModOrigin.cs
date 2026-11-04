// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace Periapsis.Data.Content;

/// <summary>
/// Plan 1471: which mod a part comes from, for the part hover. The origin is the top-level folder of <c>GameData</c> the part's config sits in
/// ("Stock" for <c>Squad</c> and <c>SquadExpansion</c>); a mod's display name is the <c>NAME</c> of the first <c>.version</c> file in its folder (the mods' own
/// version-check files), else the folder name.
/// </summary>
public static class ModOrigin
{
    /// <summary>The word shown for the stock folders.</summary>
    public const string StockLabel = "Stock";

    /// <summary>The top-level <c>GameData</c> folder of a '/'-separated relative path, or null for a file straight in <c>GameData</c>.</summary>
    public static string? FolderOf(string relativePath)
    {
        var slash = relativePath.IndexOf('/');
        return slash > 0 ? relativePath.Substring(0, slash) : null;
    }

    /// <summary>The label of <paramref name="folder"/> under <paramref name="gameData"/>: "Stock", the <c>.version</c> name, or the folder name.</summary>
    public static string Label(string gameData, string folder)
    {
        if (ModFolderReport.IsStockFolder(folder))
            return StockLabel;
        return VersionName(Path.Combine(gameData, folder)) ?? folder;
    }

    private static string? VersionName(string directory)
    {
        try
        {
            var files = Directory.EnumerateFiles(directory, "*.version", SearchOption.AllDirectories)
                .OrderBy(f => f.Count(c => c is '/' or '\\')).ThenBy(f => f, StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                var name = JObject.Parse(File.ReadAllText(file)).Value<string>("NAME");
                if (!string.IsNullOrWhiteSpace(name))
                    return Tidy(name);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            // An unreadable or malformed version file: the folder name stands.
        }
        return null;
    }

    private static readonly Regex Author = new(@"\s+by\s+.+$", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"Fuel Tanks Plus (FTP) by NecroBones" is shown as "Fuel Tanks Plus (FTP)": the author belongs to the mod's page, not a one-line origin.</summary>
    public static string Tidy(string name)
    {
        var t = Author.Replace(name.Trim(), "").Trim();
        return t.Length > 0 ? t : name.Trim();
    }
}
