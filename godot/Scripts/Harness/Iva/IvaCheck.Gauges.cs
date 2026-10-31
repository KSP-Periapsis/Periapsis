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
            if (gauges.Count == 0)
                Problem("the room has no gauges bound");
            // Look down at the panel the way a pilot would.
            _view.SetLook(0, -25);
        }));
        _queue.Enqueue((20, () => Shot("iva-gauges-rest")));
        // Hold full throttle, the stage and pitch for 4 s of frames; the keys are held by pressing them every frame.
        for (var i = 0; i < 150; i++)
        {
            var first = i == 0;
            _queue.Enqueue((1, () => _input.Apply(new FlightKeyState { ThrottleMax = true, Stage = first, PitchNoseDown = true }, Harness.FixedStepSeconds)));
        }
        _queue.Enqueue((30, () => { }));
        _queue.Enqueue((20, () => Shot("iva-gauges-flight")));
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
            foreach (var kind in new[] { "InternalLeverThrottle", "InternalVSI", "InternalAltimeterThreeHands0" })
            {
                if (total.GetValueOrDefault(kind) > 0 && moved.GetValueOrDefault(kind) == 0)
                    Problem($"{kind}: none of {total[kind]} moved");
            }
            if (gauges.Lamps.Total > 0 && gauges.Lamps.Lit == restLit)
                Problem("the lamps did not change over the climb");
            if (moved.Count == 0)
                Problem("no gauge node moved");
        }));
        _queue.Enqueue((2, () => _finish()));
    }
}
