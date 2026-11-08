// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Craft;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1513: launch clamps (the stock module and the one a part-replacement mod swaps in) are not parts, mass or size to the limits, and still cost.</summary>
public class LaunchClampLimitsTests
{
    private const string Parts = """
        PART
        {
            name = test.clampStock
            cost = 200
            mass = 0.5
            MODULE { name = LaunchClamp }
        }
        PART
        {
            name = test.clampModded
            cost = 300
            mass = 0.5
            MODULE { name = ModuleRestockLaunchClamp }
        }
        PART
        {
            name = test.pod
            cost = 600
            mass = 1
        }
        """;

    private static readonly PartCatalogue Catalogue = PartCatalogue.FromText(Parts);

    private static PartDefinition? Lookup(string name) => Catalogue.TryGet(name, out var d) ? d : null;

    [Theory]
    [InlineData("test.clampStock", true)]
    [InlineData("test.clampModded", true)]
    [InlineData("test.pod", false)]
    public void Both_clamp_module_names_are_recognised(string part, bool clamp)
    {
        Assert.Equal(clamp, LaunchClampData.HasClamp(Lookup(part)));
        Assert.Equal(clamp, PartCostRules.IsLaunchClamp(Lookup(part)!));
        Assert.Equal(clamp, LaunchClampData.TryParse(Lookup(part)!, out _));
    }

    [Fact]
    public void Plan1568_a_mods_girder_name_is_read_beside_its_stretch_dummy()
    {
        var part = PartDefinition.Parse("""
            PART
            {
                name = test.clampGirder
                MODULE
                {
                    name = ModuleRestockLaunchClamp
                    trf_towerStretch_name = obj_stretch
                    trf_towerGirder_name = obj_girder
                    trf_anchor_name = obj_ground
                }
            }
            """);
        Assert.True(LaunchClampData.TryParse(part, out var entry));
        Assert.Equal("obj_stretch", entry.TowerStretchName);
        Assert.Equal("obj_girder", entry.TowerGirderName);
        Assert.True(LaunchClampData.TryParse(Lookup("test.clampStock")!, out var stock));
        Assert.Null(stock.TowerGirderName);
    }

    [Theory]
    [InlineData("test.clampStock")]
    [InlineData("test.clampModded")]
    public void A_clamp_adds_no_part_and_no_mass_to_the_limits_but_its_cost_stays(string clamp)
    {
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot(clamp, 0.5);
        var stats = FacilityLimitRules.OfDraft(draft, Lookup, null);
        Assert.Equal(0, stats.Parts);
        Assert.Equal(0.0, stats.MassTonnes, 9);
        Assert.True(CraftCostRules.OfDraft(draft, Lookup, null).Total > 100.0);
    }

    [Fact]
    public void A_pod_still_counts()
    {
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot("test.pod", 1.0);
        var stats = FacilityLimitRules.OfDraft(draft, Lookup, null);
        Assert.Equal(1, stats.Parts);
        Assert.Equal(1.0, stats.MassTonnes, 9);
    }
}
