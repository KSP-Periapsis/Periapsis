// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-nodes</c> scenario (plan 319): a pod, a tank and a radial decoupler in the assembly building, then a part held over them. While it is held every free stack
/// node of the placed parts and every node of the held part carries a marker, at the projected position of the node (2 px), coloured by whether the shared rules let the held part
/// mate there, the same size on screen at two zooms, and gone again when nothing is held. 100 randomized hover points never choose a ghost (the held part and its symmetry copies)
/// as the parent, and a surface mount always lies on the nearest drawn part under the cursor; a part dropped on the radial decoupler attaches to the decoupler.
/// Arguments as for <c>editor</c>. Writes <c>harness-editor-nodes.json</c>, <c>editor-nodes-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The attach-node marker scenario (plan 319, <c>EditorCheck.Nodes.cs</c>).</summary>
    public const string NodesScenario = "editor-nodes";

    private bool _nodesMode;

    private void AddNodesScript()
    {
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_NODES_BAY") == "1")
        {
            AddBayScript();
            return;
        }
        var catalogue = () => Editor.PartCatalogue;
        Do(() => PickFromCatalogue("mk1pod_v2"));
        Place("fuelTank", "fuelTank",
            () => NodeWorld(0, "node_stack_bottom") - NodeLocal(catalogue(), "fuelTank", "node_stack_top"), () => Front,
            text => Check(text.StartsWith("candidate=0/node_stack_bottom<-node_stack_top"), "the tank must snap to the pod's bottom node: " + text));
        Do(() =>
        {
            PressSegment(Editor.Symmetry.MethodRow, 0);
            PressSegment(Editor.Symmetry.CountRow, 0);
        });
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_NODES_SURFACE") == "1")
        {
            AddSurfaceMountScript();
            return;
        }
        Place("radialDecoupler", "radialDecoupler",
            () => Entry(1).AssemblyPose.Position + new Vec3(0, 0.3, 0), () => Az(-45),
            text => Check(text.Contains("surface") && text.Contains("copies=0"), "the decoupler must lie on the tank hull: " + text));

        // 1. Holding a tank in free air: markers on the free nodes of the three placed parts and on the held part's own nodes.
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
            Editor.Scene.Camera.Distance = 9;
            Editor.Scene.Camera.YawDegrees = 28;
            Editor.Scene.Camera.PitchDegrees = 12;
            Check(Editor.Draft.Entries.Count == 3, $"the build must hold 3 parts, got {Editor.Draft.Entries.Count}");
            Check(Editor.Scene.NodeMarkers.Count == 0, "no marker may show while nothing is held");
            PickFromCatalogue("fuelTankSmall");
            FlowCheckInput.Motion(View, new Vector2(View.GetVisibleRect().Size.X * 0.68f, View.GetVisibleRect().Size.Y * 0.35f));
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            Check(Editor.Placement.Placing && Editor.Placement.Candidate is null, "the part must be held in free air");
            CheckNodeMarkers("distance9");
            Shot("editor-nodes-held.png");
            Editor.Scene.Camera.Distance = 24;
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            CheckNodeMarkers("distance24");
            Shot("editor-nodes-far.png");
            Editor.Scene.Camera.Distance = 9;
            // A part that mates with no free node (the decoupler has no stack node): the placed nodes show dim, its own surface node shows compatible.
            Editor.Placement.Cancel();
            PickFromCatalogue("radialDecoupler");
            FlowCheckInput.Motion(View, new Vector2(View.GetVisibleRect().Size.X * 0.68f, View.GetVisibleRect().Size.Y * 0.35f));
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            CheckNodeMarkers("decoupler-in-hand", anyPlacedCompatible: false);
            Shot("editor-nodes-incompatible.png");
        });

        // 2. Nothing held: the markers go.
        Do(() => Editor.Placement.Cancel());
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            Check(!Editor.Placement.Placing && Editor.Scene.NodeMarkers.Count == 0, "the markers must be hidden when nothing is held");
            _report["markersAfterCancel"] = Editor.Scene.NodeMarkers.Count;
            Shot("editor-nodes-cancelled.png");
        });

        // 3. Ghosts: Mirror x3 so the held part has two copies, 100 random hover points.
        Do(() =>
        {
            Editor.Scene.Camera.Distance = 9;
            PressSegment(Editor.Symmetry.MethodRow, 0);
            PressKey(Key.X);
            PressKey(Key.X);
            PickFromCatalogue("fuelTankSmall");
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => CheckGhostsNeverParents());

        // 4. A part dropped on the radial decoupler attaches to it.
        Do(() =>
        {
            Editor.Placement.Cancel();
            PressSegment(Editor.Symmetry.CountRow, 0);
        });
        Place("booster on the decoupler", "fuelTankSmall",
            () => Entry(2).AssemblyPose.Position, () => Az(-45),
            text =>
            {
                Check(text.Contains("surface") && text.Contains("copies=0"), "the part must lie on a hull: " + text);
                var parentId = Editor.Placement.Candidate?.ParentEntryId;
                var parent = parentId is not null && Editor.Draft.TryGetEntry(parentId, out var e) ? e.PartName : null;
                Check(parent == "radialDecoupler", "the hover must choose the radial decoupler under the cursor: " + parent);
            },
            shot: () => Shot("editor-nodes-on-decoupler.png"));
        Do(() =>
        {
            var placed = Editor.Draft.Entries[^1];
            var parent = Editor.Draft.TryGetEntry(placed.ParentEntryId ?? "", out var p) ? p.PartName : null;
            _report["droppedPart"] = placed.PartName;
            _report["droppedParent"] = parent;
            Check(placed.PartName == "fuelTankSmall" && parent == "radialDecoupler", $"the dropped part must attach to the radial decoupler, its parent is {parent}");
        });

        // 5. Plan 335: a part not connected to the root (parked, drawn see-through) takes no snap and shows no node markers.
        Place("parked tank", "fuelTank",
            () => Entry(0).AssemblyPose.Position + ScreenRightAssembly() * 3.2, () => Front,
            text => Check(text.StartsWith("candidate=none"), "a tank far from the craft must be placed free: " + text));
        Do(() =>
        {
            var parked = Editor.Draft.Entries[^1];
            Check(!Editor.Draft.IsConnectedToRoot(parked.EntryId), "the free tank must not be connected to the root");
            _report["parkedEntry"] = parked.EntryId;
            PressSegment(Editor.Symmetry.CountRow, 0);
            PickFromCatalogue("fuelTankSmall");
            var last = Editor.Draft.Entries.Count - 1;
            Aim(NodeWorld(last, "node_stack_top") - NodeLocal(Editor.PartCatalogue, "fuelTankSmall", "node_stack_bottom"), Front);
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            Check(Editor.Placement.Candidate is null, "a part held on a parked part's top node must not snap: " + Describe(Editor.Draft, Editor.Placement));
            CheckParkedHidden("stack");
            Shot("editor-ghosts-stack.png");
            Editor.Placement.Cancel();
            PickFromCatalogue("radialDecoupler");
            var last = Editor.Draft.Entries.Count - 1;
            Aim(Entry(last).AssemblyPose.Position, Az(-45));
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            Check(Editor.Placement.Candidate is null, "a radial part held over a parked part's hull must not mount: " + Describe(Editor.Draft, Editor.Placement));
            CheckParkedHidden("surface");
            Shot("editor-ghosts-surface.png");
            Editor.Placement.Cancel();
        });
        Do(() =>
        {
            // The parked part is see-through at the stated opacity.
            var scene = Editor.Scene;
            var holder = scene.HolderAt(Editor.Draft.Entries.Count - 1);
            var meshes = EditorPartModels.Meshes(holder!).ToList(); // the entry was just added, so its holder exists
            var worst = meshes.Max(m => Math.Abs(m.Transparency - EditorScene.ParkedTransparency));
            _report["parkedTransparency"] = EditorScene.ParkedTransparency;
            Check(meshes.Count > 0 && worst < 1e-4, "the parked part must be drawn at the parked transparency");
            float parkedTransparency = EditorScene.ParkedTransparency; // a local, so a change of the constant is still caught here
            Check(parkedTransparency is >= 0.30f and <= 0.40f, "parked parts must be 60 to 70 percent opaque");
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
            Editor.Scene.Camera.Distance = 8;
            Editor.Scene.Camera.YawDegrees = 28;
            Editor.Scene.Camera.PitchDegrees = 12;
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot("editor-ghosts-parked.png"));

        // 6. Plan 335: the skinned parts (claws, drills, relay dish, seismic sensor) in the catalogue's pictures; the tile is saved at its own size, 3x enlarged.
        foreach (var skinned in new[] { "GrapplingDevice", "smallClaw", "MiniDrill", "RadialDrill", "commDish", "DeployedSeismicSensor" })
        {
            var name = skinned;
            Do(() => Editor.Previews.Request(new[] { name }));
            Add(() => Editor.Previews.Get(name) is not null || (_stepSeconds > 30 && FailOnce("preview of " + name + " not ready")));
            Do(() =>
            {
                var image = Editor.Previews.Get(name)?.GetImage();
                if (image is null)
                    return;
                image.Resize(image.GetWidth() * 3, image.GetHeight() * 3, Image.Interpolation.Lanczos);
                image.SavePng(System.IO.Path.Combine(_outDir, "editor-skin-" + name + ".png"));
            });
        }

    }

    /// <summary>
    /// Plan 528: the relay dish and the small antenna lie on the pod's hull, and a surface-mounted part shows no free marker on the node it mounted by. Runs as the whole scenario after the
    /// pod and tank when <c>PERIAPSIS_NODES_SURFACE=1</c> (the full scenario's later parts hold a booster whose free node a hover near it would stack onto first).
    /// </summary>
    private void AddSurfaceMountScript()
    {
        foreach (var antenna in new[] { "commDish", "longAntenna" })
        {
            var partName = antenna;
            Place("surface " + partName, partName,
                () => Entry(0).AssemblyPose.Position, () => Az(partName == "commDish" ? -45 : 135),
                text => Check(text.Contains("surface"), partName + " must lie on the hull: " + text));
            Add(() => _stepSeconds > 0.3);
            Do(() =>
            {
                var placed = Editor.Draft.Entries[^1];
                Check(placed.PartName == partName && AttachmentNode.IsSurfaceKey(placed.ChildNodeKey ?? ""), $"{partName} must be surface mounted, is {placed.PartName} by {placed.ChildNodeKey}");
                PickFromCatalogue("fuelTankSmall");
                FlowCheckInput.Motion(View, new Vector2(View.GetVisibleRect().Size.X * 0.9f, View.GetVisibleRect().Size.Y * 0.1f));
            });
            Add(() => _stepSeconds > 0.4);
            Do(() => CheckSurfaceMountMarkers(partName));
        }
    }

    /// <summary>
    /// Plan 549: an open service bay as the root, parts held while the camera looks into it from every side: the hover must lie on the bay's inner wall or its inner node when the
    /// cursor ray's first hit is inside, and the ghost's distance from the bay's axis is reported (the bay's inner radius is under 0.6 m, its hull 0.625).
    /// </summary>
    private void AddBayScript()
    {
        Do(() =>
        {
            PickFromCatalogue("ServiceBay_125_v2");
            var bay = Editor.Models.Definition("ServiceBay_125_v2")!;
            if (System.Environment.GetEnvironmentVariable("PERIAPSIS_BAY_CLOSED") != "1")
            {
                PartWindowModel.ApplyEditor(Editor.Draft, Editor.Draft.Entries[0].EntryId, bay, PartWindowModel.EditorActionDeploy);
                Editor.Scene.RefreshDeploy(Editor.Draft);
            }
        });
        Add(() => _stepSeconds > 2.0);
        foreach (var held in new[] { "sensorThermometer", "batteryPack" })
        {
            foreach (var azimuth in new[] { 0, 60 })
            {
                var part = held;
                var az = azimuth;
                foreach (var side in new[] { -0.55, -0.4, -0.2, 0.2, 0.4, 0.55 })
                {
                    var up = side;
                    Do(() => PickFromCatalogue(part));
                    // The camera looks along the az direction at a point offset sideways (across the bay) from its centre.
                    Do(() => Aim(Entry(0).AssemblyPose.Position + new Vec3(-Math.Sin(az * Math.PI / 180.0), 0, Math.Cos(az * Math.PI / 180.0)) * up, new Vec3(Math.Cos(az * Math.PI / 180.0), 0.05, Math.Sin(az * Math.PI / 180.0))));
                    Add(() =>
                    {
                        var bay = Entry(0).AssemblyPose;
                        var axis = bay.Rotation.Rotate(Vec3.UnitY);
                        var rel = Editor.Placement.GhostPose.Position - bay.Position;
                        var radial = (rel - axis * Vec3.Dot(rel, axis)).Magnitude;
                        var cam = Editor.Scene.Camera;
                        var frames = Editor.Scene.Frames;
                        var rayText = "ray=miss";
                        if (new MeshRayCast().TryCast(Editor.Scene.PlacedMeshes(), cam.ProjectRayOrigin(Editor.Placement.Cursor), cam.ProjectRayNormal(Editor.Placement.Cursor), out var hit, out _, out var normal))
                        {
                            var p = frames.ToAssembly(hit) - bay.Position;
                            var n = frames.DirectionToAssembly(normal).Normalized;
                            var r = p - axis * Vec3.Dot(p, axis);
                            rayText = $"rayHitRadial={r.Magnitude:F2} normalDotOut={Vec3.Dot(n, r.SqrMagnitude > 1e-8 ? r.Normalized : axis):F2}";
                        }
                        _log.Add($"bay {part} az={az} side={up}: {Describe(Editor.Draft, Editor.Placement)} ghostRadial={radial:F2} axial={Vec3.Dot(rel, axis):F2} {rayText}");
                        return true;
                    });
                    Do(() => Editor.Placement.Cancel());
                }
            }
        }
    }

    /// <summary>Plan 528: with nothing held, the last placed part (surface mounted) shows no free marker on any stack node that sits on the node it mounted by.</summary>
    private void CheckSurfaceMountMarkers(string partName)
    {
        var entry = Editor.Draft.Entries[^1];
        var part = Editor.Models.Definition(entry.PartName)!;
        var used = part.GetAttachmentNodes().Where(n => !AttachmentNode.IsSurfaceKey(n.Key) && EditorPlacement.IsStackNodeUsedBySurfaceMount(entry, part, n)).ToList();
        Check(used.Count > 0, $"{partName} must have a stack node on its surface node (it is the case this checks)");
        var onUsed = 0;
        foreach (var marker in Editor.Scene.NodeMarkers)
        {
            if (marker.Held)
                continue;
            foreach (var node in used)
            {
                if ((entry.AssemblyPose.TransformPoint(EditorPlacement.Position(node)) - marker.Position).Magnitude < 1e-3)
                    onUsed++;
            }
        }
        _report["surfaceMount-" + partName] = new Dictionary<string, object?> { ["usedStackNodes"] = used.Count, ["markersOnUsed"] = onUsed };
        Check(onUsed == 0, $"{partName}: {onUsed} marker(s) sit on a stack node its surface mount uses");
        Editor.Placement.Cancel();
    }

    /// <summary>
    /// With a part in hand: the markers are the free stack nodes of the placed parts and the held part's own nodes (worked out here from the draft and the catalogue), each at its
    /// projected position (2 px) with the compatibility the shared rule gives, inside the view, with its colour under it in the picture, and of a readable size on screen.
    /// </summary>
    private void CheckNodeMarkers(string label, bool anyPlacedCompatible = true)
    {
        var scene = Editor.Scene;
        var camera = scene.Camera;
        var frames = scene.Frames;
        var hand = Editor.Placement.Hand ?? throw new InvalidOperationException("nothing in hand");
        var expected = new List<NodeMarker>();
        var heldCompatible = new HashSet<string>();
        foreach (var entry in Editor.Draft.Entries)
        {
            var parent = Editor.Models.Definition(entry.PartName)!;
            foreach (var node in parent.GetAttachmentNodes())
            {
                if (AttachmentNode.IsSurfaceKey(node.Key) || Editor.Draft.IsNodeOccupied(entry.EntryId, node.Key) || EditorPlacement.IsStackNodeUsedBySurfaceMount(entry, parent, node))
                    continue;
                if (NodeHidden754(entry, entry.AssemblyPose.TransformPoint(EditorPlacement.Position(node))))
                    continue; // plan 754: a node behind another part is not marked
                var verdict = EditorPlacement.EvaluateStackMate(hand, parent, node, occupied: false, Editor.Placement.FreeRotation, entry.AssemblyPose.Rotation);
                if (verdict.IsLegal)
                    heldCompatible.Add(verdict.ChildNode.Key);
                expected.Add(new NodeMarker(entry.AssemblyPose.TransformPoint(EditorPlacement.Position(node)), false, verdict.IsLegal));
            }
        }
        var placedExpected = expected.Count;
        var canLie = EditorPlacement.TryGetSurfaceNode(hand.GetAttachmentNodes(), out _)
            && Editor.Draft.Entries.Any(e => EditorSurfaceAttach.EvaluateMount(hand, Editor.Models.Definition(e.PartName)!, out _, out _, out _));
        foreach (var node in hand.GetAttachmentNodes())
            expected.Add(new NodeMarker(Editor.Placement.GhostPose.TransformPoint(EditorPlacement.Position(node)), true, AttachmentNode.IsSurfaceKey(node.Key) ? canLie : EditorPlacement.MatesLikeAny(node, hand.GetAttachmentNodes(), heldCompatible)));

        var shown = scene.NodeMarkers;
        Check(shown.Count == expected.Count, $"{label}: {expected.Count} markers expected (free placed nodes and the held part's nodes), {shown.Count} shown");
        var image = GetViewport().GetTexture().GetImage();
        var imageScale = image.GetWidth() / GetViewport().GetVisibleRect().Size.X;
        var used = new HashSet<int>();
        double largest = 0, smallestRadius = double.MaxValue, largestRadius = 0;
        var rows = new List<string>();
        foreach (var e in expected)
        {
            var world = frames.ToGodot(e.Position);
            var screen = camera.UnprojectPosition(world);
            var best = -1;
            var bestDelta = double.MaxValue;
            for (var i = 0; i < shown.Count; i++)
            {
                if (used.Contains(i) || shown[i].Held != e.Held)
                    continue;
                var d = (camera.UnprojectPosition(scene.NodeMarkerWorld(i)) - screen).Length();
                if (d < bestDelta)
                {
                    bestDelta = d;
                    best = i;
                }
            }
            if (best < 0)
            {
                Fail($"{label}: no marker for the {(e.Held ? "held" : "placed")} node at {e.Position}");
                continue;
            }
            used.Add(best);
            largest = Math.Max(largest, bestDelta);
            Check(bestDelta < 2.0, $"{label}: the marker must be at the projected node, {bestDelta:F2} px off");
            Check(shown[best].Compatible == e.Compatible, $"{label}: the marker at {e.Position} must be {(e.Compatible ? "compatible" : "not compatible")}");
            Check(!camera.IsPositionBehind(world) && GetViewport().GetVisibleRect().HasPoint(screen), $"{label}: the marker must be inside the view");
            // The size on screen: the marker's world radius carried to pixels through the camera's right axis.
            var marker = scene.NodeMarkerWorld(best);
            var radius = (camera.UnprojectPosition(marker + camera.GlobalTransform.Basis.X * scene.NodeMarkerRadius(best)) - camera.UnprojectPosition(marker)).Length();
            smallestRadius = Math.Min(smallestRadius, radius);
            largestRadius = Math.Max(largestRadius, radius);
            var colour = e.Compatible ? UiTheme.Good : e.Held ? UiTheme.Accent : UiTheme.TextDim;
            var match = 0.0;
            var at = (Vector2I)(screen * imageScale);
            for (var dy = -2; dy <= 2; dy++)
            {
                for (var dx = -2; dx <= 2; dx++)
                {
                    var x = at.X + dx;
                    var y = at.Y + dy;
                    if (x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight())
                        continue;
                    var p = image.GetPixel(x, y);
                    match = Math.Max(match, 1.0 - (Math.Abs(p.R - colour.R) + Math.Abs(p.G - colour.G) + Math.Abs(p.B - colour.B)) / 3.0);
                }
            }
            Check(match > 0.85, $"{label}: the picture must show the marker's colour at the node (match {match:F2})");
            rows.Add($"{(e.Held ? "held" : "placed")} {(e.Compatible ? "compatible" : "free")} screen=({screen.X:F1},{screen.Y:F1}) delta={bestDelta:F2}px radius={radius:F1}px colourMatch={match:F2}");
        }
        if (!anyPlacedCompatible)
            Check(expected.Skip(placedExpected).Count(m => m.Compatible) == 1, $"{label}: only the held part's surface node should be compatible");
        Check(smallestRadius >= 4.0 && largestRadius <= 16.0, $"{label}: a marker must be 4 to 16 px in radius, got {smallestRadius:F1} to {largestRadius:F1}");
        var placedCompatible = expected.Take(placedExpected).Count(m => m.Compatible);
        Check(anyPlacedCompatible ? placedCompatible > 0 : placedCompatible == 0, $"{label}: {placedCompatible} free node(s) of the placed parts compatible with {hand.Name}, expected {(anyPlacedCompatible ? "some" : "none")}");
        _report["nodes-" + label] = new Dictionary<string, object?>
        {
            ["held"] = hand.Name,
            ["placedFreeNodes"] = placedExpected,
            ["placedCompatible"] = placedCompatible,
            ["heldNodes"] = expected.Count - placedExpected,
            ["heldCompatible"] = expected.Skip(placedExpected).Count(m => m.Compatible),
            ["maxDeltaPixels"] = Math.Round(largest, 3),
            ["radiusPixels"] = $"{smallestRadius:F1}..{largestRadius:F1}",
            ["markers"] = rows.ToArray(),
        };
    }

    /// <summary>100 random cursor positions with a part and its two symmetry copies in hand: the parent is never a ghost, a surface mount lies on the nearest drawn placed part.</summary>
    private void CheckGhostsNeverParents()
    {
        var scene = Editor.Scene;
        var camera = scene.Camera;
        var size = View.GetVisibleRect().Size;
        var random = new Random(319);
        var rays = new MeshRayCast();
        int ghostsUnderCursor = 0, surface = 0, stack = 0, free = 0, ghostParents = 0, wrongNearest = 0, copiesSeen = 0;
        Check(!scene.PlacedMeshes().Any(m => scene.IsGhost(m)), "no placed mesh may be a ghost's");
        for (var i = 0; i < 100; i++)
        {
            var point = new Vector2((float)(size.X * (0.2 + 0.6 * random.NextDouble())), (float)(size.Y * (0.1 + 0.8 * random.NextDouble())));
            Editor.Placement.Cursor = point;
            Editor.Placement.Hover();
            copiesSeen += Editor.Placement.Copies.Count > 0 ? 1 : 0;
            var origin = camera.ProjectRayOrigin(point);
            var direction = camera.ProjectRayNormal(point);
            var ghostHit = rays.TryCast(scene.Ghosts.SelectMany(EditorPartModels.Meshes), origin, direction, out _, out _);
            ghostsUnderCursor += ghostHit ? 1 : 0;
            if (Editor.Placement.Candidate is not { } c)
            {
                free++;
                continue;
            }
            var index = Editor.Draft.Entries.ToList().FindIndex(e => e.EntryId == c.ParentEntryId);
            if (index < 0 || scene.IsGhost(scene.HolderAt(index)))
                ghostParents++;
            if (!c.Surface)
            {
                stack++;
                continue;
            }
            surface++;
            if (!rays.TryCast(scene.PlacedMeshes(), origin, direction, out _, out var mesh) || mesh is null || scene.PartIndexOf(mesh) != index)
                wrongNearest++;
        }
        _report["ghostRandomHover"] = new Dictionary<string, object?>
        {
            ["points"] = 100,
            ["ghostUnderCursor"] = ghostsUnderCursor,
            ["withSymmetryCopies"] = copiesSeen,
            ["surfaceMounts"] = surface,
            ["stackSnaps"] = stack,
            ["free"] = free,
            ["ghostParents"] = ghostParents,
            ["surfaceOnNotNearest"] = wrongNearest,
        };
        Check(ghostsUnderCursor > 0, "the random points must put a ghost under the cursor at least once");
        Check(surface + stack > 0, "the random points must attach at least once");
        Check(ghostParents == 0, $"a ghost was chosen as the parent {ghostParents} times in 100");
        Check(wrongNearest == 0, $"a surface mount was not on the nearest drawn part {wrongNearest} times in 100");
    }

    /// <summary>The camera's right axis in the assembly frame (it lies in the plane the ghost slides in).</summary>
    private Vec3 ScreenRightAssembly() => Editor.Scene.Frames.DirectionToAssembly(Editor.Scene.Camera.GlobalTransform.Basis.X).Normalized;

    /// <summary>With a part in hand over the parked part (the last entry): no marker sits on any node of it, and every other free node still has its marker.</summary>
    private void CheckParkedHidden(string label)
    {
        var hand = Editor.Placement.Hand ?? throw new InvalidOperationException("nothing in hand");
        var scene = Editor.Scene;
        var expected = hand.GetAttachmentNodes().Count;
        foreach (var entry in Editor.Draft.Entries)
        {
            if (!Editor.Draft.IsConnectedToRoot(entry.EntryId))
                continue;
            var parent = Editor.Models.Definition(entry.PartName)!;
            expected += parent.GetAttachmentNodes().Count(n => !AttachmentNode.IsSurfaceKey(n.Key) && !Editor.Draft.IsNodeOccupied(entry.EntryId, n.Key) && !EditorPlacement.IsStackNodeUsedBySurfaceMount(entry, parent, n)
                && !NodeHidden754(entry, entry.AssemblyPose.TransformPoint(EditorPlacement.Position(n)))); // plan 754: nodes behind another part are not marked
        }
        var parked = Editor.Draft.Entries.Where(e => !Editor.Draft.IsConnectedToRoot(e.EntryId)).ToList();
        var onParked = 0;
        for (var i = 0; i < scene.NodeMarkers.Count; i++)
        {
            if (scene.NodeMarkers[i].Held)
                continue;
            foreach (var entry in parked)
            {
                foreach (var node in Editor.Models.Definition(entry.PartName)!.GetAttachmentNodes())
                {
                    if ((entry.AssemblyPose.TransformPoint(EditorPlacement.Position(node)) - scene.NodeMarkers[i].Position).Magnitude < 1e-3)
                        onParked++;
                }
            }
        }
        _report["parkedMarkers-" + label] = new Dictionary<string, object?> { ["markers"] = scene.NodeMarkers.Count, ["expected"] = expected, ["onParkedNodes"] = onParked };
        Check(onParked == 0, $"{label}: {onParked} marker(s) on a parked part's nodes");
        Check(scene.NodeMarkers.Count == expected, $"{label}: {expected} markers expected (connected free nodes and the held part's), {scene.NodeMarkers.Count} shown");
    }
}
