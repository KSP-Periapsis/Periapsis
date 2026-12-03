// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Diagnostics;

/// <summary>A mod of the load order as the game used it (plan 2019): its GameData folder, its name and its version ("-" when none is known).</summary>
public sealed record BugReportMod(string Folder, string Name, string Version);

/// <summary>A mod that did not load, and why (plan 2019). <paramref name="Folder"/> is "" when the failure is not about one folder.</summary>
public sealed record BugReportSkip(string Folder, string Reason);

/// <summary>
/// The mod facts a "Report bug" states (plan 2019): whether the native mod host is on, the GameData path, the mods in load order and the ones that did not load.
/// </summary>
public sealed record BugReportModFacts(bool HostOn, string GameDataPath, IReadOnlyList<BugReportMod> Loaded, IReadOnlyList<BugReportSkip> Skipped);

/// <summary>One warning or error text of the whole log and how many times it was logged (plan 2019).</summary>
public sealed record BugReportProblem(string Text, int Count);

/// <summary>
/// Plan 2019: the mod list and the grouped warnings and errors that the "Report bug" puts in the issue body and at the top of the saved log.txt. Every text
/// passes <see cref="BugReport.ScrubPaths"/>. The body keeps each list within a budget of encoded characters (the address must stay under
/// <see cref="BugReport.MaxUrlLength"/>) and says how many rows it left out; log.txt keeps every row.
/// </summary>
public static class BugReportMods
{
    /// <summary>The longest a mod or problem row is kept in the body or the header (longer ones are cut with an ellipsis).</summary>
    public const int MaxRowLength = 120;

    /// <summary>Encoded characters the body's mod section may take (both lists together).</summary>
    public const int BodyModsBudget = 1500;

    /// <summary>Encoded characters the body's warnings-and-errors section may take.</summary>
    public const int BodyProblemsBudget = 1000;

    /// <summary>
    /// The mod lines the saved log.txt starts with (no trimming): the host state, the GameData path, the mods in load order and the skipped mods.
    /// </summary>
    public static IReadOnlyList<string> HeaderLines(BugReportModFacts facts, IEnumerable<string?>? personal = null)
    {
        var lines = new List<string>
        {
            "Native mod host: " + (facts.HostOn ? "on" : "off (the mod DLLs did not run)"),
            "GameData: " + BugReport.ScrubPaths(facts.GameDataPath, personal),
            "Mods in load order (" + facts.Loaded.Count + "):",
        };
        lines.AddRange(facts.Loaded.Count == 0 ? new[] { "  none" } : facts.Loaded.Select(m => "  " + ModText(m, personal)));
        lines.Add("Mods skipped (" + facts.Skipped.Count + "):");
        lines.AddRange(facts.Skipped.Count == 0 ? new[] { "  none" } : facts.Skipped.Select(s => "  " + SkipText(s, personal)));
        return lines;
    }

    /// <summary>
    /// The body's "Mods" section (markdown, ends in a blank line): the host state, the mods in load order and the skipped ones, each list kept within the budget.
    /// </summary>
    public static string BodySection(BugReportModFacts facts, IEnumerable<string?>? personal = null, int budget = BodyModsBudget)
    {
        var loadedBudget = budget * 3 / 4;
        var skippedBudget = budget - loadedBudget;
        var sb = new System.Text.StringBuilder();
        sb.Append("### Mods\n");
        sb.Append(facts.HostOn
            ? "Native mod host: on. "
            : "Native mod host: off, the mod DLLs did not run. ");
        sb.Append("Loaded in order: " + facts.Loaded.Count + ". Skipped: " + facts.Skipped.Count + ".\n");
        var loadedRows = facts.Loaded.Select(m => "- " + ModText(m, personal)).ToList();
        sb.Append(JoinRows(loadedRows.Count == 0 ? new[] { "- none" } : Fit(loadedRows, loadedBudget)));
        if (facts.Skipped.Count > 0)
        {
            sb.Append("\nSkipped:\n");
            var skippedRows = facts.Skipped.Select(s => "- " + SkipText(s, personal)).ToList();
            sb.Append(JoinRows(Fit(skippedRows, skippedBudget)));
        }
        sb.Append('\n');
        return sb.ToString();
    }

    /// <summary>
    /// The warnings and errors of the whole log as the saved log.txt's header lines: the total, then each text with its count, most frequent first.
    /// </summary>
    public static IReadOnlyList<string> ProblemHeaderLines(int total, IReadOnlyList<BugReportProblem> groups)
    {
        var lines = new List<string> { "Warnings and errors since the start: " + total + " (" + groups.Count + " kinds, most frequent first):" };
        if (total == 0)
            lines.Add("  none");
        lines.AddRange(groups.Select(g => "  " + g.Count + " x " + g.Text));
        var unlisted = total - groups.Sum(g => g.Count);
        if (unlisted > 0)
            lines.Add("  + " + unlisted + " lines of kinds the log did not keep (counted only)");
        return lines;
    }

    /// <summary>
    /// The body's warnings-and-errors section (markdown, ends in a blank line): the whole log's total and the grouped texts, kept within the budget.
    /// </summary>
    public static string ProblemsBodySection(int total, IReadOnlyList<BugReportProblem> groups, int budget = BodyProblemsBudget)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("### Warnings and errors (whole log)\n");
        if (total == 0)
        {
            sb.Append("None since the start.\n\n");
            return sb.ToString();
        }
        sb.Append(total + " lines since the start, " + groups.Count + " kinds, most frequent first:\n");
        sb.Append(JoinRows(Fit(groups.Select(g => "- " + g.Count + " x " + g.Text).ToList(), budget)));
        sb.Append('\n');
        return sb.ToString();
    }

    /// <summary>
    /// Groups a log's warning and error texts (each with its count) after scrubbing: the same text after scrubbing is one group, each text is kept to
    /// <see cref="MaxRowLength"/> characters on one line, and the result is sorted by count (most first), then by text.
    /// </summary>
    public static IReadOnlyList<BugReportProblem> Group(IEnumerable<(string Text, int Count)> tally, IEnumerable<string?>? personal = null)
    {
        var personalList = personal?.ToList();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (text, count) in tally)
        {
            if (count <= 0 || string.IsNullOrWhiteSpace(text))
                continue;
            var key = Row(BugReport.ScrubPaths(text, personalList));
            counts[key] = counts.GetValueOrDefault(key) + count;
        }
        return counts
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => new BugReportProblem(kv.Key, kv.Value))
            .ToList();
    }

    /// <summary>
    /// Keeps the leading rows whose encoded length (with their line breaks) fits in <paramref name="budget"/>, and when some are left out adds a
    /// "+N more (all in log.txt)" line that is counted in the budget too. Rows that all fit come back unchanged.
    /// </summary>
    public static IReadOnlyList<string> Fit(IReadOnlyList<string> rows, int budget)
    {
        var all = rows.Sum(r => BugReport.EncodedLength(r + "\n"));
        if (all <= budget)
            return rows.ToList();
        var reserve = BugReport.EncodedLength("+" + rows.Count + " more (all in log.txt)\n");
        var kept = new List<string>();
        var used = 0;
        foreach (var row in rows)
        {
            var cost = BugReport.EncodedLength(row + "\n");
            if (used + cost + reserve > budget)
                break;
            used += cost;
            kept.Add(row);
        }
        kept.Add("+" + (rows.Count - kept.Count) + " more (all in log.txt)");
        return kept;
    }

    private static string ModText(BugReportMod mod, IEnumerable<string?>? personal)
    {
        var text = Scrubbed(mod.Folder, personal);
        var name = Scrubbed(mod.Name, personal);
        if (name.Length > 0 && !string.Equals(name, mod.Folder, StringComparison.OrdinalIgnoreCase))
            text += " (" + name + ")";
        if (!string.IsNullOrWhiteSpace(mod.Version) && mod.Version != "-")
            text += " " + Scrubbed(mod.Version, personal);
        return Row(text);
    }

    private static string SkipText(BugReportSkip skip, IEnumerable<string?>? personal)
    {
        var reason = Scrubbed(skip.Reason, personal);
        return skip.Folder.Length == 0 ? reason : Scrubbed(skip.Folder, personal) + ": " + reason;
    }

    private static string Scrubbed(string text, IEnumerable<string?>? personal) =>
        BugReport.ScrubPaths(text ?? "", personal?.ToList()).Trim();

    private static string Row(string text)
    {
        var flat = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        return flat.Length <= MaxRowLength ? flat : flat.Substring(0, MaxRowLength - 1) + "…";
    }

    private static string JoinRows(IEnumerable<string> rows)
    {
        var list = rows.ToList();
        return list.Count == 0 ? "" : string.Join("\n", list) + "\n";
    }
}
