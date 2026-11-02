// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>Where a reference points: the node that defines the value, the key, and the line it is on; or a node of the contract (<see cref="Node"/> with no <see cref="Entry"/>).</summary>
public sealed record ConfigRefTarget(ConfigContractNode? Definer, ConfigEntry? Entry, ConfigContractNode? Node);

/// <summary>
/// Plan 1396: the names of one contract: which node holds which key, and what an <c>@</c> reference points at. Rules (https://github.com/jrossignol/ContractConfigurator/wiki/Expressions, [P]):
/// <c>@x</c> is a key of the node the expression sits in, <c>@/x</c> a key of the contract's root, <c>@../x</c> of the parent (one <c>../</c> per level), <c>@A/B/x</c> a key of the node found by names, <c>@Group:x</c> a key of
/// that contract group (and then of the group's own group). The values of a <c>DATA</c>, <c>DATA_EXPAND</c> or <c>ITERATOR</c> node belong to the root: <c>@targetBody</c> in a top-level key finds a DATA value.
/// A reference that names a node (<c>@/SpawnKerbal.Kerbals()</c>) points at the node.
/// </summary>
public sealed class ConfigScopeIndex
{
    private readonly ConfigContractSet _set;

    public ConfigScopeIndex(ConfigContractType contract, ConfigContractSet set)
    {
        Contract = contract;
        _set = set;
    }

    public ConfigContractType Contract { get; }

    private static bool IsValueNode(ConfigContractNode n) => n.Kind is ConfigNodeKind.Data or ConfigNodeKind.DataExpand or ConfigNodeKind.Iterator;

    /// <summary>The root of the contract (or group) the node sits in.</summary>
    public static ConfigContractNode RootOf(ConfigContractNode n)
    {
        while (n.Parent is not null)
            n = n.Parent;
        return n;
    }

    /// <summary>The node whose keys an expression in <paramref name="n"/> sees as its own: the node a value node sits in, else the node itself.</summary>
    public static ConfigContractNode ScopeOf(ConfigContractNode n) => IsValueNode(n) ? n.Parent ?? n : n;

    /// <summary>Finds a key in a node's scope: its own entries, then the values its <c>DATA</c>, <c>DATA_EXPAND</c> and <c>ITERATOR</c> children define.</summary>
    public static (ConfigContractNode Definer, ConfigEntry Entry)? FindKey(ConfigContractNode scope, string key)
    {
        if (scope.Entry(key) is { } own)
            return (scope, own);
        foreach (var d in scope.Children.Where(IsValueNode))
            if (d.DefinedValues.FirstOrDefault(e => e.Key == key) is { } e)
                return (d, e);
        return null;
    }

    /// <summary>Resolves <paramref name="path"/> from an expression sitting in <paramref name="scope"/>. Null when nothing is there.</summary>
    public ConfigRefTarget? Locate(ConfigContractNode scope, RefPath path)
    {
        scope = ScopeOf(scope);
        var groupChain = new List<ConfigContractNode>();
        ConfigContractNode start;
        if (path.Group is not null)
        {
            if (!_set.Groups.TryGetValue(path.Group, out var g))
                return null;
            start = g.Root;
            groupChain.Add(start);
            foreach (var up in _set.GroupChain(g))
                groupChain.Add(up.Root);
        }
        else if (path.FromRoot)
        {
            start = RootOf(scope);
        }
        else
        {
            start = scope;
            for (var i = 0; i < path.Up; i++)
            {
                if (start.Parent is null)
                    return null;
                start = ScopeOf(start.Parent);
            }
        }
        foreach (var segment in path.Segments.Take(path.Segments.Count - 1))
        {
            var next = start.FindChild(segment);
            if (next is null)
                return null;
            start = next;
        }
        var key = path.Key;
        foreach (var s in path.Group is null ? new List<ConfigContractNode> { start } : groupChain)
        {
            if (FindKey(s, key) is { } found)
                return new ConfigRefTarget(found.Definer, found.Entry, null);
        }
        var node = start.FindChild(key);
        if (node is null && path.Group is null && !path.FromRoot && path.Up == 0 && path.Segments.Count == 1)
        {
            // plan 1405 [H]: a plain @x that the node itself does not define is looked for in the nodes above it (the SCANsat patches write @targetBody in the title of a requirement, a key of the contract)
            for (var up = start.Parent; up is not null; up = up.Parent)
            {
                if (FindKey(ScopeOf(up), key) is { } above)
                    return new ConfigRefTarget(above.Definer, above.Entry, null);
            }
        }
        return node is null ? null : new ConfigRefTarget(null, null, node);
    }
}
