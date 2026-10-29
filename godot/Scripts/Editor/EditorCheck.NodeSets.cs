// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 753, a step of the <c>editor-variants</c> scenario: the stock engine plate (<c>EnginePlate3</c>, seven mount layouts) is placed and its layout cycled through the part window. For each layout the
/// objects drawn (only that layout's mount mesh), the attach nodes the editor offers (the part's own stack nodes and exactly the layout's mounts, at the model's positions) and the window's mount count are
/// checked; an engine is hung on a mount, the craft is saved and loaded back. Pictures: <c>editor-nodeset-before.png</c> (every layout's mesh forced visible, what the part drew before the fix),
/// <c>editor-nodeset-after-single.png</c>, <c>editor-nodeset-after-double.png</c>, <c>editor-nodeset-after-8x1.png</c> and <c>editor-nodeset-loaded.png</c> (from below, at the plate's bottom).
/// </summary>
public sealed partial class EditorCheck
{
    private const string NodeSetPlate = "EnginePlate3";

    private string _nsPlate = "", _nsEngine = "";

    private void NsAim(string entryId)
    {
        var frames = Editor.Scene.Frames;
        var target = Editor.Draft.Entries.First(e => e.EntryId == entryId).AssemblyPose.Position + new Vec3(0, -0.4, 0);
        var position = target + new Vec3(2.6, -2.2, 3.4);
        Editor.Scene.Camera.SetFreeView(frames.ToGodot(position), frames.ToGodot(target));
        Editor.Scene.Camera.Pose();
    }

    private void NsCheckLayout(int layout, int expectedMounts)
    {
        var def = Def(NodeSetPlate);
        var entry = DynamicNodesData.ReadPart(def)!;
        var bound = EditorPlacement.BoundTo(def, Editor.Draft.Entries.First(e => e.EntryId == _nsPlate));
        var offered = bound.GetAttachmentNodes().Where(n => entry.Blocks.Any(b => "node_stack_" + b.Name == n.Key)).Select(n => n.Key).ToList();
        _variantsReport["nodeSet" + layout] = offered.ToArray();
        Check(offered.Count == expectedMounts, $"layout {layout}: the plate offers {expectedMounts} mount nodes, offered {offered.Count}");
        Check(offered.All(k => k.StartsWith("node_stack_" + entry.Sets[layout].NodePrefix, StringComparison.Ordinal)), $"layout {layout}: every mount belongs to the layout's own prefix");
        var own = bound.GetAttachmentNodes().Select(n => n.Key).Where(k => !offered.Contains(k)).ToArray();
        Check(own.Contains("node_stack_top") && own.Contains("node_stack_bottom"), $"layout {layout}: the plate keeps its own top and bottom stack nodes");
        for (var i = 0; i < entry.Sets.Count; i++)
        {
            var shown = ObjectShown(_nsPlate, entry.Sets[i].MeshTransform);
            Check(shown == (i == layout), $"layout {layout}: the mount mesh {entry.Sets[i].MeshTransform} must be {(i == layout ? "drawn" : "hidden")}, it is {shown}");
        }
        var window = Editor.PartWindows.Find(_nsPlate);
        if (window is not null)
            Check(window.SelectedB9Subtype(DynamicNodesData.ChoiceKey) == layout.ToString(), $"layout {layout}: the window shows it chosen");
    }

    private void AddNodeSetScript()
    {
        Do(() =>
        {
            Editor.Placement.Cancel();
            Editor.PartWindows.CloseAll();
            Editor.Draft.Clear();
            var def = Def(NodeSetPlate);
            var entry = DynamicNodesData.ReadPart(def);
            Check(entry is not null && entry.Sets.Count == 7, "the engine plate has seven mount layouts");
            Check(def.DynamicNodePoints is { Count: > 0 }, "the plate's mount positions were read from its model");
            _nsPlate = Editor.Draft.PlaceRoot(NodeSetPlate, def.MassTonnes);
            Editor.Scene.Rebuild(Editor.Draft);
            NsAim(_nsPlate);
        });
        Add(() => _stepSeconds > 0.8);
        Do(() =>
        {
            // The picture of what the part drew before this fix: every layout's mount mesh at once (the model carries all of them).
            var holder = Editor.Scene.HolderAt(IndexOfEntry(_nsPlate))!;
            var entry = DynamicNodesData.ReadPart(Def(NodeSetPlate))!;
            foreach (var set in entry.Sets)
                if (GodotClipTree.Find(holder, set.MeshTransform) is { } mesh)
                    mesh.Visible = true;
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => Shot("editor-nodeset-before.png"));
        Do(() =>
        {
            Check(Editor.PartWindows.Open(_nsPlate, new Vector2(40, 140)) == "opened", "the plate's window opens");
            var window = Editor.PartWindows.Find(_nsPlate)!;
            Check(window.B9ModuleIds.Contains(DynamicNodesData.ChoiceKey), "the window has a mount layout switch");
            Check(window.B9SubtypeNames(DynamicNodesData.ChoiceKey).Count == 7, "the layout switch lists seven layouts");
            // The window starts on the first layout; choosing the second applies the fix's drawing (the forced picture above is replaced).
            Check(window.ChooseB9(DynamicNodesData.ChoiceKey, "1"), "the Double layout is chosen");
        });
        Add(() => _stepSeconds > 0.6);
        Do(() => NsCheckLayout(1, 2));
        Do(() => Shot("editor-nodeset-after-double.png"));

        // Every layout in config order, by its count: the node set the window offers is the node set the editor snaps to.
        for (var layout = 0; layout < 7; layout++)
        {
            var index = layout;
            Do(() => Check(Editor.PartWindows.Find(_nsPlate)!.ChooseB9(DynamicNodesData.ChoiceKey, index.ToString()), $"layout {index} is chosen"));
            Add(() => _stepSeconds > 0.35);
            Do(() =>
            {
                var set = DynamicNodesData.ReadPart(Def(NodeSetPlate))!.Sets[index];
                NsCheckLayout(index, set.SetCount);
                if (set.SetCount == 1)
                    Shot("editor-nodeset-after-single.png");
                if (set.SetCount == 9)
                    Shot("editor-nodeset-after-8x1.png");
            });
        }

        // An engine on a mount of the Double layout; then the craft is saved and loaded back.
        Do(() =>
        {
            var double_ = Array.FindIndex(DynamicNodesData.ReadPart(Def(NodeSetPlate))!.Sets.ToArray(), s => s.SetCount == 2);
            Check(Editor.PartWindows.Find(_nsPlate)!.ChooseB9(DynamicNodesData.ChoiceKey, double_.ToString()), "back to the Double layout");
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var plateEntry = Editor.Draft.Entries.First(e => e.EntryId == _nsPlate);
            var bound = EditorPlacement.BoundTo(Def(NodeSetPlate), plateEntry);
            var mount = bound.GetAttachmentNodes().First(n => n.Key == "node_stack_N2_1");
            var engine = Poodle;
            _nsEngine = Editor.Draft.Attach(_nsPlate, mount, engine, VNode(engine, "node_stack_top"), Def(engine).MassTonnes);
            Editor.Scene.Rebuild(Editor.Draft);
            NsAim(_nsPlate);
            var child = Editor.Draft.Entries.First(e => e.EntryId == _nsEngine);
            Check(child.ParentNodeKey == "node_stack_N2_1", "the engine hangs on the plate's N2_1 mount");
            var mountWorld = plateEntry.AssemblyPose.TransformPoint(EditorPlacement.Position(mount));
            _variantsReport["nodeSetMountWorld"] = new[] { mountWorld.X, mountWorld.Y, mountWorld.Z };
        });
        Add(() => _stepSeconds > 0.6);
        Do(() =>
        {
            var path = Editor.Save("Node set harness");
            var text = path is not null && File.Exists(path) ? File.ReadAllText(path) : "";
            _variantsReport["nodeSetSavedCraft"] = path;
            Check(text.Contains("name = ModuleDynamicNodes") && text.Contains("NodeSetIdx = "), "the saved craft carries the plate's ModuleDynamicNodes with NodeSetIdx");
            Check(text.Contains("attN = N2_1,"), "the saved craft names the N2_1 mount in attN");
            Editor.PartWindows.CloseAll();
            Editor.Placement.Cancel();
            Editor.Draft.Clear();
            Editor.Scene.Rebuild(Editor.Draft);
            Check(path is not null && Editor.LoadFile(path), "the saved plate craft loads back");
        });
        Add(() => _stepSeconds > 0.8);
        Do(() =>
        {
            var plate = Editor.Draft.Entries.FirstOrDefault(e => e.PartName == NodeSetPlate);
            var engine = Editor.Draft.Entries.FirstOrDefault(e => e.PartName == Poodle);
            Check(plate.EntryId is not null && engine.EntryId is not null, "both parts load back");
            if (plate.EntryId is null || engine.EntryId is null)
                return;
            _nsPlate = plate.EntryId;
            Check(engine.ParentNodeKey == "node_stack_N2_1", "the loaded engine still hangs on the N2_1 mount, not as a surface mount");
            var data = DynamicNodesData.ReadPart(Def(NodeSetPlate))!;
            var shown = data.Sets.Where(s => ObjectShown(_nsPlate, s.MeshTransform) == true).Select(s => s.NodePrefix).ToArray();
            Check(shown.SequenceEqual(new[] { "N2_" }), "the loaded plate draws only the Double layout's mount mesh, drew: " + string.Join(",", shown));
            NsAim(_nsPlate);
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot("editor-nodeset-loaded.png"));
    }
}
