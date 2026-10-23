// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-symmetry</c> scenario (plan 327): a radial part placed with symmetry must leave every copy in the craft, whichever side it is placed from. Two hosts: a fuel tank under the
/// pod with a fin, and the Mk1 Cockpit (not a cylinder, its mesh offset from the part's origin) with the RoveMax M1 wheel (the owner's repro: copies vanished from one side only). Both
/// symmetry methods, counts 2, 3 and 4, the camera at four azimuths round the host. For each: the pod/cockpit is rebuilt, the part picked in the catalogue, the ghost aimed at the hull and
/// placed with a real click. Then the copies the hover showed, the entries the draft gained, the parts the scene draws and each draw's visible meshes must equal what the symmetry bar asked
/// for (the Radial method is a twin pair: at most 2). Writes <c>harness-editor-symmetry.json</c>, <c>editor-symmetry-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The symmetry placement scenario (plan 327).</summary>
    public const string SymmetryScenario = "editor-symmetry";

    private bool _symmetryMode;
    private readonly Dictionary<string, object?> _symmetryReport = new();

    private void AddSymmetryScript()
    {
        OpenAndWait(CraftFacility.Vab);
        Do(() => _report["perSetting"] = _symmetryReport);
        // (host label, root part, a part stacked under it or null, the part placed radially, the aim offset from the host's origin)
        SymmetryCases("tank", "mk1pod_v2", "fuelTank", "basicFin", new Vec3(0, -0.6, 0));
        SymmetryCases("cockpit", "Mark1Cockpit", null, "roverWheel1", new Vec3(0, 0, 0));
        AddRotationAndTwinScript();
        Do(Finish);
    }

    /// <summary>
    /// Plan 327, items 8b and 9. (a) A part turned in hand about the stack axis keeps the turn when placed on a stack node. (b) In the spaceplane hangar the default method is the left/right twin
    /// (the player's "Mirror"), and a fin placed on the fuselage's side lands its twin on the other side with the same fore/aft direction (the tube's own axis) and the outward axis flipped.
    /// </summary>
    private void AddRotationAndTwinScript()
    {
        Do(() =>
        {
            Editor.Placement.Cancel();
            Editor.Draft.Clear();
            Editor.Scene.Rebuild(Editor.Draft);
            PickFromCatalogue("mk1pod_v2");
        });
        // The player turns the part in hand (Q/E, about the stack) while it hovers over the stack node, then clicks.
        Place("spun tank", "fuelTank",
            () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), () => Front,
            text =>
            {
                Check(text.StartsWith("candidate=") && !text.Contains("surface"), "the tank must hover on the stack node before it is turned: " + text);
                Editor.Placement.Rotate(EditorRotationStep.YPositive, false);
                var g = Editor.Placement.GhostPose.Rotation.Rotate(Vec3.UnitX);
                _report["spunGhostLocalX"] = new[] { g.X, g.Y, g.Z };
            });
        Do(() =>
        {
            var tank = Entry(1);
            var turned = tank.AssemblyPose.Rotation.Rotate(Vec3.UnitX);
            _report["spunTankLocalX"] = new[] { turned.X, turned.Y, turned.Z };
            // A quarter turn about the stack axis (Y): the part's local +X must lie along assembly Z, not stay on X.
            Check(Math.Abs(turned.X) < 1e-6 && Math.Abs(Math.Abs(turned.Z) - 1.0) < 1e-6, $"a part turned a quarter about the stack in hand must keep the turn when placed, its +X points {turned.X:F3}, {turned.Y:F3}, {turned.Z:F3}");
        });

        Do(() => Flight!.CloseEditor());
        OpenAndWait(CraftFacility.Sph);
        Do(() =>
        {
            Check(Editor.Draft.ToolMethod == EditorSymmetryMethod.Radial, $"the spaceplane hangar must default to Radial, it is {Editor.Draft.ToolMethod}");
            PickFromCatalogue("Mark1Cockpit");
        });
        Do(() =>
        {
            PressSegment(Editor.Symmetry.CountRow, 1);
        });
        foreach (var azimuth in new[] { 0.0, 180.0 })
        {
            var az = azimuth;
            Do(() => PressSegment(Editor.Symmetry.CountRow, 1));
            Place("sph fin " + az, "basicFin", () => Entry(0).AssemblyPose.Position, () => Az(az));
            Do(() =>
            {
                var fins = Editor.Draft.Entries.Where(e => e.PartName == "basicFin").ToList();
                Check(fins.Count == 2, $"the SPH twin must leave 2 fins, there are {fins.Count}");
                if (fins.Count == 2)
                {
                    var host = Entry(0).AssemblyPose;
                    var tube = host.Rotation.Rotate(Vec3.UnitY).Normalized;
                    var a = fins[0].AssemblyPose;
                    var b = fins[1].AssemblyPose;
                    // The part's own fore/aft axis: the local vector that points along the fuselage on the first fin; the twin must point it the same way.
                    var local = a.Rotation.Inverse.Rotate(tube);
                    var onTwin = b.Rotation.Rotate(local);
                    _report["twinForward" + az] = new { dot = Vec3.Dot(onTwin, tube) };
                    Check(Vec3.Dot(onTwin, tube) > 0.99, $"the twin must keep the fore/aft direction, its dot with the fuselage axis is {Vec3.Dot(onTwin, tube):F2}");
                    Check(Math.Abs(a.Position.X + b.Position.X) < 1e-6 && Math.Abs(a.Position.X) > 0.1, "the twin must sit on the other side of the fuselage");
                }
                Editor.Draft.Clear();
                Editor.Scene.Rebuild(Editor.Draft);
                PickFromCatalogue("Mark1Cockpit");
            });
        }
    }

    private void SymmetryCases(string host, string root, string? under, string placed, Vec3 aimOffset)
    {
        foreach (var method in new[] { 0, 1 })
        {
            foreach (var countIndex in new[] { 1, 2, 3 })
            {
                if (method == 0 && countIndex > 1)
                    continue; // Plan 561: Radial is 1x and 2x only (3x and up are greyed out); Mirror keeps the rings.
                foreach (var azimuth in new[] { -45.0, 45.0, 135.0, 225.0 })
                {
                    var methodIndex = method;
                    var count = EditorSymmetry.CopyCounts[countIndex];
                    var key = host + "-" + (methodIndex == 0 ? "Radial" : "Mirror") + "x" + count + "-az" + azimuth.ToString("0", CultureInfo.InvariantCulture);
                    var expected = count;
                    var before = 0;
                    Do(() =>
                    {
                        Editor.Placement.Cancel();
                        Editor.Draft.Clear();
                        Editor.Scene.Rebuild(Editor.Draft);
                        PickFromCatalogue(root);
                    });
                    var hostIndex = 0;
                    if (under is not null)
                    {
                        hostIndex = 1;
                        Place("under-" + key, under,
                            () => NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, under, "node_stack_top"), () => Front);
                    }
                    Do(() =>
                    {
                        PressSegment(Editor.Symmetry.MethodRow, methodIndex);
                        PressSegment(Editor.Symmetry.CountRow, countIndex);
                        before = Editor.Draft.Entries.Count;
                    });
                    Place("place-" + key, placed,
                        () => Entry(hostIndex).AssemblyPose.Position + aimOffset, () => Az(azimuth),
                        text => _symmetryReport[key + "Hover"] = text,
                        shot: () => Shot($"editor-symmetry-{key}-ghost.png"));
                    Add(() => _stepSeconds > 0.3);
                    Do(() =>
                    {
                        var parts = Editor.Draft.Entries.Count(e => e.PartName == placed);
                        var drawn = 0;
                        for (var i = 0; i < Editor.Scene.PlacedCount; i++)
                            if (Editor.Draft.Entries[i].PartName == placed && Editor.Scene.MeshesOf(i).Any(m => m.IsVisibleInTree()))
                                drawn++;
                        _symmetryReport[key] = new Dictionary<string, object?>
                        {
                            ["expected"] = expected, ["entriesBefore"] = before, ["entriesAfter"] = Editor.Draft.Entries.Count, ["placedParts"] = parts, ["drawn"] = drawn,
                            ["scenePlaced"] = Editor.Scene.PlacedCount, ["hover"] = _symmetryReport.GetValueOrDefault(key + "Hover"),
                        };
                        Check(parts == expected, $"{key}: the draft must hold {expected} {placed} after the placement, it holds {parts}");
                        Check(drawn == expected, $"{key}: the scene must draw {expected} {placed}, it draws {drawn}");
                        Check(Editor.Scene.PlacedCount == Editor.Draft.Entries.Count, $"{key}: the scene draws {Editor.Scene.PlacedCount} parts for {Editor.Draft.Entries.Count} entries");
                        Editor.Scene.Camera.ClearFreeView();
                        Editor.FrameDraft();
                        Shot($"editor-symmetry-{key}-placed.png");
                    });
                }
            }
        }
    }
}
