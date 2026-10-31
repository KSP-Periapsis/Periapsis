// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 559: numbers about the level-3 rooms for the <c>editor-camera</c> scenario: how the room's surfaces are drawn (material kind, transparency, culling), where the outside ground stands against the floor and
/// what the floor is across the hall, and where the room's animated props are (every driven node's box at three times of its clip, and for how much of the loop it is in the hall). A prop whose drawn box is
/// bigger than a vehicle or a platform fails the scenario: the elevator truck was once a 58 by 72 m strip pattern (a mesh of another file taken for its own).
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The largest side of an animated prop's drawn box, metres (a truck is 10, a platform 10 by 3).</summary>
    private const double LargestAnimatedProp = 30.0;

    /// <summary>Env <c>PERIAPSIS_ROOM_SHOTS=1</c>: pictures of the room from its middle toward the four walls, the ceiling and the floor, and from outside it (<c>editor-room-*.png</c>).</summary>
    private void AddRoomShots(string tag)
    {
        var views = new (string Name, double Yaw, double Pitch, double Distance)[]
        {
            ("n", 0, 8, 60), ("e", 90, 8, 60), ("s", 180, 8, 60), ("w", 270, 8, 60), ("up", 45, 75, 40), ("down", 45, -60, 40),
        };
        // Free views from outside the walls at the animators' first pose (clock held): where every prop is.
        foreach (var (name, from, to) in new[]
        {
            ("out-plan", new Vector3(10f, 190f, -40f), new Vector3(10f, 0f, -40f)),
            ("out-side", new Vector3(180f, 60f, 0f), new Vector3(0f, 30f, 0f)),
        })
        {
            var shot = name;
            var origin = from;
            var look = to;
            Do(() =>
            {
                foreach (var a in Editor.Interior.Animators)
                {
                    a.Seek(0f);
                    a.Speed = 0f;
                }
                Editor.Scene.Camera.SetFreeView(origin, look);
            });
            Wait(0.8);
            Do(() => Shot($"editor-room-{tag.ToLowerInvariant()}-{shot}.png"));
        }
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            foreach (var a in Editor.Interior.Animators)
                a.Speed = 1f;
        });
        foreach (var v in views)
        {
            var view = v;
            Do(() =>
            {
                var cam = Editor.Scene.Camera;
                var box = cam.Hall!.Value;
                cam.Target = new Vector3(box.GetCenter().X, box.Position.Y + 8f, box.GetCenter().Z);
                cam.Distance = (float)view.Distance;
                cam.YawDegrees = view.Yaw;
                cam.PitchDegrees = view.Pitch;
                cam.Pose();
            });
            Wait(0.8);
            Do(() => Shot($"editor-room-{tag.ToLowerInvariant()}-{view.Name}.png"));
        }
    }

    /// <summary>Plan 574: the room meshes that are a lamp's cone (the floodlight housings' additive quads).</summary>
    private IEnumerable<MeshInstance3D> LampCones() => Editor.Interior.Meshes().Where(m => m.GetParent()?.Name.ToString().Contains("lights_flood", StringComparison.OrdinalIgnoreCase) == true).ToList();

    private static Aabb? BoxOf(Node3D node)
    {
        Aabb? box = null;
        foreach (var mi in EditorPartModels.Meshes(node))
        {
            var b = mi.GlobalTransform * mi.Mesh.GetAabb();
            box = box is { } p ? p.Merge(b) : b;
        }
        return box;
    }

    private void RoomDiagnostics(string tag, Dictionary<string, object?> report)
    {
        var interior = Editor.Interior;

        // How the surfaces are drawn.
        var counts = new Dictionary<string, int>();
        var big = new List<string>();
        foreach (var m in interior.Meshes())
        {
            if (m.Mesh is null)
                continue;
            var b = m.GlobalTransform * m.Mesh.GetAabb();
            for (var s = 0; s < m.Mesh.GetSurfaceCount(); s++)
            {
                var mat = m.GetActiveMaterial(s);
                var kind = mat switch
                {
                    BaseMaterial3D bm => $"std:{bm.Transparency}:cull{bm.CullMode}",
                    ShaderMaterial => "shader",
                    _ => "none",
                };
                counts[kind] = counts.GetValueOrDefault(kind) + 1;
                if (Math.Max(b.Size.X, Math.Max(b.Size.Y, b.Size.Z)) > 25 && big.Count < 80)
                {
                    var indices = m.Mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Index].AsInt32Array();
                    var verts = m.Mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                    var area = 0.0;
                    for (var t = 0; t + 2 < indices.Length; t += 3)
                        area += (verts[indices[t + 1]] - verts[indices[t]]).Cross(verts[indices[t + 2]] - verts[indices[t]]).Length() * 0.5;
                    var texture = (mat as BaseMaterial3D)?.AlbedoTexture?.ResourceName;
                    big.Add($"{m.GetParent()?.Name} s{s} {kind} tex {texture} {indices.Length / 3} tris {area:F0} m2");
                }
            }
        }
        report["surfaceKinds"] = counts.Select(kv => $"{kv.Key}={kv.Value}").ToArray();
        report["bigSurfaces"] = big;

        // The outside ground against the floor, and the floor across the hall (the first shell surface under a point 25 m up; rows by z, columns by x).
        foreach (var m in interior.Meshes())
        {
            if (!EditorInterior.IsExteriorGround(m))
                continue;
            var gb = m.GlobalTransform * m.Mesh.GetAabb();
            report["groundBox:" + m.GetParent()?.Name] = $"y {gb.Position.Y:F2}..{gb.End.Y:F2}, x {gb.Position.X:F0}..{gb.End.X:F0}, z {gb.Position.Z:F0}..{gb.End.Z:F0}";
        }
        if (Editor.Scene.Camera.Hall is { } hb)
        {
            var space = interior.GetWorld3D().DirectSpaceState;
            var rows = new List<string>();
            for (var gz = 0; gz < 7; gz++)
            {
                var cells = new List<string>();
                for (var gx = 0; gx < 7; gx++)
                {
                    var px = hb.Position.X + 2 + (hb.Size.X - 4) * gx / 6.0;
                    var pz = hb.Position.Z + 2 + (hb.Size.Z - 4) * gz / 6.0;
                    var h = space.IntersectRay(PhysicsRayQueryParameters3D.Create(new Vector3((float)px, 25, (float)pz), new Vector3((float)px, -30, (float)pz), EditorInterior.WallLayer));
                    cells.Add(h.Count > 0 ? ((Vector3)h["position"]).Y.ToString("F1") : "none");
                }
                rows.Add($"z {hb.Position.Z + 2 + (hb.Size.Z - 4) * gz / 6.0:F0}: " + string.Join(" ", cells));
            }
            report["floorGrid_x_" + hb.Position.X.ToString("F0") + "_to_" + hb.End.X.ToString("F0")] = rows;
        }

        // The animated props: the pose at three times of the clip, the drawn box, and how long each is in the hall over one loop.
        var anim = new List<string>();
        var inside = new List<string>();
        foreach (var a in interior.Animators)
        {
            var driven = a.DrivenNodeList().ToList();
            for (var di = 0; di < driven.Count; di++)
            {
                var n = driven[di];
                var poses = new List<string>();
                var meshNode = false;
                double largest = 0;
                for (var t = 0f; t < a.ClipLength; t += 0.5f)
                {
                    a.Seek(t);
                    if (BoxOf(n) is { } box)
                    {
                        meshNode = true;
                        largest = Math.Max(largest, Math.Max(box.Size.X, Math.Max(box.Size.Y, box.Size.Z)));
                    }
                }
                foreach (var f in new[] { 0f, 0.25f, 0.5f })
                {
                    a.Seek(a.ClipLength * f);
                    var g = n.GlobalPosition;
                    poses.Add($"({g.X:F0},{g.Y:F0},{g.Z:F0})" + (BoxOf(n) is { } bx ? $" box {bx.Size.X:F0}x{bx.Size.Y:F0}x{bx.Size.Z:F0}" : ""));
                }
                anim.Add($"{a.OwnerName}/{n.Name} (clip {a.ClipName} {a.ClipLength:F0} s): {string.Join(" -> ", poses)}; largest side over the loop {largest:F1} m");
                if (meshNode)
                    Check(largest <= LargestAnimatedProp, $"{tag}: the animated prop {n.Name} is drawn {largest:F0} m across (a mesh that is not its own?)");
                if (meshNode && Editor.Scene.Camera.Hall is { } hall)
                {
                    var steps = 0;
                    var inHall = 0;
                    for (var t = 0f; t < a.ClipLength; t += 0.5f)
                    {
                        a.Seek(t);
                        if (BoxOf(n) is not { } bb)
                            continue;
                        steps++;
                        if (bb.Intersects(new Aabb(hall.Position + new Vector3(2, 0, 2), hall.Size - new Vector3(4, 0, 4))))
                            inHall++;
                    }
                    inside.Add($"{a.OwnerName}/{n.Name}: in the hall in {inHall} of {steps} half-second samples");
                }
            }
            a.Seek(0f);
        }
        report["animators"] = anim;
        report["animatedPropsInHall"] = inside;
    }
}
