// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-fairing</c> scenario (plan 485): an AE-FF2 base is picked (bare ring in hand, only its top and bottom nodes offered), placed on a tank, and the editor goes into fairing
/// build mode; three sections are added with the mouse and a right click ends the build, keeping the shell. Then the variants are chosen (the panels and the ring change), the build mode is
/// entered again and cancelled at once (the shell stays), and the craft is saved and loaded. Arguments as for <c>editor</c>. Writes <c>harness-editor-fairing.json</c>, <c>editor-fairing-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The fairing build scenario (plan 485, <c>EditorCheck.Fairing.cs</c>).</summary>
    public const string FairingScenario = "editor-fairing";

    private bool _fairingMode;
    private int _fairingIndex;

    // Plan 526: the scenario runs on the AE-FF1.5 base (the one whose mesh was drawn too small).
    private const string FairingPartName = "fairingSize1p5";

    private void AddFairingScript()
    {
        OpenAndWait(CraftFacility.Vab);
        Do(() => Editor.SetUiVisible(false));
        Do(() =>
        {
            Editor.Placement.Pick(Editor.Models.Definition("Rockomax16.BW")!);
            Check(Editor.Draft.Entries.Count == 1, "the tank must go on as the root");
        });
        // The bare ring in hand, over the tank's top node.
        Do(() => Editor.Placement.Pick(Editor.Models.Definition(FairingPartName)!));
        Do(() =>
        {
            Check(Editor.Placement.Placing && !Editor.Placement.FairingBuilding, "the base in hand is not yet building");
            var catalogue = Editor.PartCatalogue;
            var target = NodeWorld(0, "node_stack_top") - NodeLocal(catalogue, FairingPartName, "node_stack_bottom");
            FairingView(NodeWorld(0, "node_stack_top"), 2.0, 9.0);
            _aimTarget = target;
            FlowCheckInput.Motion(View, Editor.Scene.Camera.UnprojectPosition(Editor.Scene.Frames.ToGodot(target)));
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var held = Editor.Scene.InHandHolder!;
            _report["heldHasShell"] = held.GetNodeOrNull<Node3D>(FairingShellNodes.RootNodeName) is not null;
            Check(held.GetNodeOrNull<Node3D>(FairingShellNodes.RootNodeName) is null, "the base in hand must be the bare ring, with no shell");
            var text = Describe(Editor.Draft, Editor.Placement);
            _report["heldHover"] = text;
            Check(text.StartsWith("candidate=0/node_stack_top<-node_stack_bottom"), "the base must mate by its bottom node, not an interstage node: " + text);
            _report["heldMarkers"] = Editor.Scene.NodeMarkers.Count;
            Check(Editor.Scene.NodeMarkers.Count <= 4, "no interstage node may be offered: " + Editor.Scene.NodeMarkers.Count + " markers");
            Shot("editor-fairing-1-held.png");
        });
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            _fairingIndex = Editor.Draft.Entries.Select((e, i) => (e, i)).First(t => t.e.PartName == FairingPartName).i;
            Check(Editor.Placement.FairingBuilding, "placing the base must start the build mode");
            Check(Editor.Draft.Entries[_fairingIndex].LaunchSettings?.Fairing is null, "no shell yet");
            FairingView(Entry(_fairingIndex).AssemblyPose.Position, 2.5, 14.0);
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot("editor-fairing-2-build-start.png"));
        foreach (var (h, r) in new[] { (1.5, 1.25), (3.0, 1.0), (4.5, 0.8) })
        {
            Do(() => FlowCheckInput.Motion(View, Editor.Placement.FairingMode.ScreenOf(h, r)!.Value));
            Add(() => _stepSeconds > 0.3);
            Do(() =>
            {
                var c = Editor.Placement.FairingMode.Candidate;
                _log.Add($"candidate for ({h}, {r}): {c?.Height:F3}, {c?.Radius:F3}");
                Check(c is { } s && Math.Abs(s.Height - (Editor.Placement.FairingMode.Sections[^1].Height + Math.Clamp(h - Editor.Placement.FairingMode.Sections[^1].Height, 0.3, 3.0))) < 0.05, "the preview must follow the cursor's height");
                Shot($"editor-fairing-3-preview-{Editor.Placement.FairingMode.Sections.Count}.png");
            });
            Do(() => FlowCheckInput.Click(View, Editor.Placement.FairingMode.ScreenOf(h, r)!.Value));
            Add(() => _stepSeconds > 0.3);
        }
        Do(() =>
        {
            var sections = Editor.Placement.FairingMode.Sections;
            Check(sections.Count == 4, "three clicks must add three sections: " + sections.Count);
            var shell = Editor.Draft.Entries[_fairingIndex].LaunchSettings?.Fairing;
            Check(shell is { Profile.Count: 4 }, "the draft must hold the four-section shell");
            _report["profile"] = shell?.Profile.Select(p => new[] { p.Height, p.Radius }).ToArray();
            Shot("editor-fairing-4-three-sections.png");
        });
        Do(() => RightClick(Editor.Placement.FairingMode.ScreenOf(5, 3)!.Value));
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            _log.Add($"after right click: entries={Editor.Draft.Entries.Count} index={_fairingIndex} building={Editor.Placement.FairingBuilding} parts={string.Join(",", Editor.Draft.Entries.Select(e => e.PartName + ":" + (e.LaunchSettings?.Fairing?.Profile.Count.ToString() ?? "-")))}");
            Check(Editor.Placement.FairingBuilding, "a right click must step back and keep the build mode (plan 514)");
            var shell = Editor.Draft.Entries[_fairingIndex].LaunchSettings?.Fairing;
            Check(shell is { Profile.Count: 3 } && Editor.Placement.FairingMode.Sections.Count == 3, "the right click must undo the last section only");
            Editor.Placement.EndFairingBuild();
            Check(!Editor.Placement.FairingBuilding, "ending the build keeps the shell");
            Check(Editor.Scene.HolderAt(_fairingIndex)!.GetNodeOrNull<Node3D>(FairingShellNodes.RootNodeName) is not null, "the shell must stay drawn");
            Check(Editor.Scene.HolderAt(_fairingIndex)!.GetNodeOrNull<Node3D>(FairingShellNodes.PreviewNodeName) is null, "the preview must be gone");
            Shot("editor-fairing-5-after-right-click.png");
            DumpMaterials(Editor.Scene.HolderAt(_fairingIndex)!);
        });
        // Re-enter and cancel at once: the shell stays.
        Do(() => Editor.Placement.BeginFairingBuild(Entry(_fairingIndex).EntryId));
        Do(() => Check(Editor.Placement.FairingBuilding, "Build fairing must re-enter the build mode"));
        Do(() => Editor.Placement.EndFairingBuild());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(!Editor.Placement.FairingBuilding && Editor.Draft.Entries[_fairingIndex].LaunchSettings?.Fairing is { Profile.Count: 3 }, "cancelling at once must keep the shell");
            Check(Editor.Scene.HolderAt(_fairingIndex)!.GetNodeOrNull<Node3D>(FairingShellNodes.RootNodeName) is not null, "the old shell must be drawn again");
        });
        // Plan 514: a section pulled in to the axis closes the fairing to a point and ends the build.
        Do(() => Editor.Placement.BeginFairingBuild(Entry(_fairingIndex).EntryId));
        Do(() => FlowCheckInput.Motion(View, Editor.Placement.FairingMode.ScreenOf(1.5, 0.0)!.Value));
        Add(() => _stepSeconds > 0.3);
        Do(() => FlowCheckInput.Click(View, Editor.Placement.FairingMode.ScreenOf(1.5, 0.0)!.Value));
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var shell = Editor.Draft.Entries[_fairingIndex].LaunchSettings?.Fairing;
            _report["closedRadius"] = shell?.Profile[^1].Radius;
            Check(!Editor.Placement.FairingBuilding && shell is { Profile.Count: 2 }, "a section at the narrowest radius must close the fairing and end the build");
            FairingView(Entry(_fairingIndex).AssemblyPose.Position, 2.2, 7.0);
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot("editor-fairing-7-closed-nose.png"));
        // The variants.
        foreach (var variant in new[] { "Orange", "BlackAndWhite", "Gold", "Silver" })
        {
            Do(() =>
            {
                var definition = Editor.Models.Definition(FairingPartName)!;
                var error = PartWindowModel.ApplyEditor(Editor.Draft, Entry(_fairingIndex).EntryId, definition, PartWindowModel.EditorActionVariantPrefix + variant);
                Check(error is null, "variant " + variant + ": " + error);
                Editor.Scene.Rebuild(Editor.Draft);
                FairingView(Entry(_fairingIndex).AssemblyPose.Position, 2.5, 14.0);
            });
            Add(() => _stepSeconds > 0.4);
            Do(() => Shot($"editor-fairing-6-{variant}.png"));
        }
        // Save and load keep the shell and the variant.
        Do(() =>
        {
            Editor.TopBar.SetShipName("Plan481 Fairing");
            Editor.TopBar.SaveButton!.EmitSignal(Godot.BaseButton.SignalName.Pressed);
            var path = Path.Combine(new GameFolder(_flow.SavesRoot).ShipsVabPath(Flight!.ActiveGameSlug!), "Plan481 Fairing.craft");
            Check(File.Exists(path), "the craft must be saved");
            Check(Editor.LoadFile(path), "the craft must load back");
            var again = Editor.Draft.Entries.First(e => e.PartName == FairingPartName).LaunchSettings;
            Check(again?.Fairing is { Profile.Count: 2 }, "the loaded draft must keep the (closed, two-section) shell");
            Check(again?.SelectedVariant == "Silver", "the loaded draft must keep the variant: " + again?.SelectedVariant);
        });
        // Plan 1250: "Remove fairing" in the base's window deletes the built sections and keeps the base on the craft; undo brings them back.
        Do(() =>
        {
            var baseEntry = Editor.Draft.Entries.First(e => e.PartName == FairingPartName);
            var id = baseEntry.EntryId;
            var definition = Editor.Models.Definition(FairingPartName)!;
            var model = Periapsis.Sim.Presentation.PartWindowModel.BuildEditor(Editor.Draft, id, definition, FairingPartName);
            Check(model.Actions.Any(a => a.Id == Periapsis.Sim.Presentation.PartWindowModel.EditorActionFairingRemove && a.Label == "Remove fairing"), "the base's window offers Remove fairing while it has a shell");
            var before = Editor.Draft.Entries.First(e => e.EntryId == id).LaunchSettings?.Fairing?.Profile.Count ?? 0;
            Editor.Undo(); // settle the history so the removal is its own step
            Editor.Redo();
            var error = Periapsis.Sim.Presentation.PartWindowModel.ApplyEditor(Editor.Draft, id, definition, Periapsis.Sim.Presentation.PartWindowModel.EditorActionFairingRemove);
            var after = Editor.Draft.Entries.First(e => e.EntryId == id).LaunchSettings?.Fairing?.Profile.Count ?? 0;
            _report["removeFairing"] = new { before, after };
            Check(error is null && before > 0 && after == 0, $"Remove fairing: sections {before} -> {after} ({error})");
            Check(Editor.Draft.IsConnectedToRoot(id), "the base stays attached after Remove fairing");
            Editor.Undo();
            var restored = Editor.Draft.Entries.First(e => e.EntryId == id).LaunchSettings?.Fairing?.Profile.Count ?? 0;
            Check(restored == before, $"undo restores the sections: {restored} (was {before})");
        });
        // Plan 1250: a base dropped loose (parked, not attached) does not start the build; a right click on the first step cancels a build and leaves the base bare.
        Do(() =>
        {
            Editor.Placement.Pick(Editor.Models.Definition(FairingPartName)!);
            FlowCheckInput.Motion(View, new Vector2(View.GetVisibleRect().Size.X * 0.5f, 60f));
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => FlowCheckInput.Click(View, new Vector2(View.GetVisibleRect().Size.X * 0.5f, 60f)));
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var loose = Editor.Draft.Entries.Last(e => e.PartName == FairingPartName);
            Check(loose.EntryId != Entry(_fairingIndex).EntryId && !Editor.Draft.IsConnectedToRoot(loose.EntryId), "the second base must be dropped loose (parked)");
            _report["looseDropBuilding"] = Editor.Placement.FairingBuilding;
            Check(!Editor.Placement.FairingBuilding, "a loose drop must not start the build mode");
            Check(Editor.Placement.BeginFairingBuild(loose.EntryId) && Editor.Placement.FairingMode.Sections.Count == 1, "the build mode can be entered on the loose base (step 1: no section placed)");
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => RightClick(new Vector2(View.GetVisibleRect().Size.X * 0.5f, 300f)));
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var loose = Editor.Draft.Entries.Last(e => e.PartName == FairingPartName);
            _report["rightClickStep1Building"] = Editor.Placement.FairingBuilding;
            Check(!Editor.Placement.FairingBuilding, "a right click on the first step must end the build mode");
            Check(loose.LaunchSettings?.Fairing is null, "the base must be left bare: no sections");
        });
    }

    private void FairingView(Vec3 around, double up, double distance)
    {
        var scene = Editor.Scene;
        var frames = scene.Frames;
        var target = frames.ToGodot(around + new Vec3(0, up, 0));
        var position = target + frames.DirectionToGodot(Front).Normalized() * (float)distance;
        scene.Camera.SetFreeView(position, target);
        scene.Camera.Pose();
    }

    private void DumpMaterials(Node3D holder)
    {
        var rows = new List<string>();
        void Walk(Node node)
        {
            foreach (var child in node.GetChildren())
            {
                if (child is MeshInstance3D { Mesh: { } mesh } instance)
                {
                    for (var i = 0; i < mesh.GetSurfaceCount(); i++)
                    {
                        var material = instance.GetActiveMaterial(i) as StandardMaterial3D;
                        rows.Add($"{instance.Name}[{i}] material='{material?.ResourceName}' texture={(material?.AlbedoTexture is { } t ? t.GetWidth() + "x" + t.GetHeight() : "none")}");
                    }
                }
                Walk(child);
            }
        }
        Walk(holder);
        _report["fairingMaterials"] = rows.ToArray();
    }
}
