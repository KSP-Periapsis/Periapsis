// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1538: the part grouping of the stage stack is kept per part list; what is lit and burning, and the name sets, are read live, so a reused list never
/// serves a stale row.
/// </summary>
public class StageStackGroupingTests
{
    private const string PartsText = """
        PART
        {
            name = eng
            title = Test Engine
            category = Engine
            mass = 0.001
            MODULE
            {
                name = ModuleEngines
                maxThrust = 250
                atmosphereCurve
                {
                    key = 0 350
                    key = 1 280
                }
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 1.0
                }
            }
        }
        PART
        {
            name = tank
            title = Test Tank
            category = FuelTank
            mass = 0.002
        }
        PART
        {
            name = chute
            title = Test Chute
            category = Utility
            mass = 0.001
        }
        """;

    private static readonly ResourceDefinition Lf = ResourceDefinition.Create("LiquidFuel", 5.0);

    private static readonly IReadOnlyList<CraftAssemblyPart> Parts = new[]
    {
        new CraftAssemblyPart("pod", "tank", new Pose(Vec3.Zero, Quat.Identity), 1.0),
        new CraftAssemblyPart("tankA", "tank", new Pose(Vec3.Zero, Quat.Identity), 1.0, ParentInstanceId: "pod"),
        new CraftAssemblyPart("engA", "eng", new Pose(Vec3.Zero, Quat.Identity), 1.0, Stage: 1, ParentInstanceId: "tankA"),
        new CraftAssemblyPart("engB", "eng", new Pose(Vec3.Zero, Quat.Identity), 1.0, Stage: 1, ParentInstanceId: "tankA"),
        new CraftAssemblyPart("chuteA", "chute", new Pose(Vec3.Zero, Quat.Identity), 1.0, Stage: 0, ParentInstanceId: "pod"),
    };

    private static readonly IReadOnlyDictionary<string, PartDefinition> Catalogue = PartCatalogue.FromText(PartsText).ByName;

    private static HashSet<string> Set(params string[] ids) => new(ids, StringComparer.Ordinal);

    private static IReadOnlyList<StageStackRow> Build(HashSet<string> lit, HashSet<string>? burning, HashSet<string> chutes)
    {
        var inventory = new ResourceInventory(1000, new[] { ResourceTank.Create(Lf, 50, 100, stage: 1, ownerPartInstanceId: "tankA") });
        return StageStack.BuildStageStack(Parts, lit, burning, Catalogue, Set(), chutes, inventory, nextStageToFire: 1);
    }

    [Fact]
    public void A_reused_part_list_follows_the_lit_and_burning_sets()
    {
        var none = Build(Set(), null, Set("chute"));
        var one = Build(Set("engA"), Set("engA"), Set("chute"));
        var both = Build(Set("engA", "engB"), Set("engA"), Set("chute"));

        var stage1 = none.Single(r => r.Stage == 1);
        Assert.Equal(2, stage1.EngineCount);
        Assert.Equal(0, stage1.ActivatedEngineCount);
        Assert.Equal(0, stage1.BurningEngineCount);
        Assert.Equal(1, one.Single(r => r.Stage == 1).ActivatedEngineCount);
        Assert.Equal(1, one.Single(r => r.Stage == 1).BurningEngineCount);
        Assert.Equal(2, both.Single(r => r.Stage == 1).ActivatedEngineCount);
        Assert.Equal(1, both.Single(r => r.Stage == 1).BurningEngineCount);
        // Rows go highest stage first.
        Assert.Equal(new[] { 1, 0 }, both.Select(r => r.Stage).ToArray());
    }

    [Fact]
    public void A_fresh_but_equal_name_set_gives_the_same_rows_and_a_different_one_is_not_served_stale()
    {
        var withChute = Build(Set("engA"), null, Set("chute"));
        var again = Build(Set("engA"), null, Set("chute"));
        var without = Build(Set("engA"), null, Set());

        Assert.Equal(1, withChute.Single(r => r.Stage == 0).ParachuteCount);
        Assert.Equal(1, again.Single(r => r.Stage == 0).ParachuteCount);
        Assert.DoesNotContain(without, r => r.Stage == 0);
    }

    [Fact]
    public void Icon_groups_keep_first_seen_order_within_a_kind_and_sort_by_kind()
    {
        var rows = Build(Set("engA"), null, Set("chute"));

        var engines = rows.Single(r => r.Stage == 1).IconGroups;
        Assert.Equal(2, engines.Count);
        Assert.Equal(EngineIconState.FiredIdle, engines[0].EngineState);
        Assert.Equal(1, engines[0].Count);
        Assert.Equal(EngineIconState.NotFired, engines[1].EngineState);
        Assert.Equal(1, engines[1].Count);
    }
}
