// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Reflection;
using Periapsis.Data.Mods;

namespace Periapsis.Data.Localization;

/// <summary>
/// Plan 1461: Periapsis's own interface text. The tables are <c>data/Strings/&lt;code&gt;.cfg</c> (embedded), in the shape of a game dictionary
/// (<c>Localization { en-us { #PERI_key = text } }</c>), keys prefixed <c>#PERI_</c>; English is the source. A text is read in
/// <see cref="LocalizationDictionary.ActiveLanguage"/>, per key falling back to <c>en-us</c>, then to the key itself (a missing key is a bug the tests catch).
/// <c>&lt;&lt;1&gt;&gt;</c> marks a value the caller supplies. Numbers and dates are formatted invariant by the caller, never here.
/// </summary>
public static class OwnText
{
    /// <summary>The languages Periapsis ships its own text in (owner, 2026-11-03).</summary>
    public static readonly IReadOnlyList<string> ShippedLanguages = new[] { "en-us", "zh-cn", "es-es", "ru", "de-de", "fr-fr", "pt-br" };

    /// <summary>The key prefix of our own texts, so none collides with a game or mod key.</summary>
    public const string Prefix = "#PERI_";

    private static readonly Lazy<LocalizationDictionary> Table = new(Build);

    /// <summary>The table of every shipped language.</summary>
    public static LocalizationDictionary Dictionary => Table.Value;

    /// <summary>The text of <paramref name="key"/> in the active language, <paramref name="args"/> put at <c>&lt;&lt;1&gt;&gt;</c> and on.</summary>
    public static string Get(string key, params string[] args)
    {
        var text = Dictionary.Lookup(LocalizationDictionary.ActiveLanguage, key);
        if (text is null)
            return key;
        return args.Length == 0 ? text : LocalizationDictionary.Format(text, args);
    }

    /// <summary>
    /// Builds the table of every shipped language. The core's own tables come first (the assembly that holds this class). Then every mod assembly
    /// (<see cref="ModPlugins.Assemblies"/>) adds the keys of its own tables (<c>strings/&lt;code&gt;.cfg</c> embedded in that assembly), plan 1808.
    /// A mod key the core or an earlier mod already names is not replaced: the first table to name a key keeps it, and the tests catch the clash.
    /// </summary>
    private static LocalizationDictionary Build()
    {
        // The language code is the key; the value is that language's key-to-text map, filled below.
        var maps = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var code in ShippedLanguages)
            maps[code] = new Dictionary<string, string>(StringComparer.Ordinal);

        // Step 1: the core's own tables (the assembly that holds this class). A language with no file is simply empty and falls back to English.
        foreach (var code in ShippedLanguages)
            AddTable(typeof(OwnText).Assembly, code, maps[code]);

        // Step 2: every mod assembly may carry its own strings/<code>.cfg per language; its keys join the language's map (never replacing one already named).
        foreach (var assembly in ModPlugins.Assemblies)
            foreach (var code in ShippedLanguages)
                AddTable(assembly, code, maps[code]);

        var langs = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (code, map) in maps)
            langs[code] = map;
        return new LocalizationDictionary(langs);
    }

    /// <summary>
    /// Reads the embedded table of one language from <paramref name="assembly"/> (<c>strings/&lt;code&gt;.cfg</c>) and adds its keys to <paramref name="map"/>.
    /// A key the map already holds keeps its text: the first table to name a key wins, and <c>OwnTextTests</c> catches a clash.
    /// </summary>
    /// <param name="assembly">The assembly that carries the table as an embedded resource (the core, or a mod).</param>
    /// <param name="code">The language code, for example <c>en-us</c>.</param>
    /// <param name="map">The map of that language being built.</param>
    private static void AddTable(Assembly assembly, string code, Dictionary<string, string> map)
    {
        // A missing resource is normal (a mod, or the core, with no table in that language), so it is skipped quietly.
        using var stream = assembly.GetManifestResourceStream("strings/" + code + ".cfg");
        if (stream is null)
            return;
        using var reader = new StreamReader(stream);
        // The shared dictionary reader parses the game's format; the file holds one language, and its keys are copied across.
        var one = LocalizationDictionary.Load(reader.ReadToEnd());
        foreach (var language in one.Languages)
            foreach (var key in one.Keys(language))
                if (!map.ContainsKey(key))
                    map[key] = one.Lookup(language, key)!;
    }
}
