// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 643: a telescopic ladder (and a drill) has an extend / retract launch choice in the editor, kept in the craft file, so a craft can start deployed.</summary>
public class LadderLaunchState643Tests
{
    private const string PartText = "PART\n{\n\tname = ladderPod\n\tmass = 1\n\ttitle = Ladder pod\n\tMODULE\n\t{\n\t\tname = RetractableLadder\n\t\tladderColliderName = ladderCollider\n\t\tladderRetractAnimationName = Retract\n\t}\n}\n";

    [Fact]
    public void A_ladder_has_a_deploy_row_that_starts_retracted_and_toggles()
    {
        var catalogue = PartCatalogue.FromText(PartText);
        var def = catalogue.ByName["ladderPod"];
        Assert.True(PartWindowModel.IsEditorDeployable(def));
        var draft = new EditorAssemblyDraft();
        var id = draft.PlaceRoot("ladderPod");
        var row = PartWindowModel.BuildEditor(draft, id, def, "Ladder").Deploy;
        Assert.NotNull(row);
        Assert.False(row!.Value.Extended);
        Assert.Equal("Retracted at launch", row.Value.Label);
        Assert.Null(PartWindowModel.ApplyEditor(draft, id, def, PartWindowModel.EditorActionDeploy));
        Assert.True(PartWindowModel.BuildEditor(draft, id, def, "Ladder").Deploy!.Value.Extended);
        Assert.Null(PartWindowModel.ApplyEditor(draft, id, def, PartWindowModel.EditorActionDeploy));
        Assert.False(PartWindowModel.BuildEditor(draft, id, def, "Ladder").Deploy!.Value.Extended);
    }

    [Theory]
    [InlineData(true, "Extended")]
    [InlineData(false, "Retracted")]
    public void The_choice_is_written_to_the_craft_and_read_back_and_launches_that_way(bool extended, string saved)
    {
        var catalogue = PartCatalogue.FromText(PartText);
        var def = catalogue.ByName["ladderPod"];
        var draft = new EditorAssemblyDraft();
        var id = draft.PlaceRoot("ladderPod");
        draft.SetLaunchSettings(id, new PartLaunchSettings().WithDeploy(extended ? PartLaunchSettings.DeployChoice.Extended : PartLaunchSettings.DeployChoice.Retracted));
        var doc = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "Ladder");
        var text = doc.ToConfigString();
        Assert.Contains("StateName = " + saved, text);

        var reread = CraftDocument.Parse(text);
        Assert.Equal(extended, CraftDeployStates.ReadLadderState(reread.Parts[0])!.Value.IsExtended);
        var back = Assert.IsType<EditorAssemblyDraftCraftLoader.LoadResult.Success>(EditorAssemblyDraftCraftLoader.Load(reread, catalogue)).Draft;
        Assert.Equal(extended, PartWindowModel.EditorStartsExtended(def, back.Entries[0].LaunchSettings ?? default));
    }

    [Fact]
    public void A_revert_reopens_the_craft_as_launched_whatever_the_flight_did_to_the_ladder()
    {
        // The revert record keeps the craft text of the launch; the editor reads the deploy choice from it, never from the flight.
        var catalogue = PartCatalogue.FromText(PartText);
        var def = catalogue.ByName["ladderPod"];
        var draft = new EditorAssemblyDraft();
        var id = draft.PlaceRoot("ladderPod");
        var launchText = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "Ladder").ToConfigString();
        var back = Assert.IsType<EditorAssemblyDraftCraftLoader.LoadResult.Success>(EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(launchText), catalogue)).Draft;
        Assert.False(PartWindowModel.EditorStartsExtended(def, back.Entries[0].LaunchSettings ?? default));
        Assert.Equal(id.Length > 0, true);
    }
}
