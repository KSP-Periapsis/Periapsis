// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;
using Newtonsoft.Json.Linq;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Docs;

/// <summary>One mod folder of a test copy: what the census measured (plan 1477).</summary>
/// <param name="Folder">The top-level <c>GameData</c> folder.</param>
/// <param name="Name">The <c>NAME</c> of the folder's first <c>.version</c> file (author removed), else the folder name.</param>
/// <param name="Version">The <c>VERSION</c> of that file as <c>major.minor.patch[.build]</c>, or <c>-</c> when there is none.</param>
/// <param name="Parts">Parts whose config sits in the folder (after the patch pass), listed or not.</param>
/// <param name="PartsWithUnsupported">Of those, the parts that declare a module with no behaviour here.</param>
/// <param name="UnsupportedModules">Those module names with the number of parts of this folder declaring each, in name order.</param>
public sealed record ModCensusRow(string Folder, string Name, string Version, int Parts, int PartsWithUnsupported, IReadOnlyList<KeyValuePair<string, int>> UnsupportedModules);

/// <summary>
/// Plan 1477: the generated table of <c>docs/43-mod-compatibility.md</c>, one row per top-level folder of a mod test copy. The counts (parts, parts with an unsupported module, which modules)
/// and the version come from <see cref="Census"/>, which reads the copy exactly as a boot does. The status, the open bugs and the plans that touched the mod are hand-written in
/// <see cref="ModCompatibilityNotes"/>; a folder with no note makes the generator throw, so a newly installed mod cannot go undocumented. <c>tools/ModdingDoc</c> rewrites or checks the
/// block (<c>--mods &lt;copy-root&gt; --write|--check</c>), and <c>ModCompatibilityDocTests</c> checks it when <c>PERIAPSIS_MOD_CORPUS</c> names a copy.
/// </summary>
public static class ModCompatibilityDoc
{
    /// <summary>The id of the generated block.</summary>
    public const string BlockId = "mod-table";

    private static string Begin => $"<!-- BEGIN GENERATED: {BlockId} (tools/ModdingDoc --mods, do not edit by hand) -->";

    private static string End => $"<!-- END GENERATED: {BlockId} -->";

    /// <summary>Reads every mod folder of <c>&lt;copyRoot&gt;/GameData</c> the way a boot does (all mods enabled) and counts what each one gives.</summary>
    public static IReadOnlyList<ModCensusRow> Census(string copyRoot)
    {
        var gameData = Path.Combine(copyRoot, "GameData");
        var database = ConfigDatabase.ForInstall(copyRoot, ModSet.AllOf(ModSet.InstalledFolders(gameData)));
        var (catalogue, _) = PartCatalogue.FromDatabase(database);
        var byFolder = new Dictionary<string, List<PartDefinition>>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in catalogue.Parts)
        {
            var folder = part.SourceNode.SourceFile is { } file ? ModOrigin.FolderOf(file) : null;
            if (folder is null)
                continue;
            if (!byFolder.TryGetValue(folder, out var list))
                byFolder[folder] = list = new List<PartDefinition>();
            list.Add(part);
        }
        var rows = new List<ModCensusRow>();
        foreach (var folder in ModSet.InstalledFolders(gameData).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            byFolder.TryGetValue(folder, out var parts);
            parts ??= new List<PartDefinition>();
            var modules = new SortedDictionary<string, int>(StringComparer.Ordinal);
            var withUnsupported = 0;
            foreach (var part in parts)
            {
                var names = catalogue.Modules.UnsupportedOf(part);
                if (names.Count == 0)
                    continue;
                withUnsupported++;
                foreach (var n in names)
                    modules[n] = modules.GetValueOrDefault(n) + 1;
            }
            rows.Add(new ModCensusRow(folder, ModOrigin.Label(gameData, folder), VersionOf(Path.Combine(gameData, folder)), parts.Count, withUnsupported, modules.ToList()));
        }
        return rows;
    }

    /// <summary>The <c>VERSION</c> of the first <c>.version</c> file of a folder (shallowest, then by name) as text, or <c>-</c>.</summary>
    private static string VersionOf(string directory)
    {
        try
        {
            var files = Directory.EnumerateFiles(directory, "*.version", SearchOption.AllDirectories)
                .OrderBy(f => f.Count(c => c is '/' or '\\')).ThenBy(f => f, StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                var token = JObject.Parse(File.ReadAllText(file))["VERSION"];
                if (token is JValue { Type: JTokenType.String } s && !string.IsNullOrWhiteSpace((string?)s))
                    return ((string)s!).Trim(); // "VERSION": "6.6.0"
                if (token is not JObject v)
                    continue;
                var text = $"{(int?)v["MAJOR"] ?? 0}.{(int?)v["MINOR"] ?? 0}.{(int?)v["PATCH"] ?? 0}";
                return v["BUILD"] is { } b && (int)b > 0 ? text + "." + (int)b : text;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException or ArgumentException or InvalidCastException)
        {
            // An unreadable or malformed version file: no version is shown.
        }
        return "-";
    }

    private static string Cell(string text) => text.Replace("|", "\\|").Replace("\r", "").Replace("\n", " ");

    /// <summary>The generated table (header, separator, one row per folder, then the totals line), without the markers.</summary>
    public static string Block(IReadOnlyList<ModCensusRow> rows)
    {
        var sb = new StringBuilder();
        sb.Append("| Mod (folder) | Version | Status | Parts | With an unsupported module | Unsupported modules (parts) | Open bugs and gaps | Plans |\n");
        sb.Append("|---|---|---|---|---|---|---|---|\n");
        foreach (var r in rows)
        {
            var note = ModCompatibilityNotes.For(r.Folder);
            var modules = r.UnsupportedModules.Count == 0 ? "none" : string.Join(", ", r.UnsupportedModules.Select(m => $"`{m.Key}` ({m.Value})"));
            var label = string.Equals(r.Name, r.Folder, StringComparison.OrdinalIgnoreCase) ? $"`{r.Folder}`" : $"{r.Name} (`{r.Folder}`)";
            sb.Append($"| {Cell(label)} | {r.Version} | {note.Status} | {r.Parts} | {r.PartsWithUnsupported} | {Cell(modules)} | {Cell(note.Open)} | {Cell(note.Plans)} |\n");
        }
        sb.Append('\n');
        sb.Append(Totals(rows)).Append('\n');
        return sb.ToString();
    }

    /// <summary>Counts by status, parts in total and parts with an unsupported module in total.</summary>
    public static string Totals(IReadOnlyList<ModCensusRow> rows)
    {
        var byStatus = rows.GroupBy(r => ModCompatibilityNotes.For(r.Folder).Status).ToDictionary(g => g.Key, g => g.Count());
        var parts = string.Join(", ", ModCompatibilityNotes.Statuses.Select(s => $"{s} {byStatus.GetValueOrDefault(s)}"));
        return $"{rows.Count} mod folders: {parts}. Parts {rows.Sum(r => r.Parts)}, of which {rows.Sum(r => r.PartsWithUnsupported)} declare a module with no behaviour.";
    }

    private static string Normalise(string text) => text.Replace("\r\n", "\n");

    /// <summary>The document with the generated block rewritten from <paramref name="rows"/>. A missing marker throws.</summary>
    public static string Apply(string document, IReadOnlyList<ModCensusRow> rows)
    {
        var text = Normalise(document);
        var (start, end) = Span(text);
        return text[..start] + Block(rows) + text[end..];
    }

    /// <summary>True when the block of <paramref name="document"/> differs from <paramref name="rows"/> (a missing marker counts as a difference).</summary>
    public static bool IsStale(string document, IReadOnlyList<ModCensusRow> rows)
    {
        var text = Normalise(document);
        try
        {
            var (start, end) = Span(text);
            return !string.Equals(text[start..end], Block(rows), StringComparison.Ordinal);
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private static (int Start, int End) Span(string text)
    {
        var b = text.IndexOf(Begin + "\n", StringComparison.Ordinal);
        var e = text.IndexOf(End, StringComparison.Ordinal);
        if (b < 0 || e < b)
            throw new InvalidOperationException($"generated block '{BlockId}' markers not found");
        return (b + Begin.Length + 1, e);
    }

    /// <summary>The marker pair, for writing a new document.</summary>
    public static string Markers => Begin + "\n" + End;
}
