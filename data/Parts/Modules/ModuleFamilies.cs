// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Mods;

namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// Plan 1522 (ADR-019): the one lookup for "is this module a clamp, a linked mesh, ...?". A mod module that does a stock module's job is an alias in its mod's table
/// (<see cref="IPeriapsisMod.Aliases"/>); <see cref="Resolve"/> gives the stock name, so a call site asks for the stock family and never compares a mod's literal name.
/// </summary>
public static class ModuleFamilies
{
    private static readonly Lazy<IReadOnlyDictionary<string, string>> Table = new(Build, LazyThreadSafetyMode.ExecutionAndPublication);

    private static IReadOnlyDictionary<string, string> Build()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var mod in ModPlugins.Installed)
            foreach (var alias in mod.Aliases)
                map[alias.Key] = alias.Value;
        return map;
    }

    /// <summary>The stock module a name stands for: the stock name of an alias, else <paramref name="moduleName"/> itself.</summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(moduleName))]
    public static string? Resolve(string? moduleName) => moduleName is not null && Table.Value.TryGetValue(moduleName, out var stock) ? stock : moduleName;

    /// <summary>True when <paramref name="moduleName"/> is <paramref name="stockModule"/> or a mod module that does its job.</summary>
    public static bool Is(string stockModule, string? moduleName) => string.Equals(Resolve(moduleName), stockModule, StringComparison.Ordinal);
}
