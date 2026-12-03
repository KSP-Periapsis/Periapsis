// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Periapsis.Data.Config;

namespace Periapsis.Data.Localization;

/// <summary>
/// Localization dictionary loaded from config text (docs/01 §4.4–§4.5, docs/10 §1.7).
/// Positional <c>&lt;&lt;n&gt;&gt;</c> substitution only — no Lingoona grammar evaluation.
/// </summary>
public sealed class LocalizationDictionary
{
    private static readonly Regex PositionalPlaceholder = new(
        @"<<(\d+)>>",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex AutoLocRef = new(
        @"^#\S+$", // plan 1393: a mod's own keys (#LOC_CTT_...) are tags like the stock #autoLOC_ ones. Plan 1471: any '#' word is a tag (mods name keys #FTP-TPtankCube050-titl, with hyphens and no LOC_)
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private readonly Dictionary<string, Dictionary<string, string>> _languages;

    public LocalizationDictionary(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> languages)
    {
        Guard.ThrowIfNull(languages);
        _languages = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (lang, map) in languages)
        {
            var copy = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (k, v) in map)
                copy[k] = v;
            _languages[lang] = copy;
        }
    }

    /// <summary>Loaded language codes (e.g. <c>en-us</c>).</summary>
    public IReadOnlyCollection<string> Languages => _languages.Keys;

    /// <summary>Plan 1461: the keys one language holds itself (no fallback); empty when the language is unknown.</summary>
    public IEnumerable<string> Keys(string languageCode) =>
        _languages.TryGetValue(languageCode, out var m) ? m.Keys : Array.Empty<string>();

    /// <summary>Number of keys in a language, or 0 if unknown.</summary>
    public int KeyCount(string languageCode) =>
        _languages.TryGetValue(languageCode, out var m) ? m.Count : 0;

    /// <summary>
    /// Load from config text. Expects outer <c>Localization { lang { key = value } }</c>.
    /// Escapes applied on load: <c>\n</c>, <c>\t</c>, <c>\"</c>, <c>\\</c>, <c>\uXXXX</c>.
    /// </summary>
    public static LocalizationDictionary Load(string text)
    {
        Guard.ThrowIfNull(text);
        var result = ConfigParser.Parse(text);
        if (!result.Success || result.File is null)
            throw new InvalidOperationException(
                "Config parse failed: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));

        return Load(result.File);
    }

    /// <summary>Load from an already-parsed config tree.</summary>
    public static LocalizationDictionary Load(ConfigFile file)
    {
        Guard.ThrowIfNull(file);
        ConfigNode? root = null;
        foreach (var n in file.Nodes)
        {
            if (string.Equals(n.Name, "Localization", StringComparison.OrdinalIgnoreCase))
            {
                root = n;
                break;
            }
        }

        if (root is null)
            throw new InvalidOperationException("No Localization root node found.");

        var langs = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var langNode in root.Nodes)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in langNode.Pairs)
            {
                // Last duplicate key wins (rare)
                map[pair.Key] = Decode(pair.Value);
            }

            langs[langNode.Name] = map;
        }

        return new LocalizationDictionary(langs);
    }

    /// <summary>
    /// Plan 625: the dictionary of every <c>Localization</c> node in the database (the install's <c>dictionary.cfg</c> and the files a mod adds), merged: a key a later file repeats
    /// replaces the earlier value, as a repeated key inside one file does. Throws when the database has no <c>Localization</c> node.
    /// </summary>
    public static LocalizationDictionary FromDatabase(Periapsis.Data.Content.ConfigDatabase database)
    {
        Guard.ThrowIfNull(database);
        var langs = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var roots = 0;
        foreach (var file in database.CatalogueFiles)
        {
            foreach (var root in file.File!.Nodes)
            {
                if (!string.Equals(root.Name, "Localization", StringComparison.OrdinalIgnoreCase))
                    continue;
                roots++;
                foreach (var langNode in root.Nodes)
                {
                    if (!langs.TryGetValue(langNode.Name, out var map))
                        langs[langNode.Name] = map = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var pair in langNode.Pairs)
                        map[pair.Key] = Decode(pair.Value);
                }
            }
        }

        if (roots == 0)
            throw new InvalidOperationException("No Localization root node found.");
        return new LocalizationDictionary(langs.ToDictionary(kv => kv.Key, kv => (IReadOnlyDictionary<string, string>)kv.Value, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Look up a raw (already unescaped) dictionary value.
    /// Missing language or key → <c>found = false</c>, returns the key as fallback text.
    /// </summary>
    public bool TryLookup(string languageCode, string key, out string value)
    {
        Guard.ThrowIfNull(key);
        if (Find(languageCode, key) is { } v)
        {
            value = v;
            return true;
        }

        value = key;
        return false;
    }

    /// <summary>Lookup or null if missing (does not return the key).</summary>
    public string? Lookup(string languageCode, string key)
    {
        Guard.ThrowIfNull(key);
        return Find(languageCode, key);
    }

    /// <summary>Plan 1461: the language every text is the source of, and the one a missing key falls back to.</summary>
    public const string SourceLanguage = "en-us";

    private static volatile string _activeLanguage = SourceLanguage;
    private static volatile string? _languageOverride;

    /// <summary>
    /// Plan 1461: the language the game and mod text is read in: the install's own (<see cref="DetectInstallLanguage"/>) unless <see cref="LanguageOverride"/> or
    /// <c>PERIAPSIS_LANGUAGE</c> names another. Every lookup of game or mod text names this, and falls back per key to <see cref="SourceLanguage"/>, then to the raw text.
    /// </summary>
    public static string ActiveLanguage
    {
        get => _activeLanguage;
        set => _activeLanguage = string.IsNullOrWhiteSpace(value) ? SourceLanguage : value.Trim().ToLowerInvariant();
    }

    /// <summary>Plan 1461: a language forced for a check (the harness <c>-language</c> argument); null = none.</summary>
    public static string? LanguageOverride
    {
        get => _languageOverride;
        set => _languageOverride = string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
    }

    /// <summary>
    /// Plan 1461: the language block name of the install's stock <c>GameData/Squad/Localization/dictionary.cfg</c> (the store install holds only the language the player picked),
    /// or null when that file or block is missing.
    /// </summary>
    public static string? DetectInstallLanguage(Periapsis.Data.Content.ConfigDatabase database)
    {
        Guard.ThrowIfNull(database);
        foreach (var file in database.CatalogueFiles)
        {
            if (!file.RelativePath.StartsWith("Squad/Localization/", StringComparison.OrdinalIgnoreCase)
                || !file.RelativePath.EndsWith("dictionary.cfg", StringComparison.OrdinalIgnoreCase))
                continue;
            foreach (var root in file.File!.Nodes)
            {
                if (!string.Equals(root.Name, "Localization", StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (var langNode in root.Nodes)
                    return langNode.Name.ToLowerInvariant();
            }
        }

        return null;
    }

    /// <summary>
    /// Plan 1461: the same answer read from the one file without parsing it (the start menu needs the language before the install's data loads): the first bare name line
    /// inside <c>Localization { ... }</c> of <c>GameData/Squad/Localization/dictionary.cfg</c>.
    /// </summary>
    public static string? DetectInstallLanguage(string installRoot)
    {
        var path = Path.Combine(installRoot, "GameData", "Squad", "Localization", "dictionary.cfg");
        if (!File.Exists(path))
            return null;
        foreach (var line in File.ReadLines(path))
        {
            var t = line.Trim();
            if (t.Length == 0 || t.StartsWith("//", StringComparison.Ordinal) || t == "{" || t.Equals("Localization", StringComparison.OrdinalIgnoreCase))
                continue;
            return t.Contains('=') || t.Contains('{') || t.Contains('}') ? null : t.ToLowerInvariant();
        }

        return null;
    }

    /// <summary>Plan 1461: <see cref="ActiveLanguage"/> from the override, the environment, then the install's dictionary file; returns it.</summary>
    public static string SelectActiveLanguage(string installRoot)
    {
        ActiveLanguage = _languageOverride ?? Environment.GetEnvironmentVariable("PERIAPSIS_LANGUAGE") ?? DetectInstallLanguage(installRoot) ?? SourceLanguage;
        return ActiveLanguage;
    }

    /// <summary>Plan 1461: sets <see cref="ActiveLanguage"/> from the override, the environment, then the install; returns it.</summary>
    public static string SelectActiveLanguage(Periapsis.Data.Content.ConfigDatabase database)
    {
        var chosen = _languageOverride
            ?? Environment.GetEnvironmentVariable("PERIAPSIS_LANGUAGE")
            ?? DetectInstallLanguage(database);
        ActiveLanguage = chosen ?? SourceLanguage;
        return ActiveLanguage;
    }

    /// <summary>Per key: <paramref name="languageCode"/>, then <see cref="SourceLanguage"/>; null when neither holds it.</summary>
    private string? Find(string languageCode, string key)
    {
        if (_languages.TryGetValue(languageCode, out var map) && map.TryGetValue(key, out var v))
            return v;
        if (!string.Equals(languageCode, SourceLanguage, StringComparison.OrdinalIgnoreCase)
            && _languages.TryGetValue(SourceLanguage, out var source) && source.TryGetValue(key, out var s))
            return s;
        return null;
    }

    /// <summary>
    /// Positional format: <c>&lt;&lt;1&gt;&gt;</c> → <paramref name="args"/>[0], etc. (1-based).
    /// Grammar tags like <c>&lt;&lt;g:2,1&gt;&gt;</c> are left unchanged.
    /// Missing argument index → leave the placeholder unchanged.
    /// </summary>
    public static string Format(string template, params string[] args)
    {
        Guard.ThrowIfNull(template);
        args ??= Array.Empty<string>();
        return PositionalPlaceholder.Replace(template, m =>
        {
            if (!int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var oneBased))
                return m.Value;
            var idx = oneBased - 1;
            if (idx < 0 || idx >= args.Length)
                return m.Value; // leave placeholder
            return args[idx] ?? "";
        });
    }

    /// <summary>
    /// If <paramref name="valueOrAutoLoc"/> looks like <c>#autoLOC_…</c>, look it up then format.
    /// Otherwise treat as a plain template (format with args if any).
    /// Missing autoLOC → returns the key (unformatted args not applied to key fallback).
    /// </summary>
    public string Resolve(string languageCode, string valueOrAutoLoc, params string[] args)
    {
        Guard.ThrowIfNull(valueOrAutoLoc);
        args ??= Array.Empty<string>();

        string template;
        if (IsAutoLocReference(valueOrAutoLoc))
        {
            if (!TryLookup(languageCode, valueOrAutoLoc, out var found) || !KeyExists(languageCode, valueOrAutoLoc))
                return valueOrAutoLoc; // missing key policy: return key itself
            template = found;
        }
        else
        {
            template = valueOrAutoLoc;
        }

        return args.Length == 0 ? template : Format(template, args);
    }

    private static volatile LocalizationDictionary? _ambient;

    /// <summary>
    /// Plan 485: the install's own dictionary, set when a game's data is read (<c>BootstrapData</c>, <c>FlightSessionBootstrap</c>), so a label read straight from a part config
    /// (<c>startEventGUIName</c>, <c>actionGUIName</c>, ...) is resolved where it is read and no <c>#autoLOC_</c> key reaches the interface.
    /// </summary>
    public static LocalizationDictionary? Ambient
    {
        get => _ambient;
        set => _ambient = value;
    }

    /// <summary>
    /// Plan 485: <paramref name="raw"/> as the interface may show it. A plain text is returned as it is; a <c>#autoLOC_</c> key is resolved through <see cref="Ambient"/> (the language <c>en-us</c>);
    /// a key the dictionary does not hold gives null (the caller's own fallback applies: never the raw key).
    /// </summary>
    public static string? GuiText(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var text = raw.Trim();
        if (!text.StartsWith('#') && !text.StartsWith("autoLOC", StringComparison.OrdinalIgnoreCase))
            return text;
        var key = text.StartsWith('#') ? text : "#" + text;
        if (_ambient is { } dictionary && IsAutoLocReference(key) && dictionary.KeyExists(ActiveLanguage, key) && dictionary.Resolve(ActiveLanguage, key) is { Length: > 0 } resolved)
            return resolved;
        return null;
    }

    public bool KeyExists(string languageCode, string key) => Find(languageCode, key) is not null;

    /// <summary>True if the string is a stock-style <c>#autoLOC_…</c> reference.</summary>
    public static bool IsAutoLocReference(string value) =>
        !string.IsNullOrEmpty(value) && AutoLocRef.IsMatch(value.Trim());

    /// <summary>
    /// A dictionary value as the text a caller gets: the escapes expanded (<see cref="Unescape"/>) and the corner brackets U+FF62 and U+FF63 written as
    /// braces. A localisation file cannot hold braces (the config reader takes them for node edges), so a mod that formats a looked-up text with a
    /// composite format writes its placeholder with corner brackets (FAR's flight window: <c>Reynolds: ｢0:E2｣</c>, formatted by the mod with the number)
    /// and the localiser gives the braces back [P: the mod's own file and its code, which holds no corner bracket and formats the text it is given;
    /// shown raw as "Reynolds: ｢0:E2｣" before this].
    /// </summary>
    internal static string Decode(string raw)
    {
        var text = Unescape(raw);
        return string.IsNullOrEmpty(text) || (text.IndexOf('｢') < 0 && text.IndexOf('｣') < 0) ? text : text.Replace('｢', '{').Replace('｣', '}');
    }

    /// <summary>
    /// Expand dictionary escapes (docs/01 §4.4): <c>\n \t \" \\ \uXXXX</c>.
    /// Unknown escapes keep the backslash+char literally (except we consume one char after \).
    /// </summary>
    public static string Unescape(string raw)
    {
        if (string.IsNullOrEmpty(raw) || raw.IndexOf('\\') < 0)
            return raw;

        var sb = new StringBuilder(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            var c = raw[i];
            if (c != '\\' || i + 1 >= raw.Length)
            {
                sb.Append(c);
                continue;
            }

            var n = raw[++i];
            switch (n)
            {
                case 'n':
                    sb.Append('\n');
                    break;
                case 't':
                    sb.Append('\t');
                    break;
                case '"':
                    sb.Append('"');
                    break;
                case '\\':
                    sb.Append('\\');
                    break;
                case 'u' when i + 4 < raw.Length
                              && IsHex(raw[i + 1]) && IsHex(raw[i + 2])
                              && IsHex(raw[i + 3]) && IsHex(raw[i + 4]):
                {
                    var hex = raw.Substring(i + 1, 4);
                    if (int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var cp))
                    {
                        sb.Append((char)cp);
                        i += 4;
                    }
                    else
                    {
                        sb.Append('\\');
                        sb.Append('u');
                    }

                    break;
                }
                default:
                    // Unresolved (e.g. \c): keep backslash + char
                    sb.Append('\\');
                    sb.Append(n);
                    break;
            }
        }

        return sb.ToString();
    }

    private static bool IsHex(char c) =>
        (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
}
