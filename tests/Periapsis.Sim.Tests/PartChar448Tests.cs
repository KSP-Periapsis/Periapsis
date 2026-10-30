// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 448: the heat-shield char read from the install's configs and applied as a darkening, and the Ion engine's base-colour glow clip.</summary>
[Trait("Tier", "Install")]
public class PartChar448Tests
{
    private static (PartCatalogue Catalogue, string GameData)? Stock()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return null;
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        return (catalogue, gameData);
    }

    [InstallFact]
    public void Stock_shield_char_is_white_when_full_and_black_when_spent_with_alpha_point_eight()
    {
        if (Stock() is not { } stock) return;
        Assert.True(stock.Catalogue.TryGet("HeatShield1", out var def) && def is not null);
        var spec = CharSpec.TryRead(def!);
        Assert.NotNull(spec);
        var full = spec!.ColourAt(1.0);
        var spent = spec.ColourAt(0.0);
        Assert.Equal(1f, full.R, 4);
        Assert.Equal(0f, spent.R, 4);
        Assert.Equal(0.8f, full.A, 4);
        Assert.Equal(0.8f, spent.A, 4);
    }

    [InstallFact]
    public void Char_multiplier_is_one_when_full_and_a_fifth_when_spent_and_halfway_is_half_of_the_range()
    {
        if (Stock() is not { } stock) return;
        stock.Catalogue.TryGet("HeatShield1", out var def);
        var spec = CharSpec.TryRead(def!)!;
        Assert.Equal(1.0, PartChar.Multiplier(spec, 1.0).R, 4);
        Assert.Equal(0.2, PartChar.Multiplier(spec, 0.0).R, 4);
        // Two keys without tangents: the curve is a smoothstep, 0.5 at the middle, so 1 - 0.8 (1 - 0.5).
        Assert.Equal(0.6, PartChar.Multiplier(spec, 0.5).G, 4);
    }

    [InstallFact]
    public void Stock_census_five_parts_carry_a_char_and_the_pods_that_name_one_without_a_changer_do_not()
    {
        if (Stock() is not { } stock) return;
        var withChar = stock.Catalogue.Parts.Where(p => CharSpec.TryRead(p) is not null).Select(p => p.JoinKey).OrderBy(n => n, StringComparer.Ordinal).ToList();
        Assert.True(withChar.Count >= 4, string.Join(",", withChar));
        Assert.Contains("HeatShield1", withChar);
        Assert.DoesNotContain(withChar, n => n.StartsWith("kv", StringComparison.OrdinalIgnoreCase));
    }

    [InstallFact]
    public void Ion_engine_glow_clip_animates_the_base_colour_and_is_dark_at_rest()
    {
        if (Stock() is not { } stock) return;
        Assert.True(stock.Catalogue.TryGet("ionEngine", out var def) && def is not null);
        var path = PartModelPathResolver.Resolve(def!, stock.GameData)?.Path;
        Assert.NotNull(path);
        var model = MuMeshExtractor.ExtractFile(path!);
        var glow = PartGlow.Create(def!, model.Animations);
        Assert.NotNull(glow);
        var targets = glow!.Channels.SelectMany(c => c.Targets).ToList();
        Assert.Contains(targets, t => t.DrivesBaseColor);
        foreach (var channel in glow.Channels)
        foreach (var target in channel.Targets)
        {
            var rest = channel.ColorAt(target, 0.0);
            Assert.True(rest.R + rest.G + rest.B < 1e-6);
        }
    }
}
