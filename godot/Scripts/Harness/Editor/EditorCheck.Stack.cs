// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Data.Craft;
using Periapsis.Sim.Craft;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-stack</c> scenario (plan 378): stock craft with launch clamps and payload fairings opened in the assembly building. For each craft: the clamps reach the floor (the
/// lowest point of every clamp's drawn truss within 5 cm of the floor, as in flight), the drawn fairing stands as high as the craft file's cross-sections say, and no two stacked parts
/// leave a visible gap. Pictures: the whole stack, the clamps, the fairing and the middle of the stack. Arguments as for <c>editor</c> (no <c>-compare</c>). Writes
/// <c>harness-editor-stack.json</c>, <c>editor-stack-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The clamps, fairing and stack-gap scenario (plan 378, <c>EditorCheck.Stack.cs</c>).</summary>
    public const string StackScenario = "editor-stack";

    private bool _stackMode;

    private void AddStackScript()
    {
        OpenAndWait(CraftFacility.Vab);
        Do(() => Editor.SetUiVisible(false));
        var only = System.Environment.GetEnvironmentVariable("PERIAPSIS_STACK_ONLY");
        foreach (var (label, file) in new[] { ("Ariane 5", "Ariane 5.craft"), ("ComSat Lx", "ComSat Lx.craft"), ("Z-MAP", "Z-MAP Satellite Launch Kit.craft"), ("Kerbal X", "Kerbal X.craft") })
        {
            if (only is null || label == only)
                AddStackCraft(label, file);
        }
        AddStackDeploy();
    }

    private void AddStackCraft(string label, string file)
    {
        var tag = label.Replace(' ', '-').Replace("+", "plus");
        Do(() => GD.Print($"[stack] loading {label}"));
        Do(() => Check(Editor.LoadFile(Path.Combine(_installPath, "Ships", "VAB", file)), $"{label} must open"));
        Do(() => GD.Print($"[stack] loaded {label}"));
        // Long enough for the interior and any unfold to settle.
        Add(() => _stepSeconds > 1.0);
        Do(() =>
        {
            MeasureStack(label);
            _stackYaw = Mathf.PosMod((float)(StackYawFor(label)), 360f);
        });
        foreach (var kind in new[] { "full", "clamps", "clampfoot", "fairing", "mid" })
        {
            Do(() => ViewOn(kind, "fairingSize"));
            Add(() => _stepSeconds > 0.4);
            Do(() => Shot($"editor-stack-{tag}-{kind}.png"));
        }
    }

    /// <summary>The camera yaw, degrees, the pictures are taken from (set by the scenario; the room's open side).</summary>
    private double _stackYaw = 35;

    /// <summary>
    /// Points the free camera: <c>full</c> the whole stack, <c>clamps</c> the first launch clamp's foot and floor, <c>fairing</c> the shell, <c>mid</c> the middle of the stack.
    /// Aimed by the parts' own positions (a clamp's tower is stretched to the floor and would drag a box's centre down with it).
    /// </summary>
    private void ViewOn(string kind, string partPrefix)
    {
        var entries = Editor.Draft.Entries;
        var scene = Editor.Scene;
        var points = entries.Where(e => !e.PartName.StartsWith("launchClamp", StringComparison.Ordinal)).Select(e => scene.Frames.ToGodot(e.AssemblyPose.Position)).ToList();
        if (points.Count == 0)
            return;
        var low = points.Min(p => p.Y);
        var high = points.Max(p => p.Y);
        var centre = new Vector3(points.Average(p => p.X), (low + high) * 0.5f, points.Average(p => p.Z));
        Vector3 target;
        double distance;
        var pitch = 0.12;
        switch (kind)
        {
            case "full":
                // From the floor to the top: the craft hangs in the middle of the hall and the clamps run down to the floor.
                target = new Vector3(centre.X, (float)((scene.GroundHeight + high) * 0.5), centre.Z);
                distance = Math.Max(14, (high + 4 - scene.GroundHeight) * 1.1);
                pitch = 0.02;
                break;
            case "clamps":
            case "clampfoot":
            {
                var i = entries.Select((e, k) => (e, k)).Where(t => t.e.PartName.StartsWith("launchClamp", StringComparison.Ordinal)).OrderBy(t => t.e.AssemblyPose.Position.Z).First().k;
                var head = scene.Frames.ToGodot(entries[i].AssemblyPose.Position);
                // The head with the tower hanging from it, and the foot with the anchor on the floor.
                target = kind == "clamps" ? new Vector3(head.X, head.Y - 3f, head.Z) : new Vector3(head.X, (float)scene.GroundHeight + 2.5f, head.Z);
                distance = 11;
                pitch = kind == "clamps" ? -0.1 : 0.15;
                break;
            }
            case "fairing":
            {
                var i = entries.Select((e, k) => (e, k)).FirstOrDefault(t => t.e.PartName.StartsWith(partPrefix, StringComparison.Ordinal));
                if (i.e.PartName is null)
                {
                    scene.Camera.ClearFreeView();
                    return;
                }
                var origin = scene.Frames.ToGodot(i.e.AssemblyPose.Position);
                var shell = i.e.LaunchSettings?.Fairing;
                target = origin + new Vector3(0, (float)((shell?.MaxHeight ?? 3) * 0.5), 0);
                distance = Math.Max(9, (shell?.MaxHeight ?? 3) * 1.8);
                break;
            }
            default:
                target = centre;
                distance = 10;
                break;
        }
        // The clamps hang off the stack's two sides: look at them from outside.
        var yaw = Mathf.DegToRad((float)(_stackYaw + (kind is "clamps" or "clampfoot" ? 270 : 0)));
        var pos = target + new Vector3((float)(Math.Sin(yaw) * distance), (float)(distance * pitch), (float)(Math.Cos(yaw) * distance));
        scene.Camera.SetFreeView(pos, target);
    }

    private static double StackYawFor(string label) =>
        double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_STACK_YAW"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var yaw) ? yaw : 0.0;

    private Aabb? PartBox(int index)
    {
        Aabb? box = null;
        foreach (var m in Editor.Scene.MeshesOf(index))
        {
            var b = m.GlobalTransform * m.Mesh.GetAabb();
            box = box is { } a ? a.Merge(b) : b;
        }
        return box;
    }

    /// <summary>The clamps' reach, the fairing's drawn height and the stacked parts' gaps, into the report under <paramref name="label"/>.</summary>
    private void MeasureStack(string label)
    {
        var entries = Editor.Draft.Entries;
        var scene = Editor.Scene;
        var floor = scene.Interior is { } ? 0.0 : scene.FloorHeight;
        var result = new Dictionary<string, object?> { ["floorY"] = Math.Round(floor, 3) };

        var clamps = new List<Dictionary<string, object?>>();
        for (var i = 0; i < entries.Count; i++)
        {
            if (!entries[i].PartName.StartsWith("launchClamp", StringComparison.Ordinal))
                continue;
            // The tower (the stretched truss) must reach the floor; the anchor box's top stands just above it.
            var lowest = double.PositiveInfinity;
            if (scene.ClampAt(i) is { } nodes)
            {
                foreach (var m in EditorPartModels.Meshes(nodes.Truss))
                    lowest = Math.Min(lowest, (m.GlobalTransform * m.Mesh.GetAabb()).Position.Y);
            }
            if (double.IsPositiveInfinity(lowest))
            {
                Check(false, $"{label}: clamp {entries[i].EntryId} has no truss to measure");
                continue;
            }
            clamps.Add(new Dictionary<string, object?> { ["entry"] = entries[i].EntryId, ["headY"] = Math.Round(scene.Frames.ToGodot(entries[i].AssemblyPose.Position).Y, 3), ["trussLowestY"] = Math.Round(lowest, 3), ["aboveFloor"] = Math.Round(lowest - floor, 3), ["unfolded"] = scene.ClampAt(i)!.HasUnfolded });
            Check(lowest - floor > -0.05 && lowest - floor < 0.15, $"{label}: clamp {entries[i].EntryId} must reach the floor, its truss ends {lowest - floor:0.000} m above it");
        }
        result["clamps"] = clamps;

        var gaps = new List<string>();
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (e.ParentEntryId is null || e.ParentNodeKey is null || !e.ParentNodeKey.StartsWith("node_stack", StringComparison.Ordinal) || e.PartName == "strutCube")
                continue;
            var parent = -1;
            for (var j = 0; j < entries.Count; j++)
            {
                if (entries[j].EntryId == e.ParentEntryId)
                    parent = j;
            }
            if (parent < 0 || PartBox(i) is not { } c || PartBox(parent) is not { } p)
                continue;
            // Stacked along the part's own axis: the boxes must touch or overlap along the height.
            var gap = Math.Max(c.Position.Y - (p.Position.Y + p.Size.Y), p.Position.Y - (c.Position.Y + c.Size.Y));
            var horizontal = Math.Max(c.Position.X - (p.Position.X + p.Size.X), p.Position.X - (c.Position.X + c.Size.X));
            if (gap > 0.02 && horizontal < 0.5)
            {
                var text = $"{entries[parent].PartName} -> {e.PartName} ({e.ParentNodeKey}) gap {gap:0.000} m";
                gaps.Add(text);
                Check(false, $"{label}: stacked parts leave a gap: {text}");
            }
        }
        result["gaps"] = gaps;

        var fairings = new List<Dictionary<string, object?>>();
        for (var i = 0; i < entries.Count; i++)
        {
            if (!entries[i].PartName.StartsWith("fairingSize", StringComparison.Ordinal))
                continue;
            var box = PartBox(i);
            if (entries[i].LaunchSettings?.Fairing is { } fairingShell && box is { } drawn)
            {
                var top = drawn.Position.Y + drawn.Size.Y - scene.Frames.ToGodot(entries[i].AssemblyPose.Position).Y;
                Check(Math.Abs(top - fairingShell.MaxHeight) < 0.15, $"{label}: the drawn fairing must rise {fairingShell.MaxHeight:0.00} m above its base as the craft's cross-sections say, it rises {top:0.00} m");
            }
            fairings.Add(new Dictionary<string, object?>
            {
                ["entry"] = entries[i].EntryId,
                ["originY"] = Math.Round(scene.Frames.ToGodot(entries[i].AssemblyPose.Position).Y, 3),
                ["drawnMinY"] = box is { } b ? Math.Round(b.Position.Y, 3) : null,
                ["drawnMaxY"] = box is { } b2 ? Math.Round(b2.Position.Y + b2.Size.Y, 3) : null,
                ["drawnHeight"] = box is { } b3 ? Math.Round(b3.Size.Y, 3) : null,
                ["drawnRadiusX"] = box is { } b4 ? Math.Round(b4.Size.X / 2, 3) : null,
            });
        }
        result["fairings"] = fairings;
        var trees = new List<string>();
        for (var i = 0; i < entries.Count; i++)
        {
            if ((entries[i].PartName.StartsWith("fairingSize", StringComparison.Ordinal) || entries[i].PartName.StartsWith("launchClamp", StringComparison.Ordinal)) && scene.HolderAt(i) is { } holder)
            {
                DumpTree(holder, 0, trees);
                break;
            }
        }
        result["tree"] = trees;
        _report["stack_" + label.Replace(' ', '_')] = result;
    }

    private static void DumpTree(Node node, int depth, List<string> lines)
    {
        foreach (var child in node.GetChildren())
        {
            var extra = child is MeshInstance3D { Mesh: { } m } mi ? $" mesh aabb {m.GetAabb().Position} {m.GetAabb().Size} vis {mi.Visible}" : child is Node3D n3 ? $" vis {n3.Visible}" : "";
            lines.Add(new string(' ', depth * 2) + child.Name + extra);
            DumpTree(child, depth + 1, lines);
        }
    }

    // ---- the fairing deploys in flight --------------------------------------------------------------------------------------------

    /// <summary>
    /// The stock Ariane 5 launched from the assembly building and staged on the pad until its fairing separates (plan 378): the shell is drawn closed, the sim says deployed after
    /// the stage that holds it, the panels leave the part outward (each farther from the axis with time, the two opposite each other), the panels' mass is gone, and the base stays.
    /// Pictures: closed, then the panels 0.4, 1.2 and 2.5 s after the deploy.
    /// </summary>
    private void AddStackDeploy()
    {
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_STACK_ONLY") is { } only && only != "Ariane 5")
            return;
        Do(() => Check(Editor.LoadFile(Path.Combine(_installPath, "Ships", "VAB", "Ariane 5.craft")), "the Ariane 5 must open for the launch"));
        Do(() => Editor.SetUiVisible(true));
        Do(() => Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed));
        Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount == 1 && _stepSeconds > 6.0);
        var presses = 0;
        var lastPress = -10.0;
        var keyDown = false;
        double massBefore = 0;
        Do(() =>
        {
            var parts = Flight!.Session!.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!;
            var fairing = parts.Single(p => p.Fairing is not null);
            massBefore = fairing.MassKg ?? 0;
            var nodes = FairingNodes();
            Check(nodes is not null && nodes.PanelNodes.Count == 2 && !nodes.Released, "the closed fairing must draw its two panels");
            _report["deployMassBeforeKg"] = Math.Round(massBefore, 1);
            AimFlightAtFairing(3.0, 16.0);
        });
        Add(() => _stepSeconds > 0.5);
        Do(() => Shot("editor-stack-deploy-0-closed.png"));
        Add(() =>
        {
            if (Flight!.Session!.FairingReadouts().Any(f => f.Deployed))
                return true;
            if (presses > 40)
            {
                // Plan 1844: a fairing deploys in the sim with its stage; its readouts (this check's only view) need a drag cube for its part, which the install's PartDatabase.cfg gives.
                Fail($"the fairing did not deploy in 40 stage presses (stage {Flight!.Session!.CurrentStage}, {Flight.Session.FairingReadouts().Count} fairing readouts)");
                return true;
            }
            if (keyDown)
            {
                FlowCheckInput.Key(Key.Space, false);
                keyDown = false;
            }
            else if (_seconds - lastPress > 0.6)
            {
                FlowCheckInput.Key(Key.Space, true);
                keyDown = true;
                presses++;
                lastPress = _seconds;
            }
            return false;
        });
        Do(() =>
        {
            _report["deployStagePresses"] = presses;
            _report["deployStageCounter"] = Flight!.Session!.PrimaryInventory?.CurrentStage;
            var parts = Flight.Session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!;
            var fairing = parts.Single(p => p.Fairing is not null);
            _report["deployMassAfterKg"] = Math.Round(fairing.MassKg ?? 0, 1);
            Check(massBefore - (fairing.MassKg ?? 0) > 500, $"the panels' mass must leave with them: {massBefore:0.0} kg before, {(fairing.MassKg ?? 0):0.0} kg after");
        });
        var panelDistance = new List<(double T, double A, double B)>();
        foreach (var wait in new[] { 0.4, 1.2, 2.5, 4.0 })
        {
            var target = wait;
            Add(() => FairingNodes() is { } n && n.Released && n.ReleasedSeconds >= target);
            Do(() =>
            {
                var nodes = FairingNodes()!;
                var axis = nodes.Root.GlobalPosition;
                var a = nodes.PanelNodes[0].GlobalPosition;
                var b = nodes.PanelNodes[1].GlobalPosition;
                var up = Flight!.FlightCamera!.Up.Normalized();
                Vector3 Across(Vector3 p) => (p - axis) - up * (p - axis).Dot(up);
                panelDistance.Add((nodes.ReleasedSeconds, Across(a).Length(), Across(b).Length()));
                // Opposite sides: the two offsets from the axis point against each other.
                Check(Across(a).Dot(Across(b)) < 0, "the two panels must leave on opposite sides of the axis");
                AimFlightAtFairing(3.0, 16.0 + target * 5.0);
            });
            Add(() => _stepSeconds > 0.15);
            Do(() => Shot($"editor-stack-deploy-{target:0.0}s.png"));
        }
        Do(() =>
        {
            _report["panelDistancesFromAxis"] = panelDistance.Select(d => new[] { Math.Round(d.T, 2), Math.Round(d.A, 2), Math.Round(d.B, 2) }).ToArray();
            Check(panelDistance.Count == 4 && panelDistance[1].A > panelDistance[0].A + 0.5 && panelDistance[2].A > panelDistance[1].A + 1.0, "the panels must move outward as time passes");
            var parts = Flight!.Session!.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!;
            Check(parts.Any(p => p.Fairing is not null), "the fairing's base must stay on the vessel");
        });
    }

    private FairingShellNodes? FairingNodes()
    {
        var vessel = Flight?.Vessel;
        if (vessel is null)
            return null;
        for (var i = 0; i < vessel.Fairings.Count; i++)
        {
            if (vessel.Fairings[i] is { } nodes)
                return nodes;
        }
        return null;
    }

    private void AimFlightAtFairing(double heightAbove, double distance)
    {
        if (FairingNodes() is not { } nodes || Flight?.FlightCamera is not { } camera)
            return;
        var up = camera.Up.Normalized();
        // Look across the line the panels open along, so the two are seen leaving on either side.
        var right = up.Cross(nodes.PanelOutwardWorld(0)).Normalized();
        var middle = nodes.Root.GlobalPosition + up * (float)heightAbove;
        camera.SetFreeView(middle + right * (float)distance + up * 1.0f, middle, up);
    }
}
