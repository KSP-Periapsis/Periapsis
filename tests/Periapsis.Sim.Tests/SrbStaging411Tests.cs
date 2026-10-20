// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 411: boosters and engines fire first, each decoupler in a later stage than the engines it carries, outer decouplers before inner.</summary>
public class SrbStaging411Tests
{
    private const string Parts = """
        PART { name = pod
          node_stack_bottom = 0,-1,0,0,-1,0 }
        PART { name = tank
          node_stack_top = 0,1,0,0,1,0
          node_stack_bottom = 0,-1,0,0,-1,0 }
        PART { name = decoupler
          node_stack_top = 0,1,0,0,1,0
          node_stack_bottom = 0,-1,0,0,-1,0
          MODULE { name = ModuleAnchoredDecoupler } }
        PART { name = engine
          node_stack_top = 0,1,0,0,1,0
          MODULE { name = ModuleEngines
            maxThrust = 60 } }
        PART { name = srb
          node_stack_top = 0,1,0,0,1,0
          node_stack_bottom = 0,-1,0,0,-1,0
          MODULE { name = ModuleEngines
            maxThrust = 200
            throttleLocked = True
            allowShutdown = False } }
        """;

    private static readonly PartCatalogue Catalogue = PartCatalogue.FromText(Parts);
    private static AttachmentNode Top, Bottom;
    private static readonly Queue<AttachmentNode> Sides = new();

    static SrbStaging411Tests()
    {
        Assert.True(AttachmentNode.TryParse("node_stack_top", "0,1,0,0,1,0", out Top));
        Assert.True(AttachmentNode.TryParse("node_stack_bottom", "0,-1,0,0,-1,0", out Bottom));
    }

    private static AttachmentNode Side(int i)
    {
        Assert.True(AttachmentNode.TryParse("node_attach", "1,0,0,1,0,0", out var n));
        return n;
    }

    private static string Layout(EditorAssemblyDraft d) =>
        string.Join(" ", d.GetStages().Select(r => r.Index + ":" + string.Join("+", r.Members.Select(m => m.PartName))));

    private static int StageOf(EditorAssemblyDraft d, string id) => d.TryGetEntry(id, out var e) && e.Stage is int s ? s : -1;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Radial_boosters_light_with_the_core_engine_and_their_decouplers_follow(bool syncEachPart)
    {
        var staging = new EditorStaging(Catalogue);
        var d = new EditorAssemblyDraft();
        var pod = d.PlaceRoot("pod");
        staging.Sync(d);
        var tank = d.Attach(pod, Bottom, "tank", Top);
        var core = d.Attach(tank, Bottom, "engine", Top);
        if (syncEachPart) staging.Sync(d);
        var decs = new[] { d.Attach(tank, Side(0), "decoupler", Top), d.Attach(tank, Side(1), "decoupler", Top) };
        d.FormGroup(decs);
        var srbs = decs.Select(x => d.Attach(x, Bottom, "srb", Top)).ToArray();
        d.FormGroup(srbs);
        staging.Sync(d);

        var layout = Layout(d);
        Assert.True(StageOf(d, core) == StageOf(d, srbs[0]), layout);
        Assert.Equal(StageOf(d, srbs[0]), StageOf(d, srbs[1]));
        Assert.True(StageOf(d, srbs[0]) > StageOf(d, decs[0]), "the decoupler fires after the booster it carries");
        Assert.Equal(StageOf(d, decs[0]), StageOf(d, decs[1]));
        Assert.Equal(d.StageCount - 1, StageOf(d, srbs[0]));
    }

    [Fact]
    public void A_stacked_booster_lights_first_and_the_engine_above_its_decoupler_lights_with_it()
    {
        var staging = new EditorStaging(Catalogue);
        var d = new EditorAssemblyDraft();
        var pod = d.PlaceRoot("pod");
        staging.Sync(d);
        var tank = d.Attach(pod, Bottom, "tank", Top);
        var upper = d.Attach(tank, Bottom, "engine", Top);
        var dec = d.Attach(upper, Bottom, "decoupler", Top);
        var lower = d.Attach(dec, Bottom, "srb", Top);
        staging.Sync(d);

        Assert.True(StageOf(d, lower) > StageOf(d, dec));
        Assert.Equal(StageOf(d, upper), StageOf(d, dec));
        Assert.Equal(2, d.StageCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Asparagus_boosters_all_light_first_and_the_outer_decouplers_drop_before_the_inner(bool syncEachPart)
    {
        var staging = new EditorStaging(Catalogue);
        var d = new EditorAssemblyDraft();
        var pod = d.PlaceRoot("pod");
        staging.Sync(d);
        var tank = d.Attach(pod, Bottom, "tank", Top);
        var core = d.Attach(tank, Bottom, "engine", Top);
        var innerDec = d.Attach(tank, Side(0), "decoupler", Top);
        var innerSrb = d.Attach(innerDec, Bottom, "srb", Top);
        if (syncEachPart) staging.Sync(d);
        var outerDec = d.Attach(innerSrb, Side(1), "decoupler", Top);
        var outerSrb = d.Attach(outerDec, Bottom, "srb", Top);
        staging.Sync(d);

        var first = d.StageCount - 1;
        var layout = Layout(d);
        Assert.True(first == StageOf(d, core), layout);
        Assert.Equal(first, StageOf(d, innerSrb));
        Assert.Equal(first, StageOf(d, outerSrb));
        Assert.True(StageOf(d, outerDec) > StageOf(d, innerDec), "outer decoupler fires before the inner");
        Assert.True(StageOf(d, outerDec) < first);
        Assert.Equal(3, d.StageCount);
    }

    [Fact]
    public void A_booster_cfg_reads_the_throttle_lock_and_shutdown_flags()
    {
        Assert.True(Catalogue.TryGet("srb", out var def));
        Assert.True(Periapsis.Sim.Craft.DemoEngineModule.TryParseStockEngine(def!, out var spec));
        Assert.True(spec!.ThrottleLocked);
        Assert.False(spec.AllowShutdown);
        Assert.True(Catalogue.TryGet("engine", out var def2));
        Assert.True(Periapsis.Sim.Craft.DemoEngineModule.TryParseStockEngine(def2!, out var spec2));
        Assert.False(spec2!.ThrottleLocked);
        Assert.True(spec2.AllowShutdown);
    }
}
