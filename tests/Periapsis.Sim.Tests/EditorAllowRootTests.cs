// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1475: a part whose attachRules allowRoot field is 0 cannot become the root by the Re-root tool.</summary>
public class EditorAllowRootTests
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
 name = gearA
 rescaleFactor = 1
 node_stack_top = 0,0.5,0,0,1,0,1
 attachRules = 1,1,1,1,1,0,0,0
}
";

    private static readonly PartCatalogue Catalogue = PartCatalogue.FromText(Parts);

    private static AttachmentNode Node(string part, string key) => Catalogue.ByName[part].GetAttachmentNodes().First(n => n.Key == key);

    private static PartDefinition? Find(string name) => Catalogue.TryGet(name, out var def) ? def : null;

    [Fact]
    public void Gear_cannot_be_the_new_root_but_the_pod_can_return_to_it()
    {
        var draft = new EditorAssemblyDraft(EditorFacility.VAB);
        var pod = draft.PlaceRoot("podA");
        var gear = draft.Attach(pod, Node("podA", "node_stack_bottom"), "gearA", Node("gearA", "node_stack_top"));

        Assert.Equal(EditorAssemblyDraft.WhyNotFirstPart, draft.WhyNotRoot(gear, Find));
        Assert.False(draft.ReRoot(gear, Find));
        Assert.Equal(pod, draft.RootEntryId);

        // Without the catalogue the rule is not known (the old behaviour), so a gear re-roots.
        Assert.Null(draft.WhyNotRoot(gear));
    }
}
