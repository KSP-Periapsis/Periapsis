// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using Periapsis.Data.Craft;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 764 (<c>-harness editor-fixes -p764 1</c>), real clicks: a wing with Radial 2x, an elevon with Radial 2x on it, the inner wing picked up and put down a little off, then a third part
/// with Radial 2x on the outer elevon. Its twin must hang on the OTHER outer elevon (never on a wing), and the elevons stay one symmetry set.
/// </summary>
public sealed partial class EditorCheck
{
    private string? _p764;

    private Vec3 Aft764() => (Centre(BoundsOf(1)) - Centre(BoundsOf(0))).Normalized;

    /// <summary>The point where a ray from far behind, along the wing's plane, meets entry <paramref name="index"/> (as the plan 665 check finds a trailing edge).</summary>
    private Vec3 TrailingEdge764(int index)
    {
        var frames = Editor.Scene.Frames;
        var aft = Aft764();
        var centre = Centre(BoundsOf(index));
        var ok = _truthRays.TryCast(Editor.Scene.MeshesOf(index), frames.ToGodot(centre + aft * 12.0), frames.DirectionToGodot(-aft), out var hit, out _, out _);
        return ok ? frames.ToAssembly(hit) : centre;
    }
    private void AddMove764()
    {
        OpenAndWait(CraftFacility.Sph);
        ResetHangar("Mark1Cockpit");
        Place("fuselage", "Mk1FuselageStructural",
            () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "Mk1FuselageStructural", "node_stack_top"), () => Front);
        Do(() =>
        {
            PressSegment(Editor.Symmetry.MethodRow, 0); // Radial
            PressSegment(Editor.Symmetry.CountRow, 1); // 2x
        });
        Place("wing", "structuralWing", () => Centre(BoundsOf(1)), () => SideOf(1, 1));
        Place("outer", "fuelTank", () => Centre(BoundsOf(2)), () => Editor.Scene.Frames.Up);
        Do(() => Check(Editor.Draft.Entries.Count(e => e.PartName == "fuelTank") == 2, "setup: two outer parts expected"));

        // Pick up the inner wing (with its elevon) and put it down a little off.
        // Aim at the wing away from the part on it (the click on that part would pick the part up, not the wing).
        Do(() =>
        {
            var box = BoundsOf(2);
            var size = box.Max - box.Min;
            var frames = Editor.Scene.Frames;
            var up = frames.Up;
            var tankCentre = Centre(BoundsOf(4));
            var best = Vec3.Zero;
            var bestDistance = -1.0;
            var spreadA = Vec3.Cross(up, Aft764()).Normalized;
            for (var a = -4; a <= 4; a++)
            for (var b = -4; b <= 4; b++)
            {
                var from = Centre(box) + spreadA * (a * size.Magnitude * 0.1) + Aft764() * (b * size.Magnitude * 0.1) + up * 4.0;
                if (_truthRays.TryCast(Editor.Scene.MeshesOf(2), frames.ToGodot(from), frames.DirectionToGodot(-up), out var hit, out _, out _))
                {
                    var p = frames.ToAssembly(hit);
                    var d = (p - tankCentre).Magnitude;
                    if (d > bestDistance)
                    {
                        bestDistance = d;
                        best = p;
                    }
                }
            }
            Check(bestDistance > 0, "no point of the wing's mesh found from above");
            Aim(best, up);
        });
        Wait(0.2);
        Do(() => ClickAim());
        Wait(0.2);
        Do(() =>
        {
            Check(Editor.Placement.Placing, "the click on the wing must pick it up");
            Aim(Centre(BoundsOf(1)) + SideOf(1, 1) * 0.05, SideOf(1, 1));
        });
        Wait(0.2);
        Do(() => ClickAim());
        Wait(0.3);
        Do(() =>
        {
            var wings = Editor.Draft.Entries.Count(e => e.PartName == "structuralWing");
            var elevons = Editor.Draft.Entries.Where(e => e.PartName == "fuelTank").ToList();
            Check(wings == 2 && elevons.Count == 2, $"after the move: {wings} wings, {elevons.Count} elevons");
            Check(elevons.Count == 2 && !string.IsNullOrEmpty(elevons[0].SymmetryGroupId) && elevons[0].SymmetryGroupId == elevons[1].SymmetryGroupId, "the two elevons must be one symmetry set after the move");
        });

        // A part on the outer elevon with symmetry: the twin goes to the other elevon.
        Do(() => PickFromCatalogue("basicFin"));
        Do(() =>
        {
            var elevonIndex = Enumerable.Range(0, Editor.Draft.Entries.Count).First(i => Entry(i).PartName == "fuelTank");
            var box = BoundsOf(elevonIndex);
            var frames = Editor.Scene.Frames;
            var up = frames.Up;
            var centre = Centre(box);
            var found = false;
            // A ray straight down onto the elevon's own mesh, over a few points of its footprint (the box is not the mesh).
            foreach (var f in new[] { 0.0, 0.2, -0.2, 0.35, -0.35 })
            foreach (var g in new[] { 0.0, 0.2, -0.2 })
            {
                var spread = Vec3.Cross(up, Aft764()).Normalized;
                var from = centre + Aft764() * (f * (box.Max - box.Min).Magnitude) + spread * (g * (box.Max - box.Min).Magnitude) + up * 4.0;
                if (!found && _truthRays.TryCast(Editor.Scene.MeshesOf(elevonIndex), frames.ToGodot(from), frames.DirectionToGodot(-up), out var hit, out _, out _))
                {
                    Aim(frames.ToAssembly(hit), up);
                    found = true;
                }
            }
            Check(found, "no point of the elevon's mesh found from above");
        });
        Wait(0.2);
        Do(() => _log.Add("hover fin: " + Describe(Editor.Draft, Editor.Placement)));
        Do(() => ClickAim());
        Wait(0.3);
        Do(() =>
        {
            var fins = Editor.Draft.Entries.Where(e => e.PartName == "basicFin").ToList();
            var parents = fins.Select(f => Editor.Draft.TryGetEntry(f.ParentEntryId ?? "", out var p) ? p.PartName : "?").ToList();
            _fixes["move764"] = new { fins = fins.Count, parents };
            Check(fins.Count == 2, $"the part with symmetry must place twice, got {fins.Count}");
            Check(fins.Count == 2 && fins[0].ParentEntryId != fins[1].ParentEntryId && parents.All(p => p == "fuelTank"), "each copy must hang on its own outer part: " + string.Join(",", parents));
        });
    }
}
