// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2115 (<c>-harness editor-fixes -geartwin partwindows</c>): a pinned part window of a part that left the craft closes. A pod, a big tank under it and three small tanks
/// (one Radial set) on the big tank; every part's window is opened and pinned, then parts leave the craft by every path: a click that takes a symmetry set (the partners' windows go,
/// the others stay), a pick-up of the big tank (its branch goes with it), a cancel that puts them back (the windows stay closed: the part was in the hand), a delete (the hand dropped on the
/// parts list), undo and redo, and a clear. Through the real click path; the windows are read from <c>Editor.PartWindows.Windows</c>.
/// </summary>
public sealed partial class EditorCheck
{
    private string[] _pw = Array.Empty<string>();
    private int _pwBefore;

    private HashSet<string> PwOpen() => Editor.PartWindows.Windows.Select(w => w.PartId).ToHashSet();

    private void PwOpenAndPin(params string[] ids)
    {
        foreach (var id in ids)
        {
            // At the right edge: a pinned window over the craft would take the clicks that pick the parts up.
            Editor.PartWindows.Open(id, new Vector2(View.GetVisibleRect().Size.X - 300 + 6 * Array.IndexOf(_pw, id), 60));
            var window = Editor.PartWindows.Find(id);
            Check(window is not null, "the window of " + id + " must open");
            window?.SetPinned(true);
        }
    }

    private void PwExpect(string what, params string[] ids)
    {
        var open = PwOpen();
        var want = ids.ToHashSet();
        Check(open.SetEquals(want), $"{what}: windows open {open.Count} ({string.Join(",", _pw.Select((id, i) => open.Contains(id) ? i.ToString() : "-"))}), expected {want.Count} ({string.Join(",", _pw.Select((id, i) => want.Contains(id) ? i.ToString() : "-"))})");
        _fixes["partwindows-" + what] = open.Count;
    }

    private void AddPartWindows()
    {
        OpenAndWait(CraftFacility.Vab);
        ResetHangar("mk1pod_v2");
        Place("big", "fuelTank", () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), () => Front);
        Do(() =>
        {
            var draft = Editor.Draft;
            var big = draft.Entries[1];
            var stand = new AttachmentNode("node_attach", 0, 0, 0, 0, 1, 0, null);
            var ids = new List<string>();
            for (var k = 0; k < 3; k++)
            {
                var angle = k * 2.0 * Math.PI / 3.0;
                var offset = new Vec3(Math.Cos(angle) * 1.2, -0.7, Math.Sin(angle) * 1.2);
                ids.Add(draft.AttachAt(big.EntryId, stand, "fuelTankSmall", stand, new Pose(big.AssemblyPose.Position + offset, Quat.Identity), null));
            }
            draft.FormGroup(ids, EditorSymmetryMethod.Radial);
            Editor.Scene.Rebuild(draft);
            _pwBefore = draft.Entries.Count;
            Check(_pwBefore == 5, "the craft must hold the pod, the big tank and three small tanks: " + _pwBefore);
            _pw = draft.Entries.Select(e => e.EntryId).ToArray();
            PwOpenAndPin(_pw);
            PwExpect("all-open", _pw);
            Check(Editor.PartWindows.Windows.All(w => w.Pinned), "every window must be pinned");
            Aim(Centre(BoundsOf(2)), Front);
        });
        Add(() => _stepSeconds > 0.6);
        // 1. A click on one small tank takes the whole set: the three windows go, the pod's and the big tank's stay.
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(Editor.Placement.Placing && Editor.Draft.Entries.Count == _pwBefore - 3, $"a click on one small tank must take the set ({Editor.Draft.Entries.Count} left, placing {Editor.Placement.Placing})");
            PwExpect("symmetry-set-picked", _pw[0], _pw[1]);
            Editor.Placement.Cancel();
            Check(Editor.Draft.Entries.Count == _pwBefore, "the cancel puts the set back");
            PwExpect("cancel-keeps-closed", _pw[0], _pw[1]);
            // 2. The big tank with its branch: the pod's window stays, the big tank's and (reopened) the small tanks' go.
            PwOpenAndPin(_pw[2], _pw[3], _pw[4]);
            PwExpect("reopened", _pw);
            Aim(Centre(BoundsOf(1)) + Editor.Scene.Frames.Up * 0.6, Front);
        });
        Add(() => _stepSeconds > 0.6);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(Editor.Placement.Placing && Editor.Draft.Entries.Count == 1, $"a click on the big tank must lift it with its branch ({Editor.Draft.Entries.Count} left)");
            PwExpect("subtree-picked", _pw[0]);
            // 3. Dropped on the parts list: the branch is deleted for good.
            Editor.Placement.Discard();
            Check(!Editor.Placement.Placing && Editor.Draft.Entries.Count == 1, "the discard deletes the branch");
            PwExpect("deleted", _pw[0]);
        });
        // 4. Undo brings the branch back with the same ids; a window pinned on one of them then closes with the redo that deletes it again.
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(Editor.Undo(), "undo must bring the branch back");
            Check(Editor.Draft.Entries.Count == _pwBefore, "undo restores all five parts: " + Editor.Draft.Entries.Count);
            PwExpect("undo-closes-all"); // an undo or redo closes every window (the draft is restored whole)
            PwOpenAndPin(_pw[1], _pw[2]);
            PwExpect("undo-reopened", _pw[1], _pw[2]);
            Check(Editor.Redo(), "redo must delete the branch again");
            PwExpect("redo-closes-all");
            Check(Editor.Undo(), "undo again");
            PwOpenAndPin(_pw[0], _pw[3]);
            PwExpect("before-clear", _pw[0], _pw[3]);
            Editor.Clear();
            PwExpect("clear");
        });
    }
}
