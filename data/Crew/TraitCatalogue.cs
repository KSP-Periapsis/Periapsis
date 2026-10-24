// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Localization;
using Periapsis.Data.Science;

namespace Periapsis.Data.Crew;

/// <summary>One <c>EFFECT</c> of a trait (plan 408): its name, the level it needs when the file says one (<c>level</c>), and its per-level modifiers when it has any (<c>modifiers</c>).</summary>
/// <param name="Name">The effect's name (<c>RepairSkill</c>, <c>GeeForceTolerance</c>, ...).</param>
/// <param name="Level">The file's <c>level</c> key, or null when it has none.</param>
/// <param name="Modifiers">The file's <c>modifiers</c> list (empty when none).</param>
public sealed record TraitEffect(string Name, int? Level, IReadOnlyList<double> Modifiers);

/// <summary>One <c>EXPERIENCE_TRAIT</c> (plan 408): its name, its title as the install's dictionary words it, and its effects.</summary>
public sealed record TraitDefinition(string Name, string TitleKey, string Title, IReadOnlyList<TraitEffect> Effects)
{
    /// <summary>The effect called <paramref name="name"/>, or null.</summary>
    public TraitEffect? Find(string name) => Effects.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.Ordinal));
}

/// <summary>
/// The crew traits of <c>GameData/Squad/Experience/Traits.cfg</c> (plan 408, career step 11): Pilot, Engineer, Scientist and Tourist with their effect lists. The file names effects and, for
/// some, a <c>level</c> or a <c>modifiers</c> array; it does not say at which level the unlabelled effects start (the owner's observations fill those in, <c>docs/35</c>).
/// </summary>
public sealed class TraitCatalogue
{
    private readonly List<TraitDefinition> _all;

    private TraitCatalogue(List<TraitDefinition> all, List<string> problems)
    {
        _all = all;
        Problems = problems;
    }

    /// <summary>Every trait in file order.</summary>
    public IReadOnlyList<TraitDefinition> All => _all;

    /// <summary>Anything in the file this reader could not read.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>The trait called <paramref name="name"/>, or null.</summary>
    public TraitDefinition? Find(string? name) => _all.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.Ordinal));

    /// <summary>Reads the install's file.</summary>
    public static TraitCatalogue FromInstall(string installRoot, LocalizationDictionary? localization = null)
    {
        Guard.ThrowIfNull(installRoot);
        return FromDatabase(Periapsis.Data.Content.ConfigDatabase.ForInstall(installRoot), localization);
    }

    /// <summary>Plan 625: every top-level <c>EXPERIENCE_TRAIT</c> of the database (a mod's too), in file then document order.</summary>
    public static TraitCatalogue FromDatabase(Periapsis.Data.Content.ConfigDatabase database, LocalizationDictionary? localization = null)
    {
        Guard.ThrowIfNull(database);
        return FromNodes(database.TopLevel("EXPERIENCE_TRAIT").Select(e => e.Node), localization);
    }

    /// <summary>Reads config text.</summary>
    public static TraitCatalogue FromText(string text, LocalizationDictionary? localization = null) => FromFile(ConfigParser.Parse(text), localization);

    private static TraitCatalogue FromFile(ConfigParseResult parsed, LocalizationDictionary? localization)
    {
        if (parsed.File is null)
            return new TraitCatalogue(new List<TraitDefinition>(), new List<string> { "config did not parse" });
        return FromNodes(parsed.File.Nodes.Where(n => string.Equals(n.Name, "EXPERIENCE_TRAIT", StringComparison.Ordinal)), localization);
    }

    private static TraitCatalogue FromNodes(IEnumerable<ConfigNode> nodes, LocalizationDictionary? localization)
    {
        var problems = new List<string>();
        var all = new List<TraitDefinition>();
        foreach (var node in nodes)
        {
            string? Str(ConfigNode n, string key) => n.GetValues(key) is { Count: > 0 } v ? v[v.Count - 1].Trim() : null;
            var name = Str(node, "name");
            if (string.IsNullOrEmpty(name))
            {
                problems.Add("EXPERIENCE_TRAIT without a name");
                continue;
            }
            var titleKey = Str(node, "title") ?? name!;
            // The file's trailing "//" comment after the key is part of the value; the key is the first token.
            var firstSpace = titleKey.IndexOf(' ');
            if (titleKey.StartsWith("#", StringComparison.Ordinal) && firstSpace > 0)
                titleKey = titleKey.Substring(0, firstSpace);
            var title = localization is null ? titleKey : localization.Resolve(ExperimentCatalogue.DefaultLanguage, titleKey);
            var effects = new List<TraitEffect>();
            foreach (var effect in node.Nodes.Where(n => string.Equals(n.Name, "EFFECT", StringComparison.Ordinal)))
            {
                var effectName = Str(effect, "name");
                if (string.IsNullOrEmpty(effectName))
                {
                    problems.Add(name + ": EFFECT without a name");
                    continue;
                }
                int? level = Str(effect, "level") is { } l && int.TryParse(l, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lv) ? lv : null;
                var modifiers = new List<double>();
                if (Str(effect, "modifiers") is { } list)
                {
                    foreach (var part in list.Split(','))
                    {
                        if (double.TryParse(part.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var m))
                            modifiers.Add(m);
                        else
                            problems.Add($"{name}.{effectName}: modifier '{part.Trim()}' is not a number");
                    }
                }
                effects.Add(new TraitEffect(effectName!, level, modifiers));
            }
            // Plan 629: the expansion's file names Engineer and Scientist again with effects of its own. A second definition of a name adds its
            // effects to the first (an effect nobody reads stays inert), so a trait is one entry and the base definition keeps its place.
            var existing = all.FindIndex(t => string.Equals(t.Name, name, StringComparison.Ordinal));
            if (existing >= 0)
                all[existing] = all[existing] with { Effects = all[existing].Effects.Concat(effects).ToList() };
            else
                all.Add(new TraitDefinition(name!, titleKey, title, effects));
        }
        return new TraitCatalogue(all, problems);
    }
}
