// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 409: the draft counts its own changes, so a head tells "nothing changed" with one compare instead of walking every part each frame.</summary>
public class EditorDraftVersion409Tests
{
    private const string Parts = @"
PART
{
 name = podA
 rescaleFactor = 1
 node_stack_bottom = 0,-0.5,0,0,-1,0,1
 attachRules = 1,1,1,1,0
}
PART
{
 name = tankA
 rescaleFactor = 1
 node_stack_top = 0,1,0,0,1,0,1
 node_stack_bottom = 0,-1,0,0,-1,0,1
 attachRules = 1,1,1,1,0
}
";

    private static readonly PartCatalogue Catalogue = PartCatalogue.FromText(Parts);

    private static AttachmentNode Node(string part, string key) => Catalogue.ByName[part].GetAttachmentNodes().First(n => n.Key == key);

    [Fact]
    public void Version_ChangesWithEveryEdit_AndHoldsStillOtherwise()
    {
        var draft = new EditorAssemblyDraft();
        var v0 = draft.Version;
        Assert.Equal(v0, draft.Version);
        var pod = draft.PlaceRoot("podA");
        var v1 = draft.Version;
        Assert.NotEqual(v0, v1);
        var tank = draft.Attach(pod, Node("podA", "node_stack_bottom"), "tankA", Node("tankA", "node_stack_top"));
        var v2 = draft.Version;
        Assert.NotEqual(v1, v2);
        draft.TranslateSubtree(tank, new Vec3(0, 0.1, 0));
        var v3 = draft.Version;
        Assert.NotEqual(v2, v3);
        draft.AddStage();
        var v4 = draft.Version;
        Assert.NotEqual(v3, v4);
        draft.MissionFlag = "Squad/Flags/default";
        Assert.NotEqual(v4, draft.Version);
        var v5 = draft.Version;
        Assert.Equal(v5, draft.Version);
    }

    [Fact]
    public void MatchesState_FastPathAndSlowPathAgree()
    {
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("podA");
        var tank = draft.Attach(pod, Node("podA", "node_stack_bottom"), "tankA", Node("tankA", "node_stack_top"));
        var state = draft.CaptureState();
        Assert.True(draft.MatchesState(state));
        draft.TranslateSubtree(tank, new Vec3(0, 0.1, 0));
        Assert.False(draft.MatchesState(state));
        // Putting it back is a different version but the same craft: still a match, and then the fast path knows.
        draft.TranslateSubtree(tank, new Vec3(0, -0.1, 0));
        Assert.True(draft.MatchesState(state));
        Assert.True(draft.MatchesState(state));
        draft.RestoreState(state);
        Assert.True(draft.MatchesState(state));
    }

    [Fact]
    public void MatchesState_DifferentDraftIsNotTrustedByVersion()
    {
        var a = new EditorAssemblyDraft();
        a.PlaceRoot("podA");
        var state = a.CaptureState();
        var b = new EditorAssemblyDraft();
        b.PlaceRoot("tankA");
        Assert.False(b.MatchesState(state));
    }
}
