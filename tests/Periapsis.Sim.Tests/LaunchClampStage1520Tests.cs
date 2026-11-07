// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1520: a launch clamp the player places goes into the launch stage (the raw-highest one, displayed "Stage 0"), with the first engines, not a stage of its own.</summary>
public class LaunchClampStage1520Tests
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
        PART { name = clamp
          node_stack_top = 0,1,0,0,1,0
          MODULE { name = LaunchClamp } }
        PART { name = chute
          node_stack_top = 0,1,0,0,1,0
          MODULE { name = ModuleParachute } }
        """;

    private static readonly PartCatalogue Catalogue = PartCatalogue.FromText(Parts);
    private static AttachmentNode Top, Bottom, Side;

    static LaunchClampStage1520Tests()
    {
        Assert.True(AttachmentNode.TryParse("node_stack_top", "0,1,0,0,1,0", out Top));
        Assert.True(AttachmentNode.TryParse("node_stack_bottom", "0,-1,0,0,-1,0", out Bottom));
        Assert.True(AttachmentNode.TryParse("node_attach", "1,0,0,1,0,0", out Side));
    }

    private static string Layout(EditorAssemblyDraft d) =>
        string.Join(" ", d.GetStages().Select(r => r.Index + ":" + string.Join("+", r.Members.Select(m => m.PartName))));

    private static int StageOf(EditorAssemblyDraft d, string id) => d.TryGetEntry(id, out var e) && e.Stage is int s ? s : -1;

    [Fact]
    public void A_clamp_placed_after_the_engine_joins_the_launch_stage()
    {
        var staging = new EditorStaging(Catalogue);
        var d = new EditorAssemblyDraft();
        var pod = d.PlaceRoot("pod");
        staging.Sync(d);
        var tank = d.Attach(pod, Bottom, "tank", Top);
        var engine = d.Attach(tank, Bottom, "engine", Top);
        staging.Sync(d);
        var clamp = d.Attach(tank, Side, "clamp", Top);
        staging.Sync(d);

        var layout = Layout(d);
        Assert.Equal(1, d.StageCount);
        Assert.True(StageOf(d, clamp) == StageOf(d, engine) && StageOf(d, clamp) == d.StageCount - 1, layout);
        Assert.Equal(0, EditorStaging.DisplayNumber(d, StageOf(d, clamp)));
    }

    [Fact]
    public void A_clamp_and_an_engine_placed_in_one_pass_end_in_one_stage()
    {
        var staging = new EditorStaging(Catalogue);
        var d = new EditorAssemblyDraft();
        var pod = d.PlaceRoot("pod");
        staging.Sync(d);
        var tank = d.Attach(pod, Bottom, "tank", Top);
        var clamp = d.Attach(tank, Side, "clamp", Top);
        var engine = d.Attach(tank, Bottom, "engine", Top);
        staging.Sync(d);

        Assert.True(d.StageCount == 1 && StageOf(d, clamp) == StageOf(d, engine), Layout(d));
    }

    [Fact]
    public void A_clamp_placed_before_any_engine_makes_the_launch_stage_the_engine_then_joins()
    {
        var staging = new EditorStaging(Catalogue);
        var d = new EditorAssemblyDraft();
        var pod = d.PlaceRoot("pod");
        staging.Sync(d);
        var tank = d.Attach(pod, Bottom, "tank", Top);
        var clamp = d.Attach(tank, Side, "clamp", Top);
        staging.Sync(d);
        Assert.True(d.StageCount == 1 && StageOf(d, clamp) == 0, Layout(d));
        var engine = d.Attach(tank, Bottom, "engine", Top);
        staging.Sync(d);

        Assert.True(d.StageCount == 1 && StageOf(d, engine) == StageOf(d, clamp), Layout(d));
    }

    [Fact]
    public void A_symmetry_set_of_clamps_goes_into_the_launch_stage_together()
    {
        var staging = new EditorStaging(Catalogue);
        var d = new EditorAssemblyDraft();
        var pod = d.PlaceRoot("pod");
        staging.Sync(d);
        var tank = d.Attach(pod, Bottom, "tank", Top);
        var engine = d.Attach(tank, Bottom, "engine", Top);
        staging.Sync(d);
        var clamps = new[] { d.Attach(tank, Side, "clamp", Top), d.Attach(tank, Side, "clamp", Top), d.Attach(tank, Side, "clamp", Top) };
        d.FormGroup(clamps);
        staging.Sync(d);

        Assert.True(d.StageCount == 1, Layout(d));
        foreach (var c in clamps)
            Assert.Equal(StageOf(d, engine), StageOf(d, c));
    }

    [Fact]
    public void A_parachute_added_after_the_clamp_leaves_the_clamp_in_the_launch_stage()
    {
        var staging = new EditorStaging(Catalogue);
        var d = new EditorAssemblyDraft();
        var pod = d.PlaceRoot("pod");
        staging.Sync(d);
        var tank = d.Attach(pod, Bottom, "tank", Top);
        var engine = d.Attach(tank, Bottom, "engine", Top);
        var clamp = d.Attach(tank, Side, "clamp", Top);
        staging.Sync(d);
        var chute = d.Attach(pod, Side, "chute", Top);
        staging.Sync(d);

        var layout = Layout(d);
        Assert.True(StageOf(d, clamp) == StageOf(d, engine) && StageOf(d, clamp) == d.StageCount - 1, layout);
        Assert.True(StageOf(d, chute) < StageOf(d, clamp), layout);
    }

    [Fact]
    public void A_clamp_beside_only_a_parachute_stage_gets_a_launch_stage_above_it()
    {
        var staging = new EditorStaging(Catalogue);
        var d = new EditorAssemblyDraft();
        var pod = d.PlaceRoot("pod");
        staging.Sync(d);
        var chute = d.Attach(pod, Side, "chute", Top);
        staging.Sync(d);
        var tank = d.Attach(pod, Bottom, "tank", Top);
        var clamp = d.Attach(tank, Side, "clamp", Top);
        staging.Sync(d);

        var layout = Layout(d);
        Assert.True(StageOf(d, clamp) > StageOf(d, chute), layout);
        Assert.Equal(d.StageCount - 1, StageOf(d, clamp));
    }

    [Fact]
    public void A_loaded_craft_keeps_the_stage_its_file_gave_the_clamp()
    {
        var d = new EditorAssemblyDraft();
        var pod = d.PlaceRoot("pod");
        var tank = d.Attach(pod, Bottom, "tank", Top);
        var engine = d.Attach(tank, Bottom, "engine", Top);
        var clamp = d.Attach(tank, Side, "clamp", Top);
        d.AddStage();
        d.AddStage();
        d.AssignStage(engine, 1);
        d.AssignStage(clamp, 0);
        var staging = new EditorStaging(Catalogue);
        staging.Sync(d);

        Assert.Equal(0, StageOf(d, clamp));
        Assert.Equal(1, StageOf(d, engine));
    }

    [Fact]
    public void A_loaded_clamp_without_stage_info_stays_unstaged()
    {
        var d = new EditorAssemblyDraft();
        var pod = d.PlaceRoot("pod");
        var tank = d.Attach(pod, Bottom, "tank", Top);
        var clamp = d.Attach(tank, Side, "clamp", Top);
        var staging = new EditorStaging(Catalogue);
        staging.Sync(d);

        Assert.Equal(-1, StageOf(d, clamp));
        Assert.Equal(0, d.StageCount);
    }
}
