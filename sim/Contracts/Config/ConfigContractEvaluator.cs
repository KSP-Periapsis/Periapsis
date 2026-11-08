// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>A reference chain that leads back to itself.</summary>
public sealed class ExprCycleException : ExprException
{
    public ExprCycleException(string message) : base(message)
    {
    }
}

/// <summary>One value of a contract as evaluated: where it is, what it came to, or why it could not be.</summary>
public sealed record ConfigValueResult(ConfigContractNode Node, ConfigEntry Entry, object? Value, string? Error, bool IsCycle = false);

/// <summary>
/// Plan 1396: evaluates the values of one contract type against a <see cref="ConfigWorld"/>: the keys of the contract, its <c>DATA</c> values, the keys of its parameters, requirements and behaviours.
/// A value is evaluated once and remembered (a <c>Random</c> or <c>SelectUnique</c> inside it is picked once and then fixed for the contract's life [H]); a reference that comes back to itself throws <see cref="ExprCycleException"/>.
/// Values of a <c>DATA</c> node are converted to the node's <c>type</c>; contract keys the stock machinery reads (<c>rewardFunds</c>, <c>targetBody</c>, ...) to theirs (<see cref="ConfigTypeRegistry.ContractKeyTypes"/>).
/// This class does not run the contract: parameters, requirements and behaviours get their bodies in follow-ups.
/// </summary>
public sealed partial class ConfigContractEvaluator : IRefResolver
{
    private readonly ConfigScopeIndex _index;
    private readonly Dictionary<(ConfigContractNode, string), object?> _memo = new();
    private readonly List<(ConfigContractNode, string)> _stack = new();

    public ConfigContractEvaluator(ConfigContractType contract, ConfigContractSet set, ConfigWorld world, int iteratorIndex = 0)
    {
        Contract = contract;
        Set = set;
        World = world;
        IteratorIndex = iteratorIndex;
        _index = new ConfigScopeIndex(contract, set);
    }

    public ConfigContractType Contract { get; }

    public ConfigContractSet Set { get; }

    public ConfigWorld World { get; }

    public int IteratorIndex { get; }

    // ---- plan 1399: node paths and the memo as saved values -----------------------------------------------------------------------------

    /// <summary>
    /// A stable name for a node: the contract's own nodes are the child indices from the root (<c>2/0/1</c>), a node of a group <c>g:Name/2</c> (the contract itself is <c>/</c> with no indices: <c>""</c>).
    /// </summary>
    public string PathOf(ConfigContractNode node)
    {
        var indices = new List<int>();
        var n = node;
        while (n.Parent is { } parent)
        {
            indices.Insert(0, parent.Children.ToList().IndexOf(n));
            n = parent;
        }
        var prefix = ReferenceEquals(n, Contract.Root) ? "" : "g:" + (Set.Groups.Values.FirstOrDefault(g => ReferenceEquals(g.Root, n))?.Name ?? "?") + "/";
        return prefix + string.Join("/", indices);
    }

    /// <summary>The node a <see cref="PathOf"/> name stands for, or null.</summary>
    public ConfigContractNode? NodeAt(string path)
    {
        ConfigContractNode n;
        if (path.StartsWith("g:", StringComparison.Ordinal))
        {
            var slash = path.IndexOf('/');
            var name = slash < 0 ? path[2..] : path[2..slash];
            if (!Set.Groups.TryGetValue(name, out var g))
                return null;
            n = g.Root;
            path = slash < 0 ? "" : path[(slash + 1)..];
        }
        else
        {
            n = Contract.Root;
        }
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, out var i) || i < 0 || i >= n.Children.Count)
                return null;
            n = n.Children[i];
        }
        return n;
    }

    /// <summary>Every value evaluated so far, by <c>path|key</c>, as saved values.</summary>
    public Dictionary<string, Newtonsoft.Json.Linq.JToken?> ExportMemo() =>
        _memo.ToDictionary(kv => PathOf(kv.Key.Item1) + "|" + kv.Key.Item2, kv => ConfigValueCodec.Encode(kv.Value), StringComparer.Ordinal);

    /// <summary>Puts saved values back as the evaluated ones (what a contract made at the offer keeps for its life).</summary>
    public void ImportMemo(IReadOnlyDictionary<string, Newtonsoft.Json.Linq.JToken?> values)
    {
        foreach (var (id, token) in values)
        {
            var bar = id.LastIndexOf('|');
            if (bar < 0 || NodeAt(id[..bar]) is not { } node)
                continue;
            _memo[(node, id[(bar + 1)..])] = ConfigValueCodec.Decode(token, World);
        }
    }

    /// <summary>Evaluates an entry again, fresh and not remembered (a value read at run time: an <c>Expression</c> that reads the data store).</summary>
    public object? EvaluateLive(ConfigContractNode node, ConfigEntry entry) => Compute(node, entry);

    /// <summary>The evaluation context for an expression sitting in <paramref name="node"/>.</summary>
    public ExprContext ContextFor(ConfigContractNode node, bool storeIdentifiers = false) =>
        new(World, this) { Scope = ConfigScopeIndex.ScopeOf(node), IteratorIndex = IteratorIndex, StoreIdentifiers = storeIdentifiers };

    /// <summary>The value of a key of the contract's own root or of one of its <c>DATA</c> nodes. Throws when the key is not there.</summary>
    public object? Value(string key)
    {
        var found = ConfigScopeIndex.FindKey(Contract.Root, key) ?? throw new ExprException($"the contract has no value '{key}'");
        return Evaluate(found.Definer, found.Entry);
    }

    /// <summary>Evaluates one entry of <paramref name="definer"/> (memoised).</summary>
    public object? Evaluate(ConfigContractNode definer, ConfigEntry entry)
    {
        var id = (definer, entry.Key);
        if (_memo.TryGetValue(id, out var done))
            return done;
        if (_stack.Contains(id))
            throw new ExprCycleException("reference cycle: " + string.Join(" -> ", _stack.SkipWhile(s => s != id).Select(s => s.Item2).Append(entry.Key)));
        _stack.Add(id);
        try
        {
            var value = Compute(definer, entry);
            _memo[id] = value;
            return value;
        }
        finally
        {
            _stack.RemoveAt(_stack.Count - 1);
        }
    }

    private object? Compute(ConfigContractNode definer, ConfigEntry entry)
    {
        var isValueNode = definer.Kind is ConfigNodeKind.Data or ConfigNodeKind.DataExpand or ConfigNodeKind.Iterator;
        var expression = definer.Kind == ConfigNodeKind.Requirement && entry.Key == "expression";
        var storeScope = expression || definer.Parent?.Kind == ConfigNodeKind.Behaviour && definer.Parent.Type == "Expression";
        var context = ContextFor(definer, storeScope);
        var prose = !isValueNode && ConfigTypeRegistry.ProseKeys.Contains(entry.Key);
        var value = ExprEvaluator.EvalValue(entry.Value, context, prose);
        if (definer.Kind is ConfigNodeKind.Iterator or ConfigNodeKind.DataExpand)
        {
            var element = ExprValues.ListElementType(definer.Type) is null ? definer.Type : ExprValues.ListElementType(definer.Type)!;
            var list = ExprValues.ToList(value);
            if (list.Count == 0)
                return null;
            var at = definer.Kind == ConfigNodeKind.DataExpand ? ExpandIndex(definer, entry, list.Count) : IteratorIndex % list.Count;
            return ExprValues.Convert(element, list[at], World);
        }
        if (definer.Kind == ConfigNodeKind.Data && definer.Type.Length > 0)
            return ExprValues.Convert(definer.Type, value, World);
        if (definer.Parent is null && ConfigTypeRegistry.ContractKeyTypes.TryGetValue(entry.Key, out var type))
            return ExprValues.Convert(type, value, World);
        return value;
    }

    // ---- plan 1572: the expanded lists are a product ------------------------------------------------------------------------------------

    private List<(ConfigContractNode Node, ConfigEntry Entry)>? _expandSlots;
    private readonly Dictionary<(ConfigContractNode, string), int> _expandCounts = new();

    /// <summary>Every list a <c>DATA_EXPAND</c> of the contract and its groups expands, in the order of the file (the contract's own first).</summary>
    private List<(ConfigContractNode Node, ConfigEntry Entry)> ExpandSlots()
    {
        if (_expandSlots is not null)
            return _expandSlots;
        var slots = new List<(ConfigContractNode, ConfigEntry)>();
        foreach (var root in new[] { Contract }.Concat(Set.GroupChain(Contract)))
        {
            foreach (var node in root.Root.Of(ConfigNodeKind.DataExpand))
            {
                foreach (var entry in node.DefinedValues)
                    slots.Add((node, entry));
            }
        }
        return _expandSlots = slots;
    }

    private int CountOf(ConfigContractNode node, ConfigEntry entry)
    {
        if (_expandCounts.TryGetValue((node, entry.Key), out var known))
            return known;
        _expandCounts[(node, entry.Key)] = 1; // a list that reads itself counts as one
        var count = 1;
        try
        {
            count = System.Math.Max(1, ExprValues.ToList(ExprEvaluator.EvalValue(entry.Value, ContextFor(node))).Count);
        }
        catch (ExprException)
        {
            // an unreadable list is one slot; the value itself reports the failure
        }
        return _expandCounts[(node, entry.Key)] = count;
    }

    /// <summary>
    /// How many contracts a type makes: the product of the lengths of its expanded lists [H, plan 1572: the original makes one for every combination of the elements of its <c>DATA_EXPAND</c> nodes, SCANsat's
    /// Trivial type expands the home bodies and the six scan types]. Capped.
    /// </summary>
    public int ExpandCombinations()
    {
        long total = 1;
        foreach (var (node, entry) in ExpandSlots())
            total = System.Math.Min(total * CountOf(node, entry), 100000);
        return (int)total;
    }

    /// <summary>The element of an expanded list <see cref="IteratorIndex"/> stands for: the index read as digits, one per expanded list (the first list the lowest digit), so every combination has an index.</summary>
    private int ExpandIndex(ConfigContractNode node, ConfigEntry entry, int count)
    {
        long stride = 1;
        foreach (var (n, e) in ExpandSlots())
        {
            if (ReferenceEquals(n, node) && e.Key == entry.Key)
                break;
            stride *= CountOf(n, e);
        }
        return (int)(IteratorIndex / stride % count);
    }

    object? IRefResolver.Resolve(RefPath path, ExprContext context)
    {
        var scope = context.Scope as ConfigContractNode ?? Contract.Root;
        var target = _index.Locate(scope, path) ?? throw new ExprException($"{path} points at nothing");
        if (target.Entry is not null)
            return Evaluate(target.Definer!, target.Entry);
        return new NodeRefValue(target.Node!.NodeName, target.Node.Name, target.Node.Type);
    }

    /// <summary>
    /// Evaluates every value of the contract: its own keys, the values of its <c>DATA</c> nodes and the keys of every parameter, requirement and behaviour node under it, each once.
    /// <c>type</c> keys are names, not expressions, and are left out. A failure is recorded in the result, never thrown.
    /// </summary>
    public IReadOnlyList<ConfigValueResult> EvaluateAll()
    {
        var results = new List<ConfigValueResult>();
        void Visit(ConfigContractNode node)
        {
            foreach (var entry in node.Entries)
            {
                if (entry.Key == "type" && node.Kind != ConfigNodeKind.Root)
                    continue;
                if (node.Kind is ConfigNodeKind.Data or ConfigNodeKind.DataExpand or ConfigNodeKind.Iterator && ConfigContractNode.DataNodeKeys.Contains(entry.Key))
                    continue;
                if (node.Kind == ConfigNodeKind.Requirement && entry.Key == "expression" || !string.IsNullOrEmpty(entry.Value))
                {
                    try
                    {
                        results.Add(new ConfigValueResult(node, entry, Evaluate(node, entry), null));
                    }
                    catch (ExprCycleException ex)
                    {
                        results.Add(new ConfigValueResult(node, entry, null, ex.Message, true));
                    }
                    catch (ExprException ex)
                    {
                        results.Add(new ConfigValueResult(node, entry, null, ex.Message));
                    }
                }
            }
            foreach (var child in node.Children)
                Visit(child);
        }
        Visit(Contract.Root);
        return results;
    }
}
