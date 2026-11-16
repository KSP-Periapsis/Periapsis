// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1736: a load of another craft (own or stock) asks first when the craft in the editor has unsaved work. Covers the pure decision
/// (<see cref="EditorUnsavedWork.WouldLoseWork"/>); the dialog itself is the editor head's and is checked in the editor harness.
/// </summary>
public class EditorUnsavedWorkTests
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
    public void An_empty_craft_has_nothing_to_lose_even_when_it_was_never_saved()
    {
        var draft = new EditorAssemblyDraft();
        Assert.False(EditorUnsavedWork.WouldLoseWork(draft, null));
    }

    [Fact]
    public void A_craft_with_parts_that_was_never_saved_asks_before_a_stock_load_replaces_it()
    {
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot("podA");
        Assert.True(EditorUnsavedWork.WouldLoseWork(draft, null));
    }

    [Fact]
    public void A_craft_just_saved_or_loaded_does_not_ask()
    {
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot("podA");
        var saved = draft.CaptureState();
        Assert.False(EditorUnsavedWork.WouldLoseWork(draft, saved));
    }

    [Fact]
    public void A_part_added_after_the_save_is_unsaved_work()
    {
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("podA");
        var saved = draft.CaptureState();
        draft.Attach(pod, Node("podA", "node_stack_bottom"), "tankA", Node("tankA", "node_stack_top"));
        Assert.True(EditorUnsavedWork.WouldLoseWork(draft, saved));
    }

    [Fact]
    public void Undoing_back_to_the_saved_state_is_no_longer_unsaved_work()
    {
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("podA");
        var saved = draft.CaptureState();
        draft.Attach(pod, Node("podA", "node_stack_bottom"), "tankA", Node("tankA", "node_stack_top"));
        draft.RestoreState(saved);
        Assert.False(EditorUnsavedWork.WouldLoseWork(draft, saved));
    }
}
