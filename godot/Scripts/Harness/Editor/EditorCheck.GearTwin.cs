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
/// Plan 633 (<c>-harness editor-fixes -sym633 &lt;mode&gt;</c>): the owner's editor reports of 2026-10-24, through the real hover, rotate and click path. Modes: <c>sph</c> and <c>vab</c> (landing gear placed
/// with the player's rotations at Radial 2x and at Mirror: the twin's wheel rolls the mirror image of the primary's, drawn on the models, and the LY-01 default rolls along the craft axis), <c>stack</c>
/// (a click on the middle part of a loose three-part assembly picks up all three), <c>shot</c> (one screenshot of mirrored, rotated gear on a plane).
/// </summary>
public sealed partial class EditorCheck
{
    private string? _sym633;

    /// <summary>The landing gear the mirror check runs over (all five stock gears are one model family; three are enough to cover the LY-01 and the two bogey families).</summary>
    private static readonly string[] Sym633Gears = { "GearFixed", "GearFree", "GearMedium" };

    /// <summary>The player's rotation presses of the cases: Q/E rolls about the surface normal, then tilts about X and Z.</summary>
    private static readonly (int Rolls, int TiltX, int TiltZ)[] Sym633Rotations = { (0, 0, 0), (1, 0, 0), (2, 2, 0), (3, 1, 2) };

    /// <summary>The drawn nodes that are the wheel itself (not the retract arm, collider or bogey), as the rolling axis in the assembly frame (the node's local Y, which is the part's own Z).</summary>
    private List<Vec3> DrawnRollingAxes(int index)
    {
        var result = new List<Vec3>();
        var frames = Editor.Scene.Frames;
        void Walk(Node node)
        {
            var name = node.Name.ToString();
            if (node is Node3D n3 && name.Contains("wheel", StringComparison.OrdinalIgnoreCase)
                && !name.Contains("Retract", StringComparison.OrdinalIgnoreCase) && !name.Contains("Collider", StringComparison.OrdinalIgnoreCase) && !name.Contains("Bogey", StringComparison.OrdinalIgnoreCase))
                result.Add(frames.DirectionToAssembly(n3.GlobalTransform.Basis.Column1).Normalized);
            foreach (var child in node.GetChildren())
                Walk(child);
        }
        if (Editor.Scene.HolderAt(index) is { } holder)
            Walk(holder);
        return result;
    }

    /// <summary>Plan 633b: the drawn wheel's centre (the first wheel node's origin) and the strut's root (the part's own origin, where it is mounted), in the assembly frame.</summary>
    private (Vec3 Root, Vec3 Wheel)? DrawnStrut(int index)
    {
        var frames = Editor.Scene.Frames;
        Vec3? wheel = null;
        void Walk(Node node)
        {
            var name = node.Name.ToString();
            if (wheel is null && node is Node3D n3 && name.Contains("wheel", StringComparison.OrdinalIgnoreCase)
                && !name.Contains("Retract", StringComparison.OrdinalIgnoreCase) && !name.Contains("Collider", StringComparison.OrdinalIgnoreCase) && !name.Contains("Bogey", StringComparison.OrdinalIgnoreCase))
            {
                // The wheel's centre is the middle of its drawn meshes (the node's own origin is often the part's origin).
                var lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                var hi = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                var any = false;
                foreach (var mesh in n3.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Concat(n3 is MeshInstance3D self ? new[] { self } : Array.Empty<MeshInstance3D>()))
                {
                    var box = mesh.GetAabb();
                    for (var c = 0; c < 8; c++)
                    {
                        var p = mesh.GlobalTransform * (box.Position + new Vector3((c & 1) != 0 ? box.Size.X : 0, (c & 2) != 0 ? box.Size.Y : 0, (c & 4) != 0 ? box.Size.Z : 0));
                        lo = new Vector3(Mathf.Min(lo.X, p.X), Mathf.Min(lo.Y, p.Y), Mathf.Min(lo.Z, p.Z));
                        hi = new Vector3(Mathf.Max(hi.X, p.X), Mathf.Max(hi.Y, p.Y), Mathf.Max(hi.Z, p.Z));
                        any = true;
                    }
                }
                wheel = frames.ToAssembly(any ? (lo + hi) * 0.5f : n3.GlobalTransform.Origin);
            }
            foreach (var child in node.GetChildren())
                Walk(child);
        }
        if (Editor.Scene.HolderAt(index) is not { } holder)
            return null;
        Walk(holder);
        return wheel is { } w ? (frames.ToAssembly(holder.GlobalTransform.Origin), w) : null;
    }

    private static Vec3 Reflect633(Vec3 v, Vec3 n) => v - n * (2.0 * Vec3.Dot(v, n));

    private void AddSym633()
    {
        var mode = _sym633 ?? "";
        switch (mode)
        {
            case "sph":
                AddSym633Gear(sph: true, shotOnly: false);
                break;
            case "vab":
                AddSym633Gear(sph: false, shotOnly: false);
                break;
            case "shot":
                AddSym633Gear(sph: true, shotOnly: true);
                break;
            case "stack":
                AddSym633Stack();
                break;
            case "reattach":
                AddSym755Reattach();
                break;
            case "partwindows":
                AddPartWindows();
                break;
            default:
                Do(() => Fail("-sym633 takes sph, vab, shot, stack, reattach or partwindows"));
                break;
        }
    }

    private void AddSym633Gear(bool sph, bool shotOnly)
    {
        OpenAndWait(sph ? CraftFacility.Sph : CraftFacility.Vab);
        var methods = shotOnly ? new[] { 0 } : new[] { 0, 1 };
        foreach (var part in shotOnly ? new[] { "GearFixed" } : Sym633Gears)
        foreach (var method in methods)
        foreach (var (rolls, tiltX, tiltZ) in shotOnly ? new[] { (0, 0, 0) } : Sym633Rotations)
        foreach (var azimuth in shotOnly ? new[] { -35.0 } : new[] { -20.0, -50.0 })
        {
            var p = part;
            var m = method;
            var az = azimuth;
            var turns = rolls;
            var tx = tiltX;
            var tz = tiltZ;
            var key = $"{(sph ? "sph" : "vab")}-{p}-{(m == 0 ? "radial" : "mirror")}-az{az:0}-r{turns}x{tx}z{tz}";
            ResetHangar("Mark1Cockpit");
            Place("tube-" + key, "Mk1FuselageStructural",
                () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "Mk1FuselageStructural", "node_stack_top"), () => Front);
            Do(() =>
            {
                PressSegment(Editor.Symmetry.MethodRow, m);
                PressSegment(Editor.Symmetry.CountRow, 1);
            });
            Place("gear-" + key, p, () => Centre(BoundsOf(1)),
                () => sph
                    ? BelowSide() * Math.Cos(az * Math.PI / 180.0) + Editor.Scene.Frames.Up * Math.Sin(az * Math.PI / 180.0)
                    : Az(az > -30 ? 30 : 60), // the VAB's Radial plane contains the build axis and Z: aim away from it
                text =>
                {
                    for (var r = 0; r < turns; r++)
                        Editor.Placement.Rotate(EditorRotationStep.YPositive, true);
                    for (var r = 0; r < tx; r++)
                        Editor.Placement.Rotate(EditorRotationStep.XPositive, true);
                    for (var r = 0; r < tz; r++)
                        Editor.Placement.Rotate(EditorRotationStep.ZPositive, true);
                });
            Do(() => MeasureSym633(p, key, m, turns == 0 && tx == 0 && tz == 0));
            if (shotOnly)
            {
                Do(() =>
                {
                    var tail = (Centre(BoundsOf(1)) - Centre(BoundsOf(0))).Normalized;
                    Editor.Placement.Cancel();
                    Aim(Centre(BoundsOf(1)), tail + Editor.Scene.Frames.Up * 0.2);
                });
                Add(() => _stepSeconds > 0.4);
                Do(() => Shot("editor-633-mirrored-rotated-gear.png"));
            }
        }
    }

    private void MeasureSym633(string part, string key, int method, bool untouched)
    {
        var indices = Enumerable.Range(0, Editor.Draft.Entries.Count).Where(i => Entry(i).PartName == part).ToList();
        if (indices.Count != 2)
        {
            Check(false, $"{key}: 2x symmetry must leave 2 gears, the draft holds {indices.Count}");
            return;
        }
        var pa = Entry(indices[0]).AssemblyPose;
        var pb = Entry(indices[1]).AssemblyPose;
        var tube = Entry(1).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
        var plane = (pb.Position - pa.Position).Normalized;
        var report = new List<string>();
        // The mirror plane contains the craft axis, and the twin's place is the primary's reflection across it.
        var planeOffAxis = Math.Abs(Vec3.Dot(plane, tube));
        Check(planeOffAxis < 1e-3, $"{key}: the mirror plane must contain the craft axis (normal . axis = {planeOffAxis:F4})");
        foreach (var (axis, what) in new[] { (Vec3.UnitY, "mount axis") })
        {
            var want = Reflect633(pa.Rotation.Rotate(axis), plane);
            var got = pb.Rotation.Rotate(axis);
            var dot = Vec3.Dot(want, got);
            report.Add($"{what} dot {dot:F4}");
            Check(dot > 0.999, $"{key}: the twin's {what} must be the mirror image of the primary's (dot {dot:F4})");
        }
        // Both wheels roll forward: the component of the rolling axis along the craft axis is the same on both (the mirror plane contains it).
        if (method == 1 && Math.Abs(Vec3.Dot(tube, Editor.Scene.Frames.Up)) > 0.5)
        {
            var mid = (pa.Position + pb.Position) * 0.5 - Entry(1).AssemblyPose.Position;
            var off = mid - tube * Vec3.Dot(mid, tube);
            report.Add($"Mirror midpoint {off.Magnitude:F4} m from the craft axis");
            Check(off.Magnitude < 0.02, $"{key}: a Mirror twin must sit on the opposite side of the craft axis (midpoint {off.Magnitude:F3} m off it)");
        }
        // Plan 633b, on the DRAWN result in world space: the plane is the vertical one through the craft axis (normal = axis x up; in the VAB the fixed vertical plane of Radial, or the one
        // perpendicular to the primary's side for Mirror, both vertical and through the axis). The wheel centres and the strut vectors (root to wheel) are reflections, at the same height.
        var up = Editor.Scene.Frames.Up;
        var vertNormal = Vec3.Cross(tube, up);
        var drawnNormal = vertNormal.SqrMagnitude > 1e-6 ? vertNormal.Normalized : plane;
        if (vertNormal.SqrMagnitude <= 1e-6 && method == 1)
            drawnNormal = (new Vec3(pa.Position.X, 0, pa.Position.Z) - new Vec3(Entry(1).AssemblyPose.Position.X, 0, Entry(1).AssemblyPose.Position.Z)).Normalized;
        if (DrawnStrut(indices[0]) is { } sa && DrawnStrut(indices[1]) is { } sb)
        {
            var origin = Entry(1).AssemblyPose.Position;
            var strutA = sa.Wheel - sa.Root;
            var strutB = sb.Wheel - sb.Root;
            var wheelWant = origin + Reflect633(sa.Wheel - origin, drawnNormal);
            var wheelErr = (wheelWant - sb.Wheel).Magnitude;
            var strutErr = (Reflect633(strutA, drawnNormal) - strutB).Magnitude;
            var heightErr = Math.Abs(Vec3.Dot(sa.Wheel - sb.Wheel, up));
            var below = Vec3.Dot(sa.Wheel - sa.Root, up);
            var belowTwin = Vec3.Dot(sb.Wheel - sb.Root, up);
            string F(Vec3 v) => $"({v.X:F2},{v.Y:F2},{v.Z:F2})";
            report.Add($"drawn detail: rootA {F(sa.Root)} wheelA {F(sa.Wheel)} rootB {F(sb.Root)} wheelB {F(sb.Wheel)} normal {F(drawnNormal)} up {F(up)} tube {F(tube)} poseA.Y {F(pa.Rotation.Rotate(Vec3.UnitY))} poseB.Y {F(pb.Rotation.Rotate(Vec3.UnitY))}");
            report.Add($"wheel offset in the part's own axes: A {F(pa.Rotation.Inverse.Rotate(strutA))} B {F(pb.Rotation.Inverse.Rotate(strutB))}");
            report.Add($"drawn: wheel mirror err {wheelErr:F3} m, strut mirror err {strutErr:F3} m, height diff {heightErr:F3} m, wheel above root {below:F2}/{belowTwin:F2} m");
            // Plan 638: a Radial twin is drawn flipped, an exact reflection, so the old 0.15 m allowance (the LY-01's wheel sits 0.06 m off its model's symmetry plane, which a turned copy cannot
            // mirror) is gone for Radial. A Mirror twin is still the turned copy: its allowance stays.
            var allowance = method == 0 ? Sym638Tolerance : 0.15;
            Check(wheelErr < allowance, $"{key}: the drawn wheel centres must be reflections across the vertical plane through the craft axis (off by {wheelErr:F3} m)");
            Check(strutErr < allowance, $"{key}: the drawn struts must be reflections of each other (off by {strutErr:F3} m)");
            Check(heightErr < allowance, $"{key}: both drawn wheels must be at the same height (differ by {heightErr:F3} m)");
            if (untouched && Math.Abs(Vec3.Dot(tube, up)) < 0.5)
                Check(below < -0.05 && belowTwin < -0.05, $"{key}: both wheels must hang below their attach points ({below:F2} and {belowTwin:F2} m above)");
        }
        else
            Check(false, $"{key}: the drawn wheel nodes were not found");
        // The drawn models agree with the stored poses: the wheel node's rolling axis is the part's own Z (either sense), on both gears.
        foreach (var index in indices)
        {
            var pose = Entry(index).AssemblyPose;
            var drawn = DrawnRollingAxes(index);
            var rolling = pose.Rotation.Rotate(Vec3.UnitZ);
            var worst = drawn.Count == 0 ? 0.0 : drawn.Min(d => Math.Abs(Vec3.Dot(d, rolling)));
            Check(drawn.Count > 0 && worst > 0.999, $"{key}: the drawn wheel of entry {index} must roll along the part's Z ({drawn.Count} wheel nodes, worst {worst:F4})");
        }
        // The default placement (no key pressed): the LY-01's wheel rolls along the craft axis.
        if (untouched)
        {
            var rolling = Math.Abs(Vec3.Dot(pa.Rotation.Rotate(Vec3.UnitZ), tube));
            report.Add($"default rolling . craft axis {rolling:F4}");
            Check(rolling > 0.999, $"{key}: a gear placed with no key pressed must roll along the craft axis (|dot| {rolling:F4})");
        }
        _fixes["sym633-" + key] = report;
    }

    /// <summary>Plan 633 item 3: a loose (not connected) three-part assembly is picked up whole by a click on its middle part.</summary>
    private void AddSym633Stack()
    {
        OpenAndWait(CraftFacility.Sph);
        ResetHangar("Mark1Cockpit");
        Place("tank-1", "fuelTank", () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), () => Front);
        Place("tank-2", "fuelTank", () => NodeWorld(1, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), () => Front);
        Place("tank-3", "fuelTank", () => NodeWorld(2, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), () => Front);
        // Take the three tanks (a click on the first) and put them down free, far from the craft: a composite ghost part put down loose.
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 4, $"the craft must hold the pod and three tanks, it holds {Editor.Draft.Entries.Count}");
            Aim(Centre(BoundsOf(1)), Front);
        });
        Add(() => _stepSeconds > 0.6);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(Editor.Placement.Placing, "a click on the first tank must pick the branch up");
            Aim(Entry(0).AssemblyPose.Position + ScreenRightAssembly() * 5.0, Front);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        var before = 0;
        Do(() =>
        {
            before = Editor.Draft.Entries.Count;
            var loose = Editor.Draft.Entries.Where(e => e.PartName == "fuelTank").ToList();
            Check(before == 4 && loose.Count == 3 && loose.All(e => !Editor.Draft.IsConnectedToRoot(e.EntryId)), $"the three tanks must be loose now ({before} entries, {loose.Count} tanks, connected: {string.Join(",", loose.Select(e => Editor.Draft.IsConnectedToRoot(e.EntryId)))})");
            // The middle one of the three: the one that has a parent and a child among the loose tanks.
            var middle = loose.First(e => e.ParentEntryId is { } parent && loose.Any(o => o.EntryId == parent) && loose.Any(o => o.ParentEntryId == e.EntryId));
            _fixes["sym633-stack-middle"] = middle.EntryId;
            Aim(Centre(BoundsOf(Editor.Draft.Entries.ToList().FindIndex(e => e.EntryId == middle.EntryId))), Front);
        });
        Add(() => _stepSeconds > 0.6);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var left = Editor.Draft.Entries.Count;
            _fixes["sym633-stack-pick"] = new { before, left, placing = Editor.Placement.Placing, hand = Editor.Placement.Hand?.Name };
            Check(Editor.Placement.Placing, "a click on the middle of a loose assembly must pick it up");
            Check(left == before - 3, $"a click on the middle of a loose three-part assembly must take all three ({before} entries became {left})");
            Editor.Placement.Cancel();
            Check(Editor.Draft.Entries.Count == before, "a cancelled pick must put the whole assembly back");
        });
    }
}
