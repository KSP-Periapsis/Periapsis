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
/// Plan 754 (<c>-harness editor-fixes -p754 nodes|plane|free|leg|ends</c>): the five editor placement bugs the owner reported on 2026-10-29, each measured through the real hover path:
/// <c>nodes</c> (a node behind a part is neither shown nor snapped to, and a surface hit nearer the camera beats a farther node), <c>plane</c> (the held part's plane faces the camera through the
/// root's centre), <c>free</c> (a side mount with the angle snap off is radial), <c>leg</c> (the LT-1 and LT-05 lie flush), <c>ends</c> (a part on a tank's end lies flat on the collider).
/// </summary>
public sealed partial class EditorCheck
{
    private string? _p754;

    private void AddP754()
    {
        Do(() => _report["fixes"] = _fixes);
        switch (_p754 ?? "")
        {
            case "nodes":
                AddP754Nodes();
                break;
            case "plane":
                AddP754Plane();
                break;
            case "free":
                AddP754Free();
                break;
            case "leg":
                AddP754Leg();
                break;
            case "ends":
                AddP754Ends();
                break;
            case "plates":
                OpenAndWait(CraftFacility.Vab);
                Do(() => ExpandScript(AddP754PlatesSweep));
                break;
            default:
                Do(() => Fail("-p754 takes nodes, plane, free, leg or ends"));
                break;
        }
        Do(Finish);
    }

    /// <summary>The fuel-tank category's parts by name, ordinal. <c>-p754-parts a,b</c> names the parts instead; <c>-p754-skip N -p754-take M</c> cuts a window of the list (the scenario's time limit is 600 s).</summary>
    private List<string> TankNames754()
    {
        var named = FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-p754-parts");
        if (named is not null)
            return named.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var all = Editor.PartCatalogue.ListedParts.Where(p => PartCatalogueQuery.CategoryOf(p) == "FuelTank").Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
        var skip = int.TryParse(FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-p754-skip"), out var s) ? s : 0;
        var take = int.TryParse(FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-p754-take"), out var t) ? t : int.MaxValue;
        return all.Skip(skip).Take(take).ToList();
    }

    /// <summary>
    /// Plan 754: whether a free node of <paramref name="owner"/> at <paramref name="point"/> (assembly frame) is hidden behind another connected part as the camera sees it, by this check's own
    /// ray (the marker count of the older checks expects every free node, and a hidden one is no longer marked).
    /// </summary>
    private bool NodeHidden754(EditorAssemblyDraftEntry owner, Vec3 point)
    {
        var frames = Editor.Scene.Frames;
        var origin = Editor.Scene.Camera.GlobalTransform.Origin;
        var target = frames.ToGodot(point);
        var distance = (target - origin).Length();
        if (distance < 1e-4f)
            return false;
        var meshes = new List<MeshInstance3D>();
        for (var i = 0; i < Editor.Draft.Entries.Count; i++)
        {
            var e = Editor.Draft.Entries[i];
            if (e.EntryId != owner.EntryId && Editor.Draft.IsConnectedToRoot(e.EntryId))
                meshes.AddRange(Editor.Scene.MeshesOf(i));
        }
        return _truthRays.TryCast(meshes, origin, (target - origin) / distance, out var hit, out _, out _) && (hit - origin).Length() < distance - 0.05f;
    }

    private static double Deg(double radians) => radians * 180.0 / Math.PI;

    private static double AngleBetween(Vec3 a, Vec3 b) => Deg(Math.Acos(Math.Clamp(Vec3.Dot(a.Normalized, b.Normalized), -1.0, 1.0)));

    /// <summary>Two unit vectors across a tank's axis, the first the existing checks' side.</summary>
    private static (Vec3 U, Vec3 W) Across754(Vec3 axis)
    {
        var u = Vec3.Cross(axis, Vec3.UnitX);
        if (u.SqrMagnitude < 1e-6)
            u = Vec3.Cross(axis, Vec3.UnitZ);
        u = u.Normalized;
        return (u, Vec3.Cross(axis, u).Normalized);
    }

    // ---- nodes -----------------------------------------------------------------------------------------------------------------

    private void AddP754Nodes()
    {
        OpenAndWait(CraftFacility.Vab);
        ResetHangar("fuelTankSmall");
        // One long tank on the root's side, in front as the camera sees it: it hides the root's top and bottom nodes, which lie on the axis behind it.
        Do(() =>
        {
            PressSegment(Editor.Symmetry.MethodRow, 0);
            PressSegment(Editor.Symmetry.CountRow, 0);
        });
        Place("sideTank", "fuelTank_long", () => Entry(0).AssemblyPose.Position, () => Az(0));
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 2, $"the root with one side tank must be 2 parts, the draft holds {Editor.Draft.Entries.Count}");
            Editor.Placement.Cancel();
            PickFromCatalogue("fuelTankSmall");
        });
        // The cursor goes to the place on screen of the root's top node, which the long tank covers.
        Do(() => AimAtRootNode754("node_stack_top"));
        Add(() =>
        {
            ReportNodeCase754("hiddenTop", "node_stack_top");
            Shot("editor-nodes-754.png");
            return true;
        });
        Do(() => AimAtRootNode754("node_stack_bottom"));
        Add(() =>
        {
            ReportNodeCase754("hiddenBottom", "node_stack_bottom");
            return true;
        });
        // The control: the long tank's own top node is in view and still takes the part.
        Do(() =>
        {
            var frames = Editor.Scene.Frames;
            var camera = Editor.Scene.Camera;
            var node = NodeWorld(1, "node_stack_top");
            _aimTarget = node;
            FlowCheckInput.Motion(View, camera.UnprojectPosition(frames.ToGodot(node)));
        });
        Add(() =>
        {
            var c = Editor.Placement.Candidate;
            _fixes["p754Nodes-visibleControl"] = new { candidate = c is null ? "none" : $"{(c.Surface ? "surface" : "stack")} on {c.ParentEntryId}/{c.ParentNode.Key}" };
            Check(c is { Surface: false } && c.ParentEntryId == Entry(1).EntryId && c.ParentNode.Key == "node_stack_top", "a node in view must still take the part: the long tank's top node");
            return true;
        });
        // A part never blocks its own nodes: the long tank seen from the far side and above, its bottom node on the far side of its own body, still takes the part.
        Do(() =>
        {
            var frames = Editor.Scene.Frames;
            var camera = Editor.Scene.Camera;
            var centre = Entry(1).AssemblyPose.Position;
            camera.SetFreeView(frames.ToGodot(centre + Az(0).Normalized * 9.0 + frames.Up * 6.0), frames.ToGodot(centre));
            camera.Pose();
            var node = NodeWorld(1, "node_stack_bottom");
            _aimTarget = node;
            FlowCheckInput.Motion(View, camera.UnprojectPosition(frames.ToGodot(node)));
        });
        Add(() =>
        {
            var c = Editor.Placement.Candidate;
            _fixes["p754Nodes-ownBottomFromAbove"] = new { candidate = c is null ? "none" : $"{(c.Surface ? "surface" : "stack")} on {c.ParentEntryId}/{c.ParentNode.Key}", hover = Editor.Placement.HoverText, markersShown = Editor.Placement.NodeMarkerCounts754.Shown, freeNodes = Editor.Placement.NodeMarkerCounts754.Free };
            Check(c is { Surface: false } && c.ParentEntryId == Entry(1).EntryId && c.ParentNode.Key == "node_stack_bottom", $"a part must not block its own bottom node seen from above: {Editor.Placement.HoverText}");
            return true;
        });
        // The same for the root, seen from the side away from the long tank (only its own body is in the way of its bottom node).
        Do(() =>
        {
            var frames = Editor.Scene.Frames;
            var camera = Editor.Scene.Camera;
            var centre = Entry(0).AssemblyPose.Position;
            camera.SetFreeView(frames.ToGodot(centre - Az(0).Normalized * 9.0 + frames.Up * 6.0), frames.ToGodot(centre));
            camera.Pose();
            var node = NodeWorld(0, "node_stack_bottom");
            _aimTarget = node;
            FlowCheckInput.Motion(View, camera.UnprojectPosition(frames.ToGodot(node)));
        });
        Add(() =>
        {
            var c = Editor.Placement.Candidate;
            _fixes["p754Nodes-ownRootBottomFromAbove"] = new { candidate = c is null ? "none" : $"{(c.Surface ? "surface" : "stack")} on {c.ParentEntryId}/{c.ParentNode.Key}", hover = Editor.Placement.HoverText };
            Check(c is { Surface: false } && c.ParentEntryId == Entry(0).EntryId && c.ParentNode.Key == "node_stack_bottom", $"the root must not block its own bottom node seen from above: {Editor.Placement.HoverText}");
            return true;
        });
    }

    /// <summary>
    /// Plan 921: a part in contact by a stack node does not hide the owner's nodes. A tank with a small tank stacked under it, seen from high above: the small tank's free bottom node lies behind the upper
    /// tank on the view ray. Both free nodes (the upper tank's top, the lower tank's bottom) are marked. The root with a tank stuck on its side (a surface mount) still hides what is behind it
    /// (<c>-p754 nodes</c> checks that).
    /// </summary>
    public void AddNodeNeighbour921()
    {
        ResetHangar("fuelTank");
        Place("stacked under", "fuelTankSmall", () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTankSmall", "node_stack_top"), () => Front);
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 2 && Entry(1).ParentEntryId == Entry(0).EntryId, "the small tank must hang under the tank");
            Editor.Placement.Cancel();
            PickFromCatalogue("fuelTankSmall");
            var frames = Editor.Scene.Frames;
            var camera = Editor.Scene.Camera;
            var centre = Entry(1).AssemblyPose.Position;
            camera.SetFreeView(frames.ToGodot(centre + frames.Up * 15.0 + Front.Normalized * 2.0), frames.ToGodot(centre));
            camera.Pose();
            _aimTarget = NodeWorld(1, "node_stack_bottom");
            FlowCheckInput.Motion(View, camera.UnprojectPosition(frames.ToGodot(_aimTarget)));
        });
        Wait(0.3);
        Do(() =>
        {
            var counts = Editor.Placement.NodeMarkerCounts754;
            var hidden = NodeHidden754(Entry(1), NodeWorld(1, "node_stack_bottom"));
            _fixes["nodeNeighbour921"] = new { free = counts.Free, shown = counts.Shown, hiddenByUpperTankRay = hidden };
            Check(counts.Free == 2 && counts.Shown == 2, $"both free nodes must be offered, {counts.Shown} marked of {counts.Free} free");
            Editor.Placement.Cancel();
        });
    }

    /// <summary>
    /// Plan 921 (the owner's case): a quad coupler plate with one engine on its bottom node 1. The engine's mesh is in the way of the plate's other bottom nodes (they are 1.25 m apart, the engine is
    /// about as wide), seen from the side; all three are still offered while an engine is in hand (4 free nodes: top and three bottoms, all marked).
    /// </summary>
    public void AddNodePlate921()
    {
        ResetHangar("adapterLargeSmallQuad");
        Place("engine on the plate", "liquidEngine", () => NodeWorld(0, "node_stack_bottom01") - NodeLocal(Editor.PartCatalogue, "liquidEngine", "node_stack_top"), () => Front);
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 2 && Entry(1).ParentEntryId == Entry(0).EntryId, "the engine must hang on the plate");
            Editor.Placement.Cancel();
            PickFromCatalogue("liquidEngine");
            var frames = Editor.Scene.Frames;
            var camera = Editor.Scene.Camera;
            // Along the line of nodes 1 and 2 (the plate's own Z), at their height: the engine on node 1 stands between the camera and node 2.
            var onNode1 = NodeWorld(0, "node_stack_bottom01");
            var along = (onNode1 - NodeWorld(0, "node_stack_bottom02")).Normalized;
            camera.SetFreeView(frames.ToGodot(onNode1 + along * 9.0 - frames.Up * 0.8),frames.ToGodot(NodeWorld(0, "node_stack_bottom02")));
            camera.Pose();
            _aimTarget = NodeWorld(0, "node_stack_bottom02");
            FlowCheckInput.Motion(View, camera.UnprojectPosition(frames.ToGodot(_aimTarget)));
        });
        Wait(0.3);
        Do(() =>
        {
            var counts = Editor.Placement.NodeMarkerCounts754;
            var hiddenCount = new[] { "node_stack_bottom02", "node_stack_bottom03", "node_stack_bottom04" }.Count(k => NodeHidden754(Entry(0), NodeWorld(0, k)));
            _fixes["nodePlate921"] = new { free = counts.Free, shown = counts.Shown, otherBottomsHiddenByTheEngineRay = hiddenCount, engineOnNode = Entry(1).ParentNodeKey, enginePos = Entry(1).AssemblyPose.Position.ToString(), node1 = NodeWorld(0, "node_stack_bottom01").ToString(), node2 = NodeWorld(0, "node_stack_bottom02").ToString(), camera = Editor.Scene.Camera.GlobalTransform.Origin.ToString(), hover = Editor.Placement.HoverText };
            // otherBottomsHiddenByTheEngineRay is reported, not required: the camera cannot go below the floor, and from the side at the plate's height the ray only grazes the engine's top face.
            // Free: the plate's top, its three other bottoms, and the engine's own bottom node.
            Check(counts.Free == 5 && counts.Shown == counts.Free, $"the plate's other bottom nodes must stay offered with one engine on it: {counts.Shown} marked of {counts.Free} free");
            Editor.Placement.Cancel();
        });
    }

    /// <summary>
    /// Plan 1001: with Mirror 2x and 4x an engine placed on one bottom node of the quad coupler plate puts its copies on the plate's other free bottom nodes: 2x gives two engines on two distinct
    /// bottom nodes (the diagonal one), 4x four engines on the four, none closer than half a metre to another. A tank under a plain tank (no matching nodes beside it) gets no copy.
    /// </summary>
    public void AddMirrorPlateNodes1001()
    {
        foreach (var count in new[] { 2, 4 })
        {
            var n = count;
            ResetHangar("adapterLargeSmallQuad");
            Do(() =>
            {
                Editor.Draft.ToolMethod = EditorSymmetryMethod.Mirror;
                Editor.Draft.RadialCount = n;
            });
            Place($"mirror {n}x engine on the plate", "liquidEngine", () => NodeWorld(0, "node_stack_bottom01") - NodeLocal(Editor.PartCatalogue, "liquidEngine", "node_stack_top"), () => Front);
            Do(() =>
            {
                var engines = Editor.Draft.Entries.Where(e => e.PartName == "liquidEngine").ToList();
                var keys = engines.Select(e => e.ParentNodeKey).Where(k => k is not null && k.StartsWith("node_stack_bottom", StringComparison.Ordinal)).Distinct().Count();
                var onPlate = engines.Count(e => e.ParentEntryId == Entry(0).EntryId);
                var nearest = double.MaxValue;
                for (var a = 0; a < engines.Count; a++)
                    for (var b = a + 1; b < engines.Count; b++)
                        nearest = Math.Min(nearest, (engines[a].AssemblyPose.Position - engines[b].AssemblyPose.Position).Magnitude);
                _fixes["mirrorPlate1001-" + n] = new { engines = engines.Count, onPlate, distinctBottomNodes = keys, nearestPairMetres = nearest };
                Check(engines.Count == n && onPlate == n && keys == n, $"mirror {n}x on the plate: {engines.Count} engines, {onPlate} on the plate, {keys} distinct bottom nodes");
                Check(nearest > 0.5, $"mirror {n}x on the plate: the engines must not overlap, nearest pair {nearest:F2} m");
            });
        }
        ResetHangar("fuelTank");
        Do(() =>
        {
            Editor.Draft.ToolMethod = EditorSymmetryMethod.Mirror;
            Editor.Draft.RadialCount = 2;
        });
        Place("mirror 2x tank under a tank", "fuelTankSmall", () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTankSmall", "node_stack_top"), () => Front);
        Do(() =>
        {
            _fixes["mirrorPlate1001-plain"] = new { parts = Editor.Draft.Entries.Count };
            Check(Editor.Draft.Entries.Count == 2, $"a stack mount on a single-node parent must give no copy, the draft holds {Editor.Draft.Entries.Count} parts");
        });
    }

    private void AimAtRootNode754(string nodeKey)
    {
        var frames = Editor.Scene.Frames;
        var centre = Entry(0).AssemblyPose.Position;
        var camera = Editor.Scene.Camera;
        var from = Az(0);
        camera.SetFreeView(frames.ToGodot(centre + from.Normalized * 9.0), frames.ToGodot(centre));
        camera.Pose();
        var node = NodeWorld(0, nodeKey);
        _aimTarget = node;
        FlowCheckInput.Motion(View, camera.UnprojectPosition(frames.ToGodot(node)));
    }

    private void ReportNodeCase754(string label, string nodeKey)
    {
        var frames = Editor.Scene.Frames;
        var camera = Editor.Scene.Camera;
        var c = Editor.Placement.Candidate;
        var camPos = camera.GlobalTransform.Origin;
        var nodeGodot = frames.ToGodot(NodeWorld(0, nodeKey));
        // The truth, from the drawn meshes of the other part: the nearest hit of the view ray to the root's node.
        var direction = (nodeGodot - camPos).Normalized();
        var blocked = _truthRays.TryCast(Editor.Scene.MeshesOf(1), camPos, direction, out var hit, out _, out _) && (hit - camPos).Length() < (nodeGodot - camPos).Length() - 0.05f;
        var snappedToHidden = c is { Surface: false } && c.ParentEntryId == Entry(0).EntryId && c.ParentNode.Key == nodeKey;
        var counts = Editor.Placement.NodeMarkerCounts754;
        _fixes["p754Nodes-" + label] = new { rootNodeHiddenByTheLongTank = blocked, candidate = c is null ? "none" : $"{(c.Surface ? "surface" : "stack")} on {c.ParentEntryId}/{c.ParentNode.Key}", snappedToHiddenNode = snappedToHidden, markersShown = counts.Shown, freeNodes = counts.Free, hover = Editor.Placement.HoverText };
        Check(blocked, $"{label}: the root's {nodeKey} must be hidden behind the long tank (the check's own setup)");
        Check(!snappedToHidden, $"{label}: the part must not snap to the root's {nodeKey}, hidden behind the long tank: {Editor.Placement.HoverText}");
        Check(c is { Surface: true } && c.ParentEntryId == Entry(1).EntryId, $"{label}: with the cursor on the long tank the part must lie on its surface (a surface hit nearer than the node beats it): {Editor.Placement.HoverText}");
        Check(counts.Shown < counts.Free, $"{label}: the hidden free nodes must not be marked: {counts.Shown} marked of {counts.Free} free");
    }

    // ---- plane -----------------------------------------------------------------------------------------------------------------

    private void AddP754Plane()
    {
        foreach (var facility in new[] { CraftFacility.Vab, CraftFacility.Sph })
        {
            var building = facility;
            OpenAndWait(building);
            ResetHangar("fuelTank");
            Do(() =>
            {
                PressSegment(Editor.Symmetry.CountRow, 0);
                PickFromCatalogue("fuelTank");
            });
            foreach (var azimuth in new[] { 0.0, 45.0, 80.0, 90.0, 100.0, 180.0 })
            {
                var az = azimuth;
                Do(() =>
                {
                    var frames = Editor.Scene.Frames;
                    var centre = Entry(0).AssemblyPose.Position;
                    var from = Az(az);
                    var camera = Editor.Scene.Camera;
                    camera.SetFreeView(frames.ToGodot(centre + from.Normalized * 9.0), frames.ToGodot(centre));
                    camera.Pose();
                    var rootScreen = camera.UnprojectPosition(frames.ToGodot(centre));
                    _p754Cursor = rootScreen + new Vector2(260, -90);
                    FlowCheckInput.Motion(View, _p754Cursor);
                });
                Add(() =>
                {
                    var frames = Editor.Scene.Frames;
                    var camera = Editor.Scene.Camera;
                    var centre = Entry(0).AssemblyPose.Position;
                    var forward = -camera.GlobalTransform.Basis.Z;
                    var origin = camera.GlobalTransform.Origin;
                    var ghost = frames.ToGodot(Editor.Placement.GhostPose.Position);
                    var rootWorld = frames.ToGodot(centre);
                    var depthGhost = (ghost - origin).Dot(forward);
                    var depthRoot = (rootWorld - origin).Dot(forward);
                    var screen = camera.IsPositionBehind(ghost) ? new Vector2(float.NaN, float.NaN) : camera.UnprojectPosition(ghost);
                    var err = (screen - _p754Cursor).Length();
                    var free = Editor.Placement.Candidate is null;
                    _fixes[$"p754Plane-{building}-az{az:0}"] = new { depthGhost, depthRoot, depthDelta = depthGhost - depthRoot, screenError = err, free, behind = camera.IsPositionBehind(ghost) };
                    Check(free, $"{building} az {az}: the held tank must be free there (not snapped), the check's own setup");
                    Check(Math.Abs(depthGhost - depthRoot) < 0.01, $"{building} az {az}: the held part must move across the screen at the root's depth: it is {depthGhost - depthRoot:F3} m off");
                    Check(err < 1.5, $"{building} az {az}: the held part must sit under the cursor, it is {err:F1} px off");
                    if (az is 0.0 or 90.0)
                        Shot($"editor-plane-754-{building}-az{az:0}.png");
                    return true;
                });
            }
            Do(() => Editor.Placement.Cancel());
        }
    }

    private Vector2 _p754Cursor;

    // ---- free (angle snap off) -------------------------------------------------------------------------------------------------

    private void AddP754Free()
    {
        OpenAndWait(CraftFacility.Vab);
        Do(() => ExpandScript(AddP754FreeSweep));
    }

    private void AddP754FreeSweep()
    {
        foreach (var tank in TankNames754())
        {
            var tankName = tank;
            if (Editor.Models.Definition(tankName) is null)
                continue;
            ResetHangar(tankName);
            foreach (var snap in new[] { false, true })
            foreach (var azimuth in new[] { 7.0, 37.0, 109.0 })
            {
                var s = snap;
                var az = azimuth;
                Do(() =>
                {
                    Editor.Draft.SurfaceSnap = s;
                    if (!Editor.Placement.Placing || Editor.Placement.Hand?.Name != "batteryPack")
                    {
                        Editor.Placement.Cancel();
                        PickFromCatalogue("batteryPack");
                    }
                    var pose = Entry(0).AssemblyPose;
                    var axis = pose.Rotation.Rotate(Vec3.UnitY).Normalized;
                    var (u, w) = Across754(axis);
                    var radial = u * Math.Cos(az * Math.PI / 180.0) + w * Math.Sin(az * Math.PI / 180.0);
                    Aim(pose.Position + axis * 0.15, radial + axis * 0.4);
                });
                Add(() =>
                {
                    var pose = Entry(0).AssemblyPose;
                    var axis = pose.Rotation.Rotate(Vec3.UnitY).Normalized;
                    var hit = Editor.Placement.SurfaceHit;
                    var radial = hit.Point - pose.Position - axis * Vec3.Dot(hit.Point - pose.Position, axis);
                    var normalFromRadial = AngleBetween(hit.Normal, radial);
                    var ghost = Editor.Placement.GhostPose;
                    var partUp = ghost.Rotation.Rotate(Vec3.UnitY);
                    var upToAxis = Math.Min(AngleBetween(partUp, axis), AngleBetween(partUp, -axis));
                    var surface = Editor.Placement.Candidate is { Surface: true };
                    _fixes[$"p754Free-{tankName}-snap{(s ? 1 : 0)}-az{az:0}"] = new { surface, normalOffRadialDeg = normalFromRadial, partUpOffAxisDeg = upToAxis };
                    if (!surface)
                        return true; // the cursor ray met nothing mountable there (a nozzle, an open end): nothing to measure
                    // A round cylinder side (no slope along the axis): the normal is radial. A cone or a rounded-rectangle hull (the Mk2 and Mk3 fuselages) is not that, and is left out.
                    var cylinderSide = EditorSurfaceAttach.IsOnRoundHull(pose, hit.Point, hit.Normal) && Math.Abs(Vec3.Dot(hit.Normal, axis)) < 0.01;
                    if (cylinderSide)
                        Check(normalFromRadial < 1.0, $"{tankName} snap {s} az {az}: the mount normal must be radial, it is {normalFromRadial:F1} degrees off");
                    if (tankName == "fuelTank" && !s && az == 37.0)
                        Shot("editor-free-754.png");
                    return true;
                });
            }
            Do(() => Editor.Placement.Cancel());
        }
        Do(() => Editor.Draft.SurfaceSnap = true);
    }

    // ---- leg -------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The drawn faces of a held part within <paramref name="radius"/> of <paramref name="point"/> (assembly frame), grouped by their outward normal (within 8 degrees of the group's largest face):
    /// each group's area-weighted normal and area. The mounting plate is the group whose normal is nearest the surface normal and whose area is not small.
    /// </summary>
    private List<(Vec3 Normal, double Area)> FaceGroups754(Node3D holder, Vec3 point, double radius)
    {
        var frames = Editor.Scene.Frames;
        var faces = new List<(Vec3 N, double A)>();
        foreach (var mesh in EditorPartModels.Meshes(holder))
        {
            if (mesh.Mesh is not { } resource)
                continue;
            var verts = resource.GetFaces();
            var to = mesh.GlobalTransform;
            for (var i = 0; i + 2 < verts.Length; i += 3)
            {
                var a = frames.ToAssembly(to * verts[i]);
                var b = frames.ToAssembly(to * verts[i + 1]);
                var c = frames.ToAssembly(to * verts[i + 2]);
                if (((a + b + c) / 3.0 - point).Magnitude > radius)
                    continue;
                var cross = Vec3.Cross(b - a, c - a);
                var area = cross.Magnitude * 0.5;
                if (area > 1e-9)
                    faces.Add((cross.Normalized, area));
            }
        }
        var groups = new List<(Vec3 Sum, double Area, Vec3 Seed)>();
        foreach (var face in faces.OrderByDescending(f => f.A))
        {
            var found = -1;
            for (var g = 0; g < groups.Count; g++)
            {
                if (AngleBetween(groups[g].Seed, face.N) < 8.0)
                {
                    found = g;
                    break;
                }
            }
            if (found < 0)
                groups.Add((face.N * face.A, face.A, face.N));
            else
                groups[found] = (groups[found].Sum + face.N * face.A, groups[found].Area + face.A, groups[found].Seed);
        }
        return groups.Select(g => (g.Sum.Normalized, g.Area)).OrderByDescending(g => g.Area).ToList();
    }

    private static void Tree754(Node n, int depth, List<string> lines)
    {
        if (n is MeshInstance3D o && EditorScene.IsOutlineName(o.Name))
            return;
        var detail = "";
        if (n is Node3D n3)
        {
            var e = n3.Basis.GetEuler() * (180f / Mathf.Pi);
            detail = $" pos ({n3.Position.X:F3},{n3.Position.Y:F3},{n3.Position.Z:F3}) euler ({e.X:F1},{e.Y:F1},{e.Z:F1}) scale ({n3.Basis.Scale.X:F2},{n3.Basis.Scale.Y:F2},{n3.Basis.Scale.Z:F2}) vis={n3.Visible}";
        }
        lines.Add(new string(' ', depth * 2) + n.Name + (n is MeshInstance3D ? " [mesh]" : "") + detail);
        foreach (var c in n.GetChildren())
            Tree754(c, depth + 1, lines);
    }

    private void AddP754Leg()
    {
        OpenAndWait(CraftFacility.Vab);
        foreach (var leg in new[] { "landingLeg1", "landingLeg1-2", "miniLandingLeg" })
        foreach (var snap in new[] { false, true })
        foreach (var azimuth in new[] { 20.0, 110.0, -45.0 })
        {
            var legName = leg;
            var s = snap;
            var az = azimuth;
            ResetHangar("fuelTank");
            Do(() =>
            {
                Editor.Draft.SurfaceSnap = s;
                PickFromCatalogue(legName);
                var pose = Entry(0).AssemblyPose;
                var axis = pose.Rotation.Rotate(Vec3.UnitY).Normalized;
                var (u, w) = Across754(axis);
                var radial = u * Math.Cos(az * Math.PI / 180.0) + w * Math.Sin(az * Math.PI / 180.0);
                Aim(pose.Position + axis * 0.1, radial + axis * 0.1);
            });
            Add(() =>
            {
                var pose = Entry(0).AssemblyPose;
                var axis = pose.Rotation.Rotate(Vec3.UnitY).Normalized;
                var hit = Editor.Placement.SurfaceHit;
                var ghost = Editor.Placement.GhostPose;
                var def = Editor.Models.Definition(legName)!;
                EditorPlacement.TryGetSurfaceNode(def.GetAttachmentNodes(), out var node);
                var groups = Editor.Scene.InHandHolder is { } holder ? FaceGroups754(holder, hit.Point, 0.4) : new List<(Vec3 Normal, double Area)>();
                // The mounting plate: the face group most nearly facing into the tank (its normal against the surface normal) among those with at least a fifth of the biggest group's area.
                var big = groups.Count == 0 ? 0 : groups[0].Area;
                var plateGroup = groups.Where(g => g.Area >= 0.2 * big).OrderBy(g => AngleBetween(g.Normal, -hit.Normal)).Cast<(Vec3 Normal, double Area)?>().FirstOrDefault();
                var plate = plateGroup?.Normal ?? -hit.Normal;
                var count = groups.Count;
                var nodeDirWorld = ghost.Rotation.Rotate(EditorPlacement.Direction(node).Normalized);
                var radial = hit.Point - pose.Position - axis * Vec3.Dot(hit.Point - pose.Position, axis);
                var plateOff = AngleBetween(plate, -hit.Normal);
                var nodeOff = Math.Min(AngleBetween(nodeDirWorld, hit.Normal), AngleBetween(nodeDirWorld, -hit.Normal));
                var normalOff = AngleBetween(hit.Normal, radial);
                var below = Deg(Math.Asin(Math.Clamp(-Vec3.Dot(ghost.Rotation.Rotate(Vec3.UnitY), Editor.Scene.Frames.Up), -1, 1)));
                _fixes[$"p754Leg-{legName}-snap{(s ? 1 : 0)}-az{az:0}"] = new { plateNormalOffMountNormalDeg = plateOff, nodeDirOffMountNormalDeg = nodeOff, mountNormalOffRadialDeg = normalOff, plateNormalLocal = V(ghost.Rotation.Inverse.Rotate(plate)), faceGroups = count, topGroups = groups.Take(4).Select(g => new { areaPercent = Math.Round(100.0 * g.Area / Math.Max(1e-9, groups.Sum(x => x.Area)), 1), offSurfaceNormalDeg = Math.Round(AngleBetween(g.Normal, -hit.Normal), 1) }).ToArray(), nodeDir = V(EditorPlacement.Direction(node)), plateNormalWorld = V(plate), mountNormal = V(hit.Normal) };
                Check(Editor.Placement.Candidate is { Surface: true }, $"{legName} must mount on the tank's side");
                Check(plateOff < 3.0, $"{legName} snap {s} az {az}: the mounting plate must lie flush on the tank: its normal is {plateOff:F1} degrees off the surface normal");
                if (legName == "landingLeg1" && s && az == -45.0)
                {
                    // The original's own result, read from a stock craft (the Munsplorer's LT-1 on a tank, 45 degrees round it, parent unturned): the rotation it gave the leg, as the file wrote it.
                    var original = new Quat(-0.0732365176, 0.90680325, 0.176808581, 0.375610203);
                    var dot = Math.Abs(original.X * ghost.Rotation.X + original.Y * ghost.Rotation.Y + original.Z * ghost.Rotation.Z + original.W * ghost.Rotation.W);
                    var degrees = Deg(2.0 * Math.Acos(Math.Min(1.0, dot)));
                    _fixes["p754LegOriginal"] = new { degreesFromTheOriginalsRotation = degrees, ghost = new[] { ghost.Rotation.X, ghost.Rotation.Y, ghost.Rotation.Z, ghost.Rotation.W } };
                    Check(degrees < 1.0, $"the LT-1 held on a tank's side with no key pressed must have the rotation the original gave it (the stock Munsplorer's), it is {degrees:F1} degrees off");
                }
                if (az == 20.0 && !s)
                {
                    Shot($"editor-leg-754-{legName}.png");
                    if (Editor.Scene.InHandHolder is { } tree)
                    {
                        var lines = new List<string>();
                        Tree754(tree, 0, lines);
                        _fixes[$"p754LegTree-{legName}"] = lines;
                    }
                }
                return true;
            });
        }
    }

    /// <summary>Every part with a surface node (<c>-p754 plates</c>): the dominant drawn face within 10 cm of the node against the node's direction (the part held free, no key pressed).</summary>
    private void AddP754PlatesSweep()
    {
        var parts = Editor.PartCatalogue.ListedParts.Where(p => EditorPlacement.TryGetSurfaceNode(p.GetAttachmentNodes(), out _)).Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
        var skip = int.TryParse(FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-p754-skip"), out var s0) ? s0 : 0;
        var take = int.TryParse(FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-p754-take"), out var t0) ? t0 : int.MaxValue;
        parts = parts.Skip(skip).Take(take).ToList();
        _fixes["p754PlatesParts"] = parts.Count;
        Do(() =>
        {
            Editor.Placement.Cancel();
            Editor.Draft.Clear();
            Editor.Scene.Rebuild(Editor.Draft);
            PickFromCatalogue("fuelTank");
        });
        foreach (var part in parts)
        {
            var name = part;
            Do(() =>
            {
                Editor.Placement.Cancel();
                PickFromCatalogue(name);
                var camera = Editor.Scene.Camera;
                var frames = Editor.Scene.Frames;
                camera.SetFreeView(frames.ToGodot(new Vec3(0, 0, -6)), frames.ToGodot(new Vec3(0, 0, 0)));
                camera.Pose();
                FlowCheckInput.Motion(View, camera.UnprojectPosition(frames.ToGodot(new Vec3(1.5, 0, 0))));
            });
            Add(() =>
            {
                var def = Editor.Models.Definition(name)!;
                EditorPlacement.TryGetSurfaceNode(def.GetAttachmentNodes(), out var node);
                var ghost = Editor.Placement.GhostPose;
                var nodePoint = ghost.TransformPoint(EditorPlacement.Position(node));
                var dir = ghost.Rotation.Rotate(EditorPlacement.Direction(node).Normalized);
                var groups = Editor.Scene.InHandHolder is { } holder ? FaceGroups754(holder, nodePoint, 0.1) : new List<(Vec3 Normal, double Area)>();
                var total = groups.Sum(g => g.Area);
                if (groups.Count == 0 || total < 1e-6)
                {
                    _fixes["p754Plate-" + name] = new { faces = 0 };
                    return true;
                }
                var top = groups[0];
                var off = Math.Min(AngleBetween(top.Normal, dir), AngleBetween(top.Normal, -dir));
                _fixes["p754Plate-" + name] = new { nodeDir = V(EditorPlacement.Direction(node)), topFaceNormalLocal = V(ghost.Rotation.Inverse.Rotate(top.Normal)), topAreaShare = top.Area / total, offNodeDirDeg = off, groups = groups.Count };
                return true;
            });
        }
        Do(() => Editor.Placement.Cancel());
    }

    // ---- ends ------------------------------------------------------------------------------------------------------------------

    private void AddP754Ends()
    {
        OpenAndWait(CraftFacility.Vab);
        Do(() => ExpandScript(AddP754EndsSweep));
    }

    /// <summary>Runs <paramref name="build"/> from inside a step so the steps it adds run next, before the steps already queued.</summary>
    private void ExpandScript(Action build)
    {
        var tail = _script.GetRange(_step + 1, _script.Count - _step - 1);
        _script.RemoveRange(_step + 1, tail.Count);
        build();
        _script.AddRange(tail);
    }

    private void AddP754EndsSweep()
    {
        var tanks = TankNames754();
        _fixes["p754EndsTanks"] = tanks.Count;
        foreach (var tank in tanks)
        {
            var tankName = tank;
            ResetHangar(tankName);
            foreach (var end in new[] { 1.0, -1.0 })
            foreach (var fraction in new[] { 0.3, 0.7, 0.92 })
            {
                var e = end;
                var f = fraction;
                Do(() =>
                {
                    if (!Editor.Placement.Placing)
                        PickFromCatalogue("sensorThermometer");
                    Editor.Draft.SurfaceSnap = false; // the angle snap moves the point round the axis: the check compares points on the collider, so it is off
                    var pose = Entry(0).AssemblyPose;
                    var axis = pose.Rotation.Rotate(Vec3.UnitY).Normalized * e;
                    var (u, _) = Across754(axis);
                    var drawn = BoundsOf(0);
                    var corners = new[] { drawn.Min, drawn.Max, new Vec3(drawn.Min.X, drawn.Max.Y, drawn.Min.Z), new Vec3(drawn.Max.X, drawn.Min.Y, drawn.Max.Z), new Vec3(drawn.Min.X, drawn.Min.Y, drawn.Max.Z), new Vec3(drawn.Max.X, drawn.Max.Y, drawn.Min.Z), new Vec3(drawn.Min.X, drawn.Max.Y, drawn.Max.Z), new Vec3(drawn.Max.X, drawn.Min.Y, drawn.Min.Z) };
                    var top = corners.Max(c => Vec3.Dot(c, axis));
                    var radius = corners.Max(c => (c - pose.Position - axis * Vec3.Dot(c - pose.Position, axis)).Magnitude);
                    var target = pose.Position + axis * (top - Vec3.Dot(pose.Position, axis)) + u * (f * radius / Math.Sqrt(2.0)); // the corners of the drawn box are at the radius times root two
                    _p754Top = top;
                    _p754Radius = radius;
                    Aim(target, axis * 0.6 + u);
                });
                Add(() =>
                {
                    var pose = Entry(0).AssemblyPose;
                    var axis = pose.Rotation.Rotate(Vec3.UnitY).Normalized * e;
                    var hit = Editor.Placement.SurfaceHit;
                    var holder = Editor.Scene.HolderAt(0);
                    var colliders = holder is null ? 0 : EditorPartModels.Colliders(holder).Count;
                    var colliderTop = ColliderRange(0, axis)?.Max;
                    var def = Editor.Models.Definition(tankName)!;
                    var flat = Math.Abs(Vec3.Dot(hit.Normal, axis));
                    var height = Vec3.Dot(hit.Point, axis);
                    var gapToCollider = colliderTop is { } ct ? height - ct : double.NaN;
                    var surface = Editor.Placement.Candidate is { Surface: true };
                    var tankLike = EditorPartModels.IsTank(def);
                    // The truth, from the meshes alone: the cursor ray against the tank's collision meshes and against its drawn skin.
                    var frames = Editor.Scene.Frames;
                    var camera = Editor.Scene.Camera;
                    var screen = camera.UnprojectPosition(frames.ToGodot(_aimTarget));
                    var rayOrigin = camera.ProjectRayOrigin(screen);
                    var rayDirection = camera.ProjectRayNormal(screen);
                    Vector3 cp = default, cn = default;
                    var colliderHit = holder is not null && _truthRays.TryCast(EditorPartModels.Colliders(holder), rayOrigin, rayDirection, out cp, out _, out cn);
                    var drawnHit = _truthRays.TryCast(Editor.Scene.MeshesOf(0), rayOrigin, rayDirection, out var dp, out _, out var dn);
                    var offCollider = colliderHit ? (frames.ToAssembly(cp) - hit.Point).Magnitude : double.NaN;
                    var normalVsCollider = colliderHit ? Vec3.Dot(frames.DirectionToAssembly(cn).Normalized, hit.Normal) : double.NaN;
                    var drawnOffCollider = colliderHit && drawnHit ? (frames.ToAssembly(dp) - frames.ToAssembly(cp)).Magnitude : double.NaN;
                    _fixes[$"p754End-{tankName}-end{(e > 0 ? "T" : "B")}-f{f}"] = new { surface, normalDotAxis = flat, height, drawnTop = _p754Top, colliderTop, gapToCollider, colliders, isTank = tankLike, radius = _p754Radius, offCollider, normalVsCollider, drawnOffCollider, hover = Editor.Placement.HoverText };
                    if (colliderHit && offCollider > 0.05 && FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-p754-shots") is not null)
                        Shot($"editor-end-754-{tankName}-{(e > 0 ? "T" : "B")}-{f}.png");
                    if (!surface || !colliderHit || !tankLike)
                        return true; // no collision mesh under the cursor (an engine's nozzle, a hole in a torus), or not a tank by the rule: nothing to measure
                    Check(offCollider < 0.005 && normalVsCollider > 0.999, $"{tankName} end {e} at {f}: the mount must lie on the tank's collision mesh: it is {offCollider * 1000:F1} mm off it, normals dot {normalVsCollider:F4} (the drawn skin is {drawnOffCollider * 1000:F0} mm from it)");
                    return true;
                });
            }
            Do(() => Editor.Placement.Cancel());
        }
    }

    private double _p754Top;
    private double _p754Radius;
}
