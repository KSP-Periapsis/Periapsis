// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 740: the <c>targetmarker</c> scenario (<c>-site orbit</c>, a craft with a docking port): the docking pair is spawned 400 m apart and the second is the target. The camera is turned until the target
/// is in view; the marker is shown at the screen position of the drawn target, reads the sim's distance, and is hidden with the camera turned round (behind it). It is also hidden at 50 m (under the 100 m floor),
/// shown at 900 m and hidden at 2 km (over the 1 km ceiling), and hidden with no target.
/// </summary>
public sealed partial class VesselsCheck
{
    public const string TargetMarkerScenario = "targetmarker";

    private const double MarkerPositionToleranceZPixels = 2.0;

    /// <summary>The marker's state against the drawn target: shown or not, the screen error in pixels (NaN when not shown), the text and the sim's distance.</summary>
    private (bool Shown, double ErrorPixels, string Text, double SimMetres) MarkerState()
    {
        var marker = Hud.TargetMarker!;
        var camera = _boot.FlightCamera!;
        var other = _boot.OtherVessels?.NodesFor(1);
        var expected = other is null ? Vector2.Zero : camera.UnprojectPosition(other.Root.GlobalPosition);
        var error = marker.Shown && other is not null ? (double)marker.Screen.DistanceTo(expected) : double.NaN;
        return (marker.Shown, error, marker.Text, SimDistance(1));
    }

    /// <summary>Turns the camera in 15 degree steps until the marker shows (the target in view); false when no yaw does.</summary>
    private IEnumerable<int> FaceTarget(Action<bool> result)
    {
        var camera = _boot.FlightCamera!;
        for (var yaw = 0; yaw < 360; yaw += 15)
        {
            camera.YawDegrees = yaw;
            yield return 3;
            if (Hud.TargetMarker!.Shown)
            {
                result(true);
                yield break;
            }
        }
        result(false);
    }

    private IEnumerator<int> TargetMarkerScript()
    {
        yield return 30;
        var camera = _boot.FlightCamera!;
        var spawned = _boot.SpawnDockingPair(_craftPath, 400.0);
        camera.Distance = 40.0;
        yield return 10;

        var faced = false;
        foreach (var wait in FaceTarget(ok => faced = ok))
            yield return wait;
        var shown = MarkerState();
        var yawShown = camera.YawDegrees;
        Step("shown400", new Dictionary<string, object?>
        {
            ["spawned"] = spawned, ["faced"] = faced, ["shown"] = shown.Shown, ["errorPixels"] = shown.ErrorPixels, ["text"] = shown.Text,
            ["simMetres"] = Round(shown.SimMetres, 1), ["yaw"] = yawShown,
        }, spawned && faced && shown.Shown && shown.ErrorPixels <= MarkerPositionToleranceZPixels
            && shown.Text == Math.Round(shown.SimMetres).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " m" && Math.Abs(shown.SimMetres - 400.0) < 20.0);
        Shot("targetmarker-400.png");

        camera.YawDegrees = yawShown + 180.0;
        yield return 4;
        var behind = MarkerState();
        Step("hiddenBehind", new Dictionary<string, object?> { ["shown"] = behind.Shown, ["yaw"] = camera.YawDegrees }, !behind.Shown);

        _boot.SpawnDockingPair(_craftPath, 2000.0);
        camera.Distance = 40.0;
        yield return 10;
        var farOk = false;
        for (var yaw = 0; yaw < 360 && !farOk; yaw += 15)
        {
            camera.YawDegrees = yaw;
            yield return 3;
            farOk = Hud.TargetMarker!.Shown;
        }
        var far = MarkerState();
        Step("hidden2km", new Dictionary<string, object?> { ["shown"] = far.Shown, ["simMetres"] = Round(far.SimMetres, 0) }, !far.Shown && far.SimMetres > FlightTargetMarker.MaxRangeMetres);

        _boot.SpawnDockingPair(_craftPath, 50.0);
        camera.Distance = 40.0;
        yield return 10;
        var nearShown = false;
        for (var yaw = 0; yaw < 360; yaw += 15)
        {
            camera.YawDegrees = yaw;
            yield return 3;
            nearShown |= Hud.TargetMarker!.Shown;
        }
        var near = MarkerState();
        Step("hidden50m", new Dictionary<string, object?> { ["everShown"] = nearShown, ["simMetres"] = Round(near.SimMetres, 1) }, !nearShown && near.SimMetres < FlightTargetMarker.MinRangeMetres);

        _boot.SpawnDockingPair(_craftPath, 900.0);
        camera.Distance = 40.0;
        yield return 10;
        foreach (var wait in FaceTarget(_ => { }))
            yield return wait;
        var edge = MarkerState();
        Step("shown900", new Dictionary<string, object?> { ["shown"] = edge.Shown, ["text"] = edge.Text, ["errorPixels"] = edge.ErrorPixels, ["simMetres"] = Round(edge.SimMetres, 1) },
            edge.Shown && edge.ErrorPixels <= MarkerPositionToleranceZPixels);

        Session.ClearTarget();
        yield return 5;
        var cleared = MarkerState();
        Step("hiddenNoTarget", new Dictionary<string, object?> { ["shown"] = cleared.Shown, ["hasTarget"] = Session.HasTarget }, !cleared.Shown && !Session.HasTarget);
    }
}
