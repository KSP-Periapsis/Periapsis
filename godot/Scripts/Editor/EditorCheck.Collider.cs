// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using Godot;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>Plan 593: a part mounted on a tank's domed end lies flat on the collider's end, not on the drawn dome.</summary>
public sealed partial class EditorCheck
{
    /// <summary>The extent along an assembly-frame axis of a part's collision meshes (min, max), or null with none.</summary>
    private (double Min, double Max)? ColliderRange(int index, Vec3 axis)
    {
        var frames = Editor.Scene.Frames;
        if (Editor.Scene.HolderAt(index) is not { } holder)
            return null;
        double? lo = null, hi = null;
        foreach (var mesh in EditorPartModels.Colliders(holder))
        {
            var box = mesh.Mesh.GetAabb();
            for (var c = 0; c < 8; c++)
            {
                var corner = box.Position + new Vector3((c & 1) != 0 ? box.Size.X : 0, (c & 2) != 0 ? box.Size.Y : 0, (c & 4) != 0 ? box.Size.Z : 0);
                var d = Vec3.Dot(frames.ToAssembly(mesh.GlobalTransform * corner), axis);
                lo = lo is null ? d : Math.Min(lo.Value, d);
                hi = hi is null ? d : Math.Max(hi.Value, d);
            }
        }
        return lo is null ? null : (lo.Value, hi!.Value);
    }

    private void AddColliderMountScript()
    {
        ResetHangar("fuelTank");
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            PickFromCatalogue("sensorThermometer");
        });
        // On the top end, 0.3 m off the axis: the dome slopes there, the collider's end is flat.
        Do(() =>
        {
            var axis = Entry(0).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
            var range = ColliderRange(0, axis);
            var drawn = BoundsOf(0);
            var drawnTop = new[] { drawn.Max, drawn.Min }.Max(p => Vec3.Dot(p, axis));
            Check(range is not null, "the fuel tank must have a collision mesh in the editor");
            var top = range?.Max ?? 0;
            var perp = Vec3.Cross(axis, Vec3.UnitX).Normalized;
            var origin = Entry(0).AssemblyPose.Position;
            var target = origin + axis * (top - Vec3.Dot(origin, axis)) + perp * 0.3;
            _fixes["colliderTankTop"] = new { colliderMax = top, drawnMaxApprox = drawnTop, axis = V(axis) };
            Aim(target, axis * 0.6 + perp);
        });
        Add(() =>
        {
            var axis = Entry(0).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
            var hit = Editor.Placement.SurfaceHit;
            var top = ColliderRange(0, axis)?.Max ?? 0;
            var height = Vec3.Dot(hit.Point, axis);
            var tilt = Vec3.Dot(hit.Normal, axis);
            var c = Editor.Placement.Candidate;
            _fixes["colliderTopHit"] = new { height, colliderTop = top, normalDotAxis = tilt, surface = c is { Surface: true } };
            Check(c is { Surface: true }, "the part must mount on the tank's top end");
            Check(Math.Abs(tilt) > 0.999, $"on the tank's top the mount normal must be the tank's axis, the dot is {tilt:F4}");
            Check(Math.Abs(height - top) < 0.02, $"on the tank's top the mount must lie at the collider's end height {top:F3}, it is at {height:F3}");
            Shot("editor-collider-593-top.png");
            return true;
        });
        // On the side: the normal is radial.
        Do(() => Editor.Placement.Cancel());
        Do(() => PickFromCatalogue("sensorThermometer"));
        Do(() =>
        {
            var axis = Entry(0).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
            var side = Vec3.Cross(axis, Vec3.UnitX).Normalized;
            Aim(Entry(0).AssemblyPose.Position + axis * 0.2, side + axis * 0.1);
        });
        Add(() =>
        {
            var axis = Entry(0).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
            var hit = Editor.Placement.SurfaceHit;
            var tilt = Vec3.Dot(hit.Normal, axis);
            _fixes["colliderSideHit"] = new { normalDotAxis = tilt, surface = Editor.Placement.Candidate is { Surface: true } };
            Check(Editor.Placement.Candidate is { Surface: true }, "the part must mount on the tank's side");
            Check(Math.Abs(tilt) < 0.05, $"on the tank's side the mount normal must be radial, the dot with the axis is {tilt:F4}");
            return true;
        });
        Do(() => Editor.Placement.Cancel());
    }
}
