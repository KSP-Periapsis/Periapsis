// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;

namespace Periapsis.Data.Settings;

/// <summary>
/// Plan 2008: the order the player arranged the external mods in, kept in the Godot head's section of the shared settings file (key <see cref="Key"/>, the
/// comma-joined folder names). No key means the player has never placed a mod: the order comes from the defaults alone. One order per install (not per game).
/// </summary>
public static class ModLoadOrderSettings
{
    /// <summary>The key in the Godot head's section.</summary>
    public const string Key = "ModLoadOrder";

    /// <summary>The saved order, or null when the file has none (the player never moved or reset a row).</summary>
    public static IReadOnlyList<string>? Read(GameSettingsFile file)
    {
        if (file.HeadSection(GodotGraphicsSettings.HeadName)?.Get(Key) is not { } text)
            return null;
        return text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }

    /// <summary>A copy of <paramref name="file"/> with <paramref name="order"/> saved (an empty order is saved too; it is not the same as no order).</summary>
    public static GameSettingsFile Write(GameSettingsFile file, IReadOnlyList<string> order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var section = file.HeadSection(GodotGraphicsSettings.HeadName) ?? HeadSettings.Empty;
        return file.WithHead(GodotGraphicsSettings.HeadName, section.With(Key, string.Join(",", order)));
    }

    /// <summary>A copy of <paramref name="file"/> without a saved order (the reset glyph): the defaults decide again.</summary>
    public static GameSettingsFile Clear(GameSettingsFile file)
    {
        var section = file.HeadSection(GodotGraphicsSettings.HeadName);
        if (section is null || !section.Values.ContainsKey(Key))
            return file;
        var values = section.Values.Where(p => p.Key != Key).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        return file.WithHead(GodotGraphicsSettings.HeadName, HeadSettings.FromValues(values));
    }
}
