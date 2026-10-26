// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 664 (<c>-harness editor-fixes -sym638 drill</c> or <c>drillshot</c>): a placed surface drill (and the ladder and a few other animated parts) draws exactly the nodes and meshes of one copy of its model, single and as a
/// Radial 2x pair, retracted and extended. The count is taken on a fresh instance of the same part (what a lone holder is made of), per holder: every node, every mesh and the visible meshes.
/// </summary>
public sealed partial class EditorCheck
{
    private static (int Nodes, int Meshes, int Visible, string Names) Count664(Node3D holder)
    {
        var nodes = 0;
        var meshes = 0;
        var visible = 0;
        var names = new List<string>();
        void Walk(Node n)
        {
            if (n is MeshInstance3D outline && EditorScene.IsOutlineName(outline.Name))
                return; // a hover or selection outline copy is not part of the model
            nodes++;
            if (n is MeshInstance3D m)
            {
                meshes++;
                if (m.IsVisibleInTree())
                    visible++;
                var box = m.GetAabb();
                var lo = m.GlobalTransform * box.Position;
                var hi = m.GlobalTransform * (box.Position + box.Size);
                names.Add(m.Name + (m.IsVisibleInTree() ? "" : "(hidden)") + $"[{lo.X:F2},{lo.Y:F2},{lo.Z:F2}..{hi.X:F2},{hi.Y:F2},{hi.Z:F2}]");
            }
            foreach (var c in n.GetChildren())
                Walk(c);
        }
        Walk(holder);
        return (nodes, meshes, visible, string.Join(",", names));
    }

    private static void Tree664(Node n, int depth, List<string> lines, HashSet<Node> skinned)
    {
        if (n is MeshInstance3D o && EditorScene.IsOutlineName(o.Name))
            return;
        var pos = n is Node3D n3 ? $" at ({n3.Position.X:F2},{n3.Position.Y:F2},{n3.Position.Z:F2}) vis={n3.Visible}" : "";
        lines.Add(new string(' ', depth * 2) + n.Name + (n is MeshInstance3D ? " [mesh" + (skinned.Contains(n) ? ", skinned]" : "]") : "") + pos);
        foreach (var c in n.GetChildren())
            Tree664(c, depth + 1, lines, skinned);
    }

    private void Measure664(string part, string key, int expected)
    {
        var report = new List<string>();
        if (key.EndsWith("single-retracted", StringComparison.Ordinal) && part == "RadialDrill")
        {
            var firstEntry = Enumerable.Range(0, Editor.Draft.Entries.Count).First(i => Entry(i).PartName == part);
            var holder = Editor.Scene.HolderAt(firstEntry)!;
            var skinnedSet = holder.GetChild(0).GetNodeOrNull<SkinNodes>(SkinNodes.NodeName) is { } sk ? sk.SkinnedMeshes.Cast<Node>().ToHashSet() : new HashSet<Node>();
            var lines = new List<string>();
            Tree664(holder, 0, lines, skinnedSet);
            _fixes["tree664"] = lines;
        }
        for (var i = 0; i < Editor.Draft.Entries.Count; i++)
        {
            if (Entry(i).PartName != part)
                continue;
            var holder = Editor.Scene.HolderAt(i)!;
            var c = Count664(holder);
            var extended = Editor.Scene.Deploy.FractionOf(Entry(i).EntryId);
            report.Add($"entry {i} ({Entry(i).EntryId}) mirrorAxis {Entry(i).MirrorAxis} deploy {extended?.ToString("F2") ?? "none"}: {c.Nodes} nodes, {c.Meshes} meshes ({c.Visible} visible): {c.Names}");
            Check(c.Nodes == expected, $"{key}: entry {i} draws {c.Nodes} nodes, one copy of the model has {expected}");
        }
        // A skinned mesh is rewritten by its own bones: no two placed parts may share a mesh resource.
        var seen = new HashSet<Mesh>();
        var shared = 0;
        for (var i = 0; i < Editor.Draft.Entries.Count; i++)
        {
            if (Entry(i).PartName != part)
                continue;
            var holder = Editor.Scene.HolderAt(i)!;
            if (holder.GetChildCount() == 0 || holder.GetChild(0).GetNodeOrNull<SkinNodes>(SkinNodes.NodeName) is not { } skin)
                continue;
            if (part == "RadialDrill")
            {
                // Every mesh the large drill draws is a skinned one: its plain mesh (no renderer) was a second, offset housing.
                var drawn = EditorPartModels.Meshes(holder).Count();
                report.Add($"entry {i}: {drawn} meshes drawn, {skin.SkinnedMeshes.Count()} skinned");
                Check(drawn == skin.SkinnedMeshes.Count(), $"{key}: entry {i} draws {drawn} meshes but only {skin.SkinnedMeshes.Count()} are skinned (a renderer-less plain mesh is drawn)");
            }
            foreach (var mesh in skin.SkinnedMeshes)
            {
                if (mesh.Mesh is { } resource && !seen.Add(resource))
                    shared++;
            }
        }
        report.Add($"skinned meshes sharing a resource between placed parts: {shared}");
        Check(shared == 0, $"{key}: {shared} skinned meshes share a mesh resource between placed parts");
        var first = Enumerable.Range(0, Editor.Draft.Entries.Count).First(i => Entry(i).PartName == part);
        var b = BoundsOf(first);
        var height = b.Max.Y - b.Min.Y;
        report.Add($"drawn height of the first part {height:F3} m");
        _fixes["drill664-" + key] = report;
        if (key.EndsWith("-retracted", StringComparison.Ordinal))
            _height664[key[..^"-retracted".Length]] = height;
        else if (key.EndsWith("-extended", StringComparison.Ordinal) && _height664.TryGetValue(key[..^"-extended".Length], out var retracted) && part == "RadialDrill")
            Check(height > retracted + 0.05, $"{key}: an extended drill ({height:F3} m) must be taller than a retracted one ({retracted:F3} m)");
    }

    private readonly Dictionary<string, double> _height664 = new();

    /// <summary>The drill's meshes (AABB centre and size in the holder's own axes) at deploy fractions 0 to 1, to see which meshes the clip moves.</summary>
    private void AddDrillProbe664()
    {
        OpenAndWait(CraftFacility.Vab);
        ResetHangar("fuelTank");
        Place("probe", "RadialDrill", () => Centre(BoundsOf(0)), () => Az(0));
        Wait(0.5);
        Do(() =>
        {
            var fresh = Editor.Models.Instance("RadialDrill", false);
            Editor.Scene.AddChild(fresh);
            _fixes["probe664-template-rest"] = ClipBoxes664((Node3D)fresh.GetChild(0));
            fresh.Free();
        });
        foreach (var f in new[] { 0.0, 0.25, 0.5, 0.75, 1.0 })
        {
            var fraction = f;
            Do(() =>
            {
                var id = Entry(1).EntryId;
                Editor.Scene.Deploy.NodesOf(id)!.Apply(fraction, null, 0.0);
            });
            Wait(0.3);
            Do(() => _fixes[$"probe664-f{fraction:F2}"] = ClipBoxes664((Node3D)Editor.Scene.HolderAt(1)!.GetChild(0)));
        }
    }

    /// <summary>Each visible mesh's box in the model's clone space (min and max over the eight corners of its mesh box), for comparing poses.</summary>
    private static List<string> ClipBoxes664(Node3D clone)
    {
        var lines = new List<string>();
        foreach (var mesh in EditorPartModels.Meshes(clone))
        {
            var to = SkinNodes.RelativeTo(mesh, clone);
            var box = mesh.GetAabb();
            var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var hi = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            for (var c = 0; c < 8; c++)
            {
                var p = to * (box.Position + new Vector3((c & 1) != 0 ? box.Size.X : 0, (c & 2) != 0 ? box.Size.Y : 0, (c & 4) != 0 ? box.Size.Z : 0));
                lo = new Vector3(Math.Min(lo.X, p.X), Math.Min(lo.Y, p.Y), Math.Min(lo.Z, p.Z));
                hi = new Vector3(Math.Max(hi.X, p.X), Math.Max(hi.Y, p.Y), Math.Max(hi.Z, p.Z));
            }
            lines.Add($"{mesh.Name}: ({lo.X:F2},{lo.Y:F2},{lo.Z:F2}) to ({hi.X:F2},{hi.Y:F2},{hi.Z:F2})");
        }
        return lines;
    }

    /// <summary>The camera 4.5 m from the first drill's centre, the cursor parked on the empty right of the screen (no hover outline, no tooltip).</summary>
    private void Look664()
    {
        var scene = Editor.Scene;
        var frames = scene.Frames;
        var target = Centre(BoundsOf(1));
        var position = target + new Vec3(0.3, 0.1, 1).Normalized * 4.5;
        scene.Camera.SetFreeView(frames.ToGodot(position), frames.ToGodot(target));
        scene.Camera.Pose();
        FlowCheckInput.Motion(View, new Vector2(1100, 620));
    }

    private void AddDrill664(bool shots)
    {
        OpenAndWait(CraftFacility.Vab);
        foreach (var part in shots ? new[] { "RadialDrill" } : new[] { "RadialDrill", "MiniDrill", "telescopicLadder", "solarPanels5", "commDish" })
        foreach (var pair in new[] { false, true })
        {
            var p = part;
            var twin = pair;
            var key = $"{p}-{(twin ? "pair" : "single")}";
            var expected = 0;
            ResetHangar("fuelTank");
            Do(() =>
            {
                var model = Editor.Models.Instance(p, false);
                expected = Count664(model).Nodes;
                model.QueueFree();
                if (twin)
                {
                    PressSegment(Editor.Symmetry.MethodRow, 0); // Radial
                    PressSegment(Editor.Symmetry.CountRow, 1); // 2x
                }
            });
            Place("drill-" + key, p, () => Centre(BoundsOf(0)), () => Az(0));
            Wait(0.5);
            Do(() => Measure664(p, key + "-retracted", expected));
            if (shots)
            {
                Do(() =>
                {
                    Editor.Placement.Cancel();
                    Look664();
                });
                Add(() => _stepSeconds > 0.4);
                Do(() => Shot($"editor-664-{key}-retracted{_shotSuffix}.png"));
            }
            // The launch state flipped to extended (what the "Extended at launch" row does to every part of the symmetry set).
            Do(() =>
            {
                var ids = Enumerable.Range(0, Editor.Draft.Entries.Count).Where(i => Entry(i).PartName == p).Select(i => Entry(i).EntryId).ToList();
                foreach (var id in ids)
                    Editor.Draft.UpdateLaunchSettings(id, s => s.WithDeploy(PartLaunchSettings.DeployChoice.Extended));
                Editor.Scene.Rebuild(Editor.Draft);
            });
            Wait(0.5);
            Do(() => Measure664(p, key + "-extended", expected));
            if (shots)
            {
                Do(Look664);
                Add(() => _stepSeconds > 0.4);
                Do(() => Shot($"editor-664-{key}-extended{_shotSuffix}.png"));
            }
        }
    }
}
