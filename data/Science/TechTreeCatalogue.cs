// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Localization;

namespace Periapsis.Data.Science;

/// <summary>One <c>Parent</c> block of a tech node (plan 407): the node it hangs from and the sides the connecting line leaves and enters.</summary>
/// <param name="ParentId"><c>parentID</c>.</param>
/// <param name="LineFrom"><c>lineFrom</c> (the parent's side; <c>RIGHT</c> on all 81 links of the install).</param>
/// <param name="LineTo"><c>lineTo</c> (this node's side; <c>LEFT</c> on all 81).</param>
public sealed record TechParentLink(string ParentId, string LineFrom, string LineTo);

/// <summary>
/// One <c>RDNode</c> of <c>TechTree.cfg</c> (plan 407, career step 07). The keys are the file's own: <c>id</c>, <c>title</c>, <c>description</c>, <c>cost</c> (science points),
/// <c>hideEmpty</c>, <c>nodeName</c>, <c>anyToUnlock</c>, <c>icon</c>, <c>pos</c> (x, y, z of the node in the tree screen), <c>scale</c> and the <c>Parent</c> blocks.
/// </summary>
public sealed record TechNode(
    string Id,
    string TitleKey,
    string Title,
    string DescriptionKey,
    string Description,
    double Cost,
    bool HideEmpty,
    string NodeName,
    bool AnyToUnlock,
    string Icon,
    double X,
    double Y,
    double Z,
    double Scale,
    IReadOnlyList<TechParentLink> Parents)
{
    /// <summary>True for a node with no parent (a root of the tree).</summary>
    public bool IsRoot => Parents.Count == 0;
}

/// <summary>
/// The tech tree of <c>GameData/Squad/Resources/TechTree.cfg</c> (plan 407, career step 07; census in <c>docs/34-tech-tree.md</c>): 63 nodes, 81 parent links, one root (<c>start</c>, cost 0).
/// Read from the install at run time, never baked in. A parent id that names no node is a <see cref="Problems"/> entry (none in the install) and the link is dropped.
/// </summary>
public sealed class TechTreeCatalogue
{
    /// <summary>The <c>TechRequired</c> value of a part the tree never unlocks. A string the install's part files carry and a loader must match byte for byte (the misspelling is the data's).</summary>
    public const string Unresearchable = "Unresearcheable";

    private static readonly HashSet<string> KnownKeys = new(StringComparer.Ordinal)
    {
        "id", "title", "description", "cost", "hideEmpty", "nodeName", "anyToUnlock", "icon", "pos", "scale",
    };

    private readonly List<TechNode> _all;
    private readonly Dictionary<string, TechNode> _byId;
    private readonly Dictionary<string, List<TechNode>> _children;

    private TechTreeCatalogue(List<TechNode> all, IReadOnlyList<string> problems)
    {
        _all = all;
        Problems = problems;
        _byId = new Dictionary<string, TechNode>(StringComparer.Ordinal);
        foreach (var n in all)
            _byId[n.Id] = n;
        _children = new Dictionary<string, List<TechNode>>(StringComparer.Ordinal);
        foreach (var n in all)
            foreach (var p in n.Parents)
            {
                if (!_children.TryGetValue(p.ParentId, out var list))
                    _children[p.ParentId] = list = new List<TechNode>();
                list.Add(n);
            }
    }

    /// <summary>Every node in file order.</summary>
    public IReadOnlyList<TechNode> All => _all;

    /// <summary>Why a block was skipped, a link dropped or a value was unreadable (empty over the install).</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>Keys on a node this reader does not know, as <c>id:key</c> (a census value, expected empty).</summary>
    public IReadOnlyList<string> UnreadKeys { get; private set; } = Array.Empty<string>();

    /// <summary>The node with this id, or null.</summary>
    public TechNode? Find(string? id) => id != null && _byId.TryGetValue(id, out var n) ? n : null;

    /// <summary>The nodes that name <paramref name="id"/> as a parent.</summary>
    public IReadOnlyList<TechNode> ChildrenOf(string id) => _children.TryGetValue(id, out var l) ? l : Array.Empty<TechNode>();

    /// <summary>The nodes with no parent.</summary>
    public IReadOnlyList<TechNode> Roots => _all.Where(n => n.IsRoot).ToList();

    /// <summary>The nodes a new game starts with researched: the roots whose cost is 0 (<c>start</c> in the install; career step 07 [P], the owner's observation of the original's start is pending).</summary>
    public IReadOnlyList<TechNode> StartNodes => _all.Where(n => n.IsRoot && n.Cost <= 0.0).ToList();

    /// <summary>Number of parent links in the tree.</summary>
    public int EdgeCount => _all.Sum(n => n.Parents.Count);

    /// <summary>Steps from the nearest root: 0 for a root, else one more than the smallest depth among the parents.</summary>
    public int Depth(string id) => DepthOf(id, new Dictionary<string, int>(StringComparer.Ordinal), new HashSet<string>(StringComparer.Ordinal));

    private int DepthOf(string id, Dictionary<string, int> memo, HashSet<string> visiting)
    {
        if (memo.TryGetValue(id, out var known))
            return known;
        var node = Find(id);
        if (node is null || node.IsRoot || !visiting.Add(id))
            return 0;
        var best = int.MaxValue;
        foreach (var p in node.Parents)
            best = System.Math.Min(best, DepthOf(p.ParentId, memo, visiting));
        visiting.Remove(id);
        var depth = best == int.MaxValue ? 0 : best + 1;
        memo[id] = depth;
        return depth;
    }

    /// <summary>Nodes no other node hangs from (the ends of the tree).</summary>
    public IReadOnlyList<TechNode> Leaves => _all.Where(n => !_children.ContainsKey(n.Id)).ToList();

    /// <summary>Reads the install's tree file.</summary>
    public static TechTreeCatalogue FromInstall(string installRoot, LocalizationDictionary? localization = null)
    {
        Guard.ThrowIfNull(installRoot);
        return FromDatabase(Periapsis.Data.Content.ConfigDatabase.ForInstall(installRoot), localization);
    }

    /// <summary>Plan 625: the <c>TechTree</c> nodes of the database (a mod's too), their <c>RDNode</c>s in file then document order.</summary>
    public static TechTreeCatalogue FromDatabase(Periapsis.Data.Content.ConfigDatabase database, LocalizationDictionary? localization = null)
    {
        Guard.ThrowIfNull(database);
        return FromHolders(database.TopLevel("TechTree").Select(e => e.Node).ToList(), localization);
    }

    /// <summary>Reads a tree from config text.</summary>
    public static TechTreeCatalogue FromText(string text, LocalizationDictionary? localization = null) => FromFile(ConfigParser.Parse(text), localization);

    private static TechTreeCatalogue FromFile(ConfigParseResult parsed, LocalizationDictionary? localization)
    {
        var problems = new List<string>();
        var all = new List<TechNode>();
        var unread = new List<string>();
        if (parsed.File is null)
        {
            problems.Add("config did not parse: " + string.Join("; ", parsed.Diagnostics.Select(d => d.Message)));
            return new TechTreeCatalogue(all, problems);
        }
        foreach (var d in parsed.Diagnostics.Where(d => d.Severity == ConfigDiagnosticSeverity.Error))
            problems.Add(d.ToString());
        var holders = parsed.File.Nodes.Where(n => string.Equals(n.Name, "TechTree", StringComparison.Ordinal)).ToList();
        return FromHolders(holders, localization, problems);
    }

    private static TechTreeCatalogue FromHolders(List<ConfigNode> holders, LocalizationDictionary? localization, List<string>? problems = null)
    {
        problems ??= new List<string>();
        var all = new List<TechNode>();
        var unread = new List<string>();
        if (holders.Count == 0)
            problems.Add("no TechTree node");
        foreach (var holder in holders)
            foreach (var node in holder.Nodes)
            {
                if (!string.Equals(node.Name, "RDNode", StringComparison.Ordinal))
                {
                    problems.Add("unexpected node " + node.Name);
                    continue;
                }
                if (TryRead(node, localization, problems, unread) is { } n)
                    all.Add(n);
            }
        // Drop links to a node that does not exist (reported), keep the rest.
        var ids = new HashSet<string>(all.Select(n => n.Id), StringComparer.Ordinal);
        for (var i = 0; i < all.Count; i++)
        {
            var node = all[i];
            var kept = node.Parents.Where(p => ids.Contains(p.ParentId)).ToList();
            if (kept.Count != node.Parents.Count)
            {
                problems.Add(node.Id + ": parent not in the tree: " + string.Join(", ", node.Parents.Where(p => !ids.Contains(p.ParentId)).Select(p => p.ParentId)));
                all[i] = node with { Parents = kept };
            }
        }
        return new TechTreeCatalogue(all, problems) { UnreadKeys = unread };
    }

    private static TechNode? TryRead(ConfigNode node, LocalizationDictionary? localization, List<string> problems, List<string> unread)
    {
        string? Str(string key) => node.GetValues(key) is { Count: > 0 } v ? v[v.Count - 1].Trim() : null;
        var id = Str("id");
        if (string.IsNullOrEmpty(id))
        {
            problems.Add("RDNode without an id");
            return null;
        }
        double Num(string text, string key, double fallback)
        {
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) && !double.IsInfinity(v))
                return v;
            problems.Add($"{id}: {key} = '{text}' is not a number");
            return fallback;
        }
        foreach (var pair in node.Pairs)
            if (!KnownKeys.Contains(pair.Key))
                unread.Add(id + ":" + pair.Key);
        var titleKey = Str("title") ?? id!;
        var descriptionKey = Str("description") ?? "";
        string Resolve(string key) => localization is null || key.Length == 0 ? key : localization.Resolve(ExperimentCatalogue.DefaultLanguage, key);
        double x = 0, y = 0, z = 0;
        if (Str("pos") is { } pos)
        {
            var parts = pos.Split(',');
            if (parts.Length == 3)
            {
                x = Num(parts[0].Trim(), "pos", 0);
                y = Num(parts[1].Trim(), "pos", 0);
                z = Num(parts[2].Trim(), "pos", 0);
            }
            else
                problems.Add($"{id}: pos = '{pos}' is not x,y,z");
        }
        var parents = new List<TechParentLink>();
        foreach (var child in node.Nodes)
        {
            if (!string.Equals(child.Name, "Parent", StringComparison.Ordinal))
            {
                unread.Add(id + ":" + child.Name + "{}");
                continue;
            }
            var parentId = child.GetValues("parentID") is { Count: > 0 } p ? p[0].Trim() : "";
            if (parentId.Length == 0)
            {
                problems.Add(id + ": Parent without parentID");
                continue;
            }
            parents.Add(new TechParentLink(parentId, child.GetValues("lineFrom") is { Count: > 0 } f ? f[0].Trim() : "RIGHT", child.GetValues("lineTo") is { Count: > 0 } t ? t[0].Trim() : "LEFT"));
        }
        return new TechNode(
            id!, titleKey, Resolve(titleKey), descriptionKey, Resolve(descriptionKey),
            Str("cost") is { } cost ? Num(cost, "cost", 0) : 0.0,
            Str("hideEmpty") is { } h && bool.TryParse(h, out var hide) && hide,
            Str("nodeName") ?? "", Str("anyToUnlock") is { } a && bool.TryParse(a, out var any) && any,
            Str("icon") ?? "", x, y, z, Str("scale") is { } sc ? Num(sc, "scale", 1.0) : 1.0, parents);
    }
}
