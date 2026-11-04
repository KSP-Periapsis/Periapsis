// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Reflection;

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

    private static LocalizationDictionary Build()
    {
        var langs = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var assembly = typeof(OwnText).Assembly;
        foreach (var code in ShippedLanguages)
        {
            using var stream = assembly.GetManifestResourceStream("strings/" + code + ".cfg");
            if (stream is null)
                continue;
            using var reader = new StreamReader(stream);
            var one = LocalizationDictionary.Load(reader.ReadToEnd());
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var language in one.Languages)
                foreach (var key in one.Keys(language))
                    map[key] = one.Lookup(language, key)!;
            langs[code] = map;
        }

        return new LocalizationDictionary(langs);
    }
}
