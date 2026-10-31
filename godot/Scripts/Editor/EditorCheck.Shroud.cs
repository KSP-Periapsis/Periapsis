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
/// Plan 775 (<c>-harness editor-variants -shroud775 sweep</c>, optional <c>-shroud775-shots partA,partB</c>): every stock part with a <c>ModuleJettison</c> shroud and two stack nodes is stacked under a
/// tank with a decoupler below it, and again with nothing below; for each the report holds whether the shroud object is drawn, and the lowest drawn Y of the shroud's meshes against the engine's bottom node
/// (the shroud must end at the engine, not run on over the decoupler). Pictures are taken of the parts named in <c>-shroud775-shots</c> (with the decoupler, and bare).
/// </summary>
public sealed partial class EditorCheck
{
    private const string ShroudDecoupler = "Decoupler_1";
    private string? _shroud775;
    private string _shroud775Shots = "";

    /// <summary>The lowest and highest assembly Y of the visible meshes under a node (metres), or null when it draws nothing.</summary>
    private (double Min, double Max)? DrawnYRange775(Node3D node)
    {
        var frames = Editor.Scene.Frames;
        double? min = null, max = null;
        foreach (var mesh in EditorPartModels.Meshes(node).Concat(node is MeshInstance3D self ? new[] { self } : Array.Empty<MeshInstance3D>()).Distinct())
        {
            if (!mesh.IsVisibleInTree() || mesh.Mesh is not { } resource)
                continue;
            for (var s = 0; s < resource.GetSurfaceCount(); s++)
            {
                foreach (var v in resource.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array())
                {
                    var y = frames.ToAssembly(mesh.GlobalTransform * v).Y;
                    min = min is null ? y : Math.Min(min.Value, y);
                    max = max is null ? y : Math.Max(max.Value, y);
                }
            }
        }
        return min is null ? null : (min.Value, max!.Value);
    }

    /// <summary>The camera 4 m from the engine's bottom end, level with the shroud's foot, looking at the node where a part below is attached.</summary>
    private void Aim775(string entryId)
    {
        var frames = Editor.Scene.Frames;
        var target = Editor.Draft.Entries.First(e => e.EntryId == entryId).AssemblyPose.Position + new Vec3(0, -1.8, 0);
        Editor.Scene.Camera.SetFreeView(frames.ToGodot(target + new Vec3(2.2, 0.5, 3.2)), frames.ToGodot(target));
        Editor.Scene.Camera.Pose();
    }

    /// <summary>Every object of the model that draws meshes of its own: its name, whether it is shown and its lowest and highest drawn Y.</summary>
    private string[] AllObjects775(Node3D holder)
    {
        var list = new List<string>();
        void Walk(Node3D n)
        {
            foreach (var child in n.GetChildren().OfType<Node3D>())
            {
                if (child is MeshInstance3D { Mesh: not null })
                {
                    var r = DrawnYRange775(child);
                    list.Add($"{n.Name}/{child.Name} shown={child.IsVisibleInTree()} y={(r is null ? "-" : $"{r.Value.Max:F3}..{r.Value.Min:F3}")}");
                }
                Walk(child);
            }
        }
        Walk(holder);
        return list.ToArray();
    }

    private void AddShroud775()
    {
        OpenAndWait(CraftFacility.Vab);
        var rows = new List<object>();
        Do(() => _report["shroud775"] = rows);
        var shots = new HashSet<string>(_shroud775Shots.Split(',', StringSplitOptions.RemoveEmptyEntries));
        var parts = new List<PartDefinition>();
        Do(() => parts.AddRange(Editor.PartCatalogue.ByName.Values
            .Where(d => PartVisibility.ShroudNames(d).Count > 0)
            .Where(d => d.GetAttachmentNodes().Any(n => n.Key == "node_stack_top") && d.GetAttachmentNodes().Any(n => n.Key == "node_stack_bottom"))
            .OrderBy(d => d.JoinKey, StringComparer.Ordinal)));
        // The catalogue is read when the script runs, so there is one slot per possible part (a slot past the end does nothing).
        for (var slot = 0; slot < 80; slot++)
        {
            var i = slot;
            double bareMin = 0;
            bool? bareShown = null;
            Do(() =>
            {
                if (i >= parts.Count)
                    return;
                Stack("fuelTank", parts[i].JoinKey, null);
                Aim775(_vEngine);
            });
            Add(() => i >= parts.Count || _stepSeconds > 0.7);
            Do(() =>
            {
                if (i >= parts.Count)
                    return;
                var name = parts[i].JoinKey;
                var holder = Editor.Scene.HolderAt(IndexOfEntry(_vEngine))!;
                var node = GodotClipTree.Find(holder, PartVisibility.ShroudNames(parts[i]).First());
                bareShown = node?.Visible;
                bareMin = DrawnYRange775(holder)?.Min ?? double.NaN; // with the shroud hidden: the lowest point of the engine itself (the bell)
                if (shots.Contains(name))
                    Shot($"shroud-{name}-bare.png");
                Stack("fuelTank", name, ShroudDecoupler);
                Aim775(_vEngine);
            });
            Add(() => i >= parts.Count || _stepSeconds > 0.7);
            Do(() =>
            {
                if (i >= parts.Count)
                    return;
                var def = parts[i];
                var name = def.JoinKey;
                var shroudName = PartVisibility.ShroudNames(def).First();
                var isEngine = def.SourceNode.Nodes.Any(n => n.Name == "MODULE" && n.GetValues("name").FirstOrDefault()?.Trim().StartsWith("ModuleEngines", StringComparison.Ordinal) == true);
                var holder = Editor.Scene.HolderAt(IndexOfEntry(_vEngine))!;
                var node = GodotClipTree.Find(holder, shroudName);
                var entry = Editor.Draft.Entries.First(e => e.EntryId == _vEngine);
                var bottomY = entry.AssemblyPose.TransformPoint(EditorPlacement.Position(VNode(name, "node_stack_bottom", entry.LaunchSettings?.SelectedVariant))).Y;
                var range = node is null ? null : DrawnYRange775(node);
                var lowest = range?.Min ?? double.NaN;
                if (node is not null && (!node.Visible || bareShown == true))
                    Fail($"{name}: the shroud is {(node.Visible ? "drawn with nothing below" : "hidden with a decoupler below")}");
                if (node is not null && node.Visible && lowest - bottomY < -0.05)
                    Fail($"{name}: the shroud runs {bottomY - lowest:F3} m past the engine's bottom node (more than 0.05 m)");
                rows.Add(new
                {
                    part = name, isEngine, shroudObject = shroudName, foundInModel = node is not null,
                    bareShown, decouplerShown = node?.Visible, drawnTopY = range?.Max, drawnLowestY = lowest, engineBottomNodeY = bottomY,
                    overhangBelowNodeMetres = Math.Round(lowest - bottomY, 3), // below zero: the shroud runs past the engine's bottom node
                    bareLowestY = bareMin,
                    objects = AllObjects775(holder),
                    localPosition = node?.Position.ToString(), localScale = node?.Scale.ToString(), parent = node?.GetParent()?.Name.ToString(), parentScale = (node?.GetParent() as Node3D)?.Scale.ToString(),
                    meshesUnder = node is null ? null : EditorPartModels.Meshes(node).Select(m => m.Name + " " + m.Mesh?.GetAabb().Size + " scale " + m.Scale + " pos " + m.Position).ToArray(),
                });
            });
            Add(() => i >= parts.Count || !shots.Contains(parts[i].JoinKey) || _stepSeconds > 1.0);
            Do(() =>
            {
                if (i < parts.Count && shots.Contains(parts[i].JoinKey))
                {
                    Shot($"shroud-{parts[i].JoinKey}-decoupler.png");
                    // The same stack as a craft file, for a flight picture of it (the editor hall's camera does not frame an engine under a tank).
                    _report["craft775-" + parts[i].JoinKey] = Editor.Save("Shroud775 " + parts[i].JoinKey);
                }
            });
        }
    }
}
