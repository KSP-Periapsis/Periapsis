// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Config;

namespace Periapsis.Data.Contracts;

/// <summary>
/// One request row of a contract type (plan 421, career step 09): a <c>PART_REQUEST</c>, <c>RESOURCE_REQUEST</c>, <c>CREW_REQUEST</c> or <c>SURVEY_DEFINITION</c> node of the install's
/// <c>GameData/Squad/Contracts/Contracts.cfg</c>. <see cref="Values"/> keeps every pair in file order (a key may repeat: a request lists several <c>Part</c> ids); <see cref="Tiers"/> holds the
/// numbers of its <c>Trivial</c>, <c>Significant</c> and <c>Exceptional</c> sub-nodes (weight and the funds, science and reputation multipliers).
/// </summary>
public sealed class ContractRequestDef
{
    public ContractRequestDef(
        string kind,
        IReadOnlyDictionary<string, IReadOnlyList<string>> values,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> tiers,
        IReadOnlyList<ContractRequestDef>? children = null)
    {
        Kind = kind;
        Values = values;
        Tiers = tiers;
        Children = children ?? Array.Empty<ContractRequestDef>();
    }

    /// <summary>The <c>PARAM</c> sub-nodes (a survey definition lists the experiments it asks for this way).</summary>
    public IReadOnlyList<ContractRequestDef> Children { get; }

    /// <summary>The node name: <c>PART_REQUEST</c>, <c>RESOURCE_REQUEST</c>, <c>CREW_REQUEST</c> or <c>SURVEY_DEFINITION</c>.</summary>
    public string Kind { get; }

    public IReadOnlyDictionary<string, IReadOnlyList<string>> Values { get; }

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> Tiers { get; }

    public string? First(string key) => Values.TryGetValue(key, out var list) && list.Count > 0 ? list[0] : null;

    /// <summary>The first value of <paramref name="key"/> as a number, or <paramref name="fallback"/>.</summary>
    public double Number(string key, double fallback = 0.0) => First(key) is { } text && ContractsCatalogue.TryNumber(text, out var v) ? v : fallback;

    public IReadOnlyList<string> All(string key) => Values.TryGetValue(key, out var list) ? list : Array.Empty<string>();

    /// <summary>A number of the given tier ("Trivial", "Significant" or "Exceptional"), or <paramref name="fallback"/>.</summary>
    public double TierNumber(string tier, string key, double fallback = 0.0) =>
        Tiers.TryGetValue(tier, out var t) && t.TryGetValue(key, out var v) ? v : fallback;
}

/// <summary>One contract type of the install (plan 421): a top-level node of <c>Contracts.cfg</c> with its scalar settings, its <c>Expiration</c>, <c>Funds</c>, <c>Science</c> and <c>Reputation</c> blocks and its request rows.</summary>
public sealed class ContractTypeDef
{
    public ContractTypeDef(
        string name,
        IReadOnlyDictionary<string, string> scalars,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> blocks,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> tiers,
        IReadOnlyList<ContractRequestDef> requests)
    {
        Name = name;
        Scalars = scalars;
        Blocks = blocks;
        Tiers = tiers;
        Requests = requests;
    }

    public string Name { get; }

    /// <summary>The <c>key = value</c> pairs directly under the type, as text (flags, chances, counts, ranges).</summary>
    public IReadOnlyDictionary<string, string> Scalars { get; }

    /// <summary>The numbers of the <c>Expiration</c>, <c>Funds</c>, <c>Science</c> and <c>Reputation</c> sub-nodes, by block name then key.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> Blocks { get; }

    /// <summary>Numbers of type-level <c>Trivial</c>, <c>Significant</c> and <c>Exceptional</c> sub-nodes (the sentinel and comet types).</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> Tiers { get; }

    public IReadOnlyList<ContractRequestDef> Requests { get; }

    public double Number(string key, double fallback = 0.0) =>
        Scalars.TryGetValue(key, out var text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    public bool Flag(string key, bool fallback = false) =>
        Scalars.TryGetValue(key, out var text) && bool.TryParse(text, out var v) ? v : fallback;

    public string? Text(string key) => Scalars.TryGetValue(key, out var text) ? text : null;

    /// <summary>A number of one block ("Funds", "BaseReward"), or <paramref name="fallback"/> when the type has none.</summary>
    public double Block(string block, string key, double fallback = 0.0) =>
        Blocks.TryGetValue(block, out var b) && b.TryGetValue(key, out var v) ? v : fallback;

    public bool HasBlock(string block, string key) => Blocks.TryGetValue(block, out var b) && b.ContainsKey(key);

    public IEnumerable<ContractRequestDef> RequestsOf(string kind) => Requests.Where(r => string.Equals(r.Kind, kind, StringComparison.Ordinal));
}

/// <summary>One agency of <c>GameData/Squad/Agencies/Agents.cfg</c> (plan 421): the issuer a contract names, with its mentalities (a name and an optional weight).</summary>
public sealed record ContractAgent(string Name, string TitleKey, string LogoUrl, IReadOnlyList<(string Mentality, double Weight)> Mentalities)
{
    public bool Has(string mentality) => Mentalities.Any(m => string.Equals(m.Mentality, mentality, StringComparison.Ordinal));

    public double WeightOf(string mentality) => Mentalities.FirstOrDefault(m => string.Equals(m.Mentality, mentality, StringComparison.Ordinal)).Weight;
}

/// <summary>
/// The contract definitions of the install (plan 421, career step 09), read from <c>Contracts.cfg</c> (<c>docs/34-contracts.md</c>): the global settings, one <see cref="ContractTypeDef"/> per
/// contract type with the base funds, science and reputation numbers, the deadlines and the request tables, plus the agencies (<c>Agents.cfg</c>) and the parts the construction contracts
/// ask for (<c>constructionContractParts.cfg</c>). Nothing is baked in: a value is read where it lives and the catalogue reports what it could not read in <see cref="Problems"/>.
/// </summary>
public sealed class ContractsCatalogue
{
    private static readonly string[] BlockNames = { "Expiration", "Funds", "Science", "Reputation" };

    private static readonly string[] TierNames = { "Trivial", "Significant", "Exceptional" };

    private static readonly string[] RequestNodeNames = { "PART_REQUEST", "RESOURCE_REQUEST", "CREW_REQUEST", "SURVEY_DEFINITION" };

    private readonly Dictionary<string, ContractTypeDef> _byName;

    private ContractsCatalogue(
        IReadOnlyDictionary<string, string> settings,
        List<ContractTypeDef> types,
        IReadOnlyList<ContractAgent> agents,
        IReadOnlyList<(string Part, string Contract)> constructionParts,
        IReadOnlyList<string> problems)
    {
        Settings = settings;
        Types = types;
        Agents = agents;
        ConstructionParts = constructionParts;
        Problems = problems;
        _byName = new Dictionary<string, ContractTypeDef>(StringComparer.Ordinal);
        foreach (var t in types)
            _byName[t.Name] = t;
    }

    /// <summary>The global <c>key = value</c> pairs (weights, the average number of offers, the facility progression factor, the orbit names).</summary>
    public IReadOnlyDictionary<string, string> Settings { get; }

    public IReadOnlyList<ContractTypeDef> Types { get; }

    public IReadOnlyList<ContractAgent> Agents { get; }

    /// <summary>The parts the construction contracts ask for, with the contract type each belongs to.</summary>
    public IReadOnlyList<(string Part, string Contract)> ConstructionParts { get; }

    public IReadOnlyList<string> Problems { get; }

    public ContractTypeDef? Find(string name) => name != null && _byName.TryGetValue(name, out var t) ? t : null;

    public double Setting(string key, double fallback = 0.0) =>
        Settings.TryGetValue(key, out var text) && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;

    public bool SettingFlag(string key, bool fallback = false) =>
        Settings.TryGetValue(key, out var text) && bool.TryParse(text, out var v) ? v : fallback;

    public ContractAgent? FindAgent(string name) => Agents.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.Ordinal));

    public static ContractsCatalogue FromInstall(string installRoot)
    {
        Guard.ThrowIfNull(installRoot);
        return FromDatabase(Periapsis.Data.Content.ConfigDatabase.ForInstall(installRoot));
    }

    /// <summary>Plan 625: the contracts (every top-level <c>Contracts</c> node), agencies (<c>AGENT</c>) and construction parts (<c>CONTRACT_CONSTRUCTION_PARTS</c>) of the database, a mod's too.</summary>
    public static ContractsCatalogue FromDatabase(Periapsis.Data.Content.ConfigDatabase database)
    {
        Guard.ThrowIfNull(database);
        return FromNodes(
            new List<string>(),
            database.TopLevel("Contracts").Select(e => e.Node).ToList(),
            database.TopLevel("AGENT").Select(e => e.Node).ToList(),
            database.TopLevel("CONTRACT_CONSTRUCTION_PARTS").Select(e => e.Node).ToList());
    }

    public static ContractsCatalogue FromText(string contractsText, string? agentsText = null, string? constructionPartsText = null)
    {
        var problems = new List<string>();
        var parsed = ConfigParser.Parse(contractsText);
        foreach (var d in parsed.Diagnostics.Where(d => d.Severity == ConfigDiagnosticSeverity.Error))
            problems.Add(d.ToString());
        var roots = parsed.File?.Nodes.Where(n => string.Equals(n.Name.Trim(), "Contracts", StringComparison.Ordinal)).Take(1).ToList() ?? new List<ConfigNode>();

        var agentNodes = new List<ConfigNode>();
        if (agentsText is not null)
        {
            var agentsParsed = ConfigParser.Parse(agentsText);
            foreach (var d in agentsParsed.Diagnostics.Where(d => d.Severity == ConfigDiagnosticSeverity.Error))
                problems.Add("agents: " + d);
            agentNodes.AddRange((agentsParsed.File?.Nodes ?? Enumerable.Empty<ConfigNode>()).Where(n => string.Equals(n.Name, "AGENT", StringComparison.Ordinal)));
        }

        var holders = new List<ConfigNode>();
        if (constructionPartsText is not null)
        {
            var partsParsed = ConfigParser.Parse(constructionPartsText);
            foreach (var d in partsParsed.Diagnostics.Where(d => d.Severity == ConfigDiagnosticSeverity.Error))
                problems.Add("construction parts: " + d);
            holders.AddRange((partsParsed.File?.Nodes ?? Enumerable.Empty<ConfigNode>()).Where(n => string.Equals(n.Name, "CONTRACT_CONSTRUCTION_PARTS", StringComparison.Ordinal)).Take(1));
        }
        return FromNodes(problems, roots, agentNodes, holders);
    }

    private static ContractsCatalogue FromNodes(List<string> problems, List<ConfigNode> roots, List<ConfigNode> agentNodes, List<ConfigNode> holders)
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        var types = new List<ContractTypeDef>();
        if (roots.Count == 0)
            problems.Add("no Contracts node");
        foreach (var root in roots)
        {
            foreach (var pair in root.Pairs)
                settings[pair.Key] = pair.Value.Trim();
            foreach (var node in root.Nodes)
                types.Add(ReadType(node, problems));
        }

        var agents = new List<ContractAgent>();
        {
            foreach (var node in agentNodes)
            {
                var name = node.GetValues("name").LastOrDefault()?.Trim();
                if (string.IsNullOrEmpty(name))
                {
                    problems.Add("agent without a name");
                    continue;
                }
                var mentalities = new List<(string, double)>();
                foreach (var text in node.GetValues("mentality"))
                {
                    var parts = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 0)
                        continue;
                    var weight = parts.Length > 1 && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var w) ? w : 1.0;
                    mentalities.Add((parts[0], weight));
                }
                agents.Add(new ContractAgent(name!, Last(node, "title") ?? name!, Last(node, "logoURL") ?? "", mentalities));
            }
        }

        var construction = new List<(string, string)>();
        {
            foreach (var node in holders.SelectMany(h => h.Nodes))
            {
                var part = Last(node, "name");
                var contract = Last(node, "contract");
                if (part is null || contract is null)
                    problems.Add("construction part without a name or contract");
                else
                    construction.Add((part, contract));
            }
        }

        return new ContractsCatalogue(settings, types, agents, construction, problems);
    }

    private static string? Last(ConfigNode node, string key) => node.GetValues(key) is { Count: > 0 } v ? v[v.Count - 1].Trim() : null;

    private static ContractTypeDef ReadType(ConfigNode node, List<string> problems)
    {
        var name = node.Name.Trim();
        var scalars = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in node.Pairs)
            scalars[pair.Key] = pair.Value.Trim();
        var blocks = new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal);
        var tiers = new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal);
        var requests = new List<ContractRequestDef>();
        foreach (var child in node.Nodes)
        {
            if (BlockNames.Contains(child.Name, StringComparer.Ordinal))
                blocks[child.Name] = Numbers(name, child, problems);
            else if (TierNames.Contains(child.Name, StringComparer.Ordinal))
                tiers[child.Name] = Numbers(name, child, problems);
            else if (RequestNodeNames.Contains(child.Name, StringComparer.Ordinal))
                requests.Add(ReadRequest(name, child, problems));
            else
                problems.Add(name + ": unexpected node " + child.Name);
        }
        return new ContractTypeDef(name, scalars, blocks, tiers, requests);
    }

    private static ContractRequestDef ReadRequest(string type, ConfigNode node, List<string> problems)
    {
        var values = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var pair in node.Pairs)
        {
            if (!values.TryGetValue(pair.Key, out var list))
                values[pair.Key] = list = new List<string>();
            list.Add(pair.Value.Trim());
        }
        var tiers = new Dictionary<string, IReadOnlyDictionary<string, double>>(StringComparer.Ordinal);
        var children = new List<ContractRequestDef>();
        foreach (var child in node.Nodes)
        {
            if (TierNames.Contains(child.Name, StringComparer.Ordinal))
                tiers[child.Name] = Numbers(type + "." + node.Name, child, problems);
            else if (string.Equals(child.Name, "PARAM", StringComparison.Ordinal))
                children.Add(ReadRequest(type + "." + node.Name, child, problems));
            else
                problems.Add(type + "." + node.Name + ": unexpected node " + child.Name);
        }
        return new ContractRequestDef(node.Name, values.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value, StringComparer.Ordinal), tiers, children);
    }

    /// <summary>A number as the file writes it; some values carry a trailing <c>f</c> ("2f", "1.5f"), which is read as the number.</summary>
    internal static bool TryNumber(string text, out double value)
    {
        var t = text.Trim();
        if (t.Length > 1 && (t[t.Length - 1] == 'f' || t[t.Length - 1] == 'F'))
            t = t.Substring(0, t.Length - 1);
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private static IReadOnlyDictionary<string, double> Numbers(string where, ConfigNode node, List<string> problems)
    {
        var map = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var pair in node.Pairs)
        {
            if (TryNumber(pair.Value, out var v))
                map[pair.Key] = v;
            else
                problems.Add($"{where}.{node.Name}: {pair.Key} = '{pair.Value.Trim()}' is not a number");
        }
        return map;
    }
}
