// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>A parameter, requirement or behaviour type a contract uses that is known by name but has no runtime body yet, with the slice that builds it.</summary>
public sealed record PendingType(ConfigNodeKind Kind, string Name, int Slice);

/// <summary>What the validator found for one contract (inherited group problems included).</summary>
public sealed record ConfigContractReport(ConfigContractType Contract, IReadOnlyList<ConfigProblem> Problems, IReadOnlyList<PendingType> Pending)
{
    /// <summary>No problem of any kind: every name is known, every function and method has a body, every reference resolves.</summary>
    public bool Ready => Problems.Count == 0;

    /// <summary>Ready and every type it uses has a runtime body: the contract could be played.</summary>
    public bool Playable => Ready && Pending.Count == 0;
}

/// <summary>The validator's answer for a whole install: one report per contract type, and the reader's own problems.</summary>
public sealed class ConfigValidationReport
{
    public ConfigValidationReport(ConfigContractSet set, IReadOnlyList<ConfigContractReport> contracts)
    {
        Set = set;
        Contracts = contracts;
    }

    public ConfigContractSet Set { get; }

    public IReadOnlyList<ConfigContractReport> Contracts { get; }

    public int Ready => Contracts.Count(c => c.Ready);

    public int Playable => Contracts.Count(c => c.Playable);

    /// <summary>Contracts with at least one problem of <paramref name="kind"/>.</summary>
    public int ContractsWith(ConfigProblemKind kind) => Contracts.Count(c => c.Problems.Any(p => p.Kind == kind));

    /// <summary>For the "unknown" and "unsupported" kinds: each name and the number of contracts that use it, most used first.</summary>
    public IReadOnlyList<(string Name, int Contracts, string? Reason)> Names(ConfigProblemKind kind) =>
        Contracts.SelectMany(c => c.Problems.Where(p => p.Kind == kind).Select(p => (p.Detail, p.Reason)).Distinct().Select(p => (c, p.Detail, p.Reason)))
            .GroupBy(t => t.Detail, StringComparer.Ordinal)
            .Select(g => (g.Key, g.Count(), g.First().Reason))
            .OrderByDescending(t => t.Item2).ThenBy(t => t.Key, StringComparer.Ordinal).ToList();

    /// <summary>The types known by name but without a runtime body, with the number of contracts that use each and its slice.</summary>
    public IReadOnlyList<(PendingType Type, int Contracts)> PendingTypes() =>
        Contracts.SelectMany(c => c.Pending.Distinct()).GroupBy(p => p).Select(g => (g.Key, g.Count()))
            .OrderBy(t => t.Item1.Slice).ThenByDescending(t => t.Item2).ThenBy(t => t.Item1.Name, StringComparer.Ordinal).ToList();

    /// <summary>The report as text: the counts and every distinct name that blocks a contract. This is the progress meter of the contract-config layer.</summary>
    public string Summary()
    {
        var sb = new StringBuilder();
        var n = Contracts.Count;
        sb.AppendLine($"contract types {n}, groups {Set.Groups.Count}; reader problems {Set.Problems.Count}");
        sb.AppendLine($"ready (every name known, every function and method has a body, every reference resolves): {Ready} of {n}");
        sb.AppendLine($"playable (ready and every parameter, requirement and behaviour type has a runtime body): {Playable} of {n}");
        foreach (var kind in Enum.GetValues<ConfigProblemKind>())
        {
            var count = ContractsWith(kind);
            if (count == 0)
                continue;
            sb.AppendLine($"  {kind}: {count} contracts");
            if (kind is ConfigProblemKind.UnknownParameterType or ConfigProblemKind.UnknownRequirementType or ConfigProblemKind.UnknownBehaviourType or ConfigProblemKind.UnknownIteratorType or ConfigProblemKind.UnknownDataType
                or ConfigProblemKind.UnknownFunction or ConfigProblemKind.UnknownMethod or ConfigProblemKind.UnsupportedFunction or ConfigProblemKind.UnsupportedMethod or ConfigProblemKind.UnknownKey or ConfigProblemKind.UnknownNode)
                foreach (var (name, contracts, reason) in Names(kind))
                    sb.AppendLine($"    {name}: {contracts}" + (reason is null ? "" : "  - " + reason));
        }
        sb.AppendLine("types known but without a runtime body (slice, name, contracts):");
        foreach (var (type, contracts) in PendingTypes())
            sb.AppendLine($"  {type.Slice} {type.Kind} {type.Name}: {contracts}");
        return sb.ToString();
    }
}

/// <summary>
/// Plan 1396: the validator and progress meter of the contract-config layer. For every contract it lists (with file and line) every parameter, requirement, behaviour, data and iterator type the registry does not know,
/// every key or sub-node a known type does not take, every function and method the expression library does not know or cannot answer yet, every reference that points at nothing or at itself, and every expression that does not parse.
/// With a <see cref="ConfigWorld"/> it also evaluates every value of the contract (under each prestige) and lists what fails. It never runs a contract. A contract inherits the problems of its groups (a group's data and requirements apply to each member).
/// </summary>
public static class ConfigContractValidator
{
    private static readonly string[] Prestiges = { "Trivial", "Significant", "Exceptional" };

    public static ConfigValidationReport Validate(ConfigContractSet set, ConfigWorld? world = null)
    {
        var reports = new List<ConfigContractReport>();
        foreach (var contract in set.Types)
        {
            var problems = new List<ConfigProblem>();
            var pending = new List<PendingType>();
            problems.AddRange(set.Problems.Where(p => p.Contract == contract.Name && p.File == contract.File));
            var index = new ConfigScopeIndex(contract, set);
            CheckTree(contract, contract.Root, index, problems, pending, null);
            foreach (var group in set.GroupChain(contract))
                CheckTree(contract, group.Root, new ConfigScopeIndex(group, set), problems, pending, group.Name);
            if (world is not null)
                Evaluate(contract, set, world, problems);
            reports.Add(new ConfigContractReport(contract, problems, pending.Distinct().ToList()));
        }
        return new ConfigValidationReport(set, reports);
    }

    private static void CheckTree(ConfigContractType contract, ConfigContractNode root, ConfigScopeIndex index, List<ConfigProblem> problems, List<PendingType> pending, string? fromGroup)
    {
        var graph = new Dictionary<(ConfigContractNode, string), List<(ConfigContractNode, string)>>();
        var file = fromGroup is null ? contract.File : (index.Contract.File);
        string Tag(string s) => fromGroup is null ? s : $"{s} [group {fromGroup}]";
        void Add(int line, ConfigProblemKind kind, string detail, string? reason = null) => problems.Add(new ConfigProblem(contract.Name, file, line, kind, detail, reason is null || fromGroup is null ? reason : Tag(reason)));

        foreach (var e in root.Entries.Where(e => !ConfigTypeRegistry.ContractKeys.Contains(e.Key)))
            Add(e.Line, ConfigProblemKind.UnknownKey, $"{root.NodeName}.{e.Key}");

        void Node(ConfigContractNode node)
        {
            foreach (var entry in node.Entries)
                Entry(node, entry);
            foreach (var child in node.Children)
            {
                switch (child.Kind)
                {
                    case ConfigNodeKind.Parameter:
                    case ConfigNodeKind.Requirement:
                    case ConfigNodeKind.Behaviour:
                        Typed(node, child);
                        break;
                    case ConfigNodeKind.Data:
                    case ConfigNodeKind.DataExpand:
                    case ConfigNodeKind.Iterator:
                        if (child.Type.Length == 0)
                            Add(child.Line, ConfigProblemKind.MissingKey, $"{child.NodeName}.type");
                        else if (!ExprValues.IsKnownType(child.Type))
                            Add(child.Line, child.Kind == ConfigNodeKind.Iterator ? ConfigProblemKind.UnknownIteratorType : ConfigProblemKind.UnknownDataType, child.Type);
                        break;
                    case ConfigNodeKind.Other:
                        if (node.Kind is ConfigNodeKind.Root or ConfigNodeKind.Data or ConfigNodeKind.DataExpand or ConfigNodeKind.Iterator)
                            Add(child.Line, ConfigProblemKind.UnknownNode, $"{node.NodeName}/{child.NodeName}");
                        break;
                }
                Node(child);
            }
        }

        void Typed(ConfigContractNode parent, ConfigContractNode child)
        {
            if (child.Type.Length == 0)
            {
                Add(child.Line, ConfigProblemKind.MissingKey, $"{child.NodeName}.type");
                return;
            }
            var info = ConfigTypeRegistry.Find(child.Kind, child.Type);
            if (info is null)
            {
                Add(child.Line, child.Kind switch
                {
                    ConfigNodeKind.Parameter => ConfigProblemKind.UnknownParameterType,
                    ConfigNodeKind.Requirement => ConfigProblemKind.UnknownRequirementType,
                    _ => ConfigProblemKind.UnknownBehaviourType,
                }, child.Type);
                return;
            }
            if (!info.Implemented)
                pending.Add(new PendingType(child.Kind, child.Type, info.Slice));
            foreach (var e in child.Entries.Where(e => !info.Keys.Contains(e.Key)))
                Add(e.Line, ConfigProblemKind.UnknownKey, $"{child.NodeName} {child.Type}.{e.Key}");
            foreach (var other in child.Children.Where(c => c.Kind == ConfigNodeKind.Other && !info.SubNodes.Contains(c.NodeName)))
                Add(other.Line, ConfigProblemKind.UnknownNode, $"{child.NodeName} {child.Type}/{other.NodeName}");
            if (child.Kind == ConfigNodeKind.Behaviour && child.Type == "DialogBox")
            {
                foreach (var (line, detail) in ConfigDialogs.Check(child))
                    Add(line, ConfigProblemKind.MissingKey, detail);
            }
        }

        void Entry(ConfigContractNode node, ConfigEntry entry)
        {
            if (entry.Key == "type" && node.Kind != ConfigNodeKind.Root)
                return;
            if (node.Kind is ConfigNodeKind.Data or ConfigNodeKind.DataExpand or ConfigNodeKind.Iterator && ConfigContractNode.DataNodeKeys.Contains(entry.Key))
                return;
            var isValueNode = node.Kind is ConfigNodeKind.Data or ConfigNodeKind.DataExpand or ConfigNodeKind.Iterator;
            var prose = !isValueNode && ConfigTypeRegistry.ProseKeys.Contains(entry.Key);
            var text = entry.Value.Trim();
            var origin = (node, entry.Key);
            var trees = new List<Expr>();
            if (text.Length > 0)
            {
                try
                {
                    if ((!prose || text[0] == '@') && ExprParser.TryParse(text, out var tree, out _))
                        trees.Add(tree!);
                    else
                        trees.AddRange(ExprParser.ParseTemplate(text).Where(p => p.Expression is not null).Select(p => p.Expression!));
                }
                catch (ExprException ex)
                {
                    Add(entry.Line, ConfigProblemKind.ParseError, $"{node.NodeName}.{entry.Key}", ex.Message);
                    return;
                }
            }
            foreach (var tree in trees)
                Walk(tree, node, entry, origin);
        }

        void Walk(Expr e, ConfigContractNode node, ConfigEntry entry, (ConfigContractNode, string) origin)
        {
            switch (e)
            {
                case CallExpr call:
                    switch (ExprLibrary.GlobalSupport(call.Name, out var greason))
                    {
                        case LibrarySupport.Unknown:
                            Add(entry.Line, ConfigProblemKind.UnknownFunction, call.Name + "()");
                            break;
                        case LibrarySupport.Unsupported:
                            Add(entry.Line, ConfigProblemKind.UnsupportedFunction, call.Name + "()", greason);
                            break;
                    }
                    foreach (var a in call.Args)
                        Walk(a, node, entry, origin);
                    break;
                case MethodExpr m:
                    Walk(m.Target, node, entry, origin);
                    switch (ExprLibrary.MethodSupport(m.Name == "GetChildren" ? "Children" : m.Name, out var mreason))
                    {
                        case LibrarySupport.Unknown:
                            Add(entry.Line, ConfigProblemKind.UnknownMethod, "." + m.Name + "()");
                            break;
                        case LibrarySupport.Unsupported:
                            Add(entry.Line, ConfigProblemKind.UnsupportedMethod, "." + m.Name + "()", mreason);
                            break;
                    }
                    foreach (var a in m.Args)
                        Walk(a, node, entry, origin);
                    break;
                case RefExpr r:
                    var target = index.Locate(node, r.Path);
                    if (target is null)
                        Add(entry.Line, ConfigProblemKind.UnresolvedReference, r.Path.ToString());
                    else if (target.Entry is not null)
                    {
                        if (!graph.TryGetValue(origin, out var edges))
                            graph[origin] = edges = new List<(ConfigContractNode, string)>();
                        edges.Add((target.Definer!, target.Entry.Key));
                    }
                    break;
                case ListExpr list:
                    foreach (var i in list.Items)
                        Walk(i, node, entry, origin);
                    break;
                case UnaryExpr u:
                    Walk(u.Operand, node, entry, origin);
                    break;
                case BinaryExpr b:
                    Walk(b.Left, node, entry, origin);
                    Walk(b.Right, node, entry, origin);
                    break;
                case TernaryExpr t:
                    Walk(t.Condition, node, entry, origin);
                    Walk(t.Then, node, entry, origin);
                    Walk(t.Else, node, entry, origin);
                    break;
                case LambdaExpr lam:
                    Walk(lam.Body, node, entry, origin);
                    break;
            }
        }

        Node(root);
        FindCycles(graph, root, (line, detail) => Add(line, ConfigProblemKind.ReferenceCycle, detail));
    }

    private static void FindCycles(Dictionary<(ConfigContractNode, string), List<(ConfigContractNode, string)>> graph, ConfigContractNode root, Action<int, string> report)
    {
        var state = new Dictionary<(ConfigContractNode, string), int>();
        var path = new List<(ConfigContractNode, string)>();
        var reported = new HashSet<string>(StringComparer.Ordinal);
        void Dfs((ConfigContractNode, string) at)
        {
            state[at] = 1;
            path.Add(at);
            if (graph.TryGetValue(at, out var next))
            {
                foreach (var to in next)
                {
                    var s = state.GetValueOrDefault(to);
                    if (s == 0)
                        Dfs(to);
                    else if (s == 1)
                    {
                        var cycle = path.SkipWhile(p => p != to).Select(p => p.Item2).Append(to.Item2).ToList();
                        var key = string.Join(">", cycle.Take(cycle.Count - 1).OrderBy(x => x, StringComparer.Ordinal));
                        if (reported.Add(key))
                            report(to.Item1.Entry(to.Item2)?.Line ?? to.Item1.Line, string.Join(" -> ", cycle));
                    }
                }
            }
            path.RemoveAt(path.Count - 1);
            state[at] = 2;
        }
        foreach (var start in graph.Keys.ToList())
            if (state.GetValueOrDefault(start) == 0)
                Dfs(start);
    }

    private static readonly string[] NotEvaluationErrors = { "unknown function", "unknown method", "is not supported", "points at nothing", "reference cycle" };

    private static void Evaluate(ConfigContractType contract, ConfigContractSet set, ConfigWorld world, List<ConfigProblem> problems)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var prestige in Prestiges)
        {
            world.Prestige = prestige;
            var evaluator = new ConfigContractEvaluator(contract, set, world);
            foreach (var r in evaluator.EvaluateAll())
            {
                if (r.Error is null || NotEvaluationErrors.Any(m => r.Error.Contains(m, StringComparison.Ordinal)))
                    continue;
                if (seen.Add(r.Entry.Line + r.Entry.Key + r.Error))
                    problems.Add(new ConfigProblem(contract.Name, contract.File, r.Entry.Line, ConfigProblemKind.EvaluationError, $"{r.Node.NodeName}.{r.Entry.Key}", r.Error));
            }
        }
        world.Prestige = "Trivial";
    }
}
