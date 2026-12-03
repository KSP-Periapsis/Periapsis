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

    /// <summary>
    /// Plan 1808: the mod's stable id (the owner of its save files and requests, and what the head looks it up by). Defaults to <see cref="Name"/>; a bundled mod that is the
    /// reference example sets its own (the alarm clock is <c>AlarmClock</c>).
    /// </summary>
    string Id => Name;

    /// <summary>Plan 1808: the name shown for the mod in reports and menus (defaults to <see cref="Name"/>).</summary>
    string DisplayName => Name;

    /// <summary>
    /// Plan 2029: true when the mod ships with the game (a bundled mod). A bundled mod is on by default and is listed on the Mods page with a tick box; a player who
    /// unticks it (saved in <c>BundledModsSettings</c>) gets none of it on the next start: no session hooks, no head, no panels. False by default: a mod that is only
    /// installed is switched by its install folder, as before.
    /// </summary>
    bool Bundled => false;

    /// <summary>
    /// Plan 1808: the file names the mod keeps in each game's folder (for example <c>alarms.cfg</c>). The core copies each one beside every save point (as
    /// <c>&lt;save&gt;.&lt;stem&gt;.snap</c>) and copies it back on a revert; the mod reads and writes it through <c>Periapsis.Sim.Presentation.Mods.ModGameFiles</c>. Empty by default.
    /// </summary>
    IReadOnlyList<string> SaveFiles => Array.Empty<string>();

    /// <summary>The behaviour definitions of the modules only this mod has (added to <see cref="ModuleBehaviourRegistry"/>'s built-in set).</summary>
    IReadOnlyList<ModuleBehaviourDefinition> Modules => Array.Empty<ModuleBehaviourDefinition>();

    /// <summary>The mod's module names that do a stock module's job: the mod's name for the module to the stock module name (read by <see cref="ModuleFamilies"/>).</summary>
    IReadOnlyDictionary<string, string> Aliases => EmptyAliases.Value;

    /// <summary>Plan 1525: the mod's rows of the modding-surface table (<c>docs/42</c>), one per module in <see cref="Modules"/>: its pack, what it does and the config keys it reads.</summary>
    IReadOnlyDictionary<string, ModuleDocNote> ModuleNotes => EmptyNotes.Value;

    /// <summary>Plan 1532: the mod's rows of the mod compatibility table (<c>docs/43</c>), keyed by the mod's install folder name (case ignored): status, open bugs and plans. Empty by default; a folder of a mod with no support project keeps its row in the core table.</summary>
    IReadOnlyDictionary<string, ModNote> CompatibilityNotes => EmptyCompatibility.Value;

    /// <summary>Plan 1525: the names of the model objects of <paramref name="part"/> the mod says are never drawn (a placeholder the mod's own plugin turns into something invisible). Empty by default.</summary>
    IReadOnlyList<string> HiddenObjects(PartDefinition part) => Array.Empty<string>();

    /// <summary>
    /// Plan 1531: reads the model files of the parts of <paramref name="parts"/> the mod's modules need numbers from (a wheel's collider chunk) and hands them to the definitions
    /// (<see cref="PartDefinition.SetWheelModelGeometry"/>), for the install at <paramref name="installRoot"/>. Returns how many parts got numbers; 0 by default. Called once when the part definitions are built, before any session parses a part.
    /// </summary>
    int ResolvePartModels(IReadOnlyList<PartDefinition> parts, string installRoot) => 0;

    /// <summary>
    /// Plan 1649: the part patches of a mod whose own model does not run in our simulation, held back where they would take away what our model reads (see <see cref="PatchGuard"/>).
    /// Empty by default.
    /// </summary>
    IReadOnlyList<PatchGuard> PatchGuards => Array.Empty<PatchGuard>();
}

/// <summary>
/// Plan 1649: patch statements read from files under <c>GameData/</c><paramref name="Folder"/> do not delete the <c>MODULE</c>s named in <paramref name="KeptModules"/> from a
/// <c>PART</c> and do not change the <c>PART</c> keys named in <paramref name="KeptPartKeys"/>. Everything else they do (their own modules added, settings) is applied.
/// A mod that replaces a stock model with its own declares this while its model is not the one flying the craft, so its patches cannot leave our model short.
/// </summary>
public sealed record PatchGuard(string Folder, IReadOnlyList<string> KeptModules, IReadOnlyList<string> KeptPartKeys);

/// <summary>Plan 1525: the hand-written columns of one module's row in the modding-surface table.</summary>
public sealed record ModuleDocNote(string Pack, string Behaviour, string Keys);

/// <summary>Plan 1532: the hand-written columns of one mod's row in <c>docs/43-mod-compatibility.md</c> (moved from the sim's doc generator so a mod project can hold its own).</summary>
public sealed record ModNote(string Status, string Notes, string Plans);

/// <summary>Plan 1532: the status words of <see cref="ModNote.Status"/>.</summary>
public static class ModStatus
{
    public const string Works = "Works";
    public const string WorksWithGaps = "Works with gaps";
    public const string Broken = "Broken";
    public const string NotLoaded = "Not loaded";
}

internal static class EmptyCompatibility
{
    internal static readonly IReadOnlyDictionary<string, ModNote> Value = new Dictionary<string, ModNote>(0);
}

internal static class EmptyNotes
{
    internal static readonly IReadOnlyDictionary<string, ModuleDocNote> Value = new Dictionary<string, ModuleDocNote>(0);
}

internal static class EmptyAliases
{
    internal static readonly IReadOnlyDictionary<string, string> Value = new Dictionary<string, string>(0);
}
