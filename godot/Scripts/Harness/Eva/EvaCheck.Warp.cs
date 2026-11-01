// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Rails warp beside a craft (<c>PERIAPSIS_EVA_WARP=1</c>, with the ground or orbit script): after the person is outside and settled, the run warps at 10x and 100x for 3 s each and reads, every frame,
/// whether the head draws the craft (its other-vessel node exists and is visible) and where, as the distance from the drawn person to the drawn craft, against the distance read just before the warp.
/// </summary>
public sealed partial class EvaCheck
{
    private static readonly bool WarpScript = System.Environment.GetEnvironmentVariable("PERIAPSIS_EVA_WARP") == "1";

    private static readonly double[] WarpRates = { 10.0, 100.0 };

    private int _warpIndex;
    private double _warpBaseline;
    private int _warpFrames, _warpMissing, _warpHidden;
    private double _warpWorstGap, _warpSimSpread;

    /// <summary>The rate the harness steps the session at (1 outside the warp stages).</summary>
    public double Rate { get; private set; } = 1.0;

    private int WarpCraftIndex()
    {
        for (var i = 1; i < _session.World.Vessels.Count; i++)
            if (_session.World.Vessels[i].Kind == VesselKind.Craft)
                return i;
        return -1;
    }

    /// <summary>The drawn distance from the person to the craft, or null when no node is drawn for it (<paramref name="visible"/> tells a hidden one).</summary>
    private double? DrawnCraftDistance(out bool visible)
    {
        visible = false;
        var nodes = _otherNodes?.Invoke(WarpCraftIndex());
        if (nodes is null)
            return null;
        visible = nodes.Root.Visible;
        return (nodes.Root.GlobalPosition - _vessel.Root.GlobalPosition).Length();
    }

    private void WarpStages()
    {
        switch (_stage)
        {
            case "w_start":
                if (InStage >= (_orbit ? 3.0 : 6.0) && (_orbit || _session.EvaOnGround))
                {
                    _warpBaseline = DrawnCraftDistance(out _) ?? double.NaN;
                    _warpFrames = _warpMissing = _warpHidden = 0;
                    _warpWorstGap = _warpSimSpread = 0;
                    Rate = WarpRates[_warpIndex];
                    Go("w_run");
                }
                else if (InStage > 15.0)
                {
                    Step("warpStart", new Dictionary<string, object?> { ["error"] = "the person never settled" }, false);
                    Go("end");
                }
                break;
            case "w_run":
            {
                _warpFrames++;
                var distance = DrawnCraftDistance(out var visible);
                if (distance is null)
                    _warpMissing++;
                else if (!visible)
                    _warpHidden++;
                else
                {
                    // The drawn distance against the sim's own for this frame (the rails prediction is the sim tests' business): the head must draw what the snapshot says.
                    var simDistance = _session.CaptureFrame().Vessels[WarpCraftIndex()].CameraLocalPositionExact.Magnitude;
                    _warpWorstGap = Math.Max(_warpWorstGap, Math.Abs(distance.Value - simDistance));
                    _warpSimSpread = Math.Max(_warpSimSpread, Math.Abs(simDistance - _warpBaseline));
                }
                if (InStage >= 3.0)
                {
                    var rate = Rate;
                    Rate = 1.0;
                    Step("warp" + rate + "x", new Dictionary<string, object?>
                    {
                        ["frames"] = _warpFrames, ["noNode"] = _warpMissing, ["hidden"] = _warpHidden, ["baselineMetres"] = Math.Round(_warpBaseline, 3),
                        ["worstDrawnVsSnapshotMetres"] = Math.Round(_warpWorstGap, 3), ["simDriftMetres"] = Math.Round(_warpSimSpread, 3), ["vessels"] = _session.World.Vessels.Count, ["persons"] = Persons(),
                    }, _warpMissing == 0 && _warpHidden == 0 && _warpWorstGap <= 0.01 * _warpBaseline + 0.05);
                    _warpIndex++;
                    Go(_warpIndex < WarpRates.Length ? "w_start" : "end");
                }
                break;
            }
        }
    }
}
