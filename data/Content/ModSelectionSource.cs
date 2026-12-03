// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Content;

/// <summary>
/// Plan 1941: which mod set a run loads, and where it came from. The mod set (the config database, the mods' configs) comes from <c>-mods</c>, else
/// from the native host's folder list (<c>PERIAPSIS_MODHOST_NATIVE_MODS</c>), else from the enabled set the player left. Before plan 1941 a run that named
/// the native list but not <c>-mods</c> loaded the mods' DLLs and none of their configs, and nothing said so. Now the list is the set; when both are given
/// and name different mods the run is refused (<see cref="ModSelectionChoice.Error"/>), since one of them would be silently ignored.
/// </summary>
public static class ModSelectionSource
{
    /// <summary>The chosen set, where it came from (a log line), and the refusal text when the two lists disagree (null otherwise).</summary>
    public sealed record ModSelectionChoice(ModSet Set, string Source, string? Error);

    /// <summary>
    /// <paramref name="modsArgument"/>: the value of <c>-mods</c>, or null when absent. <paramref name="nativeFolders"/>: the value of
    /// <c>PERIAPSIS_MODHOST_NATIVE_MODS</c>, or null/empty when unset. <paramref name="enabledSet"/>: the set the player left enabled (used only when neither is given).
    /// </summary>
    public static ModSelectionChoice Choose(string? modsArgument, string? nativeFolders, Func<ModSet> enabledSet)
    {
        var native = string.IsNullOrWhiteSpace(nativeFolders) ? null : nativeFolders;
        if (modsArgument is not null && native is not null)
        {
            var fromArgument = ModSet.ParseArgument(modsArgument);
            var fromNative = ModSet.ParseArgument(native);
            if (fromArgument.Equals(fromNative))
                return new ModSelectionChoice(fromArgument, "-mods (the same list as PERIAPSIS_MODHOST_NATIVE_MODS)", null);
            return new ModSelectionChoice(fromArgument, "-mods",
                $"-mods names [{fromArgument}] but PERIAPSIS_MODHOST_NATIVE_MODS names [{fromNative}]. The two lists must be the same set (the configs and the DLLs would load different mods). Give one list, or the same list in both. Nothing was started.");
        }
        if (modsArgument is not null)
            return new ModSelectionChoice(ModSet.ParseArgument(modsArgument), "-mods", null);
        if (native is not null)
            return new ModSelectionChoice(ModSet.ParseArgument(native), "PERIAPSIS_MODHOST_NATIVE_MODS (no -mods)", null);
        return new ModSelectionChoice(enabledSet(), "the enabled set in the settings", null);
    }
}
