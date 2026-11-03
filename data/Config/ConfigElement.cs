// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Config;

/// <summary>
/// Ordered tree element: a key/value pair or a named node (docs/01 §3, §12.1).
/// </summary>
public abstract class ConfigElement
{
    /// <summary>Plan 659: the 1-based line of the element's first character in the text it was parsed from; 0 for an element built in code.</summary>
    public int Line { get; internal set; }
}

/// <summary>
/// A key/value pair. Duplicate keys are represented as multiple pairs in document order.
/// Empty values are present empty strings, not absence.
/// </summary>
public sealed class ConfigPair : ConfigElement
{
    public ConfigPair(string key, string value)
    {
        Key = key ?? throw new ArgumentNullException(nameof(key));
        Value = value ?? throw new ArgumentNullException(nameof(value));
    }

    public string Key { get; }
    public string Value { get; }

    public override string ToString() => $"{Key} = {Value}";
}

/// <summary>
/// A named brace-delimited group of ordered elements.
/// </summary>
public sealed class ConfigNode : ConfigElement
{
    public ConfigNode(string name, IEnumerable<ConfigElement>? children = null)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Children = children is null ? new List<ConfigElement>() : new List<ConfigElement>(children);
    }

    /// <summary>The node's name. Settable for the patch applier's rename (<c>|_ = New</c>, plan 1442); nothing else changes it.</summary>
    public string Name { get; set; }
    public List<ConfigElement> Children { get; }

    /// <summary>
    /// Plan 625: the file this node was read from, as a <c>GameData</c>-relative path with '/' separators (<c>Squad/Resources/TechTree.cfg</c>), set by
    /// <see cref="Periapsis.Data.Content.ConfigDatabase"/> on every node of every file it reads. Null for a node built or parsed outside the database.
    /// </summary>
    public string? SourceFile { get; set; }

    public IEnumerable<ConfigPair> Pairs => Children.OfType<ConfigPair>();
    public IEnumerable<ConfigNode> Nodes => Children.OfType<ConfigNode>();

    /// <summary>All values for a key in document order (duplicate keys are normal).</summary>
    public IReadOnlyList<string> GetValues(string key)
    {
        var list = new List<string>();
        foreach (var pair in Pairs)
        {
            if (pair.Key == key)
                list.Add(pair.Value);
        }
        return list;
    }

    public void Add(ConfigElement element) => Children.Add(element);

    public override string ToString() => $"{Name} {{ {Children.Count} }}";
}

/// <summary>
/// File-scope container: ordered list of elements (pairs and/or nodes).
/// Models the file as a node-like root so file-scope pairs are first-class (docs/01 §3.3).
/// </summary>
public sealed class ConfigFile
{
    public ConfigFile(IEnumerable<ConfigElement>? elements = null)
    {
        Elements = elements is null ? new List<ConfigElement>() : new List<ConfigElement>(elements);
    }

    public List<ConfigElement> Elements { get; }

    public IEnumerable<ConfigPair> Pairs => Elements.OfType<ConfigPair>();
    public IEnumerable<ConfigNode> Nodes => Elements.OfType<ConfigNode>();

    public void Add(ConfigElement element) => Elements.Add(element);
}
