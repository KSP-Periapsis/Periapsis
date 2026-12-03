// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Mods;

namespace Periapsis.Data.Settings;

/// <summary>
/// Plan 1746: the mods the player left enabled on the mods page, kept in the Godot head's section of the shared settings file (key <see cref="Key"/>, the
/// comma-joined folder names of <see cref="ModSet.ToArgument"/>). No key means no saved set: nothing is enabled. A mod that is installed but not in the
/// saved set starts disabled.
/// </summary>
public static class EnabledModsSettings
{
    /// <summary>The key in the Godot head's section.</summary>
    public const string Key = "EnabledMods";

    /// <summary>The saved enabled set, or null when the file has none (the first run).</summary>
    public static ModSet? Read(GameSettingsFile file) =>
        file.HeadSection(GodotGraphicsSettings.HeadName)?.Get(Key) is { } text ? ModSet.ParseArgument(text) : null;

    /// <summary>
    /// Plan 1802: the set a normal start loads (<c>ModSelection.Loaded</c>): the saved set, or none when the file has none. An installed mod the saved set does not
    /// list is not in it, so it starts disabled.
    /// </summary>
    public static ModSet StartSet(GameSettingsFile file) => Read(file) ?? ModSet.NoneOf;

    /// <summary>A copy of <paramref name="file"/> with <paramref name="enabled"/> saved (an empty set is saved too; it is not the same as no set).</summary>
    public static GameSettingsFile Write(GameSettingsFile file, ModSet enabled)
    {
        var section = file.HeadSection(GodotGraphicsSettings.HeadName) ?? HeadSettings.Empty;
        return file.WithHead(GodotGraphicsSettings.HeadName, section.With(Key, enabled.ToArgument()));
    }

    /// <summary>
    /// Plan 1805: a set that was actually loaded becomes the saved set, whatever started it (a restart with its game's mods, a restart from the New Game list, the
    /// mods page), so the next start loads the same mods. A file that already holds <paramref name="loaded"/> is returned unchanged, and so is a file with no saved
    /// set when nothing is loaded (the first run keeps no key).
    /// </summary>
    public static GameSettingsFile RecordLoaded(GameSettingsFile file, ModSet loaded)
    {
        var saved = Read(file);
        if (saved is null ? loaded.Folders.Count == 0 : saved.Equals(loaded))
            return file;
        return Write(file, loaded);
    }
}
