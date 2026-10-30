// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 395: the person outside's speeds and helmet limits, read from the install's part configs.</summary>
[Trait("Tier", "Install")]
public class EvaSuitData395Tests
{
    private readonly ITestOutputHelper _out;
    public EvaSuitData395Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void The_install_declares_the_same_suit_numbers_on_every_person_part_that_has_them()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        var people = catalogue.Parts.Where(p => p.Name.StartsWith("kerbalEVA", System.StringComparison.Ordinal)).ToList();
        var specs = people.Where(p => EvaSuitSpec.TryRead(p, out _)).ToList();
        _out.WriteLine($"{specs.Count} of {people.Count} kerbalEVA* parts carry the KerbalEVA module with every key");
        Assert.True(specs.Count >= 1);

        EvaSuitSpec.TryRead(specs[0], out var first);
        foreach (var part in specs)
        {
            EvaSuitSpec.TryRead(part, out var other);
            Assert.Equal(first, other);
        }

        // The numbers as the part config states them (kerbalEVA.cfg, KerbalEVA module).
        Assert.Equal(0.8, first.WalkSpeed, 9);
        Assert.Equal(0.5, first.StrafeSpeed, 9);
        Assert.Equal(2.2, first.RunSpeed, 9);
        Assert.Equal(0.177, first.HelmetMinSafePressureAtm, 9);
        Assert.Equal(223.0, first.HelmetMinSafeTempK, 9);
        Assert.Equal(333.0, first.HelmetMaxSafeTempK, 9);
        Assert.Equal(0.038, first.HelmetPressureMarginAtm, 9);
        Assert.Equal(10.0, first.HelmetMinTempMarginK, 9);
        Assert.Equal(10.0, first.HelmetMaxTempMarginK, 9);
        Assert.Equal(2.75, first.RunRatio, 9);

        Assert.True(EvaSuitSpec.TryRead(catalogue.Parts, out var viaCatalogue));
        Assert.Equal(first, viaCatalogue);
    }

    [InstallFact]
    public void The_helmet_rules_follow_the_limits_and_their_margins()
    {
        var spec = new EvaSuitSpec(0.8, 0.5, 2.2, 0.177, 223.0, 333.0, 0.038, 10.0, 10.0);
        Assert.True(spec.MayRemoveHelmet(1.0, 288.0));
        Assert.True(spec.MayRemoveHelmet(1.0, null));
        Assert.False(spec.MayRemoveHelmet(0.0, null));
        Assert.False(spec.MayRemoveHelmet(0.2, 288.0));
        Assert.True(spec.MayRemoveHelmet(0.2151, 288.0));
        Assert.False(spec.MayRemoveHelmet(1.0, 230.0));
        Assert.False(spec.MayRemoveHelmet(1.0, 330.0));
        Assert.False(spec.MustWearHelmet(0.2, 288.0));
        Assert.True(spec.MustWearHelmet(0.17, 288.0));
        Assert.True(spec.MustWearHelmet(1.0, 220.0));
        Assert.True(spec.MustWearHelmet(1.0, 340.0));
        Assert.Null(spec.WhyNotRemoveHelmet(1.0, 288.0));
        Assert.Equal("no air", spec.WhyNotRemoveHelmet(0.0, null));
    }
}
