// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;
using Periapsis.Data.Content;

namespace Periapsis.Data.Patch.Dialect;

/// <summary>
/// Plan 659: counts every dialect construct in the patch statements of a <see cref="ConfigDatabase"/> (docs/40 §9). It is an instrument: it reads the
/// database, applies nothing, and gives the denominators with every count (files, statements, uses).
/// </summary>
public sealed class DialectCensus
{
    /// <summary>cfg files looked at (after the filter).</summary>
    public int CfgFiles { get; private set; }

    /// <summary>Of those, files that did not parse as a config container.</summary>
    public int CfgFilesFailed { get; private set; }

    /// <summary>Files with at least one dialect statement at the top level.</summary>
    public int PatchFiles { get; private set; }

    /// <summary>Patch files with no <see cref="DialectConstruct.Malformed"/> construct anywhere.</summary>
    public int PatchFilesParsed { get; private set; }

    /// <summary>Plain top-level nodes (<c>PART</c>, <c>RESOURCE_DEFINITION</c>) in the files looked at.</summary>
    public int PlainTopLevelNodes { get; private set; }

    /// <summary>Top-level statements.</summary>
    public int TopLevelStatements { get; private set; }

    /// <summary>Every node statement, nested ones included.</summary>
    public int NodeStatements { get; private set; }

    /// <summary>Every value statement.</summary>
    public int ValueStatements { get; private set; }

    /// <summary>Top-level statements (with their bodies) that use no unsupported construct.</summary>
    public int StatementsFullySupported { get; private set; }

    /// <summary>Uses of each construct.</summary>
    public SortedDictionary<DialectConstruct, int> Uses { get; } = new();

    /// <summary>Files that use each construct.</summary>
    public SortedDictionary<DialectConstruct, int> FilesUsing { get; } = new();

    /// <summary>The first few places of each unsupported construct: <c>file:line text</c>.</summary>
    public SortedDictionary<DialectConstruct, List<string>> Examples { get; } = new();

    /// <summary>Statements per top-level folder.</summary>
    public SortedDictionary<string, int> StatementsByFolder { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Top-level statements per pass.</summary>
    public SortedDictionary<DialectPass, int> TopLevelByPass { get; } = new();

    /// <summary>Walks the parsed files of <paramref name="database"/> for which <paramref name="include"/> is true.</summary>
    public static DialectCensus Run(ConfigDatabase database, Func<ConfigDbFile, bool> include)
    {
        Guard.ThrowIfNull(database);
        Guard.ThrowIfNull(include);
        var census = new DialectCensus();
        foreach (var file in database.Files.Where(include))
        {
            census.CfgFiles++;
            if (!file.Parsed)
            {
                census.CfgFilesFailed++;
                continue;
            }
            census.Add(DialectParser.ParseFile(file.File!, file.RelativePath));
        }
        return census;
    }

    private void Add(DialectFile file)
    {
        PlainTopLevelNodes += file.PlainTopLevelNodes;
        if (file.Statements.Count == 0)
            return;
        PatchFiles++;
        var seen = new HashSet<DialectConstruct>();
        var folder = file.Source.Contains('/') ? file.Source[..file.Source.IndexOf('/')] : "";
        foreach (var statement in file.Statements)
        {
            TopLevelStatements++;
            StatementsByFolder[folder] = StatementsByFolder.GetValueOrDefault(folder) + 1;
            TopLevelByPass[statement.Pass] = TopLevelByPass.GetValueOrDefault(statement.Pass) + 1;
            var unsupported = false;
            Walk(statement, file.Source, seen, ref unsupported);
            if (!unsupported)
                StatementsFullySupported++;
        }
        foreach (var construct in seen)
            FilesUsing[construct] = FilesUsing.GetValueOrDefault(construct) + 1;
        if (!seen.Contains(DialectConstruct.Malformed))
            PatchFilesParsed++;
    }

    private void Walk(DialectItem item, string source, HashSet<DialectConstruct> seen, ref bool unsupported)
    {
        if (item is DialectNode) NodeStatements++; else ValueStatements++;
        foreach (var construct in item.Constructs)
        {
            Uses[construct] = Uses.GetValueOrDefault(construct) + 1;
            seen.Add(construct);
            if (!DialectConstructInfo.IsSupported(construct))
                unsupported = true;
        }
        foreach (var issue in item.Issues)
        {
            if (!Examples.TryGetValue(issue.Construct, out var list))
                Examples[issue.Construct] = list = new List<string>();
            if (list.Count < 5)
                list.Add(source + ":" + issue.Line.ToString(CultureInfo.InvariantCulture) + " " + issue.Text);
        }
        if (item is DialectNode node)
            foreach (var child in node.Children)
                Walk(child, source, seen, ref unsupported);
    }

    /// <summary>The report as text: denominators first, then each construct with its classification, uses and files.</summary>
    public string ToReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"cfg files looked at: {CfgFiles} ({CfgFilesFailed} failed to parse as a config container)");
        sb.AppendLine($"plain top-level nodes: {PlainTopLevelNodes}");
        sb.AppendLine($"patch files (a top-level statement): {PatchFiles}; fully parsed (no malformed text): {PatchFilesParsed} of {PatchFiles}");
        sb.AppendLine($"top-level statements: {TopLevelStatements}; node statements in all: {NodeStatements}; value statements: {ValueStatements}");
        sb.AppendLine($"top-level statements using only supported constructs: {StatementsFullySupported} of {TopLevelStatements}");
        sb.AppendLine("statements by folder: " + string.Join(", ", StatementsByFolder.Select(p => p.Key + " " + p.Value)));
        sb.AppendLine("top-level by pass: " + string.Join(", ", TopLevelByPass.Select(p => p.Key + " " + p.Value)));
        sb.AppendLine("construct | class | uses | files");
        foreach (var pair in Uses)
            sb.AppendLine($"{pair.Key} | {(DialectConstructInfo.IsSupported(pair.Key) ? "supported" : "unsupported")} | {pair.Value} | {FilesUsing.GetValueOrDefault(pair.Key)} of {PatchFiles}");
        foreach (var pair in Examples)
        {
            sb.AppendLine("examples of " + pair.Key + ":");
            foreach (var line in pair.Value)
                sb.AppendLine("  " + line);
        }
        return sb.ToString();
    }
}
