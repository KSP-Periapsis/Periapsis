// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text.RegularExpressions;
using Periapsis.Data.Localization;

namespace Periapsis.Data.Tests;

/// <summary>Plan 1461: Periapsis's own string table: English is the source, every shipped language holds every key, every key used in code exists.</summary>
[Collection("LanguageState")]
public class OwnTextTests
{
    private static string? RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Periapsis.sln")))
                return dir.FullName;
        return null;
    }

    [Fact]
    public void English_is_the_source_and_not_empty()
    {
        Assert.True(OwnText.Dictionary.KeyCount("en-us") > 50);
        Assert.All(OwnText.Dictionary.Keys("en-us"), k => Assert.StartsWith(OwnText.Prefix, k));
    }

    [Theory]
    [InlineData("zh-cn")]
    [InlineData("es-es")]
    [InlineData("ru")]
    [InlineData("de-de")]
    [InlineData("fr-fr")]
    [InlineData("pt-br")]
    public void Every_language_holds_every_key(string code)
    {
        var english = OwnText.Dictionary.Keys("en-us").ToHashSet();
        var other = OwnText.Dictionary.Keys(code).ToHashSet();
        Assert.Empty(english.Except(other));
        Assert.Empty(other.Except(english));
        foreach (var key in english)
        {
            // the same <<n>> markers in both, so a translation cannot lose a value
            var a = Regex.Matches(OwnText.Dictionary.Lookup("en-us", key)!, @"<<\d+>>").Select(m => m.Value).OrderBy(s => s);
            var b = Regex.Matches(OwnText.Dictionary.Lookup(code, key)!, @"<<\d+>>").Select(m => m.Value).OrderBy(s => s);
            Assert.Equal(a, b);
        }
    }

    [Fact]
    public void A_language_is_read_through_the_active_language_with_english_behind_it()
    {
        var before = LocalizationDictionary.ActiveLanguage;
        try
        {
            LocalizationDictionary.ActiveLanguage = "ja"; // no table: every key falls back to en-us
            Assert.Equal("Continue", OwnText.Get("#PERI_menu_continue"));
            LocalizationDictionary.ActiveLanguage = "ru";
            Assert.NotEqual("Continue", OwnText.Get("#PERI_menu_continue"));
            Assert.Equal("#PERI_nope", OwnText.Get("#PERI_nope"));
        }
        finally
        {
            LocalizationDictionary.ActiveLanguage = before;
        }
    }

    [Fact]
    public void Every_key_the_code_asks_for_is_in_the_table()
    {
        var root = RepoRoot();
        if (root is null)
            return;
        var wanted = new HashSet<string>();
        foreach (var dir in new[] { "godot/Scripts", "sim", "data" })
        {
            var path = Path.Combine(root, dir);
            if (!Directory.Exists(path))
                continue;
            foreach (var file in Directory.EnumerateFiles(path, "*.cs", SearchOption.AllDirectories))
                foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"(#PERI_[A-Za-z0-9_]+)\""))
                    wanted.Add(m.Groups[1].Value);
        }

        Assert.NotEmpty(wanted);
        var have = OwnText.Dictionary.Keys("en-us").ToHashSet();
        Assert.Empty(wanted.Except(have));
        Assert.Empty(have.Except(wanted)); // a key nobody asks for is dead text
    }
}
