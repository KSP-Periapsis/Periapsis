// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Data.Craft;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-camera</c> scenario (plan 556): in each building at each facility level (<c>PERIAPSIS_AMBIENT_TIERS</c>, default <c>1,2,3</c>) the orbit camera is driven to extreme yaw, pitch, zoom and
/// pan (the target pushed past every wall) and its position must stay inside the hall's box; a fine yaw sweep at the farthest zoom must not jump. One picture at the tightest corner, at the top level.
/// Arguments as for <c>editor</c>. Writes <c>harness-editor-camera.json</c> and <c>editor-camera-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The camera-walls scenario (plan 556).</summary>
    public const string CameraScenario = "editor-camera";

    private bool _cameraMode;

    private void AddCameraScript()
    {
        var tiers = (System.Environment.GetEnvironmentVariable("PERIAPSIS_AMBIENT_TIERS") ?? "1,2,3").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var facility in new[] { CraftFacility.Vab, CraftFacility.Sph })
        {
            foreach (var t in tiers)
            {
                var tier = int.Parse(t, CultureInfo.InvariantCulture);
                var tag = $"{(facility == CraftFacility.Vab ? "VAB" : "SPH")}-T{tier}";
                var report = new Dictionary<string, object?>();
                _report[tag] = report;
                Do(() => System.Environment.SetEnvironmentVariable(VesselEditor.TierVariable, tier.ToString(CultureInfo.InvariantCulture)));
                OpenAndWait(facility);
                Do(() => ShiftWheel(tag, facility == CraftFacility.Vab, report));
                Do(() => CameraExtremes(tag, report));
                if (tier == 3 || t == tiers[^1])
                {
                    Do(() => FrameTightCorner(tag));
                    Wait(1.0);
                    Do(() => Shot($"editor-camera-{tag.ToLowerInvariant()}.png"));
                }
                if (System.Environment.GetEnvironmentVariable("PERIAPSIS_ROOM_SHOTS") is { Length: > 0 } && tier == 3)
                    AddRoomShots(tag);
                Do(() => Editor.Scene.Camera.ClearFreeView());
                Do(() => Flight!.CloseEditor());
                Do(() => Flight!.ForgetEditors());
            }
        }
        Do(() => System.Environment.SetEnvironmentVariable(VesselEditor.TierVariable, null));
        Do(Finish);
    }

    private void CameraExtremes(string tag, Dictionary<string, object?> report)
    {
        Editor.SetUiVisible(false);
        var cam = Editor.Scene.Camera;
        var big = new List<string>();
        foreach (var m in Editor.Interior.Meshes())
        {
            var b = m.GlobalTransform * m.Mesh.GetAabb();
            if (b.Size.X > 25 || b.Size.Y > 25 || b.Size.Z > 25)
                big.Add($"{m.Name}|{m.GetParent()?.Name}|{m.GetParent()?.GetParent()?.Name}|c({b.GetCenter().X:F0},{b.GetCenter().Y:F0},{b.GetCenter().Z:F0})|s({b.Size.X:F0},{b.Size.Y:F0},{b.Size.Z:F0})|tri{m.Mesh.GetFaces().Length / 3}");
        }
        RoomDiagnostics(tag, report);
        var pl = Editor.Interior.Plan!;
        report["plan"] = $"offset({pl.OffsetX:F1},{pl.OffsetY:F1},{pl.OffsetZ:F1}) anchorY {pl.AnchorY:F1} floor {pl.FloorHeight:F1} roomMin({pl.RoomMin.X:F1},{pl.RoomMin.Y:F1},{pl.RoomMin.Z:F1}) roomMax({pl.RoomMax.X:F1},{pl.RoomMax.Y:F1},{pl.RoomMax.Z:F1}) volume " + (pl.Volume is { } v ? $"c({v.CentreX:F1},{v.CentreY:F1},{v.CentreZ:F1}) e({v.ExtentX:F1},{v.ExtentY:F1},{v.ExtentZ:F1})" : "none");
        var hall = cam.Hall;
        report["wallTriangles"] = Editor.Interior.WallTriangles;
        Check(Editor.Interior.WallTriangles > 100, $"{tag}: the room's shell must have a collider ({Editor.Interior.WallTriangles} triangles)");
        Check(cam.UseWalls, $"{tag}: the camera must cast against the shell");
        Check(hall is not null, $"{tag}: the hall must be known");
        if (hall is not { } box)
            return;
        report["hallMin"] = new[] { Math.Round(box.Position.X, 1), Math.Round(box.Position.Y, 1), Math.Round(box.Position.Z, 1) };
        report["hallMax"] = new[] { Math.Round(box.End.X, 1), Math.Round(box.End.Y, 1), Math.Round(box.End.Z, 1) };
        Check(cam.Hall is not null, $"{tag}: the camera must hold the hall");
        var (minD, maxD) = cam.DistanceLimits;
        var lo = box.Position;
        var hi = box.End;
        const double eps = 1e-3;
        var samples = 0;
        var worst = double.MaxValue; // the smallest gap between the camera and a wall
        var pulled = 0;
        var outside = 0;
        var cameraOutside = 0;
        void Probe(string what, double delta = 0.0)
        {
            cam.Pose(delta);
            var p = cam.GlobalPosition;
            samples++;
            var gap = Math.Min(Math.Min(p.X - lo.X, hi.X - p.X), Math.Min(Math.Min(p.Y - lo.Y, hi.Y - p.Y), Math.Min(p.Z - lo.Z, hi.Z - p.Z)));
            worst = Math.Min(worst, gap);
            if (cam.EffectiveDistance < cam.Distance - 1e-6)
                pulled++;
            if (gap < EditorCamera.WallMargin - eps)
                Check(false, $"{tag}: camera outside the hall ({what}) at {p}, gap {gap:F3} m to a wall");
            if (!cam.IsUnderRoof(p) && ++cameraOutside <= 3)
                Check(false, $"{tag}: the camera is outside the building ({what}) at {p}");
            if (!cam.TargetUnderRoof && ++outside <= 3)
                Check(false, $"{tag}: the orbit target is outside the building ({what}) at {cam.Target}");
        }
        var corners = new List<Vector3>();
        foreach (var x in new[] { lo.X - 50.0, (lo.X + hi.X) / 2, hi.X + 50.0 })
        {
            foreach (var y in new[] { lo.Y - 50.0, (lo.Y + hi.Y) / 2, hi.Y + 50.0 })
            {
                foreach (var z in new[] { lo.Z - 50.0, (lo.Z + hi.Z) / 2, hi.Z + 50.0 })
                    corners.Add(new Vector3(x, y, z));
            }
        }
        foreach (var target in corners)
        {
            cam.Target = target;
            foreach (var distance in new[] { minD, (minD + maxD) / 2, maxD })
            {
                cam.Distance = distance;
                for (var yaw = 0; yaw < 360; yaw += 30)
                {
                    foreach (var pitch in new[] { -85.0, -30.0, 0.0, 30.0, 85.0 })
                    {
                        cam.YawDegrees = yaw;
                        cam.PitchDegrees = pitch;
                        Probe($"target {target} distance {distance} yaw {yaw} pitch {pitch}");
                    }
                }
            }
        }
        // Panning: from the middle, 300 mouse steps of 40 px in each of eight directions; the target and the camera stay inside, and a pan stops at a wall.
        var panned = 0;
        for (var direction = 0; direction < 8; direction++)
        {
            cam.Target = box.GetCenter();
            cam.Distance = (minD + maxD) / 2;
            cam.YawDegrees = direction * 45;
            cam.PitchDegrees = 20;
            var angle = direction * Math.PI / 4;
            for (var i = 0; i < 300; i++)
            {
                cam.Pose();
                cam.PanBy(new Vector2((float)Math.Cos(angle) * 40f, (float)Math.Sin(angle) * 40f));
                var t = cam.Target;
                Check(t.X >= lo.X && t.X <= hi.X && t.Y >= lo.Y && t.Y <= hi.Y && t.Z >= lo.Z && t.Z <= hi.Z, $"{tag}: the pan target left the hall at {t}");
                Probe($"pan {direction}");
            }
            panned++;
        }
        report["panDirections"] = panned;
        // A fine yaw sweep at the farthest zoom from a mid-wall target must not jump.
        cam.Target = new Vector3(lo.X, (lo.Y + hi.Y) / 2, (lo.Z + hi.Z) / 2);
        cam.Distance = maxD;
        cam.PitchDegrees = 10;
        var previous = Vector3.Zero;
        var maxJump = 0.0;
        for (var i = 0; i <= 720; i++)
        {
            cam.YawDegrees = i * 0.5;
            Probe("sweep", 1.0 / 60.0);
            if (i > 0)
                maxJump = Math.Max(maxJump, cam.GlobalPosition.DistanceTo(previous));
            previous = cam.GlobalPosition;
        }
        report["samples"] = samples;
        report["pulledIn"] = pulled;
        report["targetOutsideBuilding"] = outside;
        report["cameraOutsideBuilding"] = cameraOutside;
        report["smallestWallGapMetres"] = Math.Round(worst, 3);
        report["sweepMaxJumpMetres"] = Math.Round(maxJump, 3);
        Check(pulled > 0, $"{tag}: the extreme views must have been pulled in at least once");
        // The worst case: grazing a wall from a metre away at the farthest zoom, where the wall's exit point swings across the hall. One 60 Hz frame may move the camera at most a tenth of the hall's diagonal
        // (without the easing it was 0.14 of it).
        var limit = box.Size.Length() * 0.1;
        report["sweepJumpLimitMetres"] = Math.Round(limit, 1);
        Check(maxJump < limit, $"{tag}: a half-degree orbit step (one 60 Hz frame) moved the camera {maxJump:F2} m, limit {limit:F1}");
    }

    /// <summary>
    /// Plan 1651: Shift and the wheel, sent through the camera's input, move the target one step along the craft's axis (up in the assembly building, along the hangar's long axis in the hangar) and do not
    /// zoom; the plain wheel still zooms and leaves the target where it is.
    /// </summary>
    private void ShiftWheel(string tag, bool vab, Dictionary<string, object?> report)
    {
        var cam = Editor.Scene.Camera;
        var axis = cam.CraftAxis;
        var expected = vab ? Vector3.Up : new Vector3(0, 0, 1);
        report["craftAxis"] = axis.ToString();
        Check(Math.Abs(Math.Abs(axis.Dot(expected)) - 1.0) < 1e-4, $"{tag}: the craft axis must be {(vab ? "vertical" : "along the hangar's long axis (Z)")}, was {axis}");
        if (cam.Hall is { } hall)
            cam.Target = hall.GetCenter();
        cam.Distance = (cam.DistanceLimits.Min + cam.DistanceLimits.Max) / 2;
        void Wheel(bool up, bool shift)
        {
            var button = up ? MouseButton.WheelUp : MouseButton.WheelDown;
            cam._UnhandledInput(new InputEventMouseButton { ButtonIndex = button, Pressed = true, ShiftPressed = shift });
            cam._UnhandledInput(new InputEventMouseButton { ButtonIndex = button, Pressed = false, ShiftPressed = shift });
        }
        var t0 = cam.Target;
        var d0 = cam.Distance;
        var bounded = cam.CraftBox?.Invoke() is not null;
        // Plan 1667: a notch glides. Three notches a few frames apart at 30 Hz: the target does not jump on the notch, and the camera's place along the axis climbs every frame and
        // settles where the steps add up to, never past it (no bob).
        const double dt = 1.0 / 30.0;
        var expectedStep = cam.AxisStep;
        cam.Pose();
        var camAlong = new List<double>();
        var tgtAlong = new List<double>();
        void Frames(int n)
        {
            for (var i = 0; i < n; i++)
            {
                cam.AdvanceAlong(dt);
                cam.Pose(dt);
                camAlong.Add(cam.GlobalPosition.Dot(axis));
                tgtAlong.Add(cam.Target.Dot(axis));
            }
        }
        Wheel(up: true, shift: true);
        var jumpOnNotch = (double)(cam.Target - t0).Dot(axis);
        Check(Math.Abs(jumpOnNotch) < 1e-6, $"{tag}: the notch moved the target at once by {jumpOnNotch:F3} m (it must glide)");
        Frames(1);
        var firstFrame = tgtAlong[0] - t0.Dot(axis);
        Frames(3);
        Wheel(up: true, shift: true);
        Frames(3);
        Wheel(up: true, shift: true);
        Frames(30);
        var cam0 = camAlong[0];
        var totalCam = camAlong[^1] - camAlong[0];
        var notMonotonic = 0;
        var overshoot = 0.0;
        for (var i = 1; i < camAlong.Count; i++)
        {
            if (camAlong[i] < camAlong[i - 1] - 1e-4 || tgtAlong[i] < tgtAlong[i - 1] - 1e-4)
                notMonotonic++;
            overshoot = Math.Max(overshoot, camAlong[i] - camAlong[^1]);
        }
        var glided = tgtAlong[^1] - t0.Dot(axis);
        report["shiftWheelStepMetres"] = Math.Round(expectedStep, 3);
        report["shiftWheelFirstFrameMetres"] = Math.Round(firstFrame, 3);
        report["shiftWheelThreeNotchMetres"] = Math.Round(glided, 3);
        report["shiftWheelCameraPerFrame"] = camAlong.Select(c => Math.Round(c - cam0, 3)).ToArray();
        Check(notMonotonic == 0, $"{tag}: the camera or target went back along the axis in {notMonotonic} frames of the glide (a bob)");
        Check(overshoot < 1e-3, $"{tag}: the camera overshot where it settled by {overshoot:F3} m");
        Check(Math.Abs(cam.AlongPending) < 1e-6, $"{tag}: the glide had not settled after 1.2 s ({cam.AlongPending:F4} m to go)");
        if (!bounded)
        {
            Check(firstFrame > 0.05 * expectedStep && firstFrame < 0.6 * expectedStep, $"{tag}: the first frame of a glide moved {firstFrame:F3} m of a {expectedStep:F3} m step (want a share, not all or none)");
            Check(Math.Abs(glided - 3 * expectedStep) < 1e-3, $"{tag}: three notches glided {glided:F3} m, want {3 * expectedStep:F3}");
        }
        // The camera need not move along the axis: a camera the hangar's end wall holds stays at the wall while the target glides along the line of sight.
        report["shiftWheelCameraMetres"] = Math.Round(totalCam, 3);
        cam.Target = t0;
        cam.Pose();
        Wheel(up: true, shift: true);
        Frames(30);
        var t1 = cam.Target;
        var moved = t1 - t0;
        var along = (double)moved.Dot(axis);
        var across = (moved - axis * (float)along).Length();
        report["shiftWheelUpMoveMetres"] = Math.Round(along, 3);
        report["shiftWheelCraftBounded"] = bounded;
        Check(Math.Abs(cam.Distance - d0) < 1e-6, $"{tag}: Shift and the wheel must not zoom ({d0:F2} -> {cam.Distance:F2})");
        Check(across < 1e-3, $"{tag}: Shift and the wheel moved the target off the craft axis by {across:F3} m");
        if (!bounded)
            Check(along > 0.1, $"{tag}: Shift and the wheel up must move the target along +axis (moved {along:F3} m)");
        Wheel(up: false, shift: true);
        Frames(30);
        var back = (double)(cam.Target - t1).Dot(axis);
        report["shiftWheelDownMoveMetres"] = Math.Round(back, 3);
        if (!bounded)
            Check(back < -0.1, $"{tag}: Shift and the wheel down must move the target along -axis (moved {back:F3} m)");
        var t2 = cam.Target;
        Wheel(up: true, shift: false);
        report["plainWheelDistance"] = new[] { Math.Round(d0, 3), Math.Round(cam.Distance, 3) };
        Check(cam.Distance < d0 - 1e-6, $"{tag}: the plain wheel must still zoom in ({d0:F2} -> {cam.Distance:F2})");
        Check(cam.Target.DistanceTo(t2) < 1e-6, $"{tag}: the plain wheel must not move the target");
    }

    private void FrameTightCorner(string tag)
    {
        var cam = Editor.Scene.Camera;
        var box = Editor.Scene.HallBounds()!.Value;
        var lo = box.Position;
        var hi = box.End;
        // The target in the corner of the hall by the floor, the camera asked to sit far behind the corner.
        cam.Target = new Vector3(lo.X + 3.0, lo.Y + 1.5, lo.Z + 3.0);
        cam.Distance = cam.DistanceLimits.Max;
        cam.YawDegrees = 225;
        cam.PitchDegrees = 10;
        cam.Pose();
        var shell = Editor.Interior.ShellBounds!.Value;
        var space = Editor.Interior.GetWorld3D().DirectSpaceState;
        var roofHit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(cam.Target, cam.Target + new Vector3(0, 400, 0), EditorInterior.WallLayer));
        var camRoofHit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(cam.GlobalPosition, cam.GlobalPosition + new Vector3(0, 400, 0), EditorInterior.WallLayer));
        _report["cornerShot-" + tag] = new
        {
            camera = cam.GlobalPosition.ToString(),
            roofAboveTarget = roofHit.Count > 0 ? ((Vector3)roofHit["position"]).Y.ToString("F1") : "none",
            roofAboveCamera = camRoofHit.Count > 0 ? ((Vector3)camRoofHit["position"]).Y.ToString("F1") : "none",
            target = cam.Target.ToString(),
            effectiveDistance = cam.EffectiveDistance,
            hall = $"{cam.Hall!.Value.Position} .. {cam.Hall!.Value.End}",
            shell = $"{shell.Position} .. {shell.End}",
            plan = $"{box.Position} .. {box.End}",
        };
    }
}
