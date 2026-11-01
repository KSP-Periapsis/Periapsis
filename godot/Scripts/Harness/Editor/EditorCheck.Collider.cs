// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using Godot;
using Periapsis.Sim.Craft;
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

    private readonly MeshRayCast _podRays = new();

    /// <summary>Plan 628: a science part on each stock pod sits flush on the drawn surface (the collider rule is for propellant tanks only).</summary>
    private void AddPodMountScript()
    {
        foreach (var (pod, part) in new[] { ("mk1pod_v2", "sensorThermometer"), ("landerCabinSmall", "sensorThermometer"), ("mk2LanderCabin_v2", "sensorThermometer"), ("mk1-3pod", "sensorThermometer"), ("mk1-3pod", "GooExperiment"), ("mk1pod_v2", "science_module") })
        {
            var podName = pod;
            var partName = part;
            ResetHangar(podName);
            Do(() =>
            {
                Editor.Scene.Camera.ClearFreeView();
                Editor.Draft.SurfaceSnap = false; // the snap turns a normal toward the nearest axis (plan 274): the check is of the surface, not of the snap
                if (Editor.Models.Definition(partName) is null)
                {
                    Fail($"{partName} is not in the catalogue");
                    return;
                }
                PickFromCatalogue(partName);
                var axis = Entry(0).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
                var box = BoundsOf(0);
                var side = Vec3.Cross(axis, Vec3.UnitX).Normalized;
                Aim((box.Min + box.Max) * 0.5, side + axis * 0.1);
            });
            Add(() =>
            {
                var axis = Entry(0).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
                var side = Vec3.Cross(axis, Vec3.UnitX).Normalized;
                var box = BoundsOf(0);
                var target = (box.Min + box.Max) * 0.5;
                var frames = Editor.Scene.Frames;
                var origin = frames.ToGodot(target + (side + axis * 0.1).Normalized * AimDistance);
                var direction = frames.DirectionToGodot(-(side + axis * 0.1).Normalized);
                var hit = Editor.Placement.SurfaceHit;
                var c = Editor.Placement.Candidate;
                var drawn = _podRays.TryCast(Editor.Scene.MeshesOf(0), origin, direction, out var p, out _, out var n);
                // The drawn normal as the mount rule leaves it (squared to the part's axis, as before plan 593); a collider normal would differ from it.
                var drawnNormal = EditorSurfaceAttach.Resolve(Entry(0).AssemblyPose, frames.ToAssembly(p), frames.DirectionToAssembly(n).Normalized, frames.ToAssembly(origin), frames.DirectionToAssembly(direction).Normalized, false, null).Normal;
                var dot = Vec3.Dot(hit.Normal, drawnNormal);
                var off = hit.Point - frames.ToAssembly(p);
                var gap = Math.Sqrt(Vec3.Dot(off, off));
                _fixes["podMount_" + podName + "_" + partName] = new { drawn, normalDot = dot, gap, surface = c is { Surface: true } };
                Check(drawn, $"the ray must meet the drawn {podName}");
                Check(Editor.Draft.SurfaceSnap == false, "the pod check runs without the angle snap, so the normal is the drawn one");
                Check(c is { Surface: true }, $"{partName} must mount on the {podName}'s surface");
                Check(dot > 0.9999, $"{partName} on {podName}: the mount normal must equal the drawn surface normal, the dot is {dot:F5}");
                Check(gap < 0.005, $"{partName} on {podName}: the mount point must lie on the drawn surface, it is {gap:F4} m off");
                if (podName == "mk1pod_v2" && partName == "sensorThermometer")
                    Shot("editor-pod-sensor-628.png");
                return true;
            });
            Do(() =>
            {
                Editor.Placement.Cancel();
                Editor.Draft.SurfaceSnap = true;
            });
        }
    }

    /// <summary>
    /// Plan 809: the Communotron 16-S antenna (surface-mount rules 0,1,0,0,0) mounts on the Z-200 battery (1,0,1,1,0, which has its own node_attach) and on other small
    /// parts whose position 3 is set: the Z-1k battery, two small tanks and a probe core. By numbers: the candidate is a surface mount on that part and its point lies on the drawn mesh.
    /// </summary>
    private void AddSmallTargetMountScript()
    {
        foreach (var target in new[] { "batteryBankMini", "batteryBank", "miniFuelTank", "fuelTankSmallFlat", "probeCoreOcto_v2" })
        {
            var targetName = target;
            ResetHangar(targetName);
            Do(() =>
            {
                Editor.Scene.Camera.ClearFreeView();
                Editor.Draft.SurfaceSnap = false;
                if (Editor.Models.Definition("SurfAntenna") is null)
                {
                    Fail("SurfAntenna is not in the catalogue");
                    return;
                }
                PickFromCatalogue("SurfAntenna");
                var axis = Entry(0).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
                var box = BoundsOf(0);
                var side = Vec3.Cross(axis, Vec3.UnitX).Normalized;
                Aim((box.Min + box.Max) * 0.5, side + axis * 0.1);
            });
            Add(() =>
            {
                var axis = Entry(0).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
                var side = Vec3.Cross(axis, Vec3.UnitX).Normalized;
                var box = BoundsOf(0);
                var target0 = (box.Min + box.Max) * 0.5;
                var frames = Editor.Scene.Frames;
                var origin = frames.ToGodot(target0 + (side + axis * 0.1).Normalized * AimDistance);
                var direction = frames.DirectionToGodot(-(side + axis * 0.1).Normalized);
                var hit = Editor.Placement.SurfaceHit;
                var c = Editor.Placement.Candidate;
                var drawn = _podRays.TryCast(Editor.Scene.MeshesOf(0), origin, direction, out var p, out _, out _);
                var off = hit.Point - frames.ToAssembly(p);
                var gap = Math.Sqrt(Vec3.Dot(off, off));
                var onTarget = c is { Surface: true } && c.ParentEntryId == Entry(0).EntryId;
                _fixes["smallTargetMount_" + targetName] = new { drawn, gap, surface = c is { Surface: true }, onTarget };
                Check(drawn, $"the ray must meet the drawn {targetName}");
                Check(onTarget, $"SurfAntenna must mount on the {targetName}'s surface");
                // The mount follows the part's collision mesh, which sits up to about 2.2 cm off the drawn tank shell (measured: 0.0109 and 0.0214 m on the two tanks, 1e-15 on the rest).
                Check(gap < 0.03, $"SurfAntenna on {targetName}: the mount point must lie on the drawn surface, it is {gap:F4} m off");
                return true;
            });
            Do(() =>
            {
                Editor.Placement.Cancel();
                Editor.Draft.SurfaceSnap = true;
            });
        }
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
