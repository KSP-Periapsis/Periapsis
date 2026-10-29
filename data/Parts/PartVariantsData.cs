// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;

namespace Periapsis.Data.Parts;

/// <summary>One <c>TEXTURE</c> node of a variant: the texture a variant draws its model with (plan 380).</summary>
/// <param name="MaterialName">The node's <c>materialName</c>, or null (the part's main texture is swapped).</param>
/// <param name="MainTextureUrl">The <c>mainTextureURL</c>, a GameData-rooted path without extension, or null.</param>
/// <param name="BumpMapUrl">The <c>_BumpMap</c> path, or null.</param>
/// <param name="ShaderName">The <c>shader</c> value, or null.</param>
public sealed record PartVariantTexture(string? MaterialName, string? MainTextureUrl, string? BumpMapUrl, string? ShaderName);

/// <summary>One <c>VARIANT</c> of a <c>ModulePartVariants</c> module (plan 209, docs/26), or the part's implicit base (<see cref="IsBase"/>, plan 380).</summary>
/// <param name="Name">The variant's <c>name</c>, the value a craft saves as <c>selectedVariant</c>.</param>
/// <param name="MassDeltaTonnes">The variant's <c>mass</c>: a delta added to the part's own mass, tonnes (0 when absent) [P].</param>
/// <param name="CostDelta">The variant's <c>cost</c>, a delta added to the part's cost (0 when absent) [P].</param>
/// <param name="GameObjects">The <c>GAMEOBJECTS</c> node: child object name to shown (<c>true</c>) or hidden, in config order. Empty when the variant has none.</param>
/// <param name="DisplayName">The variant's <c>displayName</c> as written (often <c>#autoLOC_...</c>); empty when absent.</param>
/// <param name="Textures">The <c>TEXTURE</c> nodes in config order (plan 380). Empty for the base and for a variant that only switches objects.</param>
/// <param name="Nodes">The <c>NODES</c> pairs: attach node key to the raw value, positions in config units (plan 380). Empty when the variant moves no node.</param>
/// <param name="ExtraInfo">The <c>EXTRA_INFO</c> pairs (the fairing skin textures), in config order. Parsed, not drawn.</param>
/// <param name="IsBase">True for the implicit base entry: the part as authored (no object, texture or node change).</param>
public sealed record PartVariant(
    string Name,
    double MassDeltaTonnes,
    double CostDelta,
    IReadOnlyList<KeyValuePair<string, bool>> GameObjects,
    string DisplayName = "",
    IReadOnlyList<PartVariantTexture>? Textures = null,
    IReadOnlyList<KeyValuePair<string, string>>? Nodes = null,
    IReadOnlyList<KeyValuePair<string, string>>? ExtraInfo = null,
    bool IsBase = false)
{
    /// <summary>The <c>TEXTURE</c> nodes (never null).</summary>
    public IReadOnlyList<PartVariantTexture> TextureNodes => Textures ?? Array.Empty<PartVariantTexture>();

    /// <summary>The <c>NODES</c> pairs (never null).</summary>
    public IReadOnlyList<KeyValuePair<string, string>> NodePairs => Nodes ?? Array.Empty<KeyValuePair<string, string>>();

    /// <summary>The name to show before localisation: <see cref="DisplayName"/>, else <see cref="Name"/>.</summary>
    public string Label => string.IsNullOrWhiteSpace(DisplayName) ? Name : DisplayName;
}

/// <summary>
/// The variants of one part and its declared default (<c>baseVariant</c>). A part that states a <c>baseDisplayName</c> and whose
/// <c>baseVariant</c> names no <c>VARIANT</c> also has an <b>implicit base</b> (plan 380): the model as authored, selectable beside the
/// <c>VARIANT</c> nodes and the default (the stock fuel tanks' dark tank, the decouplers' white one).
/// </summary>
public sealed record PartVariantsEntry(IReadOnlyList<PartVariant> Variants, string? BaseVariant, PartVariant? Base = null)
{
    /// <summary>Name the implicit base is listed under (the value a head passes back to select it). A craft never saves it: the base is the default.</summary>
    public const string BaseName = "Base";

    /// <summary>True when the part has an implicit base entry.</summary>
    public bool HasBase => Base is not null;

    /// <summary>
    /// Index of the default variant: <c>baseVariant</c> when it names a <c>VARIANT</c>, else -1 for the implicit base when the part has one, else the first
    /// (2 of 78 stock parts name a missing <c>baseVariant</c>, docs/26 section 2.1).
    /// </summary>
    public int DefaultIndex
    {
        get
        {
            var i = BaseVariant is null ? -1 : IndexOf(BaseVariant);
            if (i >= 0)
                return i;
            return HasBase ? -1 : 0;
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

    /// <summary>
    /// Index of the selected variant: the saved name when it names a variant, else <see cref="DefaultIndex"/>. -1 is the implicit base
    /// (<see cref="Active"/> returns it as a variant of its own).
    /// </summary>
    public int Resolve(string? savedName)
    {
        if (!string.IsNullOrWhiteSpace(savedName))
        {
            var i = IndexOf(savedName.Trim());
            if (i >= 0)
                return i;
            if (HasBase && string.Equals(savedName.Trim(), BaseName, StringComparison.Ordinal))
                return -1;
        }
        return DefaultIndex;
    }

    /// <summary>
    /// The one rule every consumer of a part's variant uses (plan 380: drawing, plumes, nodes, mass): the selected variant of a saved name, else the default.
    /// For the implicit base this is <see cref="Base"/>.
    /// </summary>
    public PartVariant Active(string? savedName)
    {
        var i = Resolve(savedName);
        return i >= 0 ? Variants[i] : Base ?? Variants[0];
    }

    /// <summary>The name a selection is saved under: null for the default (a craft saves no <c>selectedVariant</c> for it) and for the implicit base, else the variant's name.</summary>
    public string? SavedNameFor(string? name)
    {
        var i = Resolve(name);
        return i == DefaultIndex || i < 0 ? null : Variants[i].Name;
    }

    /// <summary>Every selectable entry in the order a part window lists them: the implicit base (when there is one), then the <c>VARIANT</c> nodes.</summary>
    public IReadOnlyList<PartVariant> Options
    {
        get
        {
            var list = new List<PartVariant>(Variants.Count + 1);
            if (Base is not null)
                list.Add(Base);
            list.AddRange(Variants);
            return list;
        }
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

/// <summary>Reads <c>ModulePartVariants</c> from part configs and the selection a craft saves (plan 209, docs/26; plan 380: textures, nodes, base, cost).</summary>
public static class PartVariantsData
{
    public const string ModuleName = "ModulePartVariants";
    public const string SelectedVariantKey = "selectedVariant";
    public const string UseVariantMassKey = "useVariantMass";

    /// <summary>The part's variants, or null when it has no <c>ModulePartVariants</c> or no <c>VARIANT</c>. Cached on the definition.</summary>
    public static PartVariantsEntry? ReadPart(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        return part.Variants;
    }

    /// <summary>Parses a part's variants from its node (uncached: <see cref="PartDefinition.Variants"/> is the cached read).</summary>
    internal static PartVariantsEntry? Parse(ConfigNode partNode)
    {
        foreach (var module in partNode.Nodes)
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
                var display = node.GetValues("displayName");
                variants.Add(new PartVariant(
                    names[0].Trim(), Number(node, "mass"), Number(node, "cost"), objects,
                    display.Count > 0 ? display[0].Trim() : string.Empty,
                    ReadTextures(node), ReadPairs(node, "NODES"), ReadPairs(node, "EXTRA_INFO")));
            }
            if (variants.Count == 0)
                return null;
            var bases = module.GetValues("baseVariant");
            var baseName = bases.Count > 0 && !string.IsNullOrWhiteSpace(bases[0]) ? bases[0].Trim() : null;
            var baseDisplay = module.GetValues("baseDisplayName");
            PartVariant? implicitBase = null;
            if (baseDisplay.Count > 0 && !string.IsNullOrWhiteSpace(baseDisplay[0])
                && (baseName is null || !variants.Exists(v => string.Equals(v.Name, baseName, StringComparison.Ordinal))))
                implicitBase = new PartVariant(PartVariantsEntry.BaseName, 0.0, 0.0, Array.Empty<KeyValuePair<string, bool>>(), baseDisplay[0].Trim(), IsBase: true);
            return new PartVariantsEntry(variants, baseName, implicitBase);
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
        foreach (var pair in entry.Active(variantName).GameObjects)
        {
            if (pair.Value && shroudNames is not null && shroudNames.Contains(pair.Key))
                continue;
            result.Add(pair);
        }
        return result;
    }

    /// <summary>
    /// Plan 380, the shared "is this child object part of the active variant" query (drawing, plumes, colliders): false only when the selected variant
    /// (the saved name, else the default) lists <paramref name="objectName"/> as <c>false</c>. An object a variant does not list, and every object of a part with no
    /// variants, is part of the part.
    /// </summary>
    public static bool IsObjectActive(PartDefinition part, string? variantName, string objectName)
    {
        Guard.ThrowIfNull(part);
        // Plan 673: an object a B9 switcher of the part hides in its bound subtype is not part of the part.
        if (part.B9HiddenTransforms.Contains(objectName))
            return false;
        // Plan 753: the mount meshes of the node sets the part is not set to are not part of it.
        if (DynamicNodesData.HiddenObjects(part).Contains(objectName))
            return false;
        if (ReadPart(part) is not { } entry)
            return true;
        foreach (var pair in entry.Active(variantName).GameObjects)
        {
            if (string.Equals(pair.Key, objectName, StringComparison.Ordinal))
                return pair.Value;
        }
        return true;
    }

    /// <summary>
    /// Plan 380: the attach nodes of a part once its active variant's <c>NODES</c> are applied. A <c>NODES</c> key replaces the part's own node of that key (or adds
    /// it); the rest stay. Positions are raw config units, like <paramref name="raw"/>.
    /// </summary>
    public static IReadOnlyList<AttachmentNode> ApplyNodes(IReadOnlyList<AttachmentNode> raw, PartVariant variant)
    {
        Guard.ThrowIfNull(raw);
        Guard.ThrowIfNull(variant);
        if (variant.NodePairs.Count == 0)
            return raw;
        var list = new List<AttachmentNode>(raw);
        foreach (var pair in variant.NodePairs)
        {
            if (!AttachmentNode.TryParse(pair.Key.Trim(), pair.Value, out var node))
                continue;
            var at = list.FindIndex(n => string.Equals(n.Key, node.Key, StringComparison.Ordinal));
            if (at >= 0)
                list[at] = node;
            else
                list.Add(node);
        }
        return list;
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
        return entry.Active(SavedSelection(craftPart)).MassDeltaTonnes;
    }

    /// <summary>The mass delta of a selection, tonnes (plan 380: the editor's own sum, which has no craft part): the selected variant's <c>mass</c>, the default's for a null name.</summary>
    public static double MassDeltaTonnes(PartVariantsEntry entry, string? variantName)
    {
        Guard.ThrowIfNull(entry);
        return entry.Active(variantName).MassDeltaTonnes;
    }

    /// <summary>The cost delta of a selection (plan 380): the selected variant's <c>cost</c>, the default's for a null name.</summary>
    public static double CostDelta(PartVariantsEntry entry, string? variantName)
    {
        Guard.ThrowIfNull(entry);
        return entry.Active(variantName).CostDelta;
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

    private static IReadOnlyList<PartVariantTexture> ReadTextures(ConfigNode variant)
    {
        var list = new List<PartVariantTexture>();
        foreach (var node in variant.Nodes)
        {
            if (!string.Equals(node.Name, "TEXTURE", StringComparison.Ordinal))
                continue;
            list.Add(new PartVariantTexture(First(node, "materialName"), First(node, "mainTextureURL"), First(node, "_BumpMap"), First(node, "shader")));
        }
        return list;
    }

    private static IReadOnlyList<KeyValuePair<string, string>> ReadPairs(ConfigNode variant, string nodeName)
    {
        var list = new List<KeyValuePair<string, string>>();
        foreach (var node in variant.Nodes)
        {
            if (!string.Equals(node.Name, nodeName, StringComparison.Ordinal))
                continue;
            foreach (var pair in node.Pairs)
                list.Add(new KeyValuePair<string, string>(pair.Key.Trim(), pair.Value.Trim()));
        }
        return list;
    }

    private static string? First(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        return v.Count > 0 && !string.IsNullOrWhiteSpace(v[0]) ? v[0].Trim() : null;
    }

    private static double Number(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        return v.Count > 0 && double.TryParse(v[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0.0;
    }
}
