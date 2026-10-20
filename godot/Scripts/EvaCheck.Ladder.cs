// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>ladder</c> script of the <c>eva</c> scenario (plan 420; <c>-site pad -eva-script ladder -craft "Kerbal 1.craft"</c>, a rocket whose pod is the Mk1 command pod): the go-outside key puts the
/// person on the ladder beside the pod's hatch (held, the figure on the ladder clip), their distance out of the ladder's axis, from the pod's hull and from the hatch are measured, side and
/// front pictures are taken, W climbs up, S down, F lets go, and the board key brings them in again. The script switches the plan 420 start on the ladder on (<see cref="DemoFreePlaySession.EvaStartsOnLadder"/>
/// is off in every other script, so their measurements of the plain hatch exit stand).
/// </summary>
public sealed partial class EvaCheck
{
    private double _ldRise0;
    private bool _ldShotSide, _ldShotFront;

    private void LadderKeys(ref FlightKeyState keys)
    {
        switch (_stage)
        {
            case "ld_up":
                keys.EvaForward = true;
                break;
            case "ld_down":
                keys.EvaBack = true;
                break;
            case "ld_letgo" when InStage < 0.01:
                keys.GrabLadder = true;
                break;
        }
    }

    /// <summary>The key press went through: the person must be holding the pod's ladder, close to it, with the figure on the climb clip.</summary>
    private void AfterWentOnLadder()
    {
        var hold = _session.EvaHold;
        var gapBoxes = double.NaN;
        var outDistance = double.NaN;
        var hatchDistance = double.NaN;
        if (hold is { } h)
        {
            // The pad turns with the planet: the person is read against the craft's own place now, carried back to where the hatch and the part boxes were measured.
            var host = -1;
            for (var i = 0; i < _session.World.Vessels.Count; i++)
            {
                if (_session.World.Vessels[i].Kind == VesselKind.Craft)
                    host = i;
            }
            var person = PersonPosition();
            if (host >= 0 && _session.TryHostPose(host, out var hostPosition, out _, out _, out _))
                person = _hatchVesselAt + (person - hostPosition);
            // The person's distance from the ladder's axis along its outward face, the hull's gap, and the hatch point.
            if (_hatch is { } hatch)
                hatchDistance = (person - hatch.Position).Magnitude;
            if (_hatchBoxes.Count > 0)
                gapBoxes = DemoFreePlaySession.DistanceToBoxes(person, _hatchVesselAt, _hatchBoxes) - EvaMotion.RadiusMetres;
            outDistance = EvaLadder.HoldOutMetres;
            _log($"[Periapsis.Godot] eva ladder start: hold {h.PartInstanceId} #{h.LadderIndex} t={h.AxisPosition:0.###} face {h.Face}");
        }
        Step("ladderStart", new Dictionary<string, object?>
        {
            ["held"] = _session.EvaHeld,
            ["kind"] = _session.PrimaryKind.ToString(),
            ["persons"] = Persons(),
            ["aboardNow"] = CrewAboardOfCraft(),
            ["aboardBefore"] = _aboardBefore,
            ["holdOutOfAxisMetres"] = double.IsNaN(outDistance) ? null : Math.Round(outDistance, 3),
            ["gapToPartBoxesMetres"] = double.IsNaN(gapBoxes) ? null : Math.Round(gapBoxes, 3),
            ["distanceToHatchMetres"] = double.IsNaN(hatchDistance) ? null : Math.Round(hatchDistance, 3),
            ["figureNodesDrawn"] = DrawnPieces(),
            ["figureClip"] = FigureClip(),
        }, _session.EvaHeld && _session.PrimaryKind == VesselKind.Eva && Persons() == 1 && CrewAboardOfCraft() == _aboardBefore - 1 && !double.IsNaN(hatchDistance) && hatchDistance < 1.0);
        _ldRise0 = Altitude();
        Go("ld_settle");
    }

    /// <summary>A picture from <paramref name="bearingDegrees"/> round the person (0 is in front of them, 90 on their side), <paramref name="radius"/> m away.</summary>
    private void BearingShot(string file, double bearingDegrees, double radius)
    {
        var centre = _vessel.Root.GlobalPosition + DrawnUp() * 0.15f;
        var facing = DrawnFacing();
        var side = DrawnSide();
        var up = DrawnUp();
        var a = Mathf.DegToRad(bearingDegrees);
        var position = centre + (facing * (float)Math.Cos(a) + side * (float)Math.Sin(a)) * (float)radius + up * 0.1f;
        _camera.SetFreeView(position, centre, up);
        _pendingShot = (System.IO.Path.Combine(_outDir, file), _now + 0.2);
    }

    private void LadderSample()
    {
        switch (_stage)
        {
            case "ld_settle":
                if (InStage >= 0.3 && !_ldShotSide)
                {
                    _ldShotSide = true;
                    BearingShot("eva-ladder-side.png", 90.0, 2.4);
                    Go("ld_shot2");
                }
                break;
            case "ld_shot2":
                if (InStage >= 0.5 && !_ldShotFront)
                {
                    _ldShotFront = true;
                    BearingShot("eva-ladder-front.png", 35.0, 2.6);
                    Go("ld_shot3");
                }
                break;
            case "ld_shot3":
                if (InStage >= 0.5)
                {
                    _ldRise0 = Altitude();
                    Go("ld_up");
                }
                break;
            case "ld_up":
                if (InStage >= 1.5)
                {
                    var rise = Altitude() - _ldRise0;
                    Step("ladderUp", new Dictionary<string, object?> { ["riseMetres"] = Math.Round(rise, 3), ["held"] = _session.EvaHeld, ["figureClip"] = FigureClip() }, rise > 0.3 && _session.EvaHeld);
                    _ldRise0 = Altitude();
                    Go("ld_down");
                }
                break;
            case "ld_down":
                if (InStage >= 1.0)
                {
                    var fall = _ldRise0 - Altitude();
                    Step("ladderDown", new Dictionary<string, object?> { ["fallMetres"] = Math.Round(fall, 3), ["held"] = _session.EvaHeld, ["figureClip"] = FigureClip() }, fall > 0.2 && _session.EvaHeld);
                    Go("ld_letgo");
                }
                break;
            case "ld_letgo":
                if (InStage >= 0.2)
                {
                    Step("ladderLetGo", new Dictionary<string, object?> { ["held"] = _session.EvaHeld }, !_session.EvaHeld);
                    Go("toBoard");
                }
                break;
        }
    }
}
