// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Localization;

namespace Periapsis.Data.Tests;

/// <summary>Plan 1461: the active language and the per-key fallback chain (language, then en-us, then the raw text).</summary>
[Collection("LanguageState")]
public class LanguageFallbackTests
{
    private const string Fixture = """
        Localization
        {
        	en-us
        	{
        		#LOC_a = Hello
        		#LOC_b = Only English
        	}
        	ru
        	{
        		#LOC_a = Privet
        	}
        }
        """;

    [Fact]
    public void A_key_the_language_holds_comes_from_it()
    {
        var dict = LocalizationDictionary.Load(Fixture);
        Assert.Equal("Privet", dict.Resolve("ru", "#LOC_a"));
    }

    [Fact]
    public void A_key_the_language_lacks_falls_back_to_en_us()
    {
        var dict = LocalizationDictionary.Load(Fixture);
        Assert.Equal("Only English", dict.Resolve("ru", "#LOC_b"));
        Assert.True(dict.KeyExists("ru", "#LOC_b"));
    }

    [Fact]
    public void A_key_no_language_holds_stays_raw()
    {
        var dict = LocalizationDictionary.Load(Fixture);
        Assert.Equal("#LOC_zzz", dict.Resolve("ru", "#LOC_zzz"));
        Assert.False(dict.KeyExists("ru", "#LOC_zzz"));
    }

    [Fact]
    public void The_active_language_drives_GuiText()
    {
        var before = LocalizationDictionary.ActiveLanguage;
        var ambient = LocalizationDictionary.Ambient;
        try
        {
            LocalizationDictionary.Ambient = LocalizationDictionary.Load(Fixture);
            LocalizationDictionary.ActiveLanguage = "ru";
            Assert.Equal("Privet", LocalizationDictionary.GuiText("#LOC_a"));
            Assert.Equal("Only English", LocalizationDictionary.GuiText("#LOC_b"));
            LocalizationDictionary.ActiveLanguage = "en-us";
            Assert.Equal("Hello", LocalizationDictionary.GuiText("#LOC_a"));
        }
        finally
        {
            LocalizationDictionary.ActiveLanguage = before;
            LocalizationDictionary.Ambient = ambient;
        }
    }
}
