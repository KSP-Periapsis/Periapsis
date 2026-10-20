// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Runtime.CompilerServices;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 401: a part list is replaced, never edited, when the craft changes, and several caches hang off the list's identity. A live-mass refresh (<see cref="LiveMassRefresh"/>) makes a new list
/// that is the old one with other masses, every few frames of a burn; a cache that does not read masses (the feed graph, the children index, the stage feed sets) should not be built again for it.
/// Such a cache is keyed by <see cref="RootOf"/> instead of the list: the first list of the chain of lists that differ only in their masses.
/// </summary>
public static class PartListLineage
{
    private static readonly ConditionalWeakTable<IReadOnlyList<CraftAssemblyPart>, IReadOnlyList<CraftAssemblyPart>> Roots = new();

    /// <summary>Records that <paramref name="fresh"/> is <paramref name="source"/> with other masses (same parts, same order, same everything else).</summary>
    public static void DerivedByMass(IReadOnlyList<CraftAssemblyPart> fresh, IReadOnlyList<CraftAssemblyPart> source) =>
        Roots.AddOrUpdate(fresh, RootOf(source));

    /// <summary>The list a mass-independent cache is keyed by: the first of the lists that differ only in their masses; the list itself when it is not derived from another.</summary>
    public static IReadOnlyList<CraftAssemblyPart> RootOf(IReadOnlyList<CraftAssemblyPart> parts) =>
        Roots.TryGetValue(parts, out var root) ? root : parts;
}
