// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Content;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>Every contract type and group of an install (plan 1396), with what the reader found wrong while reading them.</summary>
public sealed class ConfigContractSet
{
    public ConfigContractSet(IReadOnlyList<ConfigContractType> types, IReadOnlyList<ConfigContractType> groups, IReadOnlyList<ConfigProblem> problems)
    {
        Types = types;
        Groups = groups.GroupBy(g => g.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        Problems = problems;
    }

    /// <summary>The <c>CONTRACT_TYPE</c>s in file order.</summary>
    public IReadOnlyList<ConfigContractType> Types { get; }

    /// <summary>The <c>CONTRACT_GROUP</c>s by name.</summary>
    public IReadOnlyDictionary<string, ConfigContractType> Groups { get; }

    /// <summary>Reader problems: a node without a name, a duplicate name, a group that is not defined, a group that contains itself.</summary>
    public IReadOnlyList<ConfigProblem> Problems { get; }

    public ConfigContractType? Find(string name) => Types.FirstOrDefault(t => t.Name == name);

    /// <summary>The groups a contract belongs to, nearest first (its own group, that group's group, ...). Stops at a missing group or a cycle.</summary>
    public IReadOnlyList<ConfigContractType> GroupChain(ConfigContractType type)
    {
        var chain = new List<ConfigContractType>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var name = type.Group;
        while (name is { Length: > 0 } && Groups.TryGetValue(name, out var g) && seen.Add(name))
        {
            chain.Add(g);
            name = g.Group;
        }
        return chain;
    }
}

/// <summary>
/// Plan 1396: reads the <c>CONTRACT_TYPE</c> and <c>CONTRACT_GROUP</c> nodes of an install (after patching) into the typed model. Nothing is guessed: a node without a <c>name</c>, a duplicate name or a group that
/// does not exist is a <see cref="ConfigProblem"/>, and the contract is still listed so a count of contracts stays a count of contracts.
/// </summary>
public static class ConfigContractLoader
{
    /// <summary>Reads every contract type and group of <paramref name="db"/>.</summary>
    public static ConfigContractSet Load(ConfigDatabase db) =>
        Load(db.TopLevel("CONTRACT_TYPE").Select(n => (n.Node, n.File.RelativePath, false)).Concat(db.TopLevel("CONTRACT_GROUP").Select(n => (n.Node, n.File.RelativePath, true))));

    /// <summary>Reads contract nodes given with the file each came from and whether it is a group.</summary>
    public static ConfigContractSet Load(IEnumerable<(ConfigNode Node, string File, bool IsGroup)> nodes)
    {
        var types = new List<ConfigContractType>();
        var groups = new List<ConfigContractType>();
        var problems = new List<ConfigProblem>();
        foreach (var (node, file, isGroup) in nodes)
        {
            var root = Read(node, ConfigNodeKind.Root, null);
            var name = root.Value("name");
            if (string.IsNullOrEmpty(name))
            {
                problems.Add(new ConfigProblem("(unnamed)", file, root.Line, ConfigProblemKind.NoName, $"{node.Name} has no name"));
                name = "(unnamed)";
            }
            var contract = new ConfigContractType(isGroup, name, root.Value("group"), file, PackOf(file), root);
            (isGroup ? groups : types).Add(contract);
        }
        foreach (var dup in types.GroupBy(t => t.Name, StringComparer.Ordinal).Where(g => g.Count() > 1 && g.Key != "(unnamed)"))
            foreach (var t in dup.Skip(1))
                problems.Add(new ConfigProblem(t.Name, t.File, t.Root.Line, ConfigProblemKind.DuplicateName, $"also defined in {dup.First().File}"));
        var set = new ConfigContractSet(types, groups, problems);
        foreach (var t in types.Concat(groups))
        {
            if (t.Group is not { Length: > 0 } g)
                continue;
            if (!set.Groups.ContainsKey(g))
                problems.Add(new ConfigProblem(t.Name, t.File, t.Root.Line, ConfigProblemKind.GroupMissing, $"group '{g}' is not defined"));
            else if (set.GroupChain(t).Any(x => x.Name == t.Name))
                problems.Add(new ConfigProblem(t.Name, t.File, t.Root.Line, ConfigProblemKind.GroupCycle, $"group '{g}' leads back to {t.Name}"));
        }
        return set;
    }

    /// <summary>The pack a file belongs to: <c>ContractPacks/X/...</c> is X (<c>Spacetux/Y</c> for the Spacetux sub-packs), a loose file in <c>ContractPacks/</c> its own name, anything else its first folder.</summary>
    public static string PackOf(string relativePath)
    {
        var s = relativePath.Split('/');
        if (s.Length > 2 && s[0] == "ContractPacks")
            return s[1] == "Spacetux" && s.Length > 3 ? s[1] + "/" + s[2] : s[1];
        if (s.Length == 2 && s[0] == "ContractPacks")
            return System.IO.Path.GetFileNameWithoutExtension(s[1]);
        return s[0];
    }

    private static ConfigContractNode Read(ConfigNode node, ConfigNodeKind kind, ConfigContractNode? parent)
    {
        var entries = node.Pairs.Select(p => new ConfigEntry(p.Key.Trim(), p.Value, p.Line)).ToList();
        var children = new List<ConfigContractNode>();
        var result = new ConfigContractNode(kind, node.Name.Trim(), node.Line, entries, children, parent);
        foreach (var child in node.Nodes)
        {
            var childKind = child.Name.Trim() switch
            {
                "PARAMETER" => ConfigNodeKind.Parameter,
                "REQUIREMENT" => ConfigNodeKind.Requirement,
                "BEHAVIOUR" => ConfigNodeKind.Behaviour,
                "DATA" => ConfigNodeKind.Data,
                "DATA_EXPAND" => ConfigNodeKind.DataExpand,
                "ITERATOR" => ConfigNodeKind.Iterator,
                _ => ConfigNodeKind.Other,
            };
            children.Add(Read(child, childKind, result));
        }
        return result;
    }
}
