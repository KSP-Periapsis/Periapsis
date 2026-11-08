// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Contracts.Config;
using Periapsis.Sim.Contracts.Config.Expressions;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1572: SCANsat's three contract types (<c>SCAN_Trivial</c>, <c>SCAN_Significant</c>, <c>SCAN_Exceptional</c>) in a career like the owner's (home orbit reached, both moons landed on, the SCANsat parts unlocked): they must be offered.
/// </summary>
[Trait("Tier", "Install")]
public class ConfigContractScansatOfferTests
{
    private readonly ITestOutputHelper _output;

    public ConfigContractScansatOfferTests(ITestOutputHelper output) => _output = output;

    private static readonly string[] ScansatParts =
    {
        "scansat-radar-poseidon-3b-1", "scansat-multi-modis-1", "scansat-sar-paz-1", "scansat-multi-abi-1", "scansat-resources-crism-1", "scansat-recon-ikonos-1",
    };

    private static ContractFixture Career(ConfigContractSet set, double coverage = 10.0)
    {
        var f = new ContractFixture(tune: t => { t.OfferTarget = 40; t.MinimumOffers = 3; }).WithProgress("Space", "Orbit:Kerbin", "Land:Mun", "Land:Minmus");
        f.Engine.HomeBody = "Kerbin";
        f.Engine.World = () => new ContractWorldInfo(ConfigWorld.Fake().Bodies, Array.Empty<ContractTestPart>(), _ => true, n => n, null);
        f.Engine.ConfigContracts = new Lazy<ConfigContractSet?>(() => set);
        f.Engine.ConfigWorldProvider = () =>
        {
            var world = ConfigWorld.Fake(3);
            world.PartUnlocked = name => ScansatParts.Contains(name, StringComparer.Ordinal);
            world.ScanCoverage = (body, bits) => coverage;
            return world;
        };
        return f;
    }

    [InstallFact]
    public void Scansat_trivial_is_made_whichever_combination_the_pick_starts_at()
    {
        if (ConfigContractCorpusTests.Read() is not { } set || set.Find("SCAN_Trivial") is null)
            return;
        var skips = new List<string>();
        var made = 0;
        for (var i = 0; i < 40; i++)
        {
            var f = Career(set);
            f.Engine.Book.NextId += i * 7;
            if (f.Engine.OfferConfigured("SCAN_Trivial", f.Ut, out var skip) is not null)
                made++;
            else
                skips.Add(skip ?? "?");
        }
        _output.WriteLine($"made {made} of 40; skips: " + string.Join(" | ", skips));
        Assert.Equal(40, made);
    }

    /// <summary>Only the scan types whose part is unlocked can be offered: with one part unlocked the contract is for that scan type, whatever combination the pick started at.</summary>
    [InstallFact]
    public void Scansat_trivial_with_one_part_unlocked_asks_for_that_scan_type()
    {
        if (ConfigContractCorpusTests.Read() is not { } set || set.Find("SCAN_Trivial") is null)
            return;
        for (var i = 0; i < 12; i++)
        {
            var f = Career(set);
            f.Engine.ConfigWorldProvider = () =>
            {
                var world = ConfigWorld.Fake(3);
                world.PartUnlocked = name => name == "scansat-sar-paz-1";
                world.ScanCoverage = (body, bits) => 10.0;
                return world;
            };
            f.Engine.Book.NextId += i * 13;
            var offer = f.Engine.OfferConfigured("SCAN_Trivial", f.Ut, out var skip);
            Assert.True(offer is not null, skip);
            Assert.Contains(offer!.Config!.Values, kv => kv.Key.EndsWith("|scanString1", StringComparison.Ordinal) && kv.Value?.ToString() == "AltimetryHiRes");
        }
    }

    [InstallFact]
    public void Scansat_significant_and_exceptional_are_made_once_their_bodies_qualify()
    {
        if (ConfigContractCorpusTests.Read() is not { } set || set.Find("SCAN_Trivial") is null)
            return;
        foreach (var name in new[] { "SCAN_Significant", "SCAN_Exceptional" })
        {
            var f = Career(set);
            f.WithProgress("Orbit:Duna"); // one body that is neither home nor its moon, orbited
            var skips = new List<string>();
            var made = 0;
            for (var i = 0; i < 20; i++)
            {
                f.Engine.Book.NextId += 5;
                if (f.Engine.OfferConfigured(name, f.Ut, out var skip) is { } offer)
                {
                    made++;
                    f.Engine.Book.Contracts.Remove(offer);
                }
                else
                    skips.Add(skip ?? "?");
            }
            _output.WriteLine($"{name}: made {made} of 20; skips: " + string.Join(" | ", skips.Distinct()));
            Assert.Equal(20, made);
        }
    }

    /// <summary>
    /// Plan 1586: the same career, but wired the way the game's session wires it (<c>FlightSessionBootstrap</c>: the install's <c>ConfigDatabase.ForInstall</c> for the packs and the localization dictionary,
    /// <c>ContractTexts</c> over it, <c>ConfigWorld.Localize = ContractTexts.Template</c>), so a text that stays unresolved with the real dictionary shows here.
    /// </summary>
    [InstallFact]
    public void Scansat_is_offered_with_the_sessions_real_localizer_and_its_texts_are_filled_in()
    {
        var root = Periapsis.Data.Tests.KspCorpus.RealInstallRoot;
        if (root is null)
            return;
        var database = Periapsis.Data.Content.ConfigDatabase.ForInstall(root);
        if (ConfigContractLoader.Load(database) is not { } set || set.Find("SCAN_Trivial") is null)
            return;
        var dictionary = Periapsis.Data.Localization.LocalizationDictionary.FromDatabase(database);
        Periapsis.Data.Localization.LocalizationDictionary.SelectActiveLanguage(database);
        var texts = new ContractTexts(dictionary);
        foreach (var name in new[] { "SCAN_Trivial", "SCAN_Significant", "SCAN_Exceptional" })
        {
            var f = Career(set);
            f.WithProgress("Orbit:Duna");
            var baseProvider = f.Engine.ConfigWorldProvider!;
            f.Engine.ConfigWorldProvider = () =>
            {
                var world = baseProvider() ?? throw new InvalidOperationException("no world");
                world.Localize = key => texts.Template(key);
                return world;
            };
            var skips = new List<string>();
            var made = 0;
            for (var i = 0; i < 20; i++)
            {
                f.Engine.Book.NextId += 5;
                if (f.Engine.OfferConfigured(name, f.Ut, out var skip) is { } offer)
                {
                    made++;
                    foreach (var shown in new[] { offer.TitleKey, offer.SynopsisKey, offer.CompleteKey })
                        Assert.DoesNotMatch(@"@/?[A-Za-z_]", shown);
                    if (made == 1)
                        _output.WriteLine($"{name}: {offer.TitleKey} | {offer.SynopsisKey}");
                    f.Engine.Book.Contracts.Remove(offer);
                }
                else
                    skips.Add(skip ?? "?");
            }
            _output.WriteLine($"{name}: made {made} of 20; skips: " + string.Join(" | ", skips.Distinct()));
            Assert.Equal(20, made);
        }
    }

    /// <summary>Plan 1572: SCANsat names its parts unquoted, hyphens and all.</summary>
    [Fact]
    public void A_bare_word_with_hyphens_is_one_word_and_a_subtraction_stays_one()
    {
        var world = ConfigWorld.Fake();
        var context = new ExprContext(world);
        Assert.Equal("scansat-radar-poseidon-3b-1", ExprValues.Text(ExprEvaluator.Eval("scansat-radar-poseidon-3b-1", context)));
        Assert.Equal("scansat-multi-abi-1", ExprValues.Text(ExprEvaluator.Eval("1 == 2 ? scansat-sar-paz-1 : scansat-multi-abi-1", context)));
        Assert.Equal(4.0, ExprEvaluator.Eval("5-1", context));
        Assert.Equal(4.0, ExprEvaluator.Eval("5 - 1", context));
    }
}
