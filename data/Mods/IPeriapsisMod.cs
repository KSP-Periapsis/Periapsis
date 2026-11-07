// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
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

    /// <summary>Plan 1525: the mod's rows of the modding-surface table (<c>docs/42</c>), one per module in <see cref="Modules"/>: its pack, what it does and the config keys it reads.</summary>
    IReadOnlyDictionary<string, ModuleDocNote> ModuleNotes => EmptyNotes.Value;

    /// <summary>Plan 1525: the names of the model objects of <paramref name="part"/> the mod says are never drawn (a placeholder the mod's own plugin turns into something invisible). Empty by default.</summary>
    IReadOnlyList<string> HiddenObjects(PartDefinition part) => Array.Empty<string>();

    /// <summary>
    /// Plan 1531: reads the model files of the parts of <paramref name="parts"/> the mod's modules need numbers from (a wheel's collider chunk) and hands them to the definitions
    /// (<see cref="PartDefinition.SetWheelModelGeometry"/>), for the install at <paramref name="installRoot"/>. Returns how many parts got numbers; 0 by default. Called once when the part definitions are built, before any session parses a part.
    /// </summary>
    int ResolvePartModels(IReadOnlyList<PartDefinition> parts, string installRoot) => 0;
}

/// <summary>Plan 1525: the hand-written columns of one module's row in the modding-surface table.</summary>
public sealed record ModuleDocNote(string Pack, string Behaviour, string Keys);

internal static class EmptyNotes
{
    internal static readonly IReadOnlyDictionary<string, ModuleDocNote> Value = new Dictionary<string, ModuleDocNote>(0);
}

internal static class EmptyAliases
{
    internal static readonly IReadOnlyDictionary<string, string> Value = new Dictionary<string, string>(0);
}
