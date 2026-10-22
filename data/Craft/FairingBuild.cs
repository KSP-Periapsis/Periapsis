// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Craft;

/// <summary>
/// What a fairing base's part config says about shaping its shell (plan 485): the module's own limits, read from the install at run time. Every fairing base
/// of the install carries the same keys (<c>baseRadius</c>, <c>maxRadius</c>, <c>capRadius</c>, the snap thresholds and the section height range); a key a config leaves
/// out takes the stock value of the 2.5 m base.
/// </summary>
/// <param name="BaseRadius">Radius of the first section, at the base (<c>baseRadius</c>), metres.</param>
/// <param name="MaxRadius">The widest a section may be (<c>maxRadius</c>).</param>
/// <param name="CapRadius">The narrowest a section may be: the radius the shell ends on when it is closed (<c>capRadius</c>).</param>
/// <param name="SnapThreshold">A radius this close to the previous section's, or to the cap's, snaps to it (<c>snapThreshold</c>).</param>
/// <param name="SnapThresholdFine">The same while the fine adjustment is held (<c>snapThresholdFineAdjust</c>).</param>
/// <param name="HeightMin">The least height a new section may sit above the one before it (<c>xSectionHeightMin</c>).</param>
/// <param name="HeightMax">The most (<c>xSectionHeightMax</c>).</param>
/// <param name="HeightMinFine">The least while the fine adjustment is held (<c>xSectionHeightMinFineAdjust</c>).</param>
/// <param name="HeightMaxFine">The most while the fine adjustment is held (<c>xSectionHeightMaxFineAdjust</c>).</param>
public sealed record FairingBuildSpec(
    double BaseRadius, double MaxRadius, double CapRadius, double SnapThreshold, double SnapThresholdFine,
    double HeightMin, double HeightMax, double HeightMinFine, double HeightMaxFine)
{
    /// <summary>The spec of a part config, or null when the part has no <c>ModuleProceduralFairing</c> (it is not a fairing base).</summary>
    public static FairingBuildSpec? Read(PartDefinition definition)
    {
        Guard.ThrowIfNull(definition);
        var module = FairingBuild.ModuleOf(definition);
        if (module is null)
            return null;
        double Value(string key, double fallback) =>
            module.GetValues(key) is { Count: > 0 } v && double.TryParse(v[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : fallback;
        var baseRadius = Value("baseRadius", 1.25);
        return new FairingBuildSpec(
            baseRadius,
            System.Math.Max(baseRadius, Value("maxRadius", 3.0)),
            System.Math.Min(baseRadius, Value("capRadius", baseRadius * 0.3)),
            Value("snapThreshold", 0.25),
            Value("snapThresholdFineAdjust", 0.015),
            Value("xSectionHeightMin", 0.3),
            Value("xSectionHeightMax", 3.0),
            Value("xSectionHeightMinFineAdjust", 0.06),
            Value("xSectionHeightMaxFineAdjust", 6.0));
    }
}

/// <summary>The textures a fairing base draws with for a variant (plan 485): the shell's and the base ring's, from the variant's <c>EXTRA_INFO</c>, else the module's own.</summary>
/// <param name="ShellTextureUrl">GameData-rooted path, no extension, of the shell panels' picture (<c>FairingsTextureURL</c>, else the module's <c>TextureURL</c>), or null.</param>
/// <param name="BaseTextureUrl">The base ring's (<c>BaseTextureName</c>, else the module's <c>DefaultBaseTextureURL</c>), or null.</param>
/// <param name="BaseMaterialName">The material of the base ring the picture replaces (<c>BaseMaterialName</c>), or null.</param>
public sealed record FairingSkin(string? ShellTextureUrl, string? BaseTextureUrl, string? BaseMaterialName)
{
    /// <summary>The skin of a fairing base for a saved variant name (null: the part's default variant). A part with no fairing module has none.</summary>
    public static FairingSkin? For(PartDefinition definition, string? variantName)
    {
        Guard.ThrowIfNull(definition);
        var module = FairingBuild.ModuleOf(definition);
        if (module is null)
            return null;
        string? Own(string key) => module.GetValues(key) is { Count: > 0 } v && !string.IsNullOrWhiteSpace(v[0]) ? v[0].Trim() : null;
        string? shell = Own("TextureURL");
        string? baseTexture = Own("DefaultBaseTextureURL");
        string? baseMaterial = null;
        if (definition.Variants is { } variants)
        {
            foreach (var pair in variants.Active(variantName).ExtraInfo ?? System.Array.Empty<KeyValuePair<string, string>>())
            {
                if (string.IsNullOrWhiteSpace(pair.Value))
                    continue;
                switch (pair.Key)
                {
                    case "FairingsTextureURL":
                        shell = pair.Value;
                        break;
                    case "BaseTextureName":
                        baseTexture = pair.Value;
                        break;
                    case "BaseMaterialName":
                        baseMaterial = pair.Value;
                        break;
                }
            }
        }
        return new FairingSkin(shell, baseTexture, baseMaterial);
    }
}

/// <summary>The rules of building a fairing's shell section by section (plan 485), shared by both heads.</summary>
public static class FairingBuild
{
    /// <summary>The <c>ModuleProceduralFairing</c> node of a part config, or null.</summary>
    internal static ConfigNode? ModuleOf(PartDefinition definition)
    {
        foreach (var module in definition.SourceNode.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = module.GetValues("name");
            if (names.Count > 0 && string.Equals(names[0].Trim(), FairingShell.ModuleName, StringComparison.Ordinal))
                return module;
        }
        return null;
    }

    /// <summary>True when the part is a fairing base: its config carries the procedural fairing module.</summary>
    public static bool IsFairingBase(PartDefinition definition) => ModuleOf(definition) is not null;

    /// <summary>
    /// Whether a part is one of the fairing's own attachment points inside the shell: the <c>interstage</c> nodes (a lower and an upper one for each of six levels). The original
    /// leaves them off until the player turns the interstage nodes on, and they only mean something once an interstage fairing is built, so the editor offers the base's top
    /// and bottom nodes only.
    /// </summary>
    public static bool IsInterstageNode(string nodeKey) =>
        nodeKey.StartsWith("node_stack_interstage", StringComparison.Ordinal);

    /// <summary>The first section of a new shell: the base ring.</summary>
    public static FairingSection FirstSection(FairingBuildSpec spec) => new(0.0, spec.BaseRadius);

    /// <summary>
    /// The section a cursor at (<paramref name="height"/> above the base, <paramref name="radius"/> from the axis) asks for after <paramref name="last"/>, brought inside the
    /// config's limits: the height within the section height range above the previous section, the radius between the cap and the widest, and a radius close to the
    /// previous section's (or to the cap's) snapped onto it. <paramref name="fine"/> uses the fine-adjust limits.
    /// </summary>
    public static FairingSection Place(FairingBuildSpec spec, FairingSection last, double height, double radius, bool fine)
    {
        var min = fine ? spec.HeightMinFine : spec.HeightMin;
        var max = fine ? spec.HeightMaxFine : spec.HeightMax;
        var snap = fine ? spec.SnapThresholdFine : spec.SnapThreshold;
        var rise = System.Math.Clamp(height - last.Height, min, max);
        var r = System.Math.Clamp(radius, spec.CapRadius, spec.MaxRadius);
        if (System.Math.Abs(r - last.Radius) <= snap)
            r = last.Radius;
        else if (r - spec.CapRadius <= snap)
            r = spec.CapRadius;
        return new FairingSection(last.Height + rise, r);
    }

    /// <summary>True when a section sits at the narrowest radius the config allows (pulled in to the axis): it closes the fairing to a point and ends the build (plan 514).</summary>
    public static bool IsClosing(FairingBuildSpec spec, FairingSection section)
    {
        Guard.ThrowIfNull(spec);
        return section.Radius <= spec.CapRadius + 1e-9;
    }

    /// <summary>
    /// The shell of the sections built so far, or null while there are fewer than two (a base ring alone is no shell). The panel count and the ejection force are the module's
    /// stock values unless <paramref name="like"/> (the shell being rebuilt) says otherwise.
    /// </summary>
    public static FairingShell? ShellOf(IReadOnlyList<FairingSection> sections, FairingShell? like = null)
    {
        Guard.ThrowIfNull(sections);
        if (sections.Count < 2)
            return null;
        return new FairingShell(sections.ToArray(), like?.ArcCount ?? FairingShell.DefaultArcCount, like?.EjectionForce ?? FairingShell.DefaultEjectionForce);
    }
}
