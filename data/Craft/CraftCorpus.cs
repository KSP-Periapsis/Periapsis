// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Craft;

/// <summary>One craft file parse outcome for corpus / CLI reporting.</summary>
public readonly record struct CraftFileResult(string Path, bool Success, string? Error, int PartCount);

/// <summary>
/// Walk install trees for <c>*.craft</c> and parse with <see cref="CraftDocument"/>.
/// </summary>
public static class CraftCorpus
{
    /// <summary>
    /// Enumerate craft files under <paramref name="root"/> (recursive). Prefer Ships/ + GameData but
    /// includes any <c>*.craft</c> under root.
    /// </summary>
    public static IEnumerable<string> EnumerateCraftFiles(string root)
    {
        Guard.ThrowIfNull(root);
        if (!Directory.Exists(root))
            yield break;

        foreach (var path in Directory.EnumerateFiles(root, "*.craft", SearchOption.AllDirectories)
                     .OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            yield return path;
    }

    /// <summary>Parse each craft file; isolate errors per path.</summary>
    public static IReadOnlyList<CraftFileResult> ValidateAll(string root)
    {
        var results = new List<CraftFileResult>();
        foreach (var path in EnumerateCraftFiles(root))
        {
            try
            {
                var craft = CraftDocument.Parse(File.ReadAllText(path));
                results.Add(new CraftFileResult(path, true, null, craft.Parts.Count));
            }
            catch (Exception ex)
            {
                results.Add(new CraftFileResult(path, false, ex.Message, 0));
            }
        }

        return results;
    }

    public static (int Total, int Pass, int Fail, int TotalParts) Summarize(IReadOnlyList<CraftFileResult> results)
    {
        var pass = 0;
        var fail = 0;
        var parts = 0;
        foreach (var r in results)
        {
            if (r.Success)
            {
                pass++;
                parts += r.PartCount;
            }
            else
            {
                fail++;
            }
        }

        return (results.Count, pass, fail, parts);
    }
}
