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
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-seethrough</c> scenario (plan 1719, issue #12): a fairing with a probe core attached inside it. Hovering the fairing draws its shell see-through and the probe
/// stays solid; a click through the shell picks the probe up (the fairing is not picked); the probe is moved and put down in the open; the fairing is unchanged (pose, shell,
/// variant). The pointer leaving the fairing makes it solid again. Then the fairing's "Expand" row state is checked (the panels swing apart and fold back, the draft is not
/// changed). Arguments as for <c>editor</c>. Writes <c>harness-editor-seethrough.json</c> and <c>editor-seethrough-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The see-through scenario (plan 1719, <c>EditorCheck.SeeThrough.cs</c>).</summary>
    public const string SeeThroughScenario = "editor-seethrough";

    private bool _seeThroughMode;

    // The probe core is a small part that fits inside the 1.5 m fairing; it is attached to the base's top node, inside the shell.
    private const string SeeThroughPayload = "probeCoreOcto_v2";

    private void AddSeeThroughScript()
    {
        OpenAndWait(CraftFacility.Vab);
        Do(() => Editor.SetUiVisible(false));
        int fairing = -1, payload = -1;
        Vec3 probeBefore = default; // the probe's pose before the pick (the draft's indices change when it leaves the craft)
        Do(() =>
        {
            var tankId = Editor.Draft.PlaceRoot("Rockomax16.BW");
            var baseDef = Editor.Models.Definition(FairingPartName)!;
            var spec = FairingBuildSpec.Read(baseDef) ?? throw new InvalidOperationException("the fairing base has no build spec");
            var shell = new FairingShell(new[] { FairingBuild.FirstSection(spec), new FairingSection(3.0, 1.0), new FairingSection(4.5, 0.8) });
            var tankDef = Editor.Models.Definition("Rockomax16.BW")!;
            var baseId = Editor.Draft.Attach(tankId, NodeNamed(tankDef, "node_stack_top"), FairingPartName, NodeNamed(baseDef, "node_stack_bottom"));
            var settings = Editor.Draft.Entries.First(e => e.EntryId == baseId).LaunchSettings ?? default;
            Editor.Draft.SetLaunchSettings(baseId, settings.WithFairing(shell));
            var probeDef = Editor.Models.Definition(SeeThroughPayload)!;
            Editor.Draft.Attach(baseId, NodeNamed(baseDef, "node_stack_top"), SeeThroughPayload, NodeNamed(probeDef, "node_stack_bottom"));
            Editor.Scene.Rebuild(Editor.Draft);
            fairing = Editor.Draft.Entries.ToList().FindIndex(e => e.EntryId == baseId);
            payload = Editor.Draft.Entries.ToList().FindIndex(e => e.PartName == SeeThroughPayload);
            Check(fairing >= 0 && payload >= 0, "the fairing and the probe core must be on the craft");
            Check(Editor.Placement.SeeThroughEligible(fairing), "the fairing with a shell must be see-through eligible");
            _report["fairingIndex"] = fairing;
            _report["payloadIndex"] = payload;
        });
        // Aim at the probe core's own screen position: the ray meets the shell first, then the probe inside it.
        Do(() =>
        {
            FairingView(Entry(payload).AssemblyPose.Position, 0.6, 4.5);
            FlowCheckInput.Motion(View, ScreenOf(Entry(payload).AssemblyPose.Position));
        });
        Add(() => _stepSeconds > 0.5);
        Do(() =>
        {
            _report["rawTopIsFairing"] = Editor.Placement.RawTopIndexUnderCursor() == fairing;
            Check(Editor.Scene.SeeThroughIndex == fairing, $"hovering the fairing must draw it see-through: {Editor.Scene.SeeThroughIndex}");
            probeBefore = Entry(payload).AssemblyPose.Position;
            var fairingHolder = Editor.Scene.HolderAt(fairing)!;
            var probeHolder = Editor.Scene.HolderAt(payload)!;
            _report["fairingTransparency"] = MaxTransparency(fairingHolder);
            _report["probeTransparency"] = MaxTransparency(probeHolder);
            Check(MaxTransparency(fairingHolder) > 0.5f, "the fairing's meshes must be see-through while hovered");
            Check(MaxTransparency(probeHolder) < 0.01f, "the probe core inside must stay solid");
            Shot("editor-seethrough-1-hover.png");
        });
        // A click through the shell picks up the probe, not the fairing.
        Do(() => FlowCheckInput.Click(View, ScreenOf(Entry(payload).AssemblyPose.Position)));
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var hand = Editor.Placement.DescribeHand();
            _report["handAfterPick"] = hand;
            Check(Editor.Placement.Placing, "a click through the fairing must pick a part up: " + hand);
            Check(hand.Contains(SeeThroughPayload), "the part in hand must be the probe core, not the fairing: " + hand);
            Check(Editor.Draft.Entries.Any(e => e.EntryId == Entry(fairing).EntryId), "the fairing must still be on the craft");
        });
        // The fairing before the move, for the check after the put-down.
        int shellCountBefore = 0;
        Vec3 fairingPoseBefore = default;
        Do(() =>
        {
            var entry = Entry(Editor.Draft.Entries.ToList().FindIndex(e => e.PartName == FairingPartName));
            shellCountBefore = entry.LaunchSettings?.Fairing?.Profile.Count ?? 0;
            fairingPoseBefore = entry.AssemblyPose.Position;
            _report["fairingPoseBefore"] = new[] { fairingPoseBefore.X, fairingPoseBefore.Y, fairingPoseBefore.Z };
        });
        // Move the probe into the open, off the craft, and put it down.
        var open = new Vector2(View.GetVisibleRect().Size.X * 0.82f, View.GetVisibleRect().Size.Y * 0.5f);
        Do(() => FlowCheckInput.Motion(View, open));
        Add(() => _stepSeconds > 0.4);
        Do(() => FlowCheckInput.Click(View, open));
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var probe = Editor.Draft.Entries.Last(e => e.PartName == SeeThroughPayload);
            var moved = (probe.AssemblyPose.Position - probeBefore).Magnitude;
            _report["probeMovedMetres"] = moved;
            Check(!Editor.Placement.Placing, "the put-down must end the hand");
            Check(moved > 0.3, $"the probe core must have moved: {moved:F2} m");
            var fairingNow = Editor.Draft.Entries.First(e => e.PartName == FairingPartName);
            var poseDelta = (fairingNow.AssemblyPose.Position - fairingPoseBefore).Magnitude;
            _report["fairingPoseDelta"] = poseDelta;
            Check(poseDelta < 1e-6, $"the fairing must not move: {poseDelta}");
            Check((fairingNow.LaunchSettings?.Fairing?.Profile.Count ?? -1) == shellCountBefore, "the fairing's shell must not change");
            Shot("editor-seethrough-2-moved.png");
        });
        // The pointer leaves the craft: the fairing is solid again.
        Do(() => FlowCheckInput.Motion(View, new Vector2(60f, 60f)));
        Add(() => _stepSeconds > 0.5);
        Do(() =>
        {
            Check(Editor.Scene.SeeThroughIndex == -1, "the pointer off the craft must put the fairing back solid");
            var fairingEntry = Editor.Draft.Entries.ToList().FindIndex(e => e.PartName == FairingPartName);
            Check(MaxTransparency(Editor.Scene.HolderAt(fairingEntry)!) < 0.01f, "the fairing must be opaque again");
        });
        // Expand (plan 1719): the window row's state, then the panels swing apart and fold back; the draft is not changed.
        Do(() =>
        {
            var fairingEntry = Editor.Draft.Entries.ToList().FindIndex(e => e.PartName == FairingPartName);
            var id = Editor.Draft.Entries[fairingEntry].EntryId;
            var model = PartWindowModel.BuildEditor(Editor.Draft, id, Editor.Models.Definition(FairingPartName)!, FairingPartName);
            var rows = model.Actions.Where(a => a.Id == PartWindowModel.EditorActionFairingExpand).ToList();
            var label = rows.Count == 1 ? rows[0].Label : null;
            _report["expandRowLabel"] = label;
            Check(label == "Expand fairing", "the fairing's window offers Expand fairing");
            var holder = Editor.Scene.HolderAt(fairingEntry)!;
            var shell = FairingShellNodes.Of(holder)!;
            var rest = shell.PanelNodes.Select(n => n.Position).ToArray();
            var restCount = shell.PanelNodes.Count;
            Editor.Scene.SetFairingExpanded(id, true);
            _report["expandedPanels"] = restCount;
            Check(Editor.Scene.IsFairingExpanded(id), "the editor must show the fairing spread open");
            var spread = shell.PanelNodes.Select((n, i) => (n.Position - rest[i]).Length()).Max();
            _report["expandMaxShiftMetres"] = spread;
            Check(spread > 0.2, $"the panels must swing apart: {spread:F3} m");
            FairingView(Entry(fairingEntry).AssemblyPose.Position, 2.5, 11.0);
        });
        Add(() => _stepSeconds > 0.5);
        Do(() => Shot("editor-seethrough-3-expanded.png"));
        Do(() =>
        {
            var fairingEntry = Editor.Draft.Entries.ToList().FindIndex(e => e.PartName == FairingPartName);
            var id = Editor.Draft.Entries[fairingEntry].EntryId;
            Editor.Scene.SetFairingExpanded(id, false);
            var shell = FairingShellNodes.Of(Editor.Scene.HolderAt(fairingEntry)!)!;
            var folded = shell.PanelNodes.All(n => n.Transform.Basis.IsEqualApprox(Basis.Identity));
            Check(!Editor.Scene.IsFairingExpanded(id) && folded, "folding must put every panel back on the shell");
        });
    }

    /// <summary>The screen position of a point of the assembly frame, through the editor camera.</summary>
    private Vector2 ScreenOf(Vec3 point) => Editor.Scene.Camera.UnprojectPosition(Editor.Scene.Frames.ToGodot(point));

    private static AttachmentNode NodeNamed(PartDefinition definition, string key) => definition.GetAttachmentNodes().First(n => n.Key == key);

    /// <summary>The largest transparency of any geometry under a node (0 for an opaque part).</summary>
    private static float MaxTransparency(Node node)
    {
        var max = 0f;
        if (node is GeometryInstance3D geometry)
            max = geometry.Transparency;
        foreach (var child in node.GetChildren())
            max = Math.Max(max, MaxTransparency(child));
        return max;
    }
}
