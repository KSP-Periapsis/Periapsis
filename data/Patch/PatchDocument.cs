// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Data.Patch;

/// <summary>One EDIT block inside a <c>@PATCH</c> (Periapsis-owned syntax — not ModuleManager).</summary>
public sealed class PatchEdit
{
    public PatchEdit(
        string selectName,
        string? whereKey,
        string? whereValue,
        string op,
        string? key,
        string? value)
    {
        SelectName = selectName ?? throw new ArgumentNullException(nameof(selectName));
        WhereKey = whereKey;
        WhereValue = whereValue;
        Op = op ?? throw new ArgumentNullException(nameof(op));
        Key = key;
        Value = value;
    }

    public string SelectName { get; }
    public string? WhereKey { get; }
    public string? WhereValue { get; }
    public string Op { get; }
    public string? Key { get; }
    public string? Value { get; }
}

/// <summary>Parsed <c>@PATCH</c> document with ordered EDITs and optional mod gates.</summary>
public sealed class PatchDocument
{
    public const string PatchNodeName = "@PATCH";
    public const string EditNodeName = "EDIT";
    public const string NeedsModKey = "needsMod";
    public const string ForbidsModKey = "forbidsMod";

    public PatchDocument(
        string? id,
        IReadOnlyList<PatchEdit> edits,
        IReadOnlyList<string>? needsMods = null,
        IReadOnlyList<string>? forbidsMods = null)
    {
        Id = id;
        Edits = edits ?? throw new ArgumentNullException(nameof(edits));
        NeedsMods = needsMods is null || needsMods.Count == 0
            ? Array.Empty<string>()
            : needsMods.ToArray();
        ForbidsMods = forbidsMods is null || forbidsMods.Count == 0
            ? Array.Empty<string>()
            : forbidsMods.ToArray();
    }

    public string? Id { get; }
    public IReadOnlyList<PatchEdit> Edits { get; }

    /// <summary>
    /// Required mod names (AND). Empty = no need-gate.
    /// Parsed from repeated <c>needsMod</c> keys; each value may be a comma-separated list.
    /// </summary>
    public IReadOnlyList<string> NeedsMods { get; }

    /// <summary>
    /// Forbidden mod names. If any is present in the mod set, the patch is skipped.
    /// Same parse rules as <see cref="NeedsMods"/> (<c>forbidsMod</c> key).
    /// </summary>
    public IReadOnlyList<string> ForbidsMods { get; }

    /// <summary>True if either needs or forbids lists are non-empty.</summary>
    public bool IsGated => NeedsMods.Count > 0 || ForbidsMods.Count > 0;

    /// <summary>Parse one or more <c>@PATCH</c> nodes from config text (document order).</summary>
    public static IReadOnlyList<PatchDocument> ParseAll(string text)
    {
        var result = ConfigParser.Parse(text);
        if (!result.Success || result.File is null)
            throw new InvalidOperationException(
                "Patch parse failed: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        return ParseAll(result.File);
    }

    public static IReadOnlyList<PatchDocument> ParseAll(ConfigFile file)
    {
        Guard.ThrowIfNull(file);
        var list = new List<PatchDocument>();
        foreach (var n in file.Nodes)
        {
            if (string.Equals(n.Name, PatchNodeName, StringComparison.Ordinal))
                list.Add(FromNode(n));
        }

        return list;
    }

    public static PatchDocument FromNode(ConfigNode patchNode)
    {
        Guard.ThrowIfNull(patchNode);
        if (!string.Equals(patchNode.Name, PatchNodeName, StringComparison.Ordinal))
            throw new ArgumentException($"Expected {PatchNodeName}, got {patchNode.Name}.", nameof(patchNode));

        var idVals = patchNode.GetValues("id");
        string? id = idVals.Count > 0 ? idVals[0] : null;

        var needsMods = ParseModList(patchNode, NeedsModKey);
        var forbidsMods = ParseModList(patchNode, ForbidsModKey);

        var edits = new List<PatchEdit>();
        foreach (var child in patchNode.Nodes)
        {
            if (!string.Equals(child.Name, EditNodeName, StringComparison.Ordinal))
                continue;
            edits.Add(ParseEdit(child));
        }

        return new PatchDocument(id, edits, needsMods, forbidsMods);
    }

    /// <summary>
    /// Collect mod tokens for a key: every value, split on commas, trimmed, non-empty.
    /// Order preserved; duplicates kept.
    /// </summary>
    public static IReadOnlyList<string> ParseModList(ConfigNode patchNode, string key)
    {
        Guard.ThrowIfNull(patchNode);
        Guard.ThrowIfNull(key);
        var list = new List<string>();
        foreach (var raw in patchNode.GetValues(key))
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;
            foreach (var part in raw.Split(','))
            {
                var t = part.Trim();
                if (t.Length > 0)
                    list.Add(t);
            }
        }

        return list;
    }

    /// <summary>Alias for <see cref="ParseModList"/> with <see cref="NeedsModKey"/>.</summary>
    public static IReadOnlyList<string> ParseNeedsMods(ConfigNode patchNode) =>
        ParseModList(patchNode, NeedsModKey);

    /// <summary>Alias for <see cref="ParseModList"/> with <see cref="ForbidsModKey"/>.</summary>
    public static IReadOnlyList<string> ParseForbidsMods(ConfigNode patchNode) =>
        ParseModList(patchNode, ForbidsModKey);

    private static PatchEdit ParseEdit(ConfigNode edit)
    {
        var selectName = Require(edit, "selectName");
        var op = Require(edit, "op");
        var whereKey = Optional(edit, "whereKey");
        var whereValue = Optional(edit, "whereValue");
        var key = Optional(edit, "key");
        var value = Optional(edit, "value");

        if (whereKey is not null && whereValue is null)
            throw new InvalidOperationException("EDIT whereKey requires whereValue.");

        return new PatchEdit(selectName, whereKey, whereValue, op, key, value);
    }

    private static string Require(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        if (v.Count == 0 || string.IsNullOrWhiteSpace(v[0]))
            throw new InvalidOperationException($"EDIT missing required '{key}'.");
        return v[0].Trim();
    }

    private static string? Optional(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        return v.Count > 0 ? v[0] : null;
    }
}
