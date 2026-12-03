// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Content;

/// <summary>One default placement rule (plan 2008): a mod that has never been placed by the player goes first or last.</summary>
/// <param name="Last">True for <c>last</c>, false for <c>first</c>.</param>
/// <param name="Name">The folder name or the assembly name the rule names (compared ignoring case).</param>
public sealed record ModLoadOrderRule(bool Last, string Name);

/// <summary>
/// Plan 2008: the default placement rules of the load order. The rule text is one rule per line (<c>first &lt;name&gt;</c> or <c>last &lt;name&gt;</c>);
/// blank lines and lines starting with <c>#</c> are ignored, and so is any line that is not a rule. <see cref="Default"/> is the embedded file
/// <c>data/Mods/mod-load-order-defaults.txt</c>; no mod's name is written in code.
/// </summary>
public sealed class ModLoadOrderDefaults
{
    /// <summary>The embedded resource name of the default rule text.</summary>
    public const string ResourceName = "mod-load-order-defaults.txt";

    private static readonly Lazy<ModLoadOrderDefaults> DefaultRules = new(LoadEmbedded);

    /// <summary>No rules: every mod keeps its name order.</summary>
    public static ModLoadOrderDefaults None { get; } = new(Array.Empty<ModLoadOrderRule>());

    /// <summary>The rules of the embedded <c>mod-load-order-defaults.txt</c>.</summary>
    public static ModLoadOrderDefaults Default => DefaultRules.Value;

    /// <summary>A set of rules, in the order given.</summary>
    public ModLoadOrderDefaults(IEnumerable<ModLoadOrderRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        Rules = rules.ToList();
    }

    /// <summary>The rules, in file order.</summary>
    public IReadOnlyList<ModLoadOrderRule> Rules { get; }

    /// <summary>Parses the rule text (see the type's remarks).</summary>
    public static ModLoadOrderDefaults Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var rules = new List<ModLoadOrderRule>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#')
                continue;
            var parts = line.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length != 2)
                continue;
            if (string.Equals(parts[0], "last", StringComparison.OrdinalIgnoreCase))
                rules.Add(new ModLoadOrderRule(true, parts[1]));
            else if (string.Equals(parts[0], "first", StringComparison.OrdinalIgnoreCase))
                rules.Add(new ModLoadOrderRule(false, parts[1]));
        }
        return new ModLoadOrderDefaults(rules);
    }

    private static ModLoadOrderDefaults LoadEmbedded()
    {
        using var stream = typeof(ModLoadOrderDefaults).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The embedded mod load order defaults (" + ResourceName + ") are missing from Periapsis.Data.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }
}
