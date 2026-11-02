// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Contracts.Config;

/// <summary>What a node of a contract config is.</summary>
public enum ConfigNodeKind
{
    /// <summary>A <c>CONTRACT_TYPE</c> or <c>CONTRACT_GROUP</c> (the root of a <see cref="ConfigContractType"/>).</summary>
    Root,

    Parameter,

    Requirement,

    Behaviour,

    /// <summary>A <c>DATA</c> node: typed named values, computed when the offer is generated.</summary>
    Data,

    /// <summary>A <c>DATA_EXPAND</c> node: one contract type becomes one per list element.</summary>
    DataExpand,

    /// <summary>An <c>ITERATOR</c> node: a value that takes each element of a list in turn.</summary>
    Iterator,

    /// <summary>Any other node (<c>WAYPOINT</c>, <c>DIALOG_BOX</c>, <c>CONTRACT_COMPLETED_SUCCESS</c>, <c>VALIDATE</c>, ...), kept as written.</summary>
    Other,
}

/// <summary>One <c>key = value</c> line with the line it was on.</summary>
public sealed record ConfigEntry(string Key, string Value, int Line);

/// <summary>
/// Plan 1396: one node of a contract config as a typed tree. The reader keeps every key and every sub-node (nothing is dropped), so the validator can say what a loader does not know.
/// <see cref="Type"/> is the node's <c>type</c> value (the parameter, requirement, behaviour, data or iterator type); <see cref="Name"/> its <c>name</c> value or, without one, its type.
/// </summary>
public sealed class ConfigContractNode
{
    public ConfigContractNode(ConfigNodeKind kind, string nodeName, int line, IReadOnlyList<ConfigEntry> entries, IReadOnlyList<ConfigContractNode> children, ConfigContractNode? parent = null)
    {
        Kind = kind;
        NodeName = nodeName;
        Line = line;
        Entries = entries;
        Children = children;
        Parent = parent;
    }

    public ConfigNodeKind Kind { get; }

    /// <summary>The node's name as written in the file (<c>PARAMETER</c>, <c>WAYPOINT</c>, ...).</summary>
    public string NodeName { get; }

    public int Line { get; }

    public IReadOnlyList<ConfigEntry> Entries { get; }

    public IReadOnlyList<ConfigContractNode> Children { get; }

    public ConfigContractNode? Parent { get; internal set; }

    public string Type => Value("type") ?? "";

    public string Name => Value("name") ?? Type;

    /// <summary>The first value of <paramref name="key"/>, or null.</summary>
    public string? Value(string key) => Entries.FirstOrDefault(e => e.Key == key)?.Value.Trim();

    public ConfigEntry? Entry(string key) => Entries.FirstOrDefault(e => e.Key == key);

    public bool Has(string key) => Entries.Any(e => e.Key == key);

    public IEnumerable<ConfigContractNode> Of(ConfigNodeKind kind) => Children.Where(c => c.Kind == kind);

    /// <summary>
    /// The named values a <c>DATA</c>, <c>DATA_EXPAND</c> or <c>ITERATOR</c> node defines: every key except the ones that configure the node itself
    /// (<c>type</c>, <c>title</c>, <c>hidden</c>, <c>requiredValue</c>, <c>uniquenessCheck</c>; https://github.com/jrossignol/ContractConfigurator/wiki/Data-Node).
    /// </summary>
    public IEnumerable<ConfigEntry> DefinedValues => Entries.Where(e => !DataNodeKeys.Contains(e.Key));

    public static readonly IReadOnlySet<string> DataNodeKeys = new HashSet<string>(StringComparer.Ordinal) { "type", "title", "hidden", "requiredValue", "uniquenessCheck" };

    /// <summary>The first descendant (this node's own children first) called <paramref name="name"/>.</summary>
    public ConfigContractNode? FindChild(string name) =>
        Children.FirstOrDefault(c => c.Kind is not (ConfigNodeKind.Data or ConfigNodeKind.DataExpand or ConfigNodeKind.Iterator) && c.Value("name") == name)
        ?? Children.FirstOrDefault(c => c.Kind is not (ConfigNodeKind.Data or ConfigNodeKind.DataExpand or ConfigNodeKind.Iterator) && c.Type == name);

    public override string ToString() => $"{NodeName} {Name} (line {Line})";
}

/// <summary>
/// A <c>CONTRACT_TYPE</c> or a <c>CONTRACT_GROUP</c> with the file it came from. <see cref="Root"/> is its node tree; the contract's own keys (<c>title</c>, <c>targetBody</c>, <c>rewardFunds</c>, ...) are <c>Root.Entries</c>.
/// </summary>
public sealed class ConfigContractType
{
    public ConfigContractType(bool isGroup, string name, string? group, string file, string pack, ConfigContractNode root)
    {
        IsGroup = isGroup;
        Name = name;
        Group = group;
        File = file;
        Pack = pack;
        Root = root;
    }

    public bool IsGroup { get; }

    public string Name { get; }

    /// <summary>The <c>group</c> value: the group a contract type (or a group) belongs to, or null.</summary>
    public string? Group { get; }

    /// <summary>The <c>GameData</c>-relative path of the file.</summary>
    public string File { get; }

    /// <summary>The pack the file sits in (the first folder under <c>ContractPacks/</c>, two for a <c>Spacetux</c> sub-pack, the file name for a loose file).</summary>
    public string Pack { get; }

    public ConfigContractNode Root { get; }

    public IEnumerable<ConfigContractNode> Parameters => Root.Of(ConfigNodeKind.Parameter);

    public IEnumerable<ConfigContractNode> Requirements => Root.Of(ConfigNodeKind.Requirement);

    public IEnumerable<ConfigContractNode> Behaviours => Root.Of(ConfigNodeKind.Behaviour);

    public IEnumerable<ConfigContractNode> DataNodes => Root.Of(ConfigNodeKind.Data);

    public IEnumerable<ConfigContractNode> Iterators => Root.Of(ConfigNodeKind.Iterator);

    public IEnumerable<ConfigContractNode> DataExpands => Root.Of(ConfigNodeKind.DataExpand);

    public override string ToString() => (IsGroup ? "group " : "contract ") + Name;
}

/// <summary>Something the reader or the validator found wrong with the config, with the file and line.</summary>
/// <param name="Detail">What it is about: the type, key, function or reference name for the "unknown" and "unsupported" kinds (so counts can group by it), else a sentence.</param>
/// <param name="Reason">Why, when the kind has one (an unsupported name says what is missing; an evaluation error says what failed).</param>
public sealed record ConfigProblem(string Contract, string File, int Line, ConfigProblemKind Kind, string Detail, string? Reason = null)
{
    public override string ToString() => $"{File}:{Line} [{Contract}] {Kind}: {Detail}" + (Reason is null ? "" : " (" + Reason + ")");
}

/// <summary>What is wrong. The first group stops the contract from being read at all; the rest are what a validator reports per contract.</summary>
public enum ConfigProblemKind
{
    NoName,
    DuplicateName,
    GroupMissing,
    GroupCycle,
    ParseError,
    UnknownParameterType,
    UnknownRequirementType,
    UnknownBehaviourType,
    UnknownIteratorType,
    UnknownDataType,
    UnknownKey,
    UnknownNode,
    UnknownFunction,
    UnknownMethod,
    UnsupportedFunction,
    UnsupportedMethod,
    UnresolvedReference,
    ReferenceCycle,
    MissingKey,

    /// <summary>A value that parsed and resolved but could not be evaluated against the world the validator was given (a type that does not fit, a receiver that is not there).</summary>
    EvaluationError,
}
