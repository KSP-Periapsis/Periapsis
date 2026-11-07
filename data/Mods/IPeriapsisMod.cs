// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Data.Mods;

/// <summary>
/// Plan 1522 (ADR-019): what the support for one mod implements, in its own project under <c>mods/&lt;ModName&gt;/Sim/</c> (assembly <c>Periapsis.Mod.&lt;ModName&gt;</c>). The core never names a mod:
/// <see cref="ModPlugins"/> finds every implementation and the registries read these two tables.
/// </summary>
public interface IPeriapsisMod
{
    /// <summary>The mod's name, for reports.</summary>
    string Name { get; }

    /// <summary>The behaviour definitions of the modules only this mod has (added to <see cref="ModuleBehaviourRegistry"/>'s built-in set).</summary>
    IReadOnlyList<ModuleBehaviourDefinition> Modules => Array.Empty<ModuleBehaviourDefinition>();

    /// <summary>The mod's module names that do a stock module's job: the mod's name for the module to the stock module name (read by <see cref="ModuleFamilies"/>).</summary>
    IReadOnlyDictionary<string, string> Aliases => EmptyAliases.Value;
}

internal static class EmptyAliases
{
    internal static readonly IReadOnlyDictionary<string, string> Value = new Dictionary<string, string>(0);
}
