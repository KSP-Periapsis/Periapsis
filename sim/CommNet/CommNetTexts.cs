// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Localization;

namespace Periapsis.Sim.CommNet;

/// <summary>
/// The words of the signal indicator (plan 429, commnet step 07). The project writes none of them: "No Signal", "No Signal (no control)", "Partial Control" and "Signal Strength: &lt;&lt;1&gt;&gt;"
/// are the install's own localisation strings, read at run time by key (the dictionary is the install's <c>GameData/Squad/Localization/dictionary.cfg</c>). A key the dictionary lacks shows as the
/// key itself and is listed in <see cref="Missing"/>.
/// </summary>
public sealed class CommNetTexts
{
    private static string Language => LocalizationDictionary.ActiveLanguage;

    /// <summary>"No Signal".</summary>
    public const string NoSignalKey = "#autoLOC_121427";

    /// <summary>"No Signal (no control)".</summary>
    public const string NoSignalNoControlKey = "#autoLOC_121429";

    /// <summary>"Partial Control".</summary>
    public const string PartialControlKey = "#autoLOC_217437";

    /// <summary>"Signal Strength: &lt;&lt;1&gt;&gt;".</summary>
    public const string SignalStrengthKey = "#autoLOC_121438";

    /// <summary>"Not Connected".</summary>
    public const string NotConnectedKey = "#autoLOC_121470";

    private static readonly Dictionary<string, CommNetTexts> Cache = new(StringComparer.Ordinal);

    private readonly LocalizationDictionary? _dictionary;
    private readonly HashSet<string> _missing = new(StringComparer.Ordinal);

    public CommNetTexts(LocalizationDictionary? dictionary) => _dictionary = dictionary;

    /// <summary>Every key this class reads (the test that the install's dictionary holds them all).</summary>
    public static IEnumerable<string> AllKeys() => new[] { NoSignalKey, NoSignalNoControlKey, PartialControlKey, SignalStrengthKey, NotConnectedKey };

    /// <summary>Keys the dictionary did not hold when they were asked for.</summary>
    public IReadOnlyCollection<string> Missing => _missing;

    /// <summary>The texts of the install at <paramref name="installRoot"/>, read once per path; an unreadable dictionary gives texts that show their keys.</summary>
    public static CommNetTexts Load(string installRoot)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(installRoot, out var cached))
                return cached;
            CommNetTexts texts;
            try
            {
                texts = new CommNetTexts(LocalizationDictionary.FromDatabase(Periapsis.Data.Content.ConfigDatabase.ForInstall(installRoot)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                texts = new CommNetTexts(null);
            }
            return Cache[installRoot] = texts;
        }
    }

    /// <summary>The text of a key, or the key when there is none.</summary>
    public string Get(string key)
    {
        if (_dictionary is { } dictionary && dictionary.KeyExists(Language, key))
        {
            var text = dictionary.Resolve(Language, key);
            if (!string.IsNullOrWhiteSpace(text))
                return text;
        }
        _missing.Add(key);
        return key;
    }

    /// <summary>"Signal Strength: 62 %" for a strength of 0.62.</summary>
    public string SignalStrength(double strength) => Get(SignalStrengthKey).Replace("<<1>>", (System.Math.Clamp(strength, 0.0, 1.0) * 100.0).ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " %");

    /// <summary>
    /// The indicator's line for a state: the strength when connected; with no connection "No Signal" for a vessel a crew flies, "Partial Control" with partial control and "No Signal (no
    /// control)" with none.
    /// </summary>
    public string Line(bool connected, double strength, ControlState control)
    {
        if (connected)
            return (System.Math.Clamp(strength, 0.0, 1.0) * 100.0).ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " %";
        return control switch
        {
            ControlState.Partial => Get(PartialControlKey),
            ControlState.None => Get(NoSignalNoControlKey),
            _ => Get(NoSignalKey),
        };
    }
}
