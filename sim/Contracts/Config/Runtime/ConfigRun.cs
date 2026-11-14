// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>
/// Plan 1399: one look at an accepted Contract Configurator contract: its saved values (frozen at the offer), the world as it is now, and the parameter tree evaluated against the vessels. Semantics are from the
/// wiki pages of each parameter and from the published source (https://github.com/jrossignol/ContractConfigurator, <c>Parameter/VesselParameter.cs</c> and <c>VesselParameterGroup.cs</c>), all [P]:
/// a vessel parameter keeps a state per vessel; a <c>VesselParameterGroup</c> is met when every child is met by the same vessel (and stays so for its <c>duration</c>); outside a group a vessel parameter
/// looks at every vessel; <c>completeInSequence</c> keeps a parameter from completing before the ones above it; <c>disableOnStateChange</c> keeps a met state. Where the sources do not say, the choice is marked [H].
/// </summary>
public sealed partial class ConfigRun
{
    private static readonly string[] IgnoredVesselTypes = { "Debris", "Flag", "SpaceObject", "Unknown", "DroppedPart", "DeployedGroundPart", "DeployedSciencePart", "DeployedScienceController" };

    private int _inGroup;
    private bool _priorComplete = true;

    public ConfigRun(Contract contract, ConfigContractData data, ConfigContractType type, ConfigContractSet set, ConfigWorld world, ContractBook book, double ut, string home)
    {
        Contract = contract;
        Data = data;
        Type = type;
        Set = set;
        World = world;
        Book = book;
        Ut = ut;
        Home = home;
        Eval = new ConfigContractEvaluator(type, set, world);
        Eval.ImportMemo(data.Values);
        ContractBody = ReadContractBody();
        HookPeople();
    }

    public Contract Contract { get; }

    public ConfigContractData Data { get; }

    public ConfigContractType Type { get; }

    public ConfigContractSet Set { get; }

    public ConfigWorld World { get; }

    public ContractBook Book { get; }

    public ConfigContractEvaluator Eval { get; }

    public double Ut { get; }

    public string Home { get; }

    /// <summary>The contract's <c>targetBody</c> (the default body of a parameter that names none), or null.</summary>
    public string? ContractBody { get; }

    private IReadOnlyList<VesselObservation> Vessels => World.Vessels;

    private string? ReadContractBody()
    {
        try
        {
            return Eval.Value("targetBody") is { } v ? ExprValues.Text(v) : null;
        }
        catch (ExprException)
        {
            return null;
        }
    }

    // ---- reading a node's keys ---------------------------------------------------------------------------------------------------------

    /// <summary>Every value of <paramref name="key"/> on the node (a key may be written several times), as text, lists flattened.</summary>
    public List<string> Strings(ConfigContractNode node, string key)
    {
        var result = new List<string>();
        foreach (var entry in node.Entries.Where(e => e.Key == key))
        {
            var value = Eval.Evaluate(node, entry);
            if (value is System.Collections.IEnumerable list && value is not string)
                result.AddRange(list.Cast<object?>().Select(ExprValues.Text));
            else if (value is not null)
                result.Add(ExprValues.Text(value));
        }
        return result;
    }

    public string? String(ConfigContractNode node, string key) => Strings(node, key).FirstOrDefault();

    public double Number(ConfigContractNode node, string key, double fallback) =>
        node.Entry(key) is { } entry && Eval.Evaluate(node, entry) is { } v ? ExprValues.ToDouble(v is List<object?> l ? l.FirstOrDefault() : v) : fallback;

    /// <summary>Plan 1676: a <c>Duration</c> entry in seconds (a plain number is days); 0 when absent.</summary>
    public double Seconds(ConfigContractNode node, string key) =>
        node.Entry(key) is { } entry ? ExprValues.ToDurationSeconds(Eval.Evaluate(node, entry), World.DaySeconds) : 0.0;

    public bool Flag(ConfigContractNode node, string key, bool fallback) =>
        node.Entry(key) is { } entry && Eval.Evaluate(node, entry) is { } v ? ExprValues.ToBool(v) : fallback;

    /// <summary>The objects a key evaluates to (a list stays a list).</summary>
    public List<object?> Objects(ConfigContractNode node, string key)
    {
        var result = new List<object?>();
        foreach (var entry in node.Entries.Where(e => e.Key == key))
        {
            var value = Eval.Evaluate(node, entry);
            if (value is List<object?> list)
                result.AddRange(list);
            else if (value is not null)
                result.Add(value);
        }
        return result;
    }

    // ---- the tree -----------------------------------------------------------------------------------------------------------------------

    /// <summary>Evaluates the whole parameter tree; returns the state of the contract (all required parameters met, one failed, or neither) and whether any node changed state.</summary>
    public (ParameterState Contract, bool Changed) Update()
    {
        var before = Data.Nodes.ToDictionary(kv => kv.Key, kv => (kv.Value.State, kv.Value.Done?.Count ?? 0, kv.Value.Tracked, kv.Value.Until), StringComparer.Ordinal);
        TrackPeople();
        var top = Combine(Type.Root, null, true, false);
        var changed = Data.Nodes.Count != before.Count
            || Data.Nodes.Any(kv => !before.TryGetValue(kv.Key, out var b) || b != (kv.Value.State, kv.Value.Done?.Count ?? 0, kv.Value.Tracked, kv.Value.Until));
        SyncRows();
        return (top, changed);
    }

    private void SyncRows()
    {
        foreach (var row in Contract.Parameters)
        {
            if (row.NodePath is not null && Data.Nodes.TryGetValue(row.NodePath, out var s))
                row.State = s.State;
        }
    }

    private void SetState(ConfigContractNode n, ParameterState state)
    {
        Data.Node(Eval.PathOf(n)).State = state;
    }

    private ParameterState EvalNode(ConfigContractNode n, VesselObservation? v)
    {
        var path = Eval.PathOf(n);
        var st = Data.Node(path);
        ParameterState result;
        switch (n.Type)
        {
            case "All":
                result = Combine(n, v, true, false);
                break;
            case "Sequence":
                result = Combine(n, v, true, true);
                break;
            case "Any":
                result = Combine(n, v, false, false);
                break;
            case "VesselParameterGroup":
                result = Group(n, st);
                break;
            case "Duration":
                result = DurationParameter(n, st);
                break;
            default:
                result = Leaf(n, st, v);
                break;
        }
        st.State = result;
        return result;
    }

    private ParameterState Combine(ConfigContractNode n, VesselObservation? v, bool all, bool sequence)
    {
        var anyComplete = false;
        var anyOpen = false;
        var anyFailed = false;
        var allFailed = true;
        var count = 0;
        var priorComplete = true;
        foreach (var child in n.Of(ConfigNodeKind.Parameter).ToList())
        {
            var optional = Flag(child, "optional", false);
            ParameterState s;
            if ((sequence || Flag(child, "completeInSequence", false)) && !priorComplete)
            {
                SetState(child, ParameterState.Incomplete);
                s = ParameterState.Incomplete;
            }
            else
            {
                _priorComplete = priorComplete;
                s = EvalNode(child, v);
            }
            if (!optional)
            {
                count++;
                anyComplete |= s == ParameterState.Complete;
                anyOpen |= s == ParameterState.Incomplete;
                anyFailed |= s == ParameterState.Failed;
                allFailed &= s == ParameterState.Failed;
                if (s != ParameterState.Complete)
                    priorComplete = false;
            }
        }
        if (count == 0)
            return ParameterState.Complete;
        if (all)
            return anyFailed ? ParameterState.Failed : anyOpen ? ParameterState.Incomplete : ParameterState.Complete;
        return anyComplete ? ParameterState.Complete : allFailed ? ParameterState.Failed : ParameterState.Incomplete;
    }

    // ---- a vessel group -----------------------------------------------------------------------------------------------------------------

    private IEnumerable<VesselObservation> CandidatesOf(ConfigContractNode group, ConfigNodeState st)
    {
        var restricted = new HashSet<string>(StringComparer.Ordinal);
        var restrict = false;
        foreach (var item in Objects(group, "vessel"))
        {
            restrict = true;
            switch (item)
            {
                case VesselObservation o:
                    restricted.Add(o.Key);
                    break;
                default:
                    if (Book.Defined.TryGetValue(ExprValues.Text(item), out var key))
                        restricted.Add(key);
                    break;
            }
        }
        var list = Vessels.Where(v => !IgnoredVesselTypes.Contains(v.VesselType, StringComparer.OrdinalIgnoreCase) && (!restrict || restricted.Contains(v.Key))).ToList();
        var primary = World.PrimaryVesselKey?.Invoke();
        return list.OrderBy(v => v.Key == st.Tracked ? 0 : v.Key == primary ? 1 : 2).ToList();
    }

    private ParameterState Group(ConfigContractNode n, ConfigNodeState st)
    {
        if (st.State == ParameterState.Complete)
            return ParameterState.Complete;
        var candidates = CandidatesOf(n, st).ToList();
        VesselObservation? winner = null;
        _inGroup++;
        try
        {
            foreach (var v in candidates)
            {
                if (Combine(n, v, true, false) == ParameterState.Complete && winner is null)
                    winner = v;
            }
            var display = winner ?? candidates.FirstOrDefault();
            if (display is not null)
                Combine(n, display, true, false); // leaves the states a player reads those of the vessel that matters
        }
        finally
        {
            _inGroup--;
        }
        if (winner is null)
        {
            st.Until = null;
            return ParameterState.Incomplete;
        }
        st.Tracked = winner.Key;
        var duration = Seconds(n, "duration");
        if (duration > 0.0)
        {
            st.Until ??= Ut + duration;
            if (Ut < st.Until)
                return ParameterState.Incomplete;
        }
        foreach (var name in Strings(n, "define"))
            Book.Defined[name] = winner.Key;
        foreach (var name in Strings(n, "defineList"))
            AppendToStoreList(name, winner.Key);
        return ParameterState.Complete;
    }

    private void AppendToStoreList(string name, string value)
    {
        var list = Book.Store.TryGetValue(name, out var existing) && existing is Newtonsoft.Json.Linq.JArray a ? a : new Newtonsoft.Json.Linq.JArray();
        if (!list.Any(t => (string?)t == value))
            list.Add(value);
        Book.Store[name] = list;
    }

    // ---- a timer -------------------------------------------------------------------------------------------------------------------------

    private ParameterState DurationParameter(ConfigContractNode n, ConfigNodeState st)
    {
        if (st.IsDone("*"))
            return ParameterState.Complete;
        var criteria = String(n, "startCriteria") ?? "CONTRACT_ACCEPTANCE";
        var ready = _priorComplete;
        if (criteria is "PARAMETER_COMPLETION" or "PARAMETER_FAILURE")
        {
            var wanted = criteria == "PARAMETER_COMPLETION" ? ParameterState.Complete : ParameterState.Failed;
            ready = Strings(n, "parameter").Any(name => FindParameter(name) is { } p && Data.Node(Eval.PathOf(p)).State == wanted);
        }
        if (st.Until is null && ready)
            st.Until = Ut + Seconds(n, "duration");
        if (st.Until is double until && Ut >= until)
        {
            st.MarkDone("*");
            return ParameterState.Complete;
        }
        return ParameterState.Incomplete;
    }

    private ConfigContractNode? FindParameter(string name)
    {
        ConfigContractNode? Find(ConfigContractNode node)
        {
            foreach (var child in node.Of(ConfigNodeKind.Parameter))
            {
                if (child.Name == name)
                    return child;
                if (Find(child) is { } deeper)
                    return deeper;
            }
            return null;
        }
        return Find(Type.Root);
    }

    // ---- a vessel parameter --------------------------------------------------------------------------------------------------------------

    private ParameterState Leaf(ConfigContractNode n, ConfigNodeState st, VesselObservation? v)
    {
        // plan 1405: parameters about people and scanning look at the game, not at one vessel
        if (n.Type == "RecoverKerbal")
            return RecoverKerbal(n, st);
        if (n.Type == "SCANsatCoverage")
            return ScanCoverageParameter(n);
        if (n.Type == "CollectScience")
            return CollectScience(n, st);
        if (n.Type == "Monolith")
            return MonolithParameter(st); // plan 1441
        var latch = Flag(n, "disableOnStateChange", _inGroup > 0);
        var key = v?.Key ?? "*";
        if (n.Type is "PlantFlag" or "VesselDestroyed")
            return st.IsDone("*") ? ParameterState.Complete : ParameterState.Incomplete; // events: the engine marks them
        if (latch && st.IsDone(key))
            return ParameterState.Complete;
        var met = false;
        string? metKey = null;
        if (v is not null)
        {
            met = ConfigParameterRules.Met(this, n, v);
            metKey = v.Key;
        }
        else
        {
            var primary = World.PrimaryVesselKey?.Invoke();
            foreach (var w in Vessels.Where(w => !IgnoredVesselTypes.Contains(w.VesselType, StringComparer.OrdinalIgnoreCase)).OrderBy(w => w.Key == primary ? 0 : 1))
            {
                if (ConfigParameterRules.Met(this, n, w))
                {
                    met = true;
                    metKey = w.Key;
                    break;
                }
            }
        }
        if (met)
        {
            if (latch)
                st.MarkDone(key);
            _ = metKey;
            return ParameterState.Complete;
        }
        return Flag(n, "failWhenUnmet", false) && n.Type == "ReachState" ? ParameterState.Failed : ParameterState.Incomplete;
    }

    // ---- events ---------------------------------------------------------------------------------------------------------------------------

    /// <summary>An event with no vessel to look at (a flag planted, a vessel destroyed): every unmet node of the type is met.</summary>
    public bool Mark(string nodeType)
    {
        var changed = false;
        void Visit(ConfigContractNode node)
        {
            foreach (var child in node.Of(ConfigNodeKind.Parameter))
            {
                if (child.Type == nodeType && Data.Node(Eval.PathOf(child)) is { } st && !st.IsDone("*"))
                {
                    st.MarkDone("*");
                    changed = true;
                }
                Visit(child);
            }
        }
        Visit(Type.Root);
        return changed;
    }

    /// <summary>The state a parameter named <paramref name="name"/> is in (for the triggers of behaviours).</summary>
    public ParameterState? StateOfParameter(string name) => FindParameter(name) is { } p && Data.Nodes.TryGetValue(Eval.PathOf(p), out var st) ? st.State : null;
}
