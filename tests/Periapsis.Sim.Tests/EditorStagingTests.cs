// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 275: the staging rules and the crew manifest of the vessel editor, with hand values.</summary>
public class EditorStagingTests
{
    private const string Parts = @"
PART { name = pod
  MODULE { name = ModuleCommand }
  CrewCapacity = 2 }
PART { name = lab
  CrewCapacity = 3 }
PART { name = tank }
PART { name = engine
  MODULE { name = ModuleEngines } }
PART { name = decoupler
  MODULE { name = ModuleDecouple } }
PART { name = chute
  MODULE { name = ModuleParachute } }
PART { name = panel
  MODULE { name = ModuleDeployableSolarPanel
    animationName = Open } }
";

    private static readonly PartCatalogue Catalogue = PartCatalogue.FromText(Parts);

    private static AttachmentNode Node(string key, double y, double dy)
    {
        Assert.True(AttachmentNode.TryParse(key, $"0,{y},0,0,{dy},0", out var node));
        return node;
    }

    private static readonly AttachmentNode Top = Node("node_stack_top", 1, 1);
    private static readonly AttachmentNode Bottom = Node("node_stack_bottom", -1, -1);

    private static string Stack(EditorAssemblyDraft draft, string parent, string part) => draft.Attach(parent, Bottom, part, Top);

    private static string Layout(EditorAssemblyDraft draft)
    {
        // Stages from the one that fires first (the raw-highest), then the unstaged row, as part names.
        var lines = new List<string>();
        foreach (var row in draft.GetStages())
            lines.Add($"{row.Index}:" + string.Join("+", row.Members.Select(m => m.PartName)));
        lines.Add("u:" + string.Join("+", draft.GetUnstagedEntries().Select(m => m.PartName)));
        return string.Join(" ", lines);
    }

    [Fact]
    public void An_engine_decoupler_chute_stack_is_staged_in_placement_order()
    {
        var staging = new EditorStaging(Catalogue);
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("pod");
        staging.Sync(draft, force: true); // the pod alone: nothing to stage
        var decoupler = Stack(draft, pod, "decoupler");
        var tank = Stack(draft, decoupler, "tank");
        Stack(draft, tank, "engine");
        Assert.True(staging.Sync(draft));
        // The decoupler has no engine directly beneath it (a tank is between), so it takes stage 0 alone; the engine takes stage 1.
        Assert.Equal("1:engine 0:decoupler u:pod+tank", Layout(draft));

        draft.Attach(pod, Top, "chute", Bottom);
        Assert.True(staging.Sync(draft));
        // A chute takes a dedicated stage at the very bottom of the raw sequence (it fires last); every other stage moves up by one.
        Assert.Equal("2:engine 1:decoupler 0:chute u:pod+tank", Layout(draft));
        Assert.Equal("Stage 0 (current)", EditorStaging.Title(draft, 2));
        Assert.Equal("Stage 2", EditorStaging.Title(draft, 0));
    }

    [Fact]
    public void An_engine_below_a_decoupler_lights_before_it_and_a_second_chute_joins_the_first()
    {
        var staging = new EditorStaging(Catalogue);
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("pod");
        staging.Sync(draft, force: true);
        var decoupler = Stack(draft, pod, "decoupler");
        var engine = Stack(draft, decoupler, "engine"); // directly under the decoupler
        draft.Attach(pod, Top, "chute", Bottom);
        Stack(draft, engine, "chute");
        staging.Sync(draft);
        var rows = draft.GetStages(); // raw-highest first
        // Plan 411: the engine below the decoupler is carried by it, so it lights first (raw 2), the decoupler follows (raw 1), both chutes last (raw 0).
        Assert.Equal(3, draft.StageCount);
        Assert.Equal(new[] { "engine" }, rows[0].Members.Select(m => m.PartName));
        Assert.Equal(new[] { "decoupler" }, rows[1].Members.Select(m => m.PartName));
        Assert.Equal(new[] { "chute", "chute" }, rows[2].Members.Select(m => m.PartName));
    }

    [Fact]
    public void A_draft_that_arrives_with_its_parts_counts_as_staged_by_its_file()
    {
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("pod");
        Stack(draft, pod, "engine");
        var staging = new EditorStaging(Catalogue);
        staging.Sync(draft); // seen with its parts: never auto-staged
        Assert.Equal(0, draft.StageCount);
        Assert.Equal("u:pod+engine", Layout(draft));
    }

    [Fact]
    public void A_part_dragged_back_to_unstaged_is_not_staged_again()
    {
        var staging = new EditorStaging(Catalogue);
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("pod");
        staging.Sync(draft, force: true);
        var engine = Stack(draft, pod, "engine");
        staging.Sync(draft);
        Assert.Equal("0:engine u:pod", Layout(draft));
        draft.ClearStage(engine);
        staging.Sync(draft);
        Assert.Equal("0: u:pod+engine", Layout(draft));
    }

    [Fact]
    public void Rows_show_primary_and_secondary_parts_only_and_secondary_ones_are_dimmed()
    {
        var staging = new EditorStaging(Catalogue);
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("pod");
        var tank = Stack(draft, pod, "tank");
        draft.Attach(pod, Top, "panel", Bottom);
        Stack(draft, tank, "engine");
        var shown = staging.FilterShowable(draft.Entries);
        Assert.Equal(new[] { "panel", "engine" }, shown.Select(e => e.PartName));
        Assert.True(staging.IsSecondary(shown[0]));
        Assert.False(staging.IsSecondary(shown[1]));
    }

    [Fact]
    public void A_stage_holding_only_a_solar_panel_stays_through_syncs_and_is_shown()
    {
        var staging = new EditorStaging(Catalogue);
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("pod");
        staging.Sync(draft, force: true);
        var panel = draft.Attach(pod, Top, "panel", Bottom);
        var stage = draft.AddStage();
        EditorStaging.DropPart(draft, panel, stage);
        staging.Sync(draft, force: true);
        staging.Sync(draft);
        Assert.Equal(1, draft.StageCount);
        Assert.Equal("0:panel u:pod", Layout(draft));
        Assert.Equal(new[] { "panel" }, staging.FilterShowable(draft.GetStages()[0].Members).Select(m => m.PartName));
    }

    [Fact]
    public void A_part_the_catalogue_does_not_know_is_kept_and_is_not_dimmed()
    {
        var staging = new EditorStaging(Catalogue);
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot("mystery");
        Assert.Single(staging.FilterShowable(draft.Entries));
        Assert.False(staging.IsSecondary(draft.Entries[0]));
    }

    [Fact]
    public void The_signature_changes_with_the_stages_and_not_without_them()
    {
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("pod");
        var before = EditorStaging.Signature(draft);
        Assert.Equal(before, EditorStaging.Signature(draft));
        draft.AddStage();
        var staged = EditorStaging.Signature(draft);
        Assert.NotEqual(before, staged);
        draft.AssignStage(pod, 0);
        Assert.NotEqual(staged, EditorStaging.Signature(draft));
    }

    [Fact]
    public void The_column_shows_the_stage_that_fires_first_at_the_bottom()
    {
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot("pod");
        draft.AddStage();
        draft.AddStage();
        draft.AddStage();
        Assert.Equal(new[] { 0, 1, 2 }, EditorStaging.ColumnRows(draft).Select(r => r.Index));
        Assert.Equal(0, EditorStaging.DisplayNumber(draft, 2));
        Assert.Equal(2, EditorStaging.DisplayNumber(draft, 0));
    }

    // ---- crew ----------------------------------------------------------------------------------------------------------------------------

    private static CrewRoster Roster() => new(new[]
    {
        new CrewMember("Ada", CrewRole.Pilot, CrewStatus.Available),
        new CrewMember("Bo", CrewRole.Engineer, CrewStatus.Available),
        new CrewMember("Cy", CrewRole.Scientist, CrewStatus.Lost),
        new CrewMember("Di", CrewRole.Pilot, CrewStatus.Assigned),
    });

    [Fact]
    public void A_seat_cycles_default_then_each_eligible_person_then_empty()
    {
        var crew = new EditorCrewAssignment(Roster());
        // Eligible: not lost or missing (Ada, Bo, and Di, whom a save shows aboard); Cy is lost.
        Assert.Equal(new[] { "Ada", "Bo", "Di" }, crew.Eligible());
        Assert.Equal(new[] { "(default)", "(default)" }, crew.SeatsOf(0, 2));
        Assert.Equal("Ada", crew.Cycle(0, 0, 2));
        Assert.Equal("Bo", crew.Cycle(0, 0, 2));
        Assert.Equal("Di", crew.Cycle(0, 0, 2));
        Assert.Equal("(empty)", crew.Cycle(0, 0, 2));
        Assert.Equal("(default)", crew.Cycle(0, 0, 2));
    }

    [Fact]
    public void A_person_seated_elsewhere_is_skipped_by_the_cycle()
    {
        var crew = new EditorCrewAssignment(Roster());
        Assert.True(crew.Choose(0, 0, 2, "Ada"));
        // The second seat offers Bo first: Ada has a seat already.
        Assert.Equal("Bo", crew.Cycle(0, 1, 2));
        Assert.Equal("Di", crew.Cycle(0, 1, 2));
    }

    [Fact]
    public void The_manifest_is_null_until_a_seat_is_chosen_and_leaves_default_and_empty_seats_out()
    {
        var crew = new EditorCrewAssignment(Roster());
        Assert.Null(crew.Manifest());
        crew.SeatsOf(1, 3);
        Assert.Null(crew.Manifest());
        Assert.True(crew.Choose(1, 0, 3, "Bo"));
        Assert.True(crew.Choose(1, 1, 3, "(empty)"));
        var manifest = crew.Manifest()!;
        Assert.Equal(new[] { "Bo" }, manifest[1]);
        crew.Reset();
        Assert.Null(crew.Manifest());
    }

    [Fact]
    public void The_manifest_maps_by_part_index_in_draft_order_and_describes_as_text()
    {
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("pod");
        Stack(draft, pod, "tank");
        draft.Attach(pod, Top, "lab", Bottom);
        var seated = EditorCrewAssignment.SeatedParts(draft, name => PartCrewCapacity.Read(Catalogue.ByName.GetValueOrDefault(name)));
        Assert.Equal(new[] { (0, "pod", 2), (2, "lab", 3) }, seated.Select(s => (s.PartIndex, s.PartName, s.Capacity)));
        var crew = new EditorCrewAssignment(Roster());
        Assert.True(crew.Choose(2, 0, 3, "Ada"));
        Assert.True(crew.Choose(0, 0, 2, "Bo"));
        Assert.Equal("crew pod: Bo\ncrew lab: Ada", EditorCrewAssignment.Describe(crew.Manifest(), draft));
    }

    [Fact]
    public void The_roster_comes_from_the_saves_roster_node_else_the_default()
    {
        var text = "GAME\n{\n  ROSTER\n  {\n    KERBAL\n    {\n      name = Zed\n      type = Crew\n      trait = Pilot\n      state = Available\n    }\n  }\n}\n";
        Assert.Equal(new[] { "Zed" }, EditorCrewAssignment.RosterFromSave(text).Members.Select(m => m.Name));
        Assert.Equal(CrewRoster.DefaultSize, EditorCrewAssignment.RosterFromSave(null).Members.Count);
        Assert.Equal(CrewRoster.DefaultSize, EditorCrewAssignment.RosterFromSave("not a save {").Members.Count);
    }
}
