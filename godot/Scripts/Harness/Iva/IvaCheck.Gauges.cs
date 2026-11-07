// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Iva;

/// <summary>
/// The <c>iva-gauges</c> scenario (plan 787). Run with <c>-site pad</c> and a crewed rocket (<c>Ships/VAB/Kerbal X.craft</c>). In the first seat the room's gauges are counted by kind and the pose of every moving node is
/// kept; then the throttle is held at full with the stage pressed and a pitch key held, and after the climb every node must have moved (the lever, the vertical-speed needle, the altimeter hands) and the lamps
/// must have changed. Read: the gauge counts, the nodes that moved by kind, the lamps lit before and after, and the per-frame cost of the view with gauges against a run of the same frames.
/// Pictures: <c>iva-gauges-rest.png</c> and <c>iva-gauges-flight.png</c>, from the seat looking at the panel.
/// </summary>
public sealed partial class IvaCheck
{
    /// <summary>The gauges scenario name.</summary>
    public const string GaugesScenario = "iva-gauges";

    private readonly List<Dictionary<string, object?>> _gaugeRows = new();

    /// <summary>How far the picture's mean green or blue may stand above its mean red (0 to 1) before the cabin counts as tinted cyan.</summary>
    private const double CabinCyanMargin = 0.06;

    /// <summary>For each kind of prop the room placed: its meshes with no albedo texture, as "mesh/material" names (diagnostic: a face that should show an image reads here).</summary>
    private static Dictionary<string, List<string>> PlainFaces(InteriorNodes interior)
    {
        var result = new Dictionary<string, List<string>>();
        foreach (var child in interior.Root.GetChildren())
        {
            if (child is not Node3D holder || !holder.Name.ToString().StartsWith("Prop_", StringComparison.Ordinal))
                continue;
            var key = holder.Name.ToString();
            if (result.ContainsKey(key))
                continue;
            var list = new List<string>();
            foreach (var found in holder.FindChildren("*", "MeshInstance3D", true, false))
            {
                if (found is not MeshInstance3D { Mesh: { } mesh } instance)
                    continue;
                var hidden = false;
                for (Node? n = instance; n is not null && n != holder; n = n.GetParent())
                    hidden |= n is Node3D { Visible: false };
                if (hidden)
                    continue;
                for (var s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    var material = (instance.GetSurfaceOverrideMaterial(s) ?? instance.MaterialOverride ?? mesh.SurfaceGetMaterial(s)) as BaseMaterial3D;
                    if (material is { AlbedoTexture: null })
                        list.Add($"{instance.Name}/{material.ResourceName}/{material.AlbedoColor.ToHtml()}");
                }
            }
            if (list.Count > 0)
                result[key] = list;
        }
        return result;
    }

    private void PlanGauges()
    {
        _planned = true;
        _hud.Visible = false;
        var before = new List<(string Kind, Node3D Node, Basis Basis, Vector3 Position)>();
        var restLit = 0;
        var restRows = new List<(string, string, double)>();
        _queue.Enqueue((45, () => Press()));
        _queue.Enqueue((30, () =>
        {
            if (_view.Interior is not { } interior)
            {
                Problem("no interior built");
                return;
            }
            var gauges = interior.Gauges;
            foreach (var (kind, node) in gauges.MovingNodes)
                before.Add((kind, node, node.Basis, node.Position));
            restLit = gauges.Lamps.Lit;
            restRows = gauges.Rows.ToList();
            _gaugeRows.Add(new Dictionary<string, object?>
            {
                ["step"] = "room", ["space"] = interior.Space.Name, ["props"] = interior.PropsBuilt, ["gauges"] = gauges.Count,
                ["byKind"] = gauges.Rows.GroupBy(r => r.Kind).ToDictionary(g => g.Key, g => g.Count()), ["lamps"] = gauges.Lamps.Total, ["lampsLit"] = restLit, ["missed"] = gauges.Missed,
            });
            _gaugeRows.Add(new Dictionary<string, object?> { ["step"] = "plainFaces", ["props"] = PlainFaces(interior) });
            if (gauges.Count == 0)
                Problem("the room has no gauges bound");
            // Look down at the panel the way a pilot would.
            _view.SetLook(0, -25);
        }));
        _queue.Enqueue((20, () => Shot("iva-gauges-rest")));
        // Plan 1130: the mean colour of the picture (without the version strip) must not lean cyan: green or blue above red by more than a small margin.
        _queue.Enqueue((5, () =>
        {
            var path = System.IO.Path.Combine(_outDir, "iva-gauges-rest.png");
            var image = Image.LoadFromFile(path);
            if (image is null)
            {
                Problem("the rest picture could not be read back");
                return;
            }
            double r = 0, g = 0, b = 0;
            var count = 0;
            for (var y = 0; y < image.GetHeight() - 40; y += 2)
            {
                for (var x = 0; x < image.GetWidth(); x += 2)
                {
                    var c = image.GetPixel(x, y);
                    r += c.R;
                    g += c.G;
                    b += c.B;
                    count++;
                }
            }
            r /= count;
            g /= count;
            b /= count;
            _gaugeRows.Add(new Dictionary<string, object?> { ["step"] = "cabinColour", ["meanR"] = Math.Round(r, 4), ["meanG"] = Math.Round(g, 4), ["meanB"] = Math.Round(b, 4), ["maxMargin"] = CabinCyanMargin });
            if (g > r + CabinCyanMargin || b > r + CabinCyanMargin)
                Problem($"the cabin leans cyan: mean R {r:0.000} G {g:0.000} B {b:0.000}");
        }));
        // Plan 1110: a mouse press on each kind of button the room has, aimed at the button's centre on the screen.
        _queue.Enqueue((2, () =>
        {
            if (_view.Interior is not { } interior)
                return;
            var gauges = interior.Gauges;
            var buttonsBefore = gauges.Buttons.Lit;
            var speedBefore = gauges.SpeedTexts.FirstOrDefault() ?? "";
            var pressed = new Dictionary<string, int>();
            var onScreen = 0;
            foreach (var (kind, centre) in gauges.ClickableCentres.ToList())
            {
                if (_camera.IsPositionBehind(centre))
                    continue;
                var screen = _camera.UnprojectPosition(centre);
                if (screen.X < 0 || screen.Y < 0 || screen.X > _camera.GetViewport().GetVisibleRect().Size.X || screen.Y > _camera.GetViewport().GetVisibleRect().Size.Y)
                    continue;
                onScreen++;
                if (_view.ClickAt(screen) is { } hit)
                    pressed[hit] = pressed.GetValueOrDefault(hit) + 1;
            }
            _gaugeRows.Add(new Dictionary<string, object?>
            {
                ["step"] = "clicks", ["clickables"] = gauges.ClickableCount, ["onScreen"] = onScreen, ["pressedByKind"] = pressed,
                ["buttonsLitBefore"] = buttonsBefore, ["buttonsLitAfter"] = gauges.Buttons.Lit, ["buttons"] = gauges.Buttons.Total,
                ["speedTextBefore"] = speedBefore, ["speedTextNow"] = gauges.SpeedTexts.FirstOrDefault() ?? "",
            });
            if (gauges.ClickableCount > 0 && onScreen > 0 && pressed.Count == 0)
                Problem("a press at a button's centre hit nothing");
            if (gauges.Buttons.Total > 0 && onScreen > 0 && pressed.ContainsKey("InternalButtonLight") && gauges.Buttons.Lit == buttonsBefore && pressed["InternalButtonLight"] % 2 == 1)
                Problem("a button was pressed an odd number of times and its lamp state did not change");
        }));
        _queue.Enqueue((6, () => Shot("iva-gauges-clicked")));
        // Hold full throttle, the stage and pitch for 4 s of frames; the keys are held by pressing them every frame.
        for (var i = 0; i < 150; i++)
        {
            var first = i == 0;
            _queue.Enqueue((1, () => _input.Apply(new FlightKeyState { ThrottleMax = true, Stage = first, PitchNoseDown = true }, Harness.FixedStepSeconds)));
        }
        _queue.Enqueue((30, () => { }));
        _queue.Enqueue((20, () => Shot("iva-gauges-flight")));
        // Plan 1536: the navball at the top of the panel, in the middle of the picture (the climb's markers on the flight ball's face).
        _queue.Enqueue((2, () => _view.SetLook(0, -2)));
        _queue.Enqueue((20, () => Shot("iva-gauges-navball")));
        _queue.Enqueue((2, () =>
        {
            if (_view.Interior is not { } interior)
            {
                Problem("the interior was lost during the run");
                return;
            }
            var gauges = interior.Gauges;
            var moved = new Dictionary<string, int>();
            var total = new Dictionary<string, int>();
            foreach (var (kind, node, basis, position) in before)
            {
                total[kind] = total.GetValueOrDefault(kind) + 1;
                if (!GodotObject.IsInstanceValid(node))
                    continue;
                if (!node.Basis.IsEqualApprox(basis) || !node.Position.IsEqualApprox(position))
                    moved[kind] = moved.GetValueOrDefault(kind) + 1;
            }
            var after = gauges.Rows.ToList();
            _gaugeRows.Add(new Dictionary<string, object?>
            {
                ["step"] = "after", ["totalByKind"] = total, ["movedByKind"] = moved, ["lampsLitBefore"] = restLit, ["lampsLitAfter"] = gauges.Lamps.Lit,
                ["restShown"] = restRows.Select(r => new { r.Item1, r.Item2, shown = Math.Round(r.Item3, 2) }).ToList(),
                ["afterShown"] = after.Select(r => new { r.Kind, r.Prop, shown = Math.Round(r.Shown, 2) }).ToList(),
                ["updateMicrosecondsMean"] = _framesTimed > 0 ? Math.Round((double)_updateTotal / _framesTimed, 1) : 0, ["updateMicrosecondsWorst"] = _updateWorst,
            });
            // The throttle was held on and the craft left the pad: what reads that must have moved, where the room has it.
            _gaugeRows.Add(new Dictionary<string, object?> { ["step"] = "speed", ["texts"] = gauges.SpeedTexts.ToList(), ["missed"] = gauges.Missed });
            if (gauges.SpeedTexts.Any(t => t.StartsWith("SRF 0.0 ", StringComparison.Ordinal)))
                Problem("a speed panel still reads 0 after the climb");
            foreach (var kind in new[] { "InternalLeverThrottle", "InternalVSI", "InternalAltimeterThreeHands0", "InternalAxisIndicatorPitch" })
            {
                if (total.GetValueOrDefault(kind) > 0 && moved.GetValueOrDefault(kind) == 0)
                    Problem($"{kind}: none of {total[kind]} moved");
            }
            // Plan 1536: the room's navball wears the flight ball's face, its marker quads are replaced by symbols, and the chain of frames from the mesh to the room is right (read from global transforms).
            var measures = gauges.NavballMeasures.ToList();
            var quads = 0;
            foreach (var child in interior.Root.GetChildren())
            {
                if (child is Node3D holder && holder.Name.ToString().StartsWith("Prop_NavBall", StringComparison.Ordinal))
                    quads += gauges.PropMarkerQuadsVisible(holder);
            }
            _gaugeRows.Add(new Dictionary<string, object?>
            {
                ["step"] = "navball", ["balls"] = gauges.Rows.Count(r => r.Kind == "InternalNavBall"), ["sharp"] = gauges.NavballsSharp, ["markersShown"] = gauges.NavballMarkers.Shown, ["markersTotal"] = gauges.NavballMarkers.Total,
                ["propQuadsStillVisible"] = quads, ["poseErrorDegrees"] = measures.Select(m => Math.Round(m.PoseDegrees, 4)).ToList(), ["markerErrorDegrees"] = measures.Select(m => Math.Round(m.MarkerDegrees, 4)).ToList(),
                ["markersChecked"] = measures.Select(m => m.Checked).ToList(),
            });
            if (gauges.Rows.Any(r => r.Kind == "InternalNavBall"))
            {
                if (!gauges.NavballsSharp)
                    Problem("the room's navball is not drawn with the flight ball's face");
                if (quads > 0)
                    Problem($"{quads} prop marker quads are still drawn on the navball");
                if (measures.Count == 0)
                    Problem("the navball could not be measured");
                if (measures.Any(m => m.PoseDegrees > 0.05 || m.MarkerDegrees > 0.05))
                    Problem("a navball's pose or markers are off the ball's own directions");
                if (measures.Any(m => m.Checked < 1))
                    Problem("no navball marker was shown to check");
            }
            if (gauges.Lamps.Total > 0 && gauges.Lamps.Lit == restLit)
                Problem("the lamps did not change over the climb");
            if (moved.Count == 0)
                Problem("no gauge node moved");
        }));
        _queue.Enqueue((2, () => _finish()));
    }
}
