// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Parts;

namespace Periapsis.GodotHead;

/// <summary>
/// Which child objects of a part model are shown (plan 265): the engine shroud rule (a shroud shows only while something is stack-mounted
/// underneath, <c>HasStackChildBelow</c>) and then the part variant's <c>GAMEOBJECTS</c> (<see cref="PartVariantsData.VisibleObjects"/>,
/// the same call the Unity renderer makes). A variant that hides an object always wins; one that shows a shroud leaves it to the shroud rule.
/// </summary>
public static class PartVisibility
{
    /// <summary>The names of the engine shroud objects of a part (every jettison name of every <c>ModuleJettison</c>).</summary>
    public static HashSet<string> ShroudNames(PartDefinition definition) =>
        ShroudCache.GetValue(definition, ReadShroudNames);

    // Plan 401: read once per part definition (it parsed the part's config for every part built); callers only read the set.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PartDefinition, HashSet<string>> ShroudCache = new();

    private static HashSet<string> ReadShroudNames(PartDefinition definition)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (EnginePartData.TryParseJettison(definition, out var jettisons))
        {
            foreach (var jettison in jettisons)
            {
                foreach (var name in jettison.JettisonNames)
                    names.Add(name);
            }
        }
        return names;
    }

    /// <summary>Applies the shroud rule and then the variant to a freshly built part model. Names the model does not contain are skipped.</summary>
    /// <param name="clone">The part model's clone node.</param>
    /// <param name="variantName">The part's selected variant, or null for a part with none.</param>
    /// <param name="bottomOccupied">Whether something is stack-mounted under the part.</param>
    public static void Apply(Node3D clone, PartDefinition definition, string? variantName, bool bottomOccupied)
    {
        var shrouds = ShroudNames(definition);
        foreach (var name in shrouds)
        {
            if (GodotClipTree.Find(clone, name) is { } shroud)
                shroud.Visible = bottomOccupied;
        }
        // Plan 330: a part with variants and no saved selection takes the default variant (before, none was applied and every object of every variant showed together:
        // the Terrier drew its tall and short shrouds, both trusses and the toroid at once, a grey shell round the bell).
        if (PartVariantsData.ReadPart(definition) is not { } variants)
            return;
        foreach (var pair in PartVariantsData.VisibleObjects(variants, variantName, shrouds))
        {
            if (GodotClipTree.Find(clone, pair.Key) is { } node)
                node.Visible = pair.Value;
        }
    }
}
