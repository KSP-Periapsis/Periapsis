// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 755 (<c>-harness editor-fixes -sym633 reattach</c>): the owner's steps through real clicks. Three small tanks in one symmetry set under a big tank: a click on one takes all three (the baseline);
/// the big tank is picked up (the branch comes along), put down again on the pod, and a click on one small tank takes all three again.
/// </summary>
public sealed partial class EditorCheck
{
    private int _reattachBefore;

    private void AddSym755Reattach()
    {
        OpenAndWait(CraftFacility.Vab);
        ResetHangar("mk1pod_v2");
        Place("big", "fuelTank", () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), () => Front);
        Do(() =>
        {
            var draft = Editor.Draft;
            var big = draft.Entries[1];
            var stand = new AttachmentNode("node_attach", 0, 0, 0, 0, 1, 0, null);
            var ids = new System.Collections.Generic.List<string>();
            for (var k = 0; k < 3; k++)
            {
                var angle = k * 2.0 * Math.PI / 3.0;
                var offset = new Vec3(Math.Cos(angle) * 1.2, -0.7, Math.Sin(angle) * 1.2);
                ids.Add(draft.AttachAt(big.EntryId, stand, "fuelTankSmall", stand, new Pose(big.AssemblyPose.Position + offset, Quat.Identity), null));
            }
            draft.FormGroup(ids, EditorSymmetryMethod.Radial);
            Editor.Scene.Rebuild(draft);
            _reattachBefore = draft.Entries.Count;
            Check(_reattachBefore == 5, "the craft must hold the pod, the big tank and three small tanks: " + _reattachBefore);
            Aim(Centre(BoundsOf(2)), Front);
        });
        Add(() => _stepSeconds > 0.6);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(Editor.Placement.Placing && Editor.Draft.Entries.Count == _reattachBefore - 3, $"baseline: a click on one small tank must take the whole set ({Editor.Draft.Entries.Count} left of {_reattachBefore}, placing {Editor.Placement.Placing})");
            Editor.Placement.Cancel();
            Check(Editor.Draft.Entries.Count == _reattachBefore, "baseline: a cancel puts the set back");
            Aim(Centre(BoundsOf(1)) + Editor.Scene.Frames.Up * 0.6, Front);
        });
        Add(() => _stepSeconds > 0.6);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(Editor.Placement.Placing && Editor.Draft.Entries.Count == 1, $"a click on the big tank must lift it with its branch ({Editor.Draft.Entries.Count} left, placing {Editor.Placement.Placing})");
            Aim(NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), Front);
        });
        Add(() => _stepSeconds > 0.6);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var smalls = Editor.Draft.Entries.Where(e => e.PartName == "fuelTankSmall").ToList();
            var gids = smalls.Select(e => e.SymmetryGroupId).Distinct().ToList();
            _fixes["reattach755"] = new { entries = Editor.Draft.Entries.Count, smalls = smalls.Count, groups = gids.Count, members = smalls.Count > 0 ? Editor.Draft.GetGroupMembers(smalls[0].EntryId).Count : 0 };
            Check(Editor.Draft.Entries.Count == _reattachBefore && smalls.Count == 3, $"the branch must be attached again with its three small tanks ({Editor.Draft.Entries.Count} entries)");
            Check(gids.Count == 1 && !string.IsNullOrEmpty(gids[0]) && Editor.Draft.GetGroupMembers(smalls[0].EntryId).Count == 3, "the three small tanks must still be one symmetry set after the re-attach");
            var index = Editor.Draft.Entries.ToList().FindIndex(e => e.EntryId == smalls[0].EntryId);
            Aim(Centre(BoundsOf(index)), Front);
        });
        Add(() => _stepSeconds > 0.6);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(Editor.Placement.Placing && Editor.Draft.Entries.Count == _reattachBefore - 3, $"after the re-attach a click on one small tank must take all three ({Editor.Draft.Entries.Count} left of {_reattachBefore}, placing {Editor.Placement.Placing})");
            Editor.Placement.Cancel();
        });
    }
}
