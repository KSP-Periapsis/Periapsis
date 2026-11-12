// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Periapsis.Data.Localization;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Career;

/// <summary>
/// The words of the new-game mode picker and difficulty page (plan 402). The project writes none of them: the mode names and descriptions, the option labels and the preset names are the
/// install's own localisation strings, read at run time by key (the keys are listed here and in <see cref="DifficultyOptions"/>; the dictionary is the install's
/// <c>GameData/Squad/Localization/dictionary.cfg</c>). A key the dictionary lacks shows as the key itself and is listed in <see cref="Missing"/>, so a wrong key is visible in the game and in
/// the harness instead of silently blank.
/// </summary>
public sealed class CareerTexts
{
    private static string Language => LocalizationDictionary.ActiveLanguage;

    private readonly LocalizationDictionary? _dictionary;
    private readonly HashSet<string> _missing = new(StringComparer.Ordinal);

    public CareerTexts(LocalizationDictionary? dictionary) => _dictionary = dictionary;

    /// <summary>Keys the dictionary did not hold when they were asked for.</summary>
    public IReadOnlyCollection<string> Missing => _missing;

    /// <summary>The texts read from the install's dictionary; an unreadable dictionary gives texts that show their keys (the error says why).</summary>
    public static CareerTexts Load(string installRoot, out string? error)
    {
        error = null;
        try
        {
            return new CareerTexts(LocalizationDictionary.FromDatabase(Periapsis.Data.Content.ConfigDatabase.ForInstall(installRoot)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error = ex.Message;
            return new CareerTexts(null);
        }
    }

    // ---- keys ----------------------------------------------------------------------------------------------------------------------

    /// <summary>"Game Mode:".</summary>
    public const string ModeCaptionKey = "#autoLOC_190702";

    /// <summary>"Game Difficulty".</summary>
    public const string DifficultyHeadingKey = "#autoLOC_190335";

    /// <summary>Preset keys in the order of <see cref="DifficultyPresets.Rows"/> (Easy, Normal, Moderate, Hard), then Custom.</summary>
    private static string PresetKey(string preset) => preset switch
    {
        DifficultyPresets.EasyName => "#autoLOC_7000039",
        DifficultyPresets.NormalName => "#autoLOC_7000040",
        DifficultyPresets.ModerateName => "#autoLOC_7000041",
        DifficultyPresets.HardName => "#autoLOC_7000042",
        _ => "#autoLOC_7000043",
    };

    private static string ModeNameKey(string mode) => mode switch
    {
        GameModeRules.Science => "#autoLOC_190714",
        GameModeRules.Career => "#autoLOC_190722",
        _ => "#autoLOC_190706",
    };

    private static string[] ModeDescriptionKeys(string mode) => mode switch
    {
        GameModeRules.Science => new[] { "#autoLOC_190750", "#autoLOC_190751" },
        GameModeRules.Career => new[] { "#autoLOC_190758", "#autoLOC_190759" },
        _ => new[] { "#autoLOC_190742", "#autoLOC_190743" },
    };

    private static string GroupKey(DifficultyGroup group) => group switch
    {
        DifficultyGroup.Career => "#autoLOC_189717",
        DifficultyGroup.Systems => "#autoLOC_189828",
        DifficultyGroup.CommNet => "#autoLOC_117012",
        _ => "#autoLOC_189661",
    };

    /// <summary>Every key this class and <see cref="DifficultyOptions"/> read (the test that the install's dictionary holds them all).</summary>
    public static IEnumerable<string> AllKeys()
    {
        yield return ModeCaptionKey;
        yield return DifficultyHeadingKey;
        foreach (var preset in new[] { DifficultyPresets.EasyName, DifficultyPresets.NormalName, DifficultyPresets.ModerateName, DifficultyPresets.HardName, DifficultyPresets.CustomName })
            yield return PresetKey(preset);
        foreach (var mode in GameModeRules.Modes)
        {
            yield return ModeNameKey(mode);
            foreach (var key in ModeDescriptionKeys(mode))
                yield return key;
        }
        foreach (var group in new[] { DifficultyGroup.General, DifficultyGroup.Career, DifficultyGroup.Systems, DifficultyGroup.CommNet })
            yield return GroupKey(group);
        foreach (var option in DifficultyOptions.All)
            yield return option.LocKey;
    }

    // ---- texts ---------------------------------------------------------------------------------------------------------------------

    /// <summary>The text of a dictionary key, or the key when there is none.</summary>
    public string Get(string key)
    {
        // Plan 1618: an option of our own (no counterpart in the install) carries one of our own keys.
        if (key.StartsWith("#PERI_", StringComparison.Ordinal))
            return Periapsis.Data.Localization.OwnText.Get(key);
        if (_dictionary is { } dictionary && dictionary.KeyExists(Language, key))
        {
            var text = dictionary.Resolve(Language, key);
            if (!string.IsNullOrWhiteSpace(text))
                return text;
        }
        _missing.Add(key);
        return key;
    }

    /// <summary>The mode's name ("Sandbox", "Science", "Career").</summary>
    public string ModeName(string mode) => Get(ModeNameKey(mode));

    /// <summary>The mode card's description: the dictionary's two sentences for the mode.</summary>
    public string ModeDescription(string mode)
    {
        // The dictionary's second Career sentence follows one that has no full stop: join them as sentences.
        var parts = Array.ConvertAll(ModeDescriptionKeys(mode), key => Get(key).Trim());
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (parts[i].Length > 0 && ".!?".IndexOf(parts[i][parts[i].Length - 1]) < 0)
                parts[i] += ".";
        }
        return string.Join(" ", parts);
    }

    /// <summary>The preset's name; Custom for any name that is not a preset.</summary>
    public string PresetName(string preset) => Get(PresetKey(preset));

    /// <summary>The heading of an option group.</summary>
    public string GroupHeading(DifficultyGroup group) => Get(GroupKey(group));

    /// <summary>An option's label without its value placeholder (<see cref="DifficultyOptions.LabelStem"/>).</summary>
    public string OptionLabel(DifficultyOption option) => DifficultyOptions.LabelStem(Get(option.LocKey));
}
