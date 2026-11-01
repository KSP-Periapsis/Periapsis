// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Sim.Craft;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-fixes</c> scenario (plan 353): the owner's editor bugs, each reproduced through the real input path (catalogue pick, pushed cursor motion, a left click) and
/// checked by geometry read off the drawn meshes. Spaceplane hangar: a fuselage surface-mounted on a fuselage sits outside it (4b); parts aimed at the flat face of a wing mount
/// where the cursor is, not on the edge (4); an elevon on the trailing edge lies flush with the wing (3); stack parts on side tanks (9). Writes
/// <c>harness-editor-fixes.json</c> and <c>editor-fixes-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The plan 353 scenario.</summary>
    public const string FixesScenario = "editor-fixes";

    private bool _fixesMode;
    private readonly Dictionary<string, object?> _fixes = new();
    private readonly MeshRayCast _truthRays = new();

    /// <summary>The axis-aligned bounds, in the assembly frame, of the drawn meshes of the placed part at <paramref name="index"/> (ghost parts excluded).</summary>
    private (Vec3 Min, Vec3 Max) BoundsOf(int index)
    {
        var frames = Editor.Scene.Frames;
        var min = new Vec3(double.MaxValue, double.MaxValue, double.MaxValue);
        var max = new Vec3(double.MinValue, double.MinValue, double.MinValue);
        foreach (var mesh in Editor.Scene.MeshesOf(index))
        {
            var box = mesh.GetAabb();
            for (var c = 0; c < 8; c++)
            {
                var corner = box.Position + new Vector3((c & 1) != 0 ? box.Size.X : 0, (c & 2) != 0 ? box.Size.Y : 0, (c & 4) != 0 ? box.Size.Z : 0);
                var p = frames.ToAssembly(mesh.GlobalTransform * corner);
                min = new Vec3(Math.Min(min.X, p.X), Math.Min(min.Y, p.Y), Math.Min(min.Z, p.Z));
                max = new Vec3(Math.Max(max.X, p.X), Math.Max(max.Y, p.Y), Math.Max(max.Z, p.Z));
            }
        }
        return (min, max);
    }

    private static Vec3 Centre((Vec3 Min, Vec3 Max) b) => (b.Min + b.Max) * 0.5;

    private static double[] Extent((Vec3 Min, Vec3 Max) b) => new[] { b.Max.X - b.Min.X, b.Max.Y - b.Min.Y, b.Max.Z - b.Min.Z };

    private static Vec3 Axis(int i) => i == 0 ? Vec3.UnitX : i == 1 ? Vec3.UnitY : Vec3.UnitZ;

    private static double Comp(Vec3 v, int i) => i == 0 ? v.X : i == 1 ? v.Y : v.Z;

    private static Vec3 SetComp(Vec3 v, int axis, double value) => axis == 0 ? new Vec3(value, v.Y, v.Z) : axis == 1 ? new Vec3(v.X, value, v.Z) : new Vec3(v.X, v.Y, value);

    private static int Thinnest(double[] e) => e[0] <= e[1] && e[0] <= e[2] ? 0 : e[1] <= e[2] ? 1 : 2;

    private static double[] V(Vec3 v) => new[] { v.X, v.Y, v.Z };

    /// <summary>The camera direction (assembly frame) that looks at a lying fuselage from its side, a little above.</summary>
    private Vec3 SideOf(int tubeEntry, double sign)
    {
        var frames = Editor.Scene.Frames;
        var tube = Entry(tubeEntry).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
        var side = Vec3.Cross(tube, frames.Up).Normalized * sign;
        return side + frames.Up * 0.25;
    }

    private void ResetHangar(string root)
    {
        Do(() =>
        {
            Editor.Placement.Cancel();
            Editor.Draft.Clear();
            Editor.Scene.Rebuild(Editor.Draft);
            PickFromCatalogue(root);
        });
    }

    /// <summary>The nearest hit of the cursor ray through the aim target on a placed part's drawn meshes (the truth the surface rule is compared with): point and normal in the assembly frame.</summary>
    private (Vec3 Point, Vec3 Normal)? TruthHit(int partIndex)
    {
        var camera = Editor.Scene.Camera;
        var frames = Editor.Scene.Frames;
        var screen = camera.UnprojectPosition(frames.ToGodot(_aimTarget));
        if (!_truthRays.TryCast(Editor.Scene.MeshesOf(partIndex), camera.ProjectRayOrigin(screen), camera.ProjectRayNormal(screen), out var hit, out _, out var normal))
            return null;
        return (frames.ToAssembly(hit), frames.DirectionToAssembly(normal).Normalized);
    }

    /// <summary>Plan 585: <c>-gear-only 1</c> runs only the gear mirror check.</summary>
    private bool _gearOnly;
    /// <summary><c>-mounts-only</c> (plan 809): only the small-target surface mount sweep.</summary>
    private bool _mountsOnly;

    private string _shotSuffix = "";

    /// <summary>The symmetry bar's method button the gear check presses: 0 Radial (the plane mirror), 1 Mirror (the opposite side).</summary>
    private int _gearMethod;

    /// <summary>
    /// Plan 585, the owner's report: a landing gear on the side of a fuselage with Radial 2x gets a twin that does not hang like the primary. Placed through the real hover and click path
    /// in the spaceplane hangar, then read off the DRAWN nodes (the holders' global transforms): the twin's axes must be the primary's reflected across the plane through the
    /// fuselage's axis (with exactly the part's negated axis flipped), and a screenshot from behind the tail shows both.
    /// </summary>
    private void AddGearMirror()
    {
        foreach (var part in new[] { "GearFixed" })
        foreach (var azimuth in new[] { 20.0, -20.0, -50.0 })
        foreach (var rolls in new[] { 0, 1, 3 })
        foreach (var tiltX in new[] { 0, 3 })
        foreach (var tiltZ in new[] { 0, 3 })
        {
            var p = part;
            var az = azimuth;
            var turns = rolls;
            var tx = tiltX;
            var tz = tiltZ;
            var key = $"{p}-az{az:0}-roll{turns}-tx{tx}-tz{tz}";
            ResetHangar("Mark1Cockpit");
            Place("tube-" + key, "Mk1FuselageStructural",
                () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "Mk1FuselageStructural", "node_stack_top"), () => Front);
            Do(() =>
            {
                PressSegment(Editor.Symmetry.MethodRow, _gearMethod);
                PressSegment(Editor.Symmetry.CountRow, 1);
            });
            Place("gear-" + key, p, () => Centre(BoundsOf(1)),
                () => BelowSide() * Math.Cos(az * Math.PI / 180.0) + Editor.Scene.Frames.Up * Math.Sin(az * Math.PI / 180.0),
                text =>
                {
                    // The player's roll keys (Q/E about the surface normal), one hover per press.
                    for (var r = 0; r < turns; r++)
                        Editor.Placement.Rotate(EditorRotationStep.YPositive, true);
                    for (var r = 0; r < tx; r++)
                        Editor.Placement.Rotate(EditorRotationStep.XPositive, true);
                    for (var r = 0; r < tz; r++)
                        Editor.Placement.Rotate(EditorRotationStep.ZPositive, true);
                });
            Do(() => MeasureDrawnMirror(p, key, turns == 0 && tx == 0 && tz == 0 ? az : null));
            // The owner's view: from behind the tail, a little above.
            Do(() =>
            {
                var tail = (Centre(BoundsOf(1)) - Centre(BoundsOf(0))).Normalized;
                Editor.Placement.Cancel();
                Aim(Centre(BoundsOf(1)), tail + Editor.Scene.Frames.Up * 0.2);
            });
            Add(() => _stepSeconds > 0.4);
            Do(() => Shot($"editor-gear-{key}{_shotSuffix}.png"));
        }
    }

    private void MeasureDrawnMirror(string part, string key, double? untouchedAzimuth = null)
    {
        if (untouchedAzimuth is { } azDeg && _gearMethod == 0)
        {
            // Plan 585: held with no key pressed, the gear leans toward the floor by up to 45 degrees from the surface normal, so on the side it points down and out, on the belly straight down.
            var nodeDir = EditorPlacement.SurfaceNodeDirection(Editor.Models.Definition(part)!)!.Value.Normalized;
            azDeg = Math.Round(azDeg / 45.0) * 45.0; // a round hull snaps the mount to its eight meridians
            var want = -azDeg +Math.Min(45.0, 90.0 + azDeg);
            foreach (var i in Enumerable.Range(0, Editor.Draft.Entries.Count).Where(i => Entry(i).PartName == part))
            {
                var strut = Entry(i).AssemblyPose.Rotation.Rotate(-nodeDir).Normalized;
                var below = Math.Asin(Math.Clamp(-Vec3.Dot(strut, Editor.Scene.Frames.Up), -1, 1)) * 180.0 / Math.PI;
                _fixes[$"gear-{key}-strut{i}"] = below;
                Check(Math.Abs(below - want) < 4.0, $"{key}: a gear held with no key pressed must lean its strut {want:F0} degrees below the horizontal, entry {i} leans {below:F0}");
            }
        }
        var frames = Editor.Scene.Frames;
        var indices = Enumerable.Range(0, Editor.Draft.Entries.Count).Where(i => Entry(i).PartName == part).ToList();
        if (indices.Count != 2)
        {
            Check(false, $"{key}: radial x2 must leave 2 gears, the draft holds {indices.Count}");
            return;
        }
        var tube = Entry(1).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
        var across = Vec3.Cross(tube, frames.Up).Normalized;
        Vec3[] Axes(int index)
        {
            var basis = Editor.Scene.HolderAt(index)!.GlobalTransform.Basis;
            return new[] { frames.DirectionToAssembly(basis.Column0).Normalized, frames.DirectionToAssembly(basis.Column1).Normalized, frames.DirectionToAssembly(basis.Column2).Normalized };
        }
        var a = Axes(indices[0]);
        var b = Axes(indices[1]);
        var negated = new List<int>();
        var detail = new List<string>();
        var draftNegated = -1;
        for (var i = 0; i < 3; i++)
        {
            var pa = Entry(indices[0]).AssemblyPose.Rotation.Rotate(Axis(i));
            var pb = Entry(indices[1]).AssemblyPose.Rotation.Rotate(Axis(i));
            var reflected = pa - across * (2.0 * Vec3.Dot(pa, across));
            if ((pb + reflected).Magnitude < 0.02 && (pb - reflected).Magnitude >= 0.02)
                draftNegated = i;
        }
        detail.Add($"draft negates axis {draftNegated}");
        for (var i = 0; i < 3; i++)
        {
            var reflected = a[i] - across * (2.0 * Vec3.Dot(a[i], across));
            var same = (b[i] - reflected).Magnitude < 0.02;
            var flipped = (b[i] + reflected).Magnitude < 0.02;
            detail.Add($"axis {i}: primary ({a[i].X:F2},{a[i].Y:F2},{a[i].Z:F2}) twin ({b[i].X:F2},{b[i].Y:F2},{b[i].Z:F2}) {(same ? "mirror" : flipped ? "mirror negated" : "NOT a mirror")}");
            if (flipped && !same)
                negated.Add(i);
            else if (!same)
                negated.Add(-1);
        }
        _fixes["gear-" + key] = new { drawnAxes = detail, negated };
        var expected = EditorSymmetry.AxisOf(EditorPlacement.MirrorNegatedAxis(Editor.Models.Definition(part)!));
        // Plan 638: the twin is drawn flipped (its holder scaled by -1 along the part's axis), so its drawn axes are ALL the reflections of the primary's (none "negated"), and the draft's
        // pose negates the part's axis the flip names.
        Check(negated.Count == 0 && draftNegated == expected && Entry(indices[1]).MirrorAxis == expected, $"{key}: the twin must be the exact mirror image drawn flipped along the part's axis {expected}: {string.Join(" | ", detail)}");
    }

    private void AddFixesScript()
    {
        if (_p754 is not null)
        {
            AddP754();
            return;
        }
        if (_p764 is not null)
        {
            Do(() => _report["fixes"] = _fixes);
            AddMove764();
            Do(Finish);
            return;
        }
        if (_sym638 is not null)
        {
            Do(() => _report["fixes"] = _fixes);
            AddSym638();
            Do(Finish);
            return;
        }
        if (_elevon665 is not null)
        {
            Do(() => _report["fixes"] = _fixes);
            AddElevon665();
            Do(Finish);
            return;
        }
        if (_sym633 is not null)
        {
            Do(() => _report["fixes"] = _fixes);
            AddSym633();
            Do(Finish);
            return;
        }
        OpenAndWait(CraftFacility.Sph);
        Do(() => _report["fixes"] = _fixes);
        if (_gearOnly)
        {
            AddGearMirror();
            Do(Finish);
            return;
        }
        if (_mountsOnly)
        {
            AddSmallTargetMountScript();
            AddRootDeleteKeepsLooseScript();
            AddLooseCopySingleScript();
            AddNodeNeighbour921();
            AddNodePlate921();
            AddMirrorPlateNodes1001();
            Do(Finish);
            return;
        }
        AddFuselageOnFuselage();
        AddWingFaceAndElevon();
        AddSideTankStack();
        AddParkedPick();
        AddSymmetryModes();
        AddPartTextures();
        AddPreviewOrientation();
        AddSelectionOutline();
        AddWingChildren();
        AddCentreOfLift();
        AddColliderMountScript();
        AddPodMountScript();
        AddSmallTargetMountScript();
        AddRootDeleteKeepsLooseScript();
        AddLooseCopySingleScript();
        AddNodeNeighbour921();
        AddNodePlate921();
        AddMirrorPlateNodes1001();
        Do(Finish);
    }

    /// <summary>Item 4b: a fuselage surface-mounted on a fuselage sits outside it, its node on the hull.</summary>
    private void AddFuselageOnFuselage()
    {
        ResetHangar("Mark1Cockpit");
        Place("fuselage1", "Mk1FuselageStructural",
            () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "Mk1FuselageStructural", "node_stack_top"), () => Front);
        Place("fuselage-on-fuselage", "Mk1FuselageStructural", () => Centre(BoundsOf(1)), () => SideOf(1, 1),
            text => Check(text.Contains("surface"), "the fuselage must mount on the fuselage hull: " + text),
            shot: () => Shot("editor-fixes-fuselage-ghost.png"));
        Do(() =>
        {
            var host = BoundsOf(1);
            var held = BoundsOf(Editor.Draft.Entries.Count - 1);
            var tube = Entry(1).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
            var offset = Centre(held) - Centre(host);
            var radial = offset - tube * Vec3.Dot(offset, tube);
            const double hostRadius = 0.625;
            _fixes["fuselageOnFuselage"] = new { radialDistance = radial.Magnitude, hostRadius, hostCentre = V(Centre(host)), heldCentre = V(Centre(held)) };
            Check(radial.Magnitude > hostRadius + 0.3, $"a fuselage on a fuselage must sit outside it: its centre is {radial.Magnitude:F2} m from the axis, the hull is {hostRadius} m");
            Shot("editor-fixes-fuselage-placed.png");
        });
    }

    /// <summary>Items 3 and 4: parts aimed at a wing's flat face mount at the cursor, an elevon on the trailing edge lies flush with the wing and outside it.</summary>
    private void AddWingFaceAndElevon()
    {
        ResetHangar("Mark1Cockpit");
        Place("fuselage", "Mk1FuselageStructural",
            () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "Mk1FuselageStructural", "node_stack_top"), () => Front);
        Place("wing", "structuralWing", () => Centre(BoundsOf(1)), () => SideOf(1, 1));
        Do(() =>
        {
            var wing = BoundsOf(2);
            _fixes["wingBounds"] = new { min = V(wing.Min), max = V(wing.Max), part = Entry(2).PartName, colliders = new[] { Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ }.Select(a => ColliderRange(2, a) is { } r ? new[] { r.Min, r.Max } : null).ToArray(), colliderCount = Editor.Scene.HolderAt(2) is { } wh2 ? EditorPartModels.Colliders(wh2).Count : -1 };
            PickFromCatalogue("sensorThermometer");
        });
        // A grid of cursor points over the wing's flat face: the mount's point must be the drawn face under the cursor and its normal the face's.
        var hits = 0;
        var worstPoint = 0.0;
        var worstNormal = 1.0;
        var wrongParent = 0;
        const int grid = 5;
        for (var gu = 0; gu < grid; gu++)
        {
            for (var gv = 0; gv < grid; gv++)
            {
                var u = (gu + 0.5) / grid;
                var v = (gv + 0.5) / grid;
                Do(() =>
                {
                    var wing = BoundsOf(2);
                    var e = Extent(wing);
                    var thin = Thinnest(e);
                    var other = new[] { 0, 1, 2 }.Where(a => a != thin).ToArray();
                    var target = Centre(wing);
                    target = SetComp(target, other[0], Comp(wing.Min, other[0]) + e[other[0]] * u);
                    target = SetComp(target, other[1], Comp(wing.Min, other[1]) + e[other[1]] * v);
                    Aim(target, Axis(thin));
                });
                Add(() =>
                {
                    var wing = BoundsOf(2);
                    var thin = Thinnest(Extent(wing));
                    if (TruthHit(2) is not { } truth || Math.Abs(Comp(truth.Normal, thin)) < 0.98)
                        return true; // the cursor is off the wing's flat face: the triangle's empty corner, or the drawn rounded rim (plan 804: at the rim the drawn normal is tilted 30 degrees while the collider's side face is the mount's, a 9 mm miss of the face)
                    hits++;
                    var c = Editor.Placement.Candidate;
                    if (c is not { Surface: true } || c.ParentEntryId != Entry(2).EntryId)
                    {
                        wrongParent++;
                        return true;
                    }
                    var hit = Editor.Placement.SurfaceHit;
                    worstPoint = Math.Max(worstPoint, (hit.Point - truth.Point).Magnitude);
                    worstNormal = Math.Min(worstNormal, Vec3.Dot(hit.Normal, truth.Normal));
                    return true;
                });
            }
        }
        Do(() =>
        {
            _fixes["wingFaceSweep"] = new { cursorsOnFace = hits, wrongParent, worstPointErrorMetres = worstPoint, worstNormalDot = worstNormal };
            Check(hits >= 8, $"the sweep needs cursor points on the wing's face, it had {hits}");
            Check(wrongParent == 0, $"{wrongParent} cursor points on the wing's face did not mount on the wing");
            Check(worstPoint < 0.1, $"the mount point must be the face point under the cursor, the worst is {worstPoint:F2} m away");
            Check(worstNormal > 0.98, $"the mount normal must be the face's, the worst dot is {worstNormal:F3}");
            Editor.Placement.Cancel();
        });

        // The elevon on the trailing edge: aimed from behind at the wing's aft edge.
        Do(() => PickFromCatalogue("elevon2"));
        Do(() =>
        {
            var wing = BoundsOf(2);
            var aft = (Centre(BoundsOf(1)) - Centre(BoundsOf(0))).Normalized;
            var e = Extent(wing);
            var thin = Thinnest(e);
            var aftAxis = Math.Abs(aft.X) > 0.7 ? 0 : Math.Abs(aft.Y) > 0.7 ? 1 : 2;
            var sign = Comp(aft, aftAxis) >= 0 ? 1.0 : -1.0;
            _fixes["elevonAxes"] = new { thin, aftAxis, sign };
            var target = SetComp(Centre(wing), aftAxis, sign > 0 ? Comp(wing.Max, aftAxis) - 0.02 : Comp(wing.Min, aftAxis) + 0.02);
            Aim(target, Axis(aftAxis) * sign);
            _fixes["elevonAim"] = V(target);
        });
        Add(() =>
        {
            _fixes["elevonHover"] = Describe(Editor.Draft, Editor.Placement);
            var held = Editor.Scene.InHandHolder is { } h ? EditorPartModels.MeshBoundsLocal(h) : null;
            var wingBox = Editor.Scene.HolderAt(2) is { } wh ? EditorPartModels.MeshBoundsLocal(wh) : null;
            _fixes["elevonHoverDetail"] = new { hitNormal = V(Editor.Placement.SurfaceHit.Normal), hitPoint = V(Editor.Placement.SurfaceHit.Point), heldSize = held is { } hb ? V(hb.Size) : null, heldCentre = held is { } hc ? V(hc.Centre) : null, wingSize = wingBox is { } wb ? V(wb.Size) : null, ghostRot = new[] { Editor.Placement.GhostPose.Rotation.X, Editor.Placement.GhostPose.Rotation.Y, Editor.Placement.GhostPose.Rotation.Z, Editor.Placement.GhostPose.Rotation.W }, wingRot = new[] { Entry(2).AssemblyPose.Rotation.X, Entry(2).AssemblyPose.Rotation.Y, Entry(2).AssemblyPose.Rotation.Z, Entry(2).AssemblyPose.Rotation.W } };
            Shot("editor-fixes-elevon-ghost.png");
            return true;
        });
        Do(() => ClickAim());
        Do(() =>
        {
            var count = Editor.Draft.Entries.Count;
            if (count < 4)
            {
                Check(false, "the elevon was not placed: " + _fixes.GetValueOrDefault("elevonHover"));
                return;
            }
            var wing = BoundsOf(2);
            var elevon = BoundsOf(count - 1);
            var wingThin = Thinnest(Extent(wing));
            var elevonThin = Thinnest(Extent(elevon));
            var aft = (Centre(BoundsOf(1)) - Centre(BoundsOf(0))).Normalized;
            var outside = Vec3.Dot(Centre(elevon) - Centre(wing), aft);
            _fixes["elevonResult"] = new { wingThin, elevonThin, centreAftOfWingCentre = outside, elevonMin = V(elevon.Min), elevonMax = V(elevon.Max) };
            Check(wingThin == elevonThin, $"the elevon must lie flush with the wing: its thin axis is {elevonThin}, the wing's is {wingThin}");
            var aftAxis = Math.Abs(aft.X) > 0.7 ? 0 : Math.Abs(aft.Y) > 0.7 ? 1 : 2;
            var sign = Comp(aft, aftAxis) >= 0 ? 1.0 : -1.0;
            var chord = Extent(elevon)[aftAxis];
            var beyond = (sign > 0 ? Comp(elevon.Max, aftAxis) - Comp(wing.Max, aftAxis) : Comp(wing.Min, aftAxis) - Comp(elevon.Min, aftAxis));
            _fixes["elevonOutsideFraction"] = beyond / chord;
            Check(beyond / chord > 0.8, $"the elevon must lie behind the trailing edge, {beyond / chord:P0} of its chord is outside the wing");
            Check(outside > 0.3, $"the elevon must sit behind the wing's trailing edge, its centre is {outside:F2} m aft of the wing's centre");
            Shot("editor-fixes-elevon-placed.png");
        });
    }

    /// <summary>Item 9: a Juno engine on the bottom node of a side tank, off the craft's centre line, with symmetry (one on each of the two tanks) and without.</summary>
    private void AddSideTankStack()
    {
        foreach (var symmetric in new[] { true, false })
        {
            var sym = symmetric;
            var label = sym ? "withSymmetry" : "withoutSymmetry";
            ResetHangar("Mark1Cockpit");
            Place("fuselage-" + label, "Mk1FuselageStructural",
                () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "Mk1FuselageStructural", "node_stack_top"), () => Front);
            // Two side tanks: the twin (the hangar's default method) with x2.
            Do(() => PressSegment(Editor.Symmetry.CountRow, 1));
            Place("tanks-" + label, "fuelTankSmall", () => Centre(BoundsOf(1)), () => SideOf(1, 1));
            Do(() =>
            {
                Check(Editor.Draft.Entries.Count == 4, $"{label}: the draft must hold the cockpit, the fuselage and two side tanks, it holds {Editor.Draft.Entries.Count}");
                if (!sym)
                    PressSegment(Editor.Symmetry.CountRow, 0);
                Editor.Scene.Camera.ClearFreeView();
            });
            // Which tank the camera sees: the one on the side the camera looks from; the other tank is aimed from the opposite side.
            var side = sym ? 1.0 : -1.0;
            Place("juno-" + label, "miniJetEngine",
                () => NodeWorld(TankOnSide(side), "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "miniJetEngine", "node_stack_top"), () => SideOf(1, side),
                text =>
                {
                    var tank = Entry(TankOnSide(side)).EntryId;
                    var chosen = Editor.Placement.Candidate;
                    _fixes["juno-" + label + "-hover"] = text;
                    Check(chosen is { Surface: false } && chosen.ParentEntryId == tank && chosen.ParentNode.Key == "node_stack_bottom", $"{label}: the Juno must snap to the bottom node of the tank it is over: {text}");
                    Check(!sym || Editor.Placement.Copies.Count == 1, $"{label}: with symmetry the Juno must have one copy, on the other tank: {text}");
                },
                shot: () => Shot($"editor-fixes-juno-{label}-ghost.png"));
            Do(() =>
            {
                var junos = Editor.Draft.Entries.Where(e => e.PartName == "miniJetEngine").ToList();
                var parents = junos.Select(j => j.ParentEntryId ?? "").ToList();
                _fixes["juno-" + label] = new { junos = junos.Count, parents };
                Check(junos.Count == (sym ? 2 : 1), $"{label}: the draft must hold {(sym ? 2 : 1)} Juno engines, it holds {junos.Count}");
                Check(parents.Distinct().Count() == junos.Count && parents.All(p => p == Entry(2).EntryId || p == Entry(3).EntryId), $"{label}: each Juno must hang on a side tank: {string.Join(",", parents)}");
                Shot($"editor-fixes-juno-{label}-placed.png");
            });
        }
    }

    /// <summary>Item 5: a part left free (not connected to the root, drawn see-through) is picked off by a click and dragged to another place, with either tool, and is still no snap target.</summary>
    private void AddParkedPick()
    {
        var before = 0;
        var parkedAt = Vec3.Zero;
        ResetHangar("Mark1Cockpit");
        Place("fuselage-parked", "Mk1FuselageStructural",
            () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "Mk1FuselageStructural", "node_stack_top"), () => Front);
        Place("parked tank", "fuelTank", () => Entry(0).AssemblyPose.Position + ScreenRightAssembly() * 3.2, () => Front,
            text => Check(text.StartsWith("candidate=none"), "a tank far from the craft must be placed free: " + text));
        Do(() =>
        {
            var parked = Editor.Draft.Entries[^1];
            Check(!Editor.Draft.IsConnectedToRoot(parked.EntryId), "the free tank must not be connected to the root");
            before = Editor.Draft.Entries.Count;
            parkedAt = parked.AssemblyPose.Position;
            Aim(Centre(BoundsOf(before - 1)), Front);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var held = Editor.Placement.Placing && Editor.Placement.Hand?.Name == "fuelTank";
            _fixes["parkedPick"] = new { picked = held, entriesBefore = before, entriesAfter = Editor.Draft.Entries.Count };
            Check(held, "a click on a parked part must pick it into the hand");
            Check(Editor.Draft.Entries.Count == before - 1, $"the picked parked part must leave the draft, {before} entries became {Editor.Draft.Entries.Count}");
            Aim(Entry(0).AssemblyPose.Position + Editor.Scene.Frames.Up * 3.2 + ScreenRightAssembly() * 3.2, Front);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var tankIndex = IndexOf("fuelTank");
            var moved = tankIndex >= 0 ? Entry(tankIndex).AssemblyPose.Position : parkedAt;
            var distance = (moved - parkedAt).Magnitude;
            _fixes["parkedDrag"] = new { distance, entries = Editor.Draft.Entries.Count, tankIndex, connected = tankIndex >= 0 && Editor.Draft.IsConnectedToRoot(Entry(tankIndex).EntryId), parent = tankIndex >= 0 ? Entry(tankIndex).ParentEntryId : null, parts = Editor.Draft.Entries.Select(e => e.PartName).ToArray() };
            Check(Editor.Draft.Entries.Count == before && distance > 2.5, $"a dragged parked part must land where it was dropped: {distance:F1} m from where it was");
            Check(tankIndex >= 0 && !Editor.Draft.IsConnectedToRoot(Entry(tankIndex).EntryId), "a dragged free part must stay free (no snap)");
            // With the Move tool too: a parked part is not selected for the gizmo, it is picked off.
            Editor.Draft.HangarTool = EditorHangarTool.Move;
            Aim(Centre(BoundsOf(IndexOf("fuelTank"))), Front);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(Editor.Placement.Placing && Editor.Placement.Hand?.Name == "fuelTank", "with the Move tool a click on a parked part must pick it into the hand too");
            Editor.Placement.Cancel();
            Editor.Draft.HangarTool = EditorHangarTool.Place;
            Check(Editor.Draft.Entries.Count == before, "a cancelled pick must put the parked part back");
        });
    }

    /// <summary>
    /// Item 6: what the two symmetry methods do in the spaceplane hangar, on a fuselage lying along the build axis. Mirror (the bar's second button) reflects across the craft's
    /// centre plane: the copy sits at the same height and along the tube, on the other side, and every axis of the part that points along the tube still does. Radial 2x (plan 633b) gives
    /// the same placement: both are the reflection across the vertical plane through the tube.
    /// </summary>
    private void AddSymmetryModes()
    {
        // (part, aimed from below the tube: gear and legs go under it, whether forward must be kept: not for a wheel on the side, which is turned about the vertical to stay upright)
        var parts = new (string Part, bool Below, bool Forward)[]
        {
            ("basicFin", false, true), ("structuralWing", false, true), ("radialDecoupler", false, true),
            ("roverWheel1", false, false), ("GearSmall", true, true), ("landingLeg1", true, true),
        };
        foreach (var (part, below, forward) in parts)
        {
            foreach (var mirror in new[] { true, false })
            {
                var p = part;
                var isMirror = mirror;
                var fromBelow = below;
                var keepForward = forward;
                var key = p + (isMirror ? "-Mirror" : "-Radial");
                ResetHangar("Mark1Cockpit");
                Place("tube-" + key, "Mk1FuselageStructural",
                    () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "Mk1FuselageStructural", "node_stack_top"), () => Front);
                Do(() =>
                {
                    PressSegment(Editor.Symmetry.MethodRow, isMirror ? 1 : 0);
                    PressSegment(Editor.Symmetry.CountRow, 1);
                    Check(Editor.Draft.ToolMethod == (isMirror ? EditorSymmetryMethod.Mirror : EditorSymmetryMethod.Radial), $"{key}: the bar's {(isMirror ? "Mirror" : "Radial")} button must set the {(isMirror ? "twin" : "ring")} method");
                });
                // Aimed a little above the tube's axis so the part sits off the plane the centre line lies in.
                Place("place-" + key, p, () => Centre(BoundsOf(1)) + (fromBelow ? BelowSide() * 0.25 - Editor.Scene.Frames.Up * 0.55 : Editor.Scene.Frames.Up * 0.3),
                    () => fromBelow ? BelowSide() * 0.15 - Editor.Scene.Frames.Up : SideOf(1, 1));
                Do(() => MeasureSymmetry(p, key, isMirror, keepForward));
            }
        }
    }

    /// <summary>The direction across the fuselage (to the camera's side).</summary>
    private Vec3 BelowSide()
    {
        var tube = Entry(1).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
        return Vec3.Cross(tube, Editor.Scene.Frames.Up).Normalized;
    }

    private void MeasureSymmetry(string part, string key, bool mirror, bool keepForward)
    {
        var entries = Editor.Draft.Entries.Where(e => e.PartName == part).ToList();
        if (entries.Count != 2)
        {
            Check(false, $"{key}: x2 symmetry must leave 2 parts, the draft holds {entries.Count}");
            return;
        }
        var frames = Editor.Scene.Frames;
        var tube = Entry(1).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
        var up = frames.Up;
        var across = Vec3.Cross(tube, up).Normalized;
        var centre = Entry(1).AssemblyPose.Position;
        var a = entries[0].AssemblyPose;
        var b = entries[1].AssemblyPose;
        (double Along, double Across, double Vertical) Coord(Vec3 v) => (Vec3.Dot(v, tube), Vec3.Dot(v, across), Vec3.Dot(v, up));
        var pa = Coord(a.Position - centre);
        var pb = Coord(b.Position - centre);
        var forwardKept = true;
        var uprightKept = true;
        var axes = new List<object>();
        for (var i = 0; i < 3; i++)
        {
            var ia = Coord(a.Rotation.Rotate(Axis(i)));
            var ib = Coord(b.Rotation.Rotate(Axis(i)));
            axes.Add(new { axis = i, primary = new[] { ia.Along, ia.Across, ia.Vertical }, copy = new[] { ib.Along, ib.Across, ib.Vertical } });
            if (Math.Abs(ia.Along) > 0.7 && ia.Along * ib.Along < 0)
                forwardKept = false;
            if (Math.Abs(ia.Vertical) > 0.7 && ia.Vertical * ib.Vertical < 0)
                uprightKept = false;
        }
        _fixes["sym-" + key] = new { primary = new[] { pa.Along, pa.Across, pa.Vertical }, copy = new[] { pb.Along, pb.Across, pb.Vertical }, forwardKept, uprightKept, axes };
        Check(Math.Abs(pa.Along - pb.Along) < 0.02, $"{key}: the copy must sit at the same place along the tube ({pa.Along:F2} against {pb.Along:F2})");
        Check(pa.Across * pb.Across < 0 && Math.Abs(pa.Across + pb.Across) < 0.02, $"{key}: the copy must sit on the other side of the tube ({pa.Across:F2} against {pb.Across:F2})");
        // Plan 633b: Mirror 2x in the hangar and Radial 2x are both the reflection across the vertical plane through the tube: the height is kept.
        Check(Math.Abs(pa.Vertical - pb.Vertical) < 0.02,
            $"{key}: {(mirror ? "Mirror" : "Radial 2x")} reflects across the vertical plane, so the height is kept ({pa.Vertical:F2} against {pb.Vertical:F2})");
        if (keepForward)
            Check(forwardKept, $"{key}: an axis of the part that points along the tube must still point the same way on the copy");
        // The vertical-axis sign is not checked: a plate or an axle flips its own up/down (or axle sign) when its twin is a reflection, which shows on nothing. A part that stands (a booster, a tank) keeping its vertical is
        // held numerically by BoosterOnRadialDecoupler595Tests.
    }

    /// <summary>Item 7: the part the Move tool selects, and its symmetry copies, carry the accent outline; nothing else does; the Place tool clears it.</summary>
    private void AddSelectionOutline()
    {
        ResetHangar("Mark1Cockpit");
        Place("fuselage-outline", "Mk1FuselageStructural",
            () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "Mk1FuselageStructural", "node_stack_top"), () => Front);
        Do(() => PressSegment(Editor.Symmetry.CountRow, 1));
        Place("wings-outline", "structuralWing", () => Centre(BoundsOf(1)), () => SideOf(1, 1));
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 4, $"outline: two wings must stand on the fuselage, the draft holds {Editor.Draft.Entries.Count} parts");
            Check(Editor.Scene.Selected.Count == 0, "outline: nothing is selected with the Place tool");
            Editor.Draft.HangarTool = EditorHangarTool.Move;
            Aim(Centre(BoundsOf(TankOnSide(1.0))), SideOf(1, 1) + Editor.Scene.Frames.Up * 0.5);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var selected = Editor.Scene.Selected.OrderBy(i => i).ToArray();
            _fixes["outline"] = new { selected, gizmo = Editor.Gizmo.Selected, outlinedMeshes = OutlineCount(2) + OutlineCount(3) };
            Check(selected.SequenceEqual(new[] { 2, 3 }), $"outline: the selected wing and its symmetry copy must be outlined, the scene outlines [{string.Join(",", selected)}]");
            Check(OutlineCount(2) > 0 && OutlineCount(3) > 0, "outline: each outlined part must carry outline meshes");
            Check(OutlineCount(0) == 0 && OutlineCount(1) == 0, "outline: the cockpit and the fuselage must not be outlined");
            // The outline is no part of the part: rays and bounds ignore it.
            Check(Editor.Scene.MeshesOf(2).All(m => m.Name != EditorScene.OutlineName), "outline: the part's own meshes must not include the outline copies");
            var colour = Editor.Scene.MeshesOf(2).Select(m => m.GetChildren().OfType<MeshInstance3D>().FirstOrDefault(c => c.Name == EditorScene.OutlineName)).FirstOrDefault(c => c is not null);
            if (colour?.MaterialOverride is ShaderMaterial material)
            {
                var c = (Color)material.GetShaderParameter("outline_colour");
                _fixes["outlineColour"] = new[] { c.R, c.G, c.B };
                Check(Math.Abs(c.R - UiTheme.Accent.R) < 0.01 && Math.Abs(c.G - UiTheme.Accent.G) < 0.01 && Math.Abs(c.B - UiTheme.Accent.B) < 0.01, "outline: the colour must be the UiTheme accent");
            }
            Editor.Scene.Camera.CentreOn(Editor.Scene.Frames.ToGodot(Centre(BoundsOf(1))));
            Shot("editor-fixes-outline.png");
            Editor.Draft.HangarTool = EditorHangarTool.Place;
            Editor.Gizmo.ClearSelection();
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => Check(Editor.Scene.Selected.Count == 0 && OutlineCount(2) == 0, "outline: choosing the Place tool must clear the outline"));
    }

    private int OutlineCount(int index) => Editor.Scene.HolderAt(index) is { } holder ? CountOutlines(holder) : 0;

    private static int CountOutlines(Node node)
    {
        var n = 0;
        foreach (var child in node.GetChildren())
            n += (child is MeshInstance3D m && m.Name == EditorScene.OutlineName ? 1 : 0) + CountOutlines(child);
        return n;
    }

    /// <summary>Item 8: the CoL button shows a blue marker where the wings lift; none for a craft with no wing; it follows the wings.</summary>
    private void AddCentreOfLift()
    {
        ResetHangar("Mark1Cockpit");
        Place("fuselage-lift", "Mk1FuselageStructural",
            () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "Mk1FuselageStructural", "node_stack_top"), () => Front);
        Do(() =>
        {
            Check(Editor.ToolStrip.LiftButton is not null, "lift: the tool strip must have a CoL button");
            Check(!Editor.CentreOfLiftShown && !Editor.Scene.CentreOfLiftMarker.Visible, "lift: the marker must start hidden");
            Editor.ToolStrip.LiftButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            Check(Editor.CentreOfLiftShown, "lift: the CoL button must show the marker");
            Check(Editor.CentreOfLift is null && !Editor.Scene.CentreOfLiftMarker.Visible, "lift: a craft with no wing has no centre of lift");
            PressSegment(Editor.Symmetry.CountRow, 1);
        });
        Place("wings-lift", "structuralWing", () => Centre(BoundsOf(1)), () => SideOf(1, 1));
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            var wings = Editor.Draft.Entries.Where(e => e.PartName == "structuralWing").ToList();
            Check(wings.Count == 2, $"lift: two wings must stand on the fuselage, there are {wings.Count}");
            var lift = Editor.CentreOfLift;
            Check(lift is not null && Editor.Scene.CentreOfLiftMarker.Visible, "lift: wings must give a centre of lift and show the marker");
            if (lift is not { } l)
                return;
            // Independent of the rule: a symmetric pair lifts at its own middle: on the centre line (assembly X = 0), between the wing roots' and tips' reach along the fuselage.
            var yMin = wings.Min(w => BoundsOf(Editor.Draft.Entries.ToList().IndexOf(w)).Min.Y);
            var yMax = wings.Max(w => BoundsOf(Editor.Draft.Entries.ToList().IndexOf(w)).Max.Y);
            var com = Editor.Centres!.Value.CentreOfMass;
            _fixes["centreOfLift"] = new { lift = V(l), centreOfMass = V(com), wingsYMin = yMin, wingsYMax = yMax };
            Check(Math.Abs(l.X) < 0.05, $"lift: a symmetric wing pair lifts on the centre line, X = {l.X:F3}");
            Check(l.Y > yMin - 0.01 && l.Y < yMax + 0.01, $"lift: the centre of lift must lie within the wings' reach along the craft ({l.Y:F2} not in {yMin:F2}..{yMax:F2})");
            var expected = Editor.Scene.Frames.ToGodot(l);
            Check((Editor.Scene.CentreOfLiftMarker.Position - expected).Length() < 1e-3, "lift: the marker must sit at the centre of lift");
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
            Editor.ShowCentres(true);
            Shot("editor-fixes-centre-of-lift.png");
        });
        Do(() =>
        {
            Editor.ToolStrip.LiftButton!.EmitSignal(BaseButton.SignalName.Pressed);
            Editor.ShowCentres(false);
        });
        Add(() => _stepSeconds > 0.2);
        Do(() => Check(!Editor.CentreOfLiftShown && !Editor.Scene.CentreOfLiftMarker.Visible, "lift: the CoL button must hide the marker again"));
    }

    /// <summary>Item 6, children: a part placed on the top face of one wing of a mirror pair lands on the top face of the other wing too, not under it.</summary>
    private void AddWingChildren()
    {
        ResetHangar("Mark1Cockpit");
        Place("fuselage-children", "Mk1FuselageStructural",
            () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "Mk1FuselageStructural", "node_stack_top"), () => Front);
        Do(() => PressSegment(Editor.Symmetry.CountRow, 1));
        Place("wings-children", "structuralWing", () => Centre(BoundsOf(1)), () => SideOf(1, 1));
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 4, $"children: two wings must stand on the fuselage, the draft holds {Editor.Draft.Entries.Count}");
            PickFromCatalogue("sensorThermometer");
            var wing = TankOnSide(1.0);
            var box = BoundsOf(wing);
            var thin = Thinnest(Extent(box));
            // Aimed along the wing's thin axis from the hangar's up side, at the middle of its face.
            var up = Editor.Scene.Frames.Up;
            var from = Axis(thin) * (Vec3.Dot(Axis(thin), up) >= 0 ? 1 : -1);
            Aim(Centre(box), from);
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            var sensors = Editor.Draft.Entries.Select((e, i) => (e, i)).Where(t => t.e.PartName == "sensorThermometer").ToList();
            Check(sensors.Count == 2, $"children: the sensor must have a copy on the twin wing, there are {sensors.Count} sensors");
            if (sensors.Count != 2)
                return;
            var up = Editor.Scene.Frames.Up;
            var height = sensors.Select(t => Vec3.Dot(t.e.AssemblyPose.Position, up)).ToArray();
            var wingHeights = new[] { 2, 3 }.Select(i => Vec3.Dot(Entry(i).AssemblyPose.Position, up)).ToArray();
            _fixes["wingChildren"] = new { sensorHeights = height, wingHeights, sensorUp = sensors.Select(t => V(t.e.AssemblyPose.Rotation.Rotate(Vec3.UnitY))).ToArray() };
            // Both sensors on the same side of their wing: the same height above it (the wings are level: both at the same height).
            // Plan 633b: the twin wing is the vertical-plane reflection (height kept), so the sensor keeps the same offset above its own wing.
            var off0 = height[0] - wingHeights[0];
            var off1 = height[1] - wingHeights[1];
            Check(Math.Abs(off0 - off1) < 0.02, $"children: the twin's sensor must sit as far above its wing as the first, {off0:F2} against {off1:F2}");
            // And the sensors face the same way up (the part's own sense of up points to the sky on both).
            foreach (var t in sensors)
            {
                var node = Editor.Models.Definition(t.e.PartName)!.GetAttachmentNodes().First(n => n.Key == "node_attach");
                var mountWorld = t.e.AssemblyPose.Rotation.Rotate(EditorPlacement.Direction(node)).Normalized;
                _fixes["sensorMount" + t.i] = V(mountWorld);
                Check(Vec3.Dot(mountWorld, up) < -0.5 || Vec3.Dot(mountWorld, up) > 0.5, "children: the sensor's mount axis must stand on the wing's face (vertical)");
            }
            var m0 = sensors[0].e.AssemblyPose.Rotation.Rotate(EditorPlacement.Direction(Editor.Models.Definition("sensorThermometer")!.GetAttachmentNodes().First(n => n.Key == "node_attach")));
            var m1 = sensors[1].e.AssemblyPose.Rotation.Rotate(EditorPlacement.Direction(Editor.Models.Definition("sensorThermometer")!.GetAttachmentNodes().First(n => n.Key == "node_attach")));
            Check(Vec3.Dot(m0, up) * Vec3.Dot(m1, up) > 0, "children: both sensors must stand on the same face of their wing (the twin is a reflection across the vertical plane, so the mounts point the same way up or down)");
            Shot("editor-fixes-wing-children.png");
        });
    }

    /// <summary>Item 1: a part whose MODEL block replaces a texture is drawn with the replacement, not the placeholder beside the model.</summary>
    private void AddPartTextures()
    {
        Do(() =>
        {
            var results = new Dictionary<string, object?>();
            foreach (var part in new[] { "HECS2_ProbeCore", "probeCoreOcto2_v2", "roverBody_v2", "noseconeTiny", "noseconeVS" })
            {
                var widths = new List<int>();
                if (Editor.Models.Definition(part) is null)
                {
                    Check(false, $"textures: {part} must be in the catalogue");
                    continue;
                }
                var holder = Editor.Models.Instance(part, false, true, false);
                foreach (var mesh in EditorPartModels.Meshes(holder))
                {
                    for (var surface = 0; surface < mesh.GetSurfaceOverrideMaterialCount(); surface++)
                    {
                        if ((mesh.GetActiveMaterial(surface) as StandardMaterial3D)?.AlbedoTexture is { } texture)
                            widths.Add(texture.GetWidth());
                    }
                }
                results[part] = widths.ToArray();
                Check(widths.Count > 0 && widths.Max() >= 256, $"textures: {part} must be drawn with its real texture (256 pixels or more), the widest is {(widths.Count > 0 ? widths.Max() : 0)}");
                holder.QueueFree();
            }
            _fixes["partTextureWidths"] = results;
        });
    }

    /// <summary>Item 2: the catalogue picture of a cockpit shows it lying nose forward; a tank stays upright. The pictures are saved for a look.</summary>
    private void AddPreviewOrientation()
    {
        var names = new[] { "Mark1Cockpit", "mk2Cockpit_Standard", "mk3Cockpit_Shuttle", "mk2Cockpit_Inline", "fuelTank", "mk1pod_v2" };
        Do(() =>
        {
            foreach (var name in names)
            {
                var transform = PartPreviewRenderer.HolderTransform(Editor.Models.Definition(name));
                // The nose is the assembly +Y; in the part's own (import) numbers that is the model's up. Where it points on the stage:
                var nose = (transform.Basis * GodotFrames.ModelBasis * new Vector3(0, 1, 0)).Normalized();
                _ = nose;
            }
            Editor.Previews.Request(names);
        });
        Add(() => Editor.Previews.Pending == 0 || _stepSeconds > 60);
        Do(() =>
        {
            var report = new Dictionary<string, object?>();
            foreach (var name in names)
            {
                var texture = Editor.Previews.Get(name);
                Check(texture is not null, $"previews: {name} must be rendered");
                if (texture is null)
                    continue;
                var image = texture.GetImage();
                image.SavePng(Path.Combine(_outDir, $"editor-fixes-preview-{name}.png"));
                // The picture's solid pixels: a part lying along the build axis spans more across the picture than up it, one standing spans more up it than across.
                int minX = image.GetWidth(), maxX = 0, minY = image.GetHeight(), maxY = 0;
                for (var y = 0; y < image.GetHeight(); y++)
                {
                    for (var x = 0; x < image.GetWidth(); x++)
                    {
                        if (image.GetPixel(x, y).A < 0.5f)
                            continue;
                        minX = Math.Min(minX, x);
                        maxX = Math.Max(maxX, x);
                        minY = Math.Min(minY, y);
                        maxY = Math.Max(maxY, y);
                    }
                }
                report[name] = new { width = maxX - minX + 1, height = maxY - minY + 1 };
            }
            _fixes["previewExtents"] = report;
            // The nose axis as drawn: assembly +Y through the holder's transform and the import's own map.
            foreach (var (name, lying) in new[] { ("Mark1Cockpit", true), ("mk3Cockpit_Shuttle", true), ("mk2Cockpit_Standard", true), ("fuelTank", false), ("mk1pod_v2", false) })
            {
                var up = PreviewNoseUp(name);
                _fixes["previewNoseUp-" + name] = up;
                Check(lying ? Math.Abs(up) < 0.2 : up > 0.95, $"previews: {name} must {(lying ? "lie along the floor (nose forward)" : "stand upright")}, its nose is {up:F2} up");
            }
        });
    }

    /// <summary>How far up the stage the part's nose (its stack axis, assembly +Y) points in the catalogue picture's pose: 1 straight up, 0 level.</summary>
    private double PreviewNoseUp(string name)
    {
        var holder = Editor.Models.Instance(name, false);
        holder.Transform = PartPreviewRenderer.HolderTransform(Editor.Models.Definition(name));
        // The assembly +Y is the model's own +Y; the import frame carries it to the holder's local direction GodotFrames.ModelTranslationDelta(model +Y).
        var local = GodotFrames.ModelTranslationDelta(new Vector3(0, 1, 0));
        var world = (holder.Transform.Basis * local).Normalized();
        holder.QueueFree();
        return world.Y;
    }

    /// <summary>The index of the side tank on the camera's side (+1: the one at the positive side of the fuselage across its tube and the hangar's up).</summary>
    private int TankOnSide(double side)
    {
        var frames = Editor.Scene.Frames;
        var tube = Entry(1).AssemblyPose.Rotation.Rotate(Vec3.UnitY).Normalized;
        var across = Vec3.Cross(tube, frames.Up).Normalized * side;
        var a = Vec3.Dot(Centre(BoundsOf(2)) - Centre(BoundsOf(1)), across);
        var b = Vec3.Dot(Centre(BoundsOf(3)) - Centre(BoundsOf(1)), across);
        return a >= b ? 2 : 3;
    }
}
