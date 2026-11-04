// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Localization;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1471: how many listed parts show their internal name for a title (the census on a modded copy, <c>PERIAPSIS_MOD_CORPUS</c>), and the key forms a mod's title may take.</summary>
public class PartTitleCensusTests
{
    private readonly ITestOutputHelper _output;

    public PartTitleCensusTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void Mod_title_key_with_a_hyphen_resolves()
    {
        var dict = LocalizationDictionary.Load("Localization\n{\n\ten-us\n\t{\n\t\t#LOC_ReStock_engine-125-pug_title = Pug Engine\n\t}\n}");
        var part = PartDefinition.Parse("PART\n{\n\tname = restock-engine-125-pug\n\ttitle = #LOC_ReStock_engine-125-pug_title\n\tmass = 1\n}");
        Assert.Equal("Pug Engine", PartNameResolver.ResolveDisplayName(part, dict));
    }

    [Fact]
    public void Mod_title_key_with_a_dot_or_colon_and_other_marks_resolves()
    {
        var dict = LocalizationDictionary.Load("Localization\n{\n\ten-us\n\t{\n\t\t#LOC_x.y:z_title = Odd Key\n\t}\n}");
        var part = PartDefinition.Parse("PART\n{\n\tname = odd\n\ttitle = #LOC_x.y:z_title\n\tmass = 1\n}");
        Assert.Equal("Odd Key", PartNameResolver.ResolveDisplayName(part, dict));
    }

    [Fact]
    public void Title_key_missing_from_the_dictionary_never_shows_the_key_or_the_name_when_a_title_remains()
    {
        var part = PartDefinition.Parse("PART\n{\n\tname = x-part\n\ttitle = #LOC_missing_title\n\tmass = 1\n}");
        Assert.Equal("x-part", PartNameResolver.ResolveDisplayName(part, null));
    }

    /// <summary>The census: listed parts whose display name is the part's own <c>name</c> (a title that is missing, or a key the dictionary does not hold).</summary>
    [Fact]
    public void Census_raw_names_of_the_modded_copy()
    {
        var root = Environment.GetEnvironmentVariable("PERIAPSIS_MOD_CORPUS");
        if (root is null || !Directory.Exists(Path.Combine(root, "GameData")))
            return;
        var database = ConfigDatabase.ForInstall(root);
        var dictionary = LocalizationDictionary.FromDatabase(database);
        LocalizationDictionary.SelectActiveLanguage(database);
        var (catalogue, _) = PartCatalogue.FromDatabase(database);
        var listed = catalogue.ListedParts;
        var raw = listed.Where(p => PartNameResolver.ResolveDisplayName(p, dictionary) == p.Name).ToList();
        _output.WriteLine($"listed parts {listed.Count}; showing a raw name {raw.Count}");
        var oldKey = new System.Text.RegularExpressions.Regex(@"^#(?:auto)?LOC_\w+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        var wasRaw = listed.Count(p => p.Title is { Length: > 0 } t && t[0] == '#' && !oldKey.IsMatch(t) && dictionary.KeyExists(LocalizationDictionary.ActiveLanguage, t));
        _output.WriteLine($"raw names before the key-form fix (a '#' title the old pattern refused, found in the dictionary): {wasRaw} of {listed.Count}");
        foreach (var g in listed.Where(p => int.TryParse(p.Category, out _)).GroupBy(p => "category " + p.Category + " -> " + PartCatalogueQuery.CategoryOf(p)))
            _output.WriteLine($"numeric categories {g.Key}: {g.Count()}");
        if (catalogue.TryGet("restock-engine-125-pug", out var pug))
            _output.WriteLine($"restock-engine-125-pug: title '{pug.Title}' shows '{PartNameResolver.ResolveDisplayName(pug, dictionary)}', origin '{pug.Origin}'");
        var propulsion = listed.Where(p => p.Category == "Propulsion").ToList();
        var engines = propulsion.Where(p => PartCatalogueQuery.CategoryOf(p) == "Engine").ToList();
        _output.WriteLine($"category Propulsion {propulsion.Count} of {listed.Count}; listed as Engine now (was FuelTank) {engines.Count}: {string.Join(", ", engines.Select(p => p.Name))}");
        foreach (var group in raw.GroupBy(p => p.Title is null ? "(no title)" : p.Title.StartsWith('#') ? "(key not in dictionary)" : "(other)"))
            _output.WriteLine($"  {group.Key}: {group.Count()}; first: {string.Join(", ", group.Take(8).Select(p => p.Name + " [" + p.Title + "]"))}");
    }
}
