// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// Plan 2029: the bundled mods the player switched off on the Mods page, kept in the Godot head's section of the shared settings file (key <see cref="Key"/>, the
/// comma-joined mod ids). The opposite of <see cref="EnabledModsSettings"/>: a bundled mod is on unless its id is listed here, so no key means every bundled mod is on.
/// </summary>
public static class BundledModsSettings
{
    /// <summary>The key in the Godot head's section.</summary>
    public const string Key = "DisabledBundledMods";

    /// <summary>The ids of the bundled mods saved as switched off (empty when the file has none).</summary>
    public static IReadOnlySet<string> Read(GameSettingsFile file)
    {
        var text = file.HeadSection(GodotGraphicsSettings.HeadName)?.Get(Key);
        return Parse(text);
    }

    /// <summary>
    /// Plan 2048: true when a bundled mod of <paramref name="ids"/> is switched off in one of the two sets and on in the other. <paramref name="loadedOff"/> is what this process
    /// started with, <paramref name="shownOff"/> the page's ticks. Ids are compared without case; a mod in neither set is on in both.
    /// </summary>
    public static bool Differs(IEnumerable<string> ids, IReadOnlySet<string>? loadedOff, IReadOnlySet<string> shownOff) =>
        ids.Any(id => (loadedOff is not null && loadedOff.Contains(id)) != shownOff.Contains(id));

    /// <summary>A copy of <paramref name="file"/> with <paramref name="disabled"/> saved (an empty list is saved too, so the key stays and says so).</summary>
    public static GameSettingsFile Write(GameSettingsFile file, IEnumerable<string> disabled)
    {
        var section = file.HeadSection(GodotGraphicsSettings.HeadName) ?? HeadSettings.Empty;
        return file.WithHead(GodotGraphicsSettings.HeadName, section.With(Key, Format(disabled)));
    }

    /// <summary>Reads a saved list: ids separated by commas, blanks dropped, duplicates ignored (ids are compared without case).</summary>
    public static IReadOnlySet<string> Parse(string? text) =>
        new HashSet<string>(
            (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            StringComparer.OrdinalIgnoreCase);

    /// <summary>The saved text of a list of ids (sorted, without blanks, so the same set is saved the same way).</summary>
    public static string Format(IEnumerable<string> ids) =>
        string.Join(",", ids.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(id => id, StringComparer.Ordinal));
}
