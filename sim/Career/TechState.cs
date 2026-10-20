// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Science;

namespace Periapsis.Sim.Career;

/// <summary>
/// What a game has researched (plan 407, career step 07): the tech nodes bought with science points and, for a career game later, the parts whose entry cost was paid. A plain set with a
/// change event and a config-node codec; the rules that change it are <see cref="TechRules"/>. Career step 01's <c>CareerState</c> can hold one of these without this class knowing it.
/// </summary>
public sealed class TechState
{
    private readonly HashSet<string> _nodes = new(StringComparer.Ordinal);
    private readonly HashSet<string> _purchased = new(StringComparer.Ordinal);

    /// <summary>Raised after the set of researched nodes or purchased parts changed (a save is due).</summary>
    public event Action? Changed;

    /// <summary>The researched node ids, in no particular order.</summary>
    public IReadOnlyCollection<string> Nodes => _nodes;

    /// <summary>The parts whose entry cost was paid (a career game; empty until funds exist, plan 407 leaves the hook).</summary>
    public IReadOnlyCollection<string> PurchasedParts => _purchased;

    /// <summary>True when the node is researched.</summary>
    public bool Has(string nodeId) => nodeId != null && _nodes.Contains(nodeId);

    /// <summary>True when the part's entry cost was paid.</summary>
    public bool IsPurchased(string partName) => partName != null && _purchased.Contains(partName);

    /// <summary>Marks a node researched with no rules checked (the rules are <see cref="TechRules.TryResearch"/>'s, this is its last step and the cheat's).</summary>
    public bool Add(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId) || !_nodes.Add(nodeId))
            return false;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Marks a part's entry cost as paid.</summary>
    public bool MarkPurchased(string partName)
    {
        if (string.IsNullOrEmpty(partName) || !_purchased.Add(partName))
            return false;
        Changed?.Invoke();
        return true;
    }

    /// <summary>A state with the tree's start nodes researched: what a new science or career game begins with.</summary>
    public static TechState NewGame(TechTreeCatalogue? tree)
    {
        var state = new TechState();
        if (tree is not null)
            foreach (var n in tree.StartNodes)
                state._nodes.Add(n.Id);
        return state;
    }

    /// <summary>Researches every node of the tree (the unlock-all cheat).</summary>
    public void AddAll(TechTreeCatalogue tree)
    {
        var any = false;
        foreach (var n in tree.All)
            any |= _nodes.Add(n.Id);
        if (any)
            Changed?.Invoke();
    }

    /// <summary>Replaces the state with the tree's start nodes (a new game).</summary>
    public void Reset(TechTreeCatalogue? tree)
    {
        _nodes.Clear();
        _purchased.Clear();
        if (tree is not null)
            foreach (var n in tree.StartNodes)
                _nodes.Add(n.Id);
        Changed?.Invoke();
    }

    // ---- save and load -----------------------------------------------------------------------------------------------------------

    /// <summary>The save node's name (in a save point at file scope, and the single node of the game's <see cref="FileName"/>).</summary>
    public const string NodeName = "PERIAPSIS_TECH";

    /// <summary>The game folder's file name.</summary>
    public const string FileName = "tech.cfg";

    /// <summary>The state as a config node: <c>node = id</c> per researched node and <c>part = name</c> per purchased part, sorted so the text is stable.</summary>
    public ConfigNode ToNode()
    {
        var node = new ConfigNode(NodeName);
        node.Add(new ConfigPair("version", "1"));
        foreach (var id in _nodes.OrderBy(x => x, StringComparer.Ordinal))
            node.Add(new ConfigPair("node", id));
        foreach (var name in _purchased.OrderBy(x => x, StringComparer.Ordinal))
            node.Add(new ConfigPair("part", name));
        return node;
    }

    /// <summary>
    /// Replaces the state with what <paramref name="node"/> holds. A node that is not this one leaves the state empty; <paramref name="fallback"/> (the tree) then gives a new game's start nodes, so a game
    /// with no file begins where a new one does. A blank id is skipped.
    /// </summary>
    public void LoadFrom(ConfigNode? node, TechTreeCatalogue? fallback = null)
    {
        _nodes.Clear();
        _purchased.Clear();
        if (node is not null && node.Name == NodeName)
        {
            foreach (var id in node.GetValues("node"))
                if (!string.IsNullOrWhiteSpace(id))
                    _nodes.Add(id.Trim());
            foreach (var name in node.GetValues("part"))
                if (!string.IsNullOrWhiteSpace(name))
                    _purchased.Add(name.Trim());
        }
        else if (fallback is not null)
        {
            foreach (var n in fallback.StartNodes)
                _nodes.Add(n.Id);
        }
        Changed?.Invoke();
    }

    /// <summary>The game file's text (a file holding just the state node).</summary>
    public string ToFileText() => ConfigWriter.WriteToString(new ConfigFile(new[] { ToNode() }));

    /// <summary>Loads the text of a game file; null, empty or unreadable text gives a new game's state.</summary>
    public void LoadFromFileText(string? text, TechTreeCatalogue? fallback = null)
    {
        ConfigNode? node = null;
        if (!string.IsNullOrWhiteSpace(text))
        {
            var parsed = ConfigParser.Parse(text!);
            if (parsed.File is not null)
                node = parsed.File.Nodes.FirstOrDefault(n => n.Name == NodeName);
        }
        LoadFrom(node, fallback);
    }
}
