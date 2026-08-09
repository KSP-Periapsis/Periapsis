using Periapsis.Data.Config;

namespace Periapsis.Data.Patch;

/// <summary>Result of applying patches: new tree + non-fatal warnings.</summary>
public sealed class PatchApplyResult
{
    public PatchApplyResult(ConfigFile tree, IReadOnlyList<string> warnings)
    {
        Tree = tree ?? throw new ArgumentNullException(nameof(tree));
        Warnings = warnings ?? Array.Empty<string>();
    }

    public ConfigFile Tree { get; }
    public IReadOnlyList<string> Warnings { get; }
}

/// <summary>
/// Minimal Periapsis config patch engine (docs/12 subset). Not ModuleManager-compatible.
/// Non-destructive deep copy; zero matches warn, do not throw.
/// </summary>
public static class PatchEngine
{
    public const string OpSet = "set";
    public const string OpInsertPair = "insertPair";
    public const string OpDeletePair = "deletePair";
    public const string OpDeleteNode = "deleteNode";

    /// <summary>
    /// Apply patch documents (as text) in list order to a deep copy of <paramref name="baseTree"/>.
    /// </summary>
    public static PatchApplyResult Apply(ConfigFile baseTree, IEnumerable<string> patchTextsInOrder)
    {
        ArgumentNullException.ThrowIfNull(baseTree);
        ArgumentNullException.ThrowIfNull(patchTextsInOrder);

        var patches = new List<PatchDocument>();
        foreach (var text in patchTextsInOrder)
        {
            foreach (var p in PatchDocument.ParseAll(text))
                patches.Add(p);
        }

        return Apply(baseTree, patches);
    }

    /// <summary>Apply parsed patches in order to a deep copy of the base tree.</summary>
    public static PatchApplyResult Apply(ConfigFile baseTree, IReadOnlyList<PatchDocument> patches)
    {
        ArgumentNullException.ThrowIfNull(baseTree);
        ArgumentNullException.ThrowIfNull(patches);

        var tree = ConfigTreeClone.Clone(baseTree);
        var warnings = new List<string>();

        foreach (var patch in patches)
        {
            var patchId = patch.Id ?? "(anonymous)";
            foreach (var edit in patch.Edits)
                ApplyEdit(tree, edit, patchId, warnings);
        }

        return new PatchApplyResult(tree, warnings);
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
        // Also walk remaining nodes for nested deletes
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
