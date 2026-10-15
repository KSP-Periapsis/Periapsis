// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;

namespace Periapsis.Data.Parts;

/// <summary>One <c>VARIANT</c> of a <c>ModulePartVariants</c> module (plan 209, docs/26).</summary>
/// <param name="Name">The variant's <c>name</c>, the value a craft saves as <c>selectedVariant</c>.</param>
/// <param name="MassDeltaTonnes">The variant's <c>mass</c>: a delta added to the part's own mass, tonnes (0 when absent) [P].</param>
/// <param name="CostDelta">The variant's <c>cost</c>, a delta added to the part's cost (0 when absent) [P].</param>
/// <param name="GameObjects">The <c>GAMEOBJECTS</c> node: child object name to shown (<c>true</c>) or hidden, in config order. Empty when the variant has none.</param>
public sealed record PartVariant(
    string Name,
    double MassDeltaTonnes,
    double CostDelta,
    IReadOnlyList<KeyValuePair<string, bool>> GameObjects);

/// <summary>The variants of one part and its declared default (<c>baseVariant</c>).</summary>
public sealed record PartVariantsEntry(IReadOnlyList<PartVariant> Variants, string? BaseVariant)
{
    /// <summary>
    /// Index of the default variant: <c>baseVariant</c> when it names a <c>VARIANT</c>, else the first (2 of 78 stock
    /// parts name a missing <c>baseVariant</c>, docs/26 section 2.1).
    /// </summary>
    public int DefaultIndex
    {
        get
        {
            var i = BaseVariant is null ? -1 : IndexOf(BaseVariant);
            return i >= 0 ? i : 0;
        }
    }

    /// <summary>Index of the variant called <paramref name="name"/> (ordinal), or -1.</summary>
    public int IndexOf(string name)
    {
        for (var i = 0; i < Variants.Count; i++)
            if (string.Equals(Variants[i].Name, name, StringComparison.Ordinal))
                return i;
        return -1;
    }

    /// <summary>Index of the selected variant: the saved name when it names a variant, else <see cref="DefaultIndex"/>.</summary>
    public int Resolve(string? savedName)
    {
        if (!string.IsNullOrWhiteSpace(savedName))
        {
            var i = IndexOf(savedName.Trim());
            if (i >= 0)
                return i;
        }
        return DefaultIndex;
    }

    /// <summary>
    /// The drag-cube label a selected variant flies: its index in <c>VARIANT</c> order as text, when the part's cubes
    /// carry every label <c>0..n-1</c> for its n variants (14 of 78 stock parts) [P]; else null.
    /// </summary>
    public string? DragLabel(int index, IReadOnlyDictionary<string, DragCube> cubesByLabel)
    {
        if (index < 0 || index >= Variants.Count)
            return null;
        for (var i = 0; i < Variants.Count; i++)
            if (!cubesByLabel.ContainsKey(i.ToString(CultureInfo.InvariantCulture)))
                return null;
        return index.ToString(CultureInfo.InvariantCulture);
    }
}

/// <summary>Reads <c>ModulePartVariants</c> from part configs and the selection a craft saves (plan 209, docs/26).</summary>
public static class PartVariantsData
{
    public const string ModuleName = "ModulePartVariants";
    public const string SelectedVariantKey = "selectedVariant";
    public const string UseVariantMassKey = "useVariantMass";

    /// <summary>The part's variants, or null when it has no <c>ModulePartVariants</c> or no <c>VARIANT</c>.</summary>
    public static PartVariantsEntry? ReadPart(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        foreach (var module in part.SourceNode.Nodes)
        {
            if (!IsModule(module))
                continue;
            var variants = new List<PartVariant>();
            foreach (var node in module.Nodes)
            {
                if (!string.Equals(node.Name, "VARIANT", StringComparison.Ordinal))
                    continue;
                var names = node.GetValues("name");
                if (names.Count == 0 || string.IsNullOrWhiteSpace(names[0]))
                    continue;
                var objects = new List<KeyValuePair<string, bool>>();
                foreach (var go in node.Nodes)
                {
                    if (!string.Equals(go.Name, "GAMEOBJECTS", StringComparison.Ordinal))
                        continue;
                    foreach (var pair in go.Pairs)
                        objects.Add(new KeyValuePair<string, bool>(
                            pair.Key.Trim(), string.Equals(pair.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase)));
                }
                variants.Add(new PartVariant(names[0].Trim(), Number(node, "mass"), Number(node, "cost"), objects));
            }
            if (variants.Count == 0)
                return null;
            var bases = module.GetValues("baseVariant");
            return new PartVariantsEntry(variants, bases.Count > 0 && !string.IsNullOrWhiteSpace(bases[0]) ? bases[0].Trim() : null);
        }
        return null;
    }

    /// <summary>Part join key to its variants, for every part that has some.</summary>
    public static IReadOnlyDictionary<string, PartVariantsEntry> BuildByPartName(IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);
        var dict = new Dictionary<string, PartVariantsEntry>(StringComparer.Ordinal);
        foreach (var part in parts)
            if (ReadPart(part) is { } entry)
                dict[part.JoinKey] = entry;
        return dict;
    }

    /// <summary>
    /// Plan 265 (moved out of the Unity renderer, plan 209): the child objects a part shows or hides for a variant. Each
    /// <c>GAMEOBJECTS</c> entry of the selected variant (the saved name, else the default) is <c>child = true|false</c>. An entry that shows
    /// an object in <paramref name="shroudNames"/> is dropped: the shroud rule has already decided that object (it still needs
    /// something underneath), while a variant that hides it always wins. Names the model does not contain are the head's to skip.
    /// </summary>
    /// <param name="entry">The part's variants.</param>
    /// <param name="variantName">The selected variant's name, or null for the default.</param>
    /// <param name="shroudNames">Names of the engine shroud objects (jettison transforms); null or empty for none.</param>
    public static IReadOnlyList<KeyValuePair<string, bool>> VisibleObjects(
        PartVariantsEntry entry, string? variantName, ICollection<string>? shroudNames)
    {
        Guard.ThrowIfNull(entry);
        var result = new List<KeyValuePair<string, bool>>();
        foreach (var pair in entry.Variants[entry.Resolve(variantName)].GameObjects)
        {
            if (pair.Value && shroudNames is not null && shroudNames.Contains(pair.Key))
                continue;
            result.Add(pair);
        }
        return result;
    }

    /// <summary>The <c>selectedVariant</c> a craft part saved in its <c>ModulePartVariants</c> block, or null (block or key absent).</summary>
    public static string? SavedSelection(CraftPart craftPart)
    {
        Guard.ThrowIfNull(craftPart);
        var module = SavedModule(craftPart);
        if (module is null)
            return null;
        var v = module.GetValues(SelectedVariantKey);
        return v.Count > 0 && !string.IsNullOrWhiteSpace(v[0]) ? v[0].Trim() : null;
    }

    /// <summary>
    /// The mass delta a craft part adds, tonnes: the selected variant's <c>mass</c> (the saved selection, else the
    /// default), or 0 when the craft saved <c>useVariantMass = False</c> [P].
    /// </summary>
    public static double MassDeltaTonnes(PartVariantsEntry entry, CraftPart craftPart)
    {
        Guard.ThrowIfNull(entry);
        Guard.ThrowIfNull(craftPart);
        var module = SavedModule(craftPart);
        if (module is not null)
        {
            var use = module.GetValues(UseVariantMassKey);
            if (use.Count > 0 && string.Equals(use[0].Trim(), "false", StringComparison.OrdinalIgnoreCase))
                return 0.0;
        }
        return entry.Variants[entry.Resolve(SavedSelection(craftPart))].MassDeltaTonnes;
    }

    private static ConfigNode? SavedModule(CraftPart craftPart)
    {
        foreach (var node in craftPart.ChildNodes)
        {
            if (IsModule(node))
                return node;
        }
        return null;
    }

    private static bool IsModule(ConfigNode node)
    {
        if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
            return false;
        var names = node.GetValues("name");
        return names.Count > 0 && string.Equals(names[0].Trim(), ModuleName, StringComparison.Ordinal);
    }

    private static double Number(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        return v.Count > 0 && double.TryParse(v[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0.0;
    }
}
