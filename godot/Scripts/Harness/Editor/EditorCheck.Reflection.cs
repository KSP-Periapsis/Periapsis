// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 638 (<c>-harness editor-fixes -sym638 &lt;mode&gt;</c>): the Radial twin is a TRUE REFLECTION of the primary (a flipped copy, not a turned one). Modes: <c>sph</c> (landing gear, a wing, a
/// control surface and a fin on a lying fuselage, with no rotation key and with one), <c>vab</c> (rover wheels on a rover chassis, whose axis is vertical), <c>shot</c> (the pictures of the gear: top, back, side, front).
/// Every case is measured on the DRAWN meshes in world space, vertex by vertex: the twin's vertices must be the primary's reflected across the plane halfway between the two parts (strict, no 0.15 m), for the
/// ghost while it hovers and for the placed parts.
/// </summary>
public sealed partial class EditorCheck
{
    private string? _sym638;

    /// <summary>The largest distance, metres, a drawn vertex of the twin may be from the reflected vertex of the primary: float32 rounding of a model a few metres from the origin.</summary>
    private const double Sym638Tolerance = 2e-3;

    /// <summary>The drawn vertices of a holder in the assembly frame, mesh by mesh in the holder's own order (the same model gives the same order).</summary>
    private List<Vec3> DrawnVertices638(Node3D holder)
    {
        var frames = Editor.Scene.Frames;
        var result = new List<Vec3>();
        foreach (var mesh in EditorPartModels.Meshes(holder))
        {
            if (mesh.Mesh is not { } resource)
                continue;
            for (var s = 0; s < resource.GetSurfaceCount(); s++)
            {
                var arrays = resource.SurfaceGetArrays(s);
                var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var to = mesh.GlobalTransform;
                foreach (var v in vertices)
                    result.Add(frames.ToAssembly(to * v));
            }
        }
        return result;
    }

    private static Vec3 Reflect638(Vec3 p, Vec3 mid, Vec3 normal) => p - normal * (2.0 * Vec3.Dot(p - mid, normal));

    /// <summary>Checks that <paramref name="twin"/>'s drawn vertices are <paramref name="primary"/>'s reflected across the plane halfway between the two origins; adds a line to the report.</summary>
    private void CheckReflection638(string key, string what, Node3D primary, Node3D twin, int flipAxis, string? parentEntryId, List<string> report)
    {
        if (parentEntryId is null || !Editor.Draft.TryGetEntry(parentEntryId, out var parentEntry))
        {
            Check(false, $"{key}: {what}: the parent of the pair is unknown");
            return;
        }
        var frames = Editor.Scene.Frames;
        var originA = frames.ToAssembly(primary.GlobalTransform.Origin);
        var originB = frames.ToAssembly(twin.GlobalTransform.Origin);
        var across = originB - originA;
        if (across.SqrMagnitude < 1e-8)
        {
            Check(false, $"{key}: {what}: the two parts are on top of each other");
            return;
        }
        var normal = across.Normalized;
        var mid = (originA + originB) * 0.5;
        // The plane is the craft's centre plane: it contains the craft's axis (the fuselage's, or the chassis's) and, in the hangar, the vertical.
        // In the spaceplane hangar the craft axis is the parent fuselage's own; in the assembly building it is the vertical.
        var craftAxis = Editor.Draft.Facility == EditorFacility.SPH
            ? parentEntry.AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized
            : frames.Up;
        // The pair is left and right of the craft: the plane between them passes through the parent (and so holds the parent's axis), not off to one side of it.
        var parentOrigin = parentEntry.AssemblyPose.Position;
        var planeOffParent = Math.Abs(Vec3.Dot(mid - parentOrigin, normal));
        report.Add($"{what}: the plane between the pair is {planeOffParent:F6} m from the parent's origin");
        Check(planeOffParent < 1e-4, $"{key}: {what}: the pair must sit left and right of the parent (the plane between them is {planeOffParent:F4} m from its origin)");
        report.Add($"{what}: plane normal . craft axis {Vec3.Dot(normal, craftAxis):F6}, . up {Vec3.Dot(normal, frames.Up):F6}");
        Check(Math.Abs(Vec3.Dot(normal, craftAxis)) < 1e-4, $"{key}: {what}: the mirror plane must contain the craft axis (normal . axis {Vec3.Dot(normal, craftAxis):F6})");
        if (Editor.Draft.Facility == EditorFacility.SPH)
            Check(Math.Abs(Vec3.Dot(normal, frames.Up)) < 1e-4, $"{key}: {what}: the mirror plane must be vertical in the hangar (normal . up {Vec3.Dot(normal, frames.Up):F6})");
        var a = DrawnVertices638(primary);
        var b = DrawnVertices638(twin);
        if (a.Count == 0 || a.Count != b.Count)
        {
            Check(false, $"{key}: {what}: the models draw {a.Count} and {b.Count} vertices");
            return;
        }
        var worst = 0.0;
        for (var i = 0; i < a.Count; i++)
            worst = Math.Max(worst, (Reflect638(a[i], mid, normal) - b[i]).Magnitude);
        // Before the flip (plan 633b and earlier), for the report: the twin drawn only turned, which is the same holder without its negation. How far that is from the mirror image is what the
        // owner saw (the LY-01's wheel sits off its symmetry plane); a part that is symmetric about its flip plane (a wing) shows no difference, so it is drawn unchanged.
        var before = 0.0;
        if (flipAxis is >= 0 and <= 2)
        {
            var g = flipAxis switch { 0 => 0, 1 => 2, _ => 1 };
            var scale = new Vector3(g == 0 ? -1 : 1, g == 1 ? -1 : 1, g == 2 ? -1 : 1);
            var unflip = twin.GlobalTransform * new Transform3D(Basis.FromScale(scale), Vector3.Zero) * twin.GlobalTransform.AffineInverse();
            for (var i = 0; i < a.Count; i++)
            {
                var drawn = frames.ToGodot(b[i]);
                before = Math.Max(before, (Reflect638(a[i], mid, normal) - frames.ToAssembly(unflip * drawn)).Magnitude);
            }
        }
        report.Add($"{what}: the same twin drawn only turned (before the flip) would be {before * 1000.0:F1} mm from the mirror image");
        if (flipAxis is >= 0 and <= 2)
        {
            // How far the model reaches to each side of its own flip plane, in the holder's axes (the model's axis a is the holder's X, Z, Y): a model that reaches the same to both sides is its own mirror image.
            var g2 = flipAxis switch { 0 => 0, 1 => 2, _ => 1 };
            var toLocal = primary.GlobalTransform.AffineInverse();
            double lo = double.MaxValue, hi = double.MinValue;
            foreach (var p in a)
            {
                var local = toLocal * frames.ToGodot(p);
                var c = g2 == 0 ? local.X : g2 == 1 ? local.Y : local.Z;
                lo = Math.Min(lo, c);
                hi = Math.Max(hi, c);
            }
            report.Add($"{what}: the model reaches {lo:F4} to {hi:F4} m along its own axis {flipAxis} (the flip axis)");
        }
        // The handedness of the holder: a reflection has a negative determinant, the primary a positive one.
        var detA = primary.GlobalTransform.Basis.Determinant();
        var detB = twin.GlobalTransform.Basis.Determinant();
        report.Add($"{what}: {a.Count} vertices, worst reflection error {worst * 1000.0:F3} mm, holder determinants {detA:F3} / {detB:F3}");
        Check(worst < Sym638Tolerance, $"{key}: {what}: the twin's drawn vertices must be the primary's reflected across the plane between them (worst {worst * 1000.0:F3} mm, limit {Sym638Tolerance * 1000.0:F1} mm)");
        Check(detA > 0 && detB < 0, $"{key}: {what}: the primary's holder must be a rotation and the twin's a reflection (determinants {detA:F3}, {detB:F3})");
    }

    private void MeasureSym638(string part, string key, bool ghost)
    {
        var report = new List<string>();
        if (ghost)
        {
            var ghosts = Editor.Scene.Ghosts;
            if (ghosts.Count < 2)
            {
                Check(false, $"{key}: the hovering ghost must show the primary and one twin ({ghosts.Count} holders)");
                return;
            }
            CheckReflection638(key, "ghost", ghosts[0], ghosts[1], Editor.Placement.Copies.Count > 0 ? Editor.Placement.Copies[0].FlipAxis : -1, Editor.Placement.Candidate?.ParentEntryId, report);
            // Plan 653: with the angle snap on (the default) a part hovering over a round hull sits on one of the eight meridians (45 degrees), whatever the symmetry mode.
            if (Editor.Draft.SurfaceSnap && Editor.Placement.Candidate?.ParentEntryId is { } snapParent && Editor.Draft.TryGetEntry(snapParent, out var snapParentEntry) && snapParentEntry.PartName.Contains("Fuselage", StringComparison.Ordinal))
            {
                var parentPose = snapParentEntry.AssemblyPose;
                var axis = parentPose.Rotation.Rotate(Vec3.UnitY);
                var offset = Editor.Scene.Frames.ToAssembly(ghosts[0].GlobalTransform.Origin) - parentPose.Position;
                var radial = offset - axis * Vec3.Dot(offset, axis);
                var xRef = parentPose.Rotation.Rotate(Vec3.UnitX);
                var yRef = Vec3.Cross(axis, xRef);
                var azimuth = Math.Atan2(Vec3.Dot(radial, yRef), Vec3.Dot(radial, xRef)) * 180.0 / Math.PI;
                var off = Math.Abs(azimuth - Math.Round(azimuth / 45.0) * 45.0);
                report.Add($"ghost azimuth around the hull {azimuth:F2} degrees ({off:F2} from the nearest of the eight meridians)");
                Check(off < 4.0, $"{key}: with the snap on the ghost must sit on a 45 degree meridian of the hull (it is at {azimuth:F2}, {off:F2} off)");
            }
        }
        else
        {
            var indices = Enumerable.Range(0, Editor.Draft.Entries.Count).Where(i => Entry(i).PartName == part).ToList();
            if (indices.Count != 2)
            {
                Check(false, $"{key}: Radial 2x must leave 2 parts, the draft holds {indices.Count}");
                return;
            }
            var ea = Entry(indices[0]);
            var eb = Entry(indices[1]);
            report.Add($"draft mirror axes: primary {ea.MirrorAxis}, twin {eb.MirrorAxis}");
            Check(ea.MirrorAxis < 0 && eb.MirrorAxis is >= 0 and <= 2, $"{key}: the primary must not be flipped and the twin must carry a flip axis (got {ea.MirrorAxis}, {eb.MirrorAxis})");
            CheckReflection638(key, "placed", Editor.Scene.HolderAt(indices[0])!, Editor.Scene.HolderAt(indices[1])!, eb.MirrorAxis, ea.ParentEntryId, report);
        }
        _fixes["sym638-" + key + (ghost ? "-ghost" : "")] = report;
    }

    private void AddSym638()
    {
        switch (_sym638 ?? "")
        {
            case "sph":
                AddSym638Sph(shots: false);
                break;
            case "shot":
                AddSym638Sph(shots: true);
                break;
            case "wing":
                AddSym638Sph(shots: true, wings: true);
                break;
            case "vab":
                AddSym638Vab();
                break;
            case "snap":
                AddSym655Snap(shots: true);
                break;
            case "nudge":
                // Plan 653: the same strict drawn-vertex check after the offset gizmo's moves and the rings' turns of one member (the primary, then the twin), in both buildings.
                AddSym638Sph(shots: false, nudges: true);
                AddSym638Vab(nudges: true);
                break;
            case "nudgeshot":
                AddSym638Sph(shots: true, wings: true, nudges: true);
                break;
            case "wheelnest":
                AddSym638WheelNest();
                break;
            case "nested":
                AddSym1510Nested(shots: false);
                break;
            case "nestedshot":
                AddSym1510Nested(shots: true);
                break;
            case "drill":
                AddDrill664(shots: false);
                break;
            case "drillshot":
                AddDrill664(shots: true);
                break;
            case "drillprobe":
                AddDrillProbe664();
                break;
            default:
                Do(() => Fail("-sym638 takes sph, shot, wing, vab, nudge, nudgeshot, drill or drillshot"));
                break;
        }
    }

    /// <summary>Plan 653: moves and turns one member of the placed pair along and about each of its own axes (the primary for the first three, the twin for the rest), and measures the drawn twin against the reflection after each.</summary>
    private void AddSym638Nudges(string part, string key)
    {
        for (var k = 0; k < 12; k++)
        {
            var step = k;
            Do(() =>
            {
                var indices = Enumerable.Range(0, Editor.Draft.Entries.Count).Where(i => Entry(i).PartName == part).ToList();
                if (indices.Count != 2)
                {
                    Check(false, $"{key}: nudge {step}: the draft holds {indices.Count} of {part}");
                    return;
                }
                var primary = Entry(indices[0]);
                var twin = Entry(indices[1]);
                var axis = step % 3;
                var unit = axis == 0 ? Vec3.UnitX : axis == 1 ? Vec3.UnitY : Vec3.UnitZ;
                var rotate = step % 6 >= 3;
                var delta = rotate ? new Pose(Vec3.Zero, Quat.FromAxisAngle(unit, 20.0 * Math.PI / 180.0)) : new Pose(unit * 0.15, Quat.Identity);
                var target = step < 6 ? primary.EntryId : twin.EntryId;
                Check(Editor.Draft.TryApplyLocalDelta(target, delta, clampTranslation: false), $"{key}: nudge {step} must apply");
                Editor.Scene.RefreshPoses(Editor.Draft); // as the gizmo's drag does after each move
            });
            Wait(0.3);
            Do(() =>
            {
                // The scene must have followed the draft (else the reflection check would compare two unchanged holders).
                foreach (var i in Enumerable.Range(0, Editor.Draft.Entries.Count).Where(i => Entry(i).PartName == part))
                {
                    var drawn = Editor.Scene.Frames.ToAssembly(Editor.Scene.HolderAt(i)!.GlobalTransform.Origin);
                    Check((drawn - Entry(i).AssemblyPose.Position).Magnitude < 1e-3, $"{key}: nudge {step}: the drawn part is {(drawn - Entry(i).AssemblyPose.Position).Magnitude:F4} m from the draft's pose");
                }
                MeasureSym638(part, $"{key}-nudge{step}", ghost: false);
            });
        }
    }

    private void AddSym638Sph(bool shots, bool wings = false, bool nudges = false)
    {
        OpenAndWait(CraftFacility.Sph);
        // part, azimuth of the cursor ray around the fuselage (degrees from the side, downward positive).
        var cases = wings
            ? new[] { ("structuralWing", 0.0) }
            : shots
            ? new[] { ("GearFixed", -35.0) }
            : new[] { ("GearFixed", -35.0), ("GearFree", -35.0), ("structuralWing", 0.0), ("StandardCtrlSrf", 0.0), ("basicFin", 0.0) };
        foreach (var (part, azimuth) in cases)
        foreach (var rolls in new[] { 0, 1 })
        {
            var p = part;
            var az = azimuth;
            var turns = rolls;
            var key = $"sph-{p}-roll{turns}";
            ResetHangar("Mark1Cockpit");
            Place("tube-" + key, "Mk1FuselageStructural",
                () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "Mk1FuselageStructural", "node_stack_top"), () => Front);
            Do(() =>
            {
                PressSegment(Editor.Symmetry.MethodRow, 0); // Radial
                PressSegment(Editor.Symmetry.CountRow, 1); // 2x
            });
            Place("part-" + key, p, () => Centre(BoundsOf(1)),
                () => BelowSide() * Math.Cos(az * Math.PI / 180.0) + Editor.Scene.Frames.Up * Math.Sin(az * Math.PI / 180.0),
                text =>
                {
                    for (var r = 0; r < turns; r++)
                        Editor.Placement.Rotate(EditorRotationStep.YPositive, true);
                    MeasureSym638(p, key, ghost: true);
                });
            Do(() => MeasureSym638(p, key, ghost: false));
            if (nudges && turns == 0)
                AddSym638Nudges(p, key);
            if (shots)
                AddSym638Shots(key);
        }
    }

    /// <summary>Four pictures of the two parts: from above, from behind the tail, from the side and from the nose.</summary>
    private void AddSym638Shots(string key)
    {
        foreach (var (name, direction) in new (string, Func<Vec3>)[]
        {
            ("top", () => Editor.Scene.Frames.Up + (Centre(BoundsOf(1)) - Centre(BoundsOf(0))).Normalized * 0.02),
            ("back", () => (Centre(BoundsOf(1)) - Centre(BoundsOf(0))).Normalized + Editor.Scene.Frames.Up * 0.15),
            ("side", () => SideOf(1, 1.0)),
            ("front", () => -(Centre(BoundsOf(1)) - Centre(BoundsOf(0))).Normalized + Editor.Scene.Frames.Up * 0.15),
        })
        {
            var view = name;
            var dir = direction;
            Do(() =>
            {
                Editor.Placement.Cancel();
                var gears = Enumerable.Range(0, Editor.Draft.Entries.Count).Where(i => Entry(i).MirrorAxis >= 0 || Entry(i).PartName == "GearFixed").ToList();
                Aim(Centre(BoundsOf(1)), dir());
            });
            Add(() => _stepSeconds > 0.4);
            Do(() => Shot($"editor-638-{key}-{view}{_shotSuffix}.png"));
        }
    }

    /// <summary>
    /// Plan 655 (<c>-sym638 snap</c>), symmetry x1, through the real hover and click path: a thermometer placed with the angle snap on at points between the eight meridians of a tank standing in the
    /// assembly building and of a tank lying in the spaceplane hangar. The part must sit on a meridian (a multiple of 45 degrees from the tank's X) and its attach axis must be exactly the tank's outward
    /// radial direction there (flush, facing straight out), not the facet normal of the mesh (15 degrees off on a 12-sided tank).
    /// </summary>
    private void AddSym655Snap(bool shots)
    {
        bool? openBuilding = null;
        foreach (var vab in new[] { true, false })
        {
            if (openBuilding != vab)
            {
                if (openBuilding is not null)
                    Do(() => Flight!.CloseEditor());
                OpenAndWait(vab ? CraftFacility.Vab : CraftFacility.Sph);
                openBuilding = vab;
            }
            foreach (var azimuth in new[] { 20.0, 70.0, 100.0, 160.0, -35.0 })
            {
                var az = azimuth;
                var key = $"snap-{(vab ? "vab" : "sph")}-az{az:0}";
                ResetHangar(vab ? "fuelTank" : "Mark1Cockpit");
                if (!vab)
                {
                    Place("tube-" + key, "fuelTank",
                        () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), () => Front);
                }
                var hullIndex = vab ? 0 : 1;
                Do(() =>
                {
                    Editor.Draft.SurfaceSnap = true;
                    PressSegment(Editor.Symmetry.CountRow, 0); // x1
                });
                Place("part-" + key, "sensorThermometer", () => Centre(BoundsOf(hullIndex)),
                    () => vab ? Az(az) : BelowSide() * Math.Cos(az * Math.PI / 180.0) + Editor.Scene.Frames.Up * Math.Sin(az * Math.PI / 180.0));
                Do(() =>
                {
                    var report = new List<string>();
                    var indices = Enumerable.Range(0, Editor.Draft.Entries.Count).Where(i => Entry(i).PartName == "sensorThermometer").ToList();
                    Check(indices.Count == 1, $"{key}: one thermometer must be placed (symmetry x1), the draft holds {indices.Count}");
                    if (indices.Count != 1)
                        return;
                    var hull = Entry(hullIndex).AssemblyPose;
                    var axis = hull.Rotation.Rotate(Vec3.UnitY).Normalized;
                    var xRef = hull.Rotation.Rotate(Vec3.UnitX);
                    var yRef = Vec3.Cross(axis, xRef);
                    var e = Entry(indices[0]);
                    var offset = e.AssemblyPose.Position - hull.Position;
                    var radial = offset - axis * Vec3.Dot(offset, axis);
                    var azimuthDeg = Math.Atan2(Vec3.Dot(radial, yRef), Vec3.Dot(radial, xRef)) * 180.0 / Math.PI;
                    var offMeridian = Math.Abs(azimuthDeg - Math.Round(azimuthDeg / 45.0) * 45.0);
                    // The part's attach axis (its node direction, (0, 0, -1) in its own numbers) against the outward radial direction at its place.
                    var dir = e.AssemblyPose.Rotation.Rotate(new Vec3(0, 0, -1));
                    var flush = Vec3.Dot(dir, radial.Normalized);
                    var degrees = Math.Acos(Math.Clamp(Math.Abs(flush), 0.0, 1.0)) * 180.0 / Math.PI;
                    report.Add($"azimuth {azimuthDeg:F2} degrees ({offMeridian:F2} off a meridian), attach axis {degrees:F3} degrees off the outward radial direction");
                    _fixes["sym655-" + key] = report;
                    Check(offMeridian < 0.5, $"{key}: the part must sit on a meridian (azimuth {azimuthDeg:F2})");
                    Check(degrees < 0.5, $"{key}: the attach axis must face straight out of the hull ({degrees:F3} degrees off the radial direction)");
                });
                if (shots)
                {
                    Do(() =>
                    {
                        Editor.Placement.Cancel();
                        var one = Entry(Enumerable.Range(0, Editor.Draft.Entries.Count).First(i => Entry(i).PartName == "sensorThermometer")).AssemblyPose.Position;
                        var hullPose = Entry(hullIndex).AssemblyPose;
                        var hullAxis = hullPose.Rotation.Rotate(Vec3.UnitY).Normalized;
                        var off = one - hullPose.Position;
                        var outward = (off - hullAxis * Vec3.Dot(off, hullAxis)).Normalized;
                        Aim(one, outward + Editor.Scene.Frames.Up * 0.3, 1.3);
                    });
                    Add(() => _stepSeconds > 0.4);
                    Do(() => Shot($"editor-655-{key}{_shotSuffix}.png"));
                }
            }
        }
    }

    /// <summary>
    /// Plan 1733 (<c>-sym638 wheelnest</c>): the owner's build in the assembly building. A tube root, two trusses with Radial 2x on its side (a pair, the centre plane through the root's
    /// axis), two wheels (<c>wheelMed</c>, the TR-2L) with Radial 2x on the trusses, one on each. The wheels' pair is the reflection of each other across the root's centre plane, drawn exactly, before
    /// and after every move and turn of the primary and then of the twin (the twin of a wheel on a flipped truss used to be a turned copy: a turn that made one wheel face down turned the other up).
    /// The plane is checked against the root, not the truss: the two wheels sit left and right of the root, not of their own truss.
    /// </summary>
    private void AddSym638WheelNest()
    {
        OpenAndWait(CraftFacility.Vab);
        ResetHangar("fuelTank");
        Do(() =>
        {
            PressSegment(Editor.Symmetry.MethodRow, 0); // Radial
            PressSegment(Editor.Symmetry.CountRow, 1); // 2x
        });
        Place("wheelnest-truss", "trussPiece1x", () => Entry(0).AssemblyPose.Position + new Vec3(0, 0.3, 0), () => Az(0),
            text => Check(text.Contains("surface") && text.Contains("copies=1"), $"wheelnest: the truss must lie on the root's side with one copy: {text}"));
        Place("wheelnest-wheel", "wheelMed",
            () => Entry(Editor.Draft.Entries.Count - 1).AssemblyPose.Position + new Vec3(0, -0.2, 0), () => new Vec3(0, -1, 0.1),
            text => Check(text.Contains("surface") && text.Contains("copies=1"), $"wheelnest: the wheel must lie on a truss with one copy: {text}"));
        Do(() => Check(Enumerable.Range(0, Editor.Draft.Entries.Count).Count(i => Entry(i).PartName == "wheelMed") == 2, "wheelnest: two wheels expected"));
        Do(() => MeasureWheelNest("wheelnest-placed"));
        Do(() => Shot("wheelnest-placed.png"));
        for (var step = 0; step < 12; step++)
        {
            var s = step;
            Do(() =>
            {
                var indices = Enumerable.Range(0, Editor.Draft.Entries.Count).Where(i => Entry(i).PartName == "wheelMed").ToList();
                if (indices.Count != 2)
                {
                    Check(false, $"wheelnest nudge {s}: the draft holds {indices.Count} wheels");
                    return;
                }
                var axis = s % 3;
                var unit = axis == 0 ? Vec3.UnitX : axis == 1 ? Vec3.UnitY : Vec3.UnitZ;
                var rotate = s % 6 >= 3;
                var delta = rotate ? new Pose(Vec3.Zero, Quat.FromAxisAngle(unit, 90.0 * Math.PI / 180.0)) : new Pose(unit * 0.15, Quat.Identity);
                var target = s < 6 ? Entry(indices[0]).EntryId : Entry(indices[1]).EntryId;
                Check(Editor.Draft.TryApplyLocalDelta(target, delta, clampTranslation: false), $"wheelnest nudge {s} must apply");
                Editor.Scene.RefreshPoses(Editor.Draft);
            });
            Wait(0.3);
            Do(() => MeasureWheelNest($"wheelnest-nudge{s}"));
        }
        Do(() => Shot("wheelnest-nudged.png"));
    }

    /// <summary>Plan 1733: the two wheels of the nest, measured against the reflection across the root's centre plane (the root is the parent of the truss pair).</summary>
    private void MeasureWheelNest(string key)
    {
        var indices = Enumerable.Range(0, Editor.Draft.Entries.Count).Where(i => Entry(i).PartName == "wheelMed").ToList();
        if (indices.Count != 2)
        {
            Check(false, $"{key}: {indices.Count} wheels in the draft");
            return;
        }
        var a = Entry(indices[0]);
        var b = Entry(indices[1]);
        var lines = new List<string> { $"draft mirror axes: primary {a.MirrorAxis}, twin {b.MirrorAxis}" };
        Check(a.MirrorAxis < 0 && b.MirrorAxis is >= 0 and <= 2, $"{key}: the primary must not be flipped and the twin must carry a flip axis (got {a.MirrorAxis}, {b.MirrorAxis})");
        CheckReflection638(key, "wheel", Editor.Scene.HolderAt(indices[0])!, Editor.Scene.HolderAt(indices[1])!, b.MirrorAxis, Entry(0).EntryId, lines);
        _fixes["sym638-" + key] = lines;
    }

    /// <summary>
    /// Plan 1510 (<c>-sym638 nested</c>, <c>nestedshot</c>): the owner's recipe in the assembly building, through the real hover and click path. A tank, two radial decouplers with Mirror 2x, a tank on a
    /// decoupler with Mirror 2x (one tank each side), then two thermometers with Mirror 2x on one of the side tanks, run twice: on the near tank and on the far one. The pair must be one on each tank, on
    /// opposite sides of the vessel (the front of one tank, the back of the other: the point reflection about the vessel axis), the drawn holders at the draft's poses.
    /// </summary>
    private void AddSym1510Nested(bool shots)
    {
        OpenAndWait(CraftFacility.Vab);
        foreach (var (onFar, rotationSteps, radialPair) in new[] { (false, 0, false), (true, 0, false), (false, 1, false), (true, 1, false), (false, 0, true), (true, 1, true) })
        {
            var far = onFar;
            var turns = rotationSteps;
            var radial = radialPair;
            var key = "nested-" + (radial ? "radial-" : "") + (far ? "far" : "near") + (turns > 0 ? $"-turned{turns}" : "");
            ResetHangar("fuelTank");
            Do(() =>
            {
                PressSegment(Editor.Symmetry.MethodRow, 1); // Mirror
                PressSegment(Editor.Symmetry.CountRow, 1); // 2x
            });
            Place("decoupler-" + key, "radialDecoupler", () => Entry(0).AssemblyPose.Position + new Vec3(0, 0.3, 0), () => Az(0),
                text => Check(text.Contains("surface") && text.Contains("copies=1"), $"{key}: the decoupler must lie on the tank hull with one copy: {text}"));
            Place("tank-" + key, "fuelTank",
                () => Entry(Editor.Draft.Entries.Count - 2).AssemblyPose.Position, () => OutwardFrom(Entry(Editor.Draft.Entries.Count - 2).AssemblyPose.Position, Entry(0).AssemblyPose.Position),
                text => Check(text.Contains("surface") && text.Contains("copies=1"), $"{key}: the side tank must lie on a decoupler with one copy: {text}"));
            // Radial: the thermometers are placed with Radial 2x on the pair of tanks made with Mirror (the original forces Mirror there, so the result is the Mirror half turn).
            if (radial)
            {
                Do(() =>
                {
                    PressSegment(Editor.Symmetry.MethodRow, 0); // Radial
                    PressSegment(Editor.Symmetry.CountRow, 1); // 2x
                });
            }
            Place("sensor-" + key, "sensorThermometer",
                () =>
                {
                    var tanks = Enumerable.Range(1, Editor.Draft.Entries.Count - 1).Where(i => Entry(i).PartName == "fuelTank").ToList();
                    var near = tanks.OrderByDescending(i => Entry(i).AssemblyPose.Position.X).First();
                    var far2 = tanks.OrderBy(i => Entry(i).AssemblyPose.Position.X).First();
                    return Entry(far ? far2 : near).AssemblyPose.Position;
                },
                () => Az(90),
                text =>
                {
                    Check(text.Contains("surface") && text.Contains("copies=1"), $"{key}: the thermometer must lie on a side tank with one copy: {text}");
                    for (var r = 0; r < turns; r++)
                        Editor.Placement.Rotate(EditorRotationStep.YPositive, true);
                    if (radial)
                        Check(Editor.Symmetry.StateText.StartsWith("Mirror x2", StringComparison.Ordinal), $"{key}: the symmetry bar must show Mirror x2 while hovering a Mirror pair with the tool on Radial (it says '{Editor.Symmetry.StateText}')");
                });
            Do(() =>
            {
                var report = new List<string>();
                var sensors = Enumerable.Range(0, Editor.Draft.Entries.Count).Where(i => Entry(i).PartName == "sensorThermometer").ToList();
                var tanks = Enumerable.Range(1, Editor.Draft.Entries.Count - 1).Where(i => Entry(i).PartName == "fuelTank").ToList();
                Check(sensors.Count == 2 && tanks.Count == 2, $"{key}: two thermometers and two side tanks expected, got {sensors.Count} and {tanks.Count}");
                if (sensors.Count != 2 || tanks.Count != 2)
                    return;
                var parents = sensors.Select(i => Entry(i).ParentEntryId).Distinct().ToList();
                Check(parents.Count == 2, $"{key}: the thermometers must stand one on each side tank");
                var pa = Entry(tanks[0]).AssemblyPose.Position;
                var pb = Entry(tanks[1]).AssemblyPose.Position;
                var mid = (pa + pb) * 0.5;
                if (radial)
                {
                    // The original forces Mirror on a part placed on a Mirror pair: the tool still says Radial, the new pair is a Mirror group, and the checks below (half turn) hold as for Mirror.
                    Check(Editor.Draft.ToolMethod == EditorSymmetryMethod.Radial, $"{key}: the tool's own method must stay Radial after the placement");
                    var sensorGroup = Entry(sensors[0]).SymmetryGroupId;
                    Check(sensorGroup is not null && Editor.Draft.TryGetGroupSymmetryMethod(sensorGroup, out var groupMethod) && groupMethod == EditorSymmetryMethod.Mirror, $"{key}: the thermometer pair must be a Mirror group");
                    report.Add("tool method Radial kept; the pair placed on the Mirror pair of tanks is a Mirror group");
                }
                var s0 = Entry(sensors[0]).AssemblyPose.Position;
                var s1 = Entry(sensors[1]).AssemblyPose.Position;
                var want = new Vec3(2 * mid.X - s0.X, s0.Y, 2 * mid.Z - s0.Z);
                var err = (want - s1).Magnitude;
                var sideZ0 = s0.Z - Entry(tanks.First(t => Entry(t).EntryId == Entry(sensors[0]).ParentEntryId)).AssemblyPose.Position.Z;
                var sideZ1 = s1.Z - Entry(tanks.First(t => Entry(t).EntryId == Entry(sensors[1]).ParentEntryId)).AssemblyPose.Position.Z;
                report.Add($"thermometer offsets in Z from their tanks: {sideZ0:F4} and {sideZ1:F4} (opposite signs: front and back); point-reflection error {err * 1000.0:F4} mm");
                Check(err < 1e-6, $"{key}: the thermometer pair must be the point reflection about the vessel axis ({err:E2} m off)");
                Check(sideZ0 * sideZ1 < 0 && Math.Abs(sideZ0) > 0.1, $"{key}: one thermometer on the near face of its tank and one on the far face (Z offsets {sideZ0:F3}, {sideZ1:F3})");
                // Plan 1510 (owner, tested in the game): the copy is the placed part turned a HALF TURN about the vertical through the pair's midpoint: every DRAWN vertex of the copy (so its facing and roll
                // too) is the primary's half-turned vertex. The primary is the thermometer on the tank the player aimed at.
                var up = Editor.Scene.Frames.Up;
                var half = Quat.FromAxisAngle(up, Math.PI);
                var a = DrawnVertices638(Editor.Scene.HolderAt(sensors[0])!);
                var b = DrawnVertices638(Editor.Scene.HolderAt(sensors[1])!);
                var worstTurn = 0.0;
                Check(a.Count > 0 && a.Count == b.Count, $"{key}: the thermometers draw {a.Count} and {b.Count} vertices");
                for (var i = 0; i < Math.Min(a.Count, b.Count); i++)
                    worstTurn = Math.Max(worstTurn, (mid + half.Rotate(a[i] - mid) - b[i]).Magnitude);
                report.Add($"thermometer pair: {a.Count} drawn vertices, worst distance of the copy from the half-turned primary {worstTurn * 1000.0:F3} mm (turns of the held part {turns})");
                Check(worstTurn < Sym638Tolerance, $"{key}: the copy's drawn vertices must be the primary's turned a half turn about the vertical through the pair's midpoint (worst {worstTurn * 1000.0:F3} mm)");
                for (var k = 0; k < 2; k++)
                {
                    var holder = Editor.Scene.HolderAt(sensors[k])!;
                    var drawn = Editor.Scene.Frames.ToAssembly(holder.GlobalTransform.Origin);
                    var gap = (drawn - Entry(sensors[k]).AssemblyPose.Position).Magnitude;
                    report.Add($"thermometer {k}: drawn holder {gap * 1000.0:F3} mm from the draft's pose");
                    Check(gap < Sym638Tolerance, $"{key}: the drawn thermometer {k} must sit at the draft's pose ({gap * 1000.0:F3} mm)");
                }
                _fixes["sym1510-" + key] = report;
                Editor.Placement.Cancel();
            });
            if (shots)
            {
                Do(() => Aim(Entry(0).AssemblyPose.Position, Az(90), 9.0));
                Add(() => _stepSeconds > 0.4);
                Do(() => Shot($"editor-1510-{key}-front{_shotSuffix}.png"));
                Do(() => Aim(Entry(0).AssemblyPose.Position, Az(-90), 9.0));
                Add(() => _stepSeconds > 0.4);
                Do(() => Shot($"editor-1510-{key}-back{_shotSuffix}.png"));
            }
        }
    }

    private void AddSym638Vab(bool nudges = false)
    {
        // Plan 655: after the spaceplane hangar's cases the editor of that building is still up (it was handed back for the "assembly building" and the cases ran in the wrong room).
        if (nudges)
            Do(() => Flight!.CloseEditor());
        OpenAndWait(CraftFacility.Vab);
        foreach (var rolls in new[] { 0, 1 })
        foreach (var azimuth in new[] { 0.0, 25.0 })
        {
            if (nudges && (rolls != 0 || azimuth != 25.0))
                continue;
            var turns = rolls;
            var az = azimuth;
            var key = $"vab-roverWheel1-roll{turns}-az{az:0}";
            ResetHangar("roverBody_v2");
            Do(() =>
            {
                PressSegment(Editor.Symmetry.MethodRow, 0); // Radial
                PressSegment(Editor.Symmetry.CountRow, 1); // 2x
            });
            Place("wheel-" + key, "roverWheel1", () => Centre(BoundsOf(0)), () => Az(az),
                text =>
                {
                    for (var r = 0; r < turns; r++)
                        Editor.Placement.Rotate(EditorRotationStep.YPositive, true);
                    MeasureSym638("roverWheel1", key, ghost: true);
                });
            Do(() => MeasureSym638("roverWheel1", key, ghost: false));
            if (nudges)
                AddSym638Nudges("roverWheel1", key);
            foreach (var (view, direction) in turns == 0 && az == 0.0 ? new (string, Vec3)[] { ("front", new Vec3(0, 0.15, 1)), ("side", new Vec3(1, 0.15, 0)), ("top", new Vec3(0.01, 1, 0.02)) } : Array.Empty<(string, Vec3)>())
            {
                var name = view;
                var dir = direction;
                Do(() =>
                {
                    Editor.Placement.Cancel();
                    Aim(Centre(BoundsOf(0)), dir);
                });
                Add(() => _stepSeconds > 0.4);
                Do(() => Shot($"editor-638-{key}-{name}{_shotSuffix}.png"));
            }
        }

        // A four-wheel rover as a player builds it: a pair in front and a pair behind, each placed once with Radial 2x.
        ResetHangar("roverBody_v2");
        Do(() =>
        {
            PressSegment(Editor.Symmetry.MethodRow, 0); // Radial
            PressSegment(Editor.Symmetry.CountRow, 1); // 2x
        });
        foreach (var along in new[] { 0.3, -0.3 })
        {
            var dz = along;
            // The rover body is 1.0 x 1.5 x 0.45 m in the assembly's axes: the two pairs go one above the other on its side faces (the wheels are 0.76 m across).
            Do(() => _fixes["sym638-vab-rover-body-extent"] = Extent(BoundsOf(0)));
            Place("rover-wheel-" + dz, "roverWheel1",
                () => { var e = Extent(BoundsOf(0)); return Centre(BoundsOf(0)) + new Vec3(0, dz * e[1], 0); }, () => Az(0));
        }
        Do(() =>
        {
            var wheels = Enumerable.Range(0, Editor.Draft.Entries.Count).Where(i => Entry(i).PartName == "roverWheel1").ToList();
            Check(wheels.Count == 4, $"the rover must hold four wheels, it holds {wheels.Count}");
            var flipped = wheels.Count(i => Entry(i).MirrorAxis >= 0);
            Check(flipped == 2, $"two of the four wheels (the twins) must be flipped, {flipped} are");
            // Each pair is left and right of the body: x mirrored, same height and same place along the body.
            var report = new List<string>();
            foreach (var pair in new[] { (1, 2), (3, 4) })
            {
                var a = Entry(pair.Item1).AssemblyPose.Position;
                var b = Entry(pair.Item2).AssemblyPose.Position;
                var body = Entry(0).AssemblyPose.Position;
                var mirrored = new Vec3(2 * body.X - a.X, a.Y, a.Z); // the plane is x = the body's, the one the editor reflects across in the assembly building
                report.Add($"pair {pair}: {(mirrored - b).Magnitude:F6} m from the mirror image across the body's centre plane");
                Check((mirrored - b).Magnitude < 1e-6, $"pair {pair}: the wheels must be mirror images across the body's centre plane");
            }
            _fixes["sym638-vab-rover"] = report;
            // The craft file the player's save writes, for the flight pictures (the twins carry their mir).
            _fixes["sym638-vab-rover-craft"] = Editor.Save("Plan638 rover");
            Editor.Placement.Cancel();
        });
        foreach (var (view, direction) in new (string, Vec3)[] { ("front", new Vec3(0, 0.15, 1)), ("side", new Vec3(1, 0.15, 0)), ("top", new Vec3(0.01, 1, 0.02)), ("three-quarter", Az(-55)) })
        {
            var name = view;
            var dir = direction;
            Do(() => Aim(Centre(BoundsOf(0)), dir));
            Add(() => _stepSeconds > 0.4);
            Do(() => Shot($"editor-638-vab-rover-{name}{_shotSuffix}.png"));
        }
    }
}
