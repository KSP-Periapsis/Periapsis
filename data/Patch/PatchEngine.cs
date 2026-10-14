// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Data.Patch;

/// <summary>Result of applying patches: new tree + non-fatal warnings + skipped gated patches.</summary>
public sealed class PatchApplyResult
{
    public PatchApplyResult(
        ConfigFile tree,
        IReadOnlyList<string> warnings,
        IReadOnlyList<string>? skippedPatches = null)
    {
        Tree = tree ?? throw new ArgumentNullException(nameof(tree));
        Warnings = warnings ?? Array.Empty<string>();
        SkippedPatches = skippedPatches ?? Array.Empty<string>();
    }

    public ConfigFile Tree { get; }
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>Human-readable skip records, e.g. <c>[demo-gate] skipped: missing mod 'SomeMod'</c>.</summary>
    public IReadOnlyList<string> SkippedPatches { get; }
}

/// <summary>
/// Minimal Periapsis config patch engine (docs/12 subset). Not ModuleManager-compatible.
/// Non-destructive deep copy; zero matches warn, do not throw.
/// Optional <c>needsMod</c> / <c>forbidsMod</c> gates (AND needs; any forbid present → skip).
/// </summary>
public static class PatchEngine
{
    public const string OpSet = "set";
    public const string OpInsertPair = "insertPair";
    public const string OpDeletePair = "deletePair";
    public const string OpDeleteNode = "deleteNode";

    /// <summary>
    /// Apply patch documents (as text) in list order to a deep copy of <paramref name="baseTree"/>.
    /// <paramref name="presentMods"/> empty/null ⇒ gated patches skip (safe default).
    /// </summary>
    public static PatchApplyResult Apply(
        ConfigFile baseTree,
        IEnumerable<string> patchTextsInOrder,
        IEnumerable<string>? presentMods = null)
    {
        Guard.ThrowIfNull(baseTree);
        Guard.ThrowIfNull(patchTextsInOrder);

        var patches = new List<PatchDocument>();
        foreach (var text in patchTextsInOrder)
        {
            foreach (var p in PatchDocument.ParseAll(text))
                patches.Add(p);
        }

        return Apply(baseTree, patches, presentMods);
    }

    /// <summary>
    /// Apply parsed patches in order to a deep copy of the base tree.
    /// Default overload (no mod set) treats present mods as empty: gated patches are skipped.
    /// </summary>
    public static PatchApplyResult Apply(ConfigFile baseTree, IReadOnlyList<PatchDocument> patches) =>
        Apply(baseTree, patches, presentMods: null);

    /// <summary>
    /// Apply patches with optional mod gates (ordinal string match):
    /// <list type="bullet">
    /// <item><see cref="PatchDocument.NeedsMods"/>: every name must be in <paramref name="presentMods"/>; missing any → skip.</item>
    /// <item><see cref="PatchDocument.ForbidsMods"/>: if any name is in <paramref name="presentMods"/> → skip.</item>
    /// <item>Both: all needs present AND no forbids present; else skip.</item>
    /// <item>Empty/null presentMods: needs-gated patches skip; forbids-only patches still apply (nothing present to forbid).</item>
    /// </list>
    /// </summary>
    public static PatchApplyResult Apply(
        ConfigFile baseTree,
        IReadOnlyList<PatchDocument> patches,
        IEnumerable<string>? presentMods)
    {
        Guard.ThrowIfNull(baseTree);
        Guard.ThrowIfNull(patches);

        // Materialise once for Contains (netstandard2.1 has no IReadOnlySet).
        var mods = presentMods is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : presentMods as HashSet<string>
              ?? new HashSet<string>(presentMods, StringComparer.Ordinal);
        var tree = ConfigTreeClone.Clone(baseTree);
        var warnings = new List<string>();
        var skipped = new List<string>();

        foreach (var patch in patches)
        {
            var patchId = patch.Id ?? "(anonymous)";

            if (patch.NeedsMods.Count > 0)
            {
                var missing = patch.NeedsMods
                    .Where(m => !mods.Contains(m))
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                if (missing.Count > 0)
                {
                    skipped.Add(
                        $"[{patchId}] skipped: missing mod '{string.Join("', '", missing)}'");
                    continue;
                }
            }

            if (patch.ForbidsMods.Count > 0)
            {
                var forbidden = patch.ForbidsMods
                    .Where(m => mods.Contains(m))
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                if (forbidden.Count > 0)
                {
                    skipped.Add(
                        $"[{patchId}] skipped: forbidden mod '{string.Join("', '", forbidden)}'");
                    continue;
                }
            }

            foreach (var edit in patch.Edits)
                ApplyEdit(tree, edit, patchId, warnings);
        }

        return new PatchApplyResult(tree, warnings, skipped);
    }

    private static void ApplyEdit(ConfigFile tree, PatchEdit edit, string patchId, List<string> warnings)
    {
        var op = edit.Op.Trim();
        if (string.Equals(op, OpDeleteNode, StringComparison.OrdinalIgnoreCase))
        {
            var removed = DeleteMatchingNodes(tree, edit);
            if (removed == 0)
                warnings.Add($"[{patchId}] deleteNode: zero matches for selectName={edit.SelectName}");
            return;
        }

        var matches = FindMatches(tree, edit).ToList();
        if (matches.Count == 0)
        {
            warnings.Add($"[{patchId}] {op}: zero matches for selectName={edit.SelectName}");
            return;
        }

        foreach (var node in matches)
        {
            switch (op)
            {
                case var s when string.Equals(s, OpSet, StringComparison.OrdinalIgnoreCase):
                    RequireKey(edit, op);
                    SetPair(node, edit.Key!, edit.Value ?? "");
                    break;
                case var s when string.Equals(s, OpInsertPair, StringComparison.OrdinalIgnoreCase):
                    RequireKey(edit, op);
                    node.Children.Add(new ConfigPair(edit.Key!, edit.Value ?? ""));
                    break;
                case var s when string.Equals(s, OpDeletePair, StringComparison.OrdinalIgnoreCase):
                    RequireKey(edit, op);
                    node.Children.RemoveAll(el => el is ConfigPair p && p.Key == edit.Key);
                    break;
                default:
                    warnings.Add($"[{patchId}] unknown op '{edit.Op}' (skipped)");
                    return;
            }
        }
    }

    private static void RequireKey(PatchEdit edit, string op)
    {
        if (string.IsNullOrEmpty(edit.Key))
            throw new InvalidOperationException($"EDIT op={op} requires key.");
    }

    private static void SetPair(ConfigNode node, string key, string value)
    {
        // Replace entire value list for key with a single pair; preserve first occurrence index
        var firstIndex = -1;
        for (var i = 0; i < node.Children.Count; i++)
        {
            if (node.Children[i] is ConfigPair p && p.Key == key)
            {
                if (firstIndex < 0)
                    firstIndex = i;
            }
        }

        node.Children.RemoveAll(el => el is ConfigPair p && p.Key == key);
        var pair = new ConfigPair(key, value);
        if (firstIndex < 0 || firstIndex > node.Children.Count)
            node.Children.Add(pair);
        else
            node.Children.Insert(firstIndex, pair);
    }

    /// <summary>Depth-first match of nodes by name + optional whereKey/whereValue.</summary>
    public static IEnumerable<ConfigNode> FindMatches(ConfigFile tree, PatchEdit edit)
    {
        foreach (var n in EnumerateNodesDepthFirst(tree))
        {
            if (!string.Equals(n.Name, edit.SelectName, StringComparison.Ordinal))
                continue;
            if (edit.WhereKey is not null)
            {
                var vals = n.GetValues(edit.WhereKey);
                if (!vals.Any(v => v == edit.WhereValue))
                    continue;
            }

            yield return n;
        }
    }

    private static int DeleteMatchingNodes(ConfigFile tree, PatchEdit edit)
    {
        var removed = 0;
        removed += RemoveFromList(tree.Elements, edit);
        foreach (var n in tree.Nodes.ToList())
            removed += DeleteMatchingRecursive(n, edit);
        return removed;
    }

    private static int DeleteMatchingRecursive(ConfigNode parent, PatchEdit edit)
    {
        var removed = RemoveFromList(parent.Children, edit);
        foreach (var child in parent.Nodes.ToList())
            removed += DeleteMatchingRecursive(child, edit);
        return removed;
    }

    private static int RemoveFromList(List<ConfigElement> list, PatchEdit edit)
    {
        var count = 0;
        for (var i = list.Count - 1; i >= 0; i--)
        {
            if (list[i] is not ConfigNode n)
                continue;
            if (!string.Equals(n.Name, edit.SelectName, StringComparison.Ordinal))
                continue;
            if (edit.WhereKey is not null)
            {
                var vals = n.GetValues(edit.WhereKey);
                if (!vals.Any(v => v == edit.WhereValue))
                    continue;
            }

            list.RemoveAt(i);
            count++;
        }

        return count;
    }

    private static IEnumerable<ConfigNode> EnumerateNodesDepthFirst(ConfigFile file)
    {
        foreach (var el in file.Elements)
        {
            if (el is ConfigNode n)
            {
                yield return n;
                foreach (var c in EnumerateNodesDepthFirst(n))
                    yield return c;
            }
        }
    }

    private static IEnumerable<ConfigNode> EnumerateNodesDepthFirst(ConfigNode node)
    {
        foreach (var el in node.Children)
        {
            if (el is ConfigNode n)
            {
                yield return n;
                foreach (var c in EnumerateNodesDepthFirst(n))
                    yield return c;
            }
        }
    }
}
