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
/// Plan 665 (<c>-harness editor-fixes -elevon665 &lt;wingPart&gt;</c>): an elevon surface-attached to the trailing edge of a wing on a lying fuselage must lie flush with the wing
/// (its thin axis along the wing's) and behind the edge, whichever stock wing it is. Reports the hit normal and the placed pose, and takes a top-view picture.
/// </summary>
public sealed partial class EditorCheck
{
    private string? _elevon665;

    private void AddElevon665()
    {
        var wingPart = _elevon665 ?? "structuralWing";
        OpenAndWait(CraftFacility.Sph);
        ResetHangar("Mark1Cockpit");
        Place("fuselage", "Mk1FuselageStructural",
            () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "Mk1FuselageStructural", "node_stack_top"), () => Front);
        Place("wing", wingPart, () => Centre(BoundsOf(1)), () => SideOf(1, 1));
        Do(() => PickFromCatalogue("elevon2"));
        Do(() =>
        {
            var wing = BoundsOf(2);
            var aft = (Centre(BoundsOf(1)) - Centre(BoundsOf(0))).Normalized;
            var frames = Editor.Scene.Frames;
            var centre = Centre(wing);
            // The trailing edge at the wing's middle station: a ray from far behind, forward along the wing's plane.
            var origin = centre + aft * 12.0;
            var ok = _truthRays.TryCast(Editor.Scene.MeshesOf(2), frames.ToGodot(origin), frames.DirectionToGodot(-aft), out var hit, out _, out var normal);
            var edge = ok ? frames.ToAssembly(hit) : centre;
            // Face normals: rays straight down onto the wing's face over a grid, the dot of each hit normal with the thin axis (a face is 1, a bevel less).
            var thinAxisIndex = Thinnest(Extent(wing));
            var faceDots = new List<string>();
            for (var gu = 0; gu < 9; gu++)
            for (var gv = 0; gv < 9; gv++)
            {
                var p = centre;
                var other = new[] { 0, 1, 2 }.Where(a => a != thinAxisIndex).ToArray();
                p = SetComp(p, other[0], Comp(wing.Min, other[0]) + (Comp(wing.Max, other[0]) - Comp(wing.Min, other[0])) * (gu + 0.5) / 9.0);
                p = SetComp(p, other[1], Comp(wing.Min, other[1]) + (Comp(wing.Max, other[1]) - Comp(wing.Min, other[1])) * (gv + 0.5) / 9.0);
                var from = p + Axis(thinAxisIndex) * 3.0;
                if (_truthRays.TryCast(Editor.Scene.MeshesOf(2), frames.ToGodot(from), frames.DirectionToGodot(-Axis(thinAxisIndex)), out var fh, out _, out var fn))
                {
                    var n = frames.DirectionToAssembly(fn).Normalized;
                    faceDots.Add($"({gu},{gv}) dot {Math.Abs(Comp(n, thinAxisIndex)):F3} depth {Comp(frames.ToAssembly(fh), thinAxisIndex) - Comp(centre, thinAxisIndex):F3}");
                }
            }
            _fixes["elevon665-faceDots"] = faceDots;
            _fixes["elevon665-wing"] = new { part = Entry(2).PartName, min = V(wing.Min), max = V(wing.Max), edgeFound = ok, edge = V(edge), edgeNormal = V(frames.DirectionToAssembly(normal).Normalized), aft = V(aft) };
            Aim(edge, aft);
        });
        Add(() =>
        {
            var hit = Editor.Placement.SurfaceHit;
            var wingHolder = Editor.Scene.HolderAt(2)!;
            var wingBox = EditorPartModels.MeshBoundsLocal(wingHolder);
            var thinLocal = wingBox is { } b ? EditorSurfaceAttach.FlatAxisOf(b.Size) : -1;
            var thinWorld = thinLocal >= 0 ? Entry(2).AssemblyPose.Rotation.Rotate(Axis(thinLocal)) : Vec3.UnitY;
            _fixes["elevon665-hover"] = new
            {
                text = Describe(Editor.Draft, Editor.Placement),
                hitPoint = V(hit.Point),
                hitNormal = V(hit.Normal),
                hitNormalDotWingThin = Vec3.Dot(hit.Normal, thinWorld),
                wingThinLocal = thinLocal,
                wingLocalSize = wingBox is { } wb ? V(wb.Size) : null,
                wingLocalCentre = wingBox is { } wc ? V(wc.Centre) : null,
                wingRot = new[] { Entry(2).AssemblyPose.Rotation.X, Entry(2).AssemblyPose.Rotation.Y, Entry(2).AssemblyPose.Rotation.Z, Entry(2).AssemblyPose.Rotation.W },
            };
            return true;
        });
        Do(() => ClickAim());
        Do(() =>
        {
            var count = Editor.Draft.Entries.Count;
            if (count < 4)
            {
                Check(false, "the elevon was not placed: " + _fixes.GetValueOrDefault("elevon665-hover"));
                return;
            }
            var wingEntry = Entry(2);
            var elevonEntry = Entry(count - 1);
            var wingHolder = Editor.Scene.HolderAt(2)!;
            var elevonHolder = Editor.Scene.HolderAt(count - 1)!;
            var wingThinLocal = EditorPartModels.MeshBoundsLocal(wingHolder) is { } wbox ? EditorSurfaceAttach.FlatAxisOf(wbox.Size) : -1;
            var elevonThinLocal = EditorPartModels.MeshBoundsLocal(elevonHolder) is { } ebox ? EditorSurfaceAttach.FlatAxisOf(ebox.Size) : -1;
            var wingThin = wingEntry.AssemblyPose.Rotation.Rotate(Axis(Math.Max(0, wingThinLocal)));
            var elevonThin = elevonEntry.AssemblyPose.Rotation.Rotate(Axis(Math.Max(0, elevonThinLocal)));
            var wing = BoundsOf(2);
            var elevon = BoundsOf(count - 1);
            var aft = (Centre(BoundsOf(1)) - Centre(BoundsOf(0))).Normalized;
            var flush = Math.Abs(Vec3.Dot(wingThin, elevonThin));
            var lift = Vec3.Dot(Centre(elevon) - Centre(wing), wingThin);
            _fixes["elevon665-result"] = new
            {
                wingThinLocal,
                elevonThinLocal,
                thinAxesDot = flush,
                elevonCentreOffThePlane = lift,
                centreAftOfWingCentre = Vec3.Dot(Centre(elevon) - Centre(wing), aft),
                elevonMin = V(elevon.Min),
                elevonMax = V(elevon.Max),
            };
            Check(wingThinLocal >= 0 && elevonThinLocal >= 0, "both parts must be flat plates");
            Check(flush > 0.98, $"the elevon must lie flat with the wing: thin axes dot {flush:F3}");
            Check(Math.Abs(lift) < 0.1, $"the elevon must sit in the wing's plane, its centre is {lift:F2} m off it");
            Editor.Placement.Cancel();
            Aim(Centre(wing) + aft * 0.8, Editor.Scene.Frames.Up + aft * 0.02);
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot($"editor-665-{wingPart}-top{_shotSuffix}.png"));
    }
}
