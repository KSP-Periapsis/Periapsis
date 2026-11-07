// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using SimVec3 = Periapsis.Sim.Math.Vec3;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1490: the navball photographed at several attitudes (<c>PERIAPSIS_NAVBALL_LOOK=1</c> with <c>-harness navball -site pad</c>; the colour map from
/// <c>PERIAPSIS_NAVBALL_STYLE=original|sharp</c>, the UI scale from <c>-game-settings</c>, the ball size from <c>PERIAPSIS_NAVBALL_PREFS</c>). Each attitude is put on the ball
/// as a preview (level east, level north, pitch 45, pitch 80, inverted, pitch -30), a picture of the whole screen and one cropped to the navball are written, and the map is
/// read at the reticle: the ball-local direction under it, through the map's own texture-coordinate rule, must be the heading and pitch that
/// <see cref="NavReference.HeadingPitchRoll"/> gives for the same attitude (what the readouts say), so the printed numbers line up with the attitude.
/// </summary>
public sealed partial class NavballCheck
{
    private const double LookToleranceDegrees = 0.6;
    private const double LookSettleSeconds = 0.5;
    private const double LookSharpTimeoutSeconds = 12.0;

    private int _lookStage = -1;
    private double _lookAt;
    private bool _lookWaitedForMap;
    private readonly List<Dictionary<string, object?>> _lookRows = new();
    private Dictionary<string, object?>? _look;
    private bool _lookPending;
    private bool _lookFailed;

    /// <summary>True when the look sequence is asked for (the scenario then runs longer).</summary>
    public static bool LookEnabled => System.Environment.GetEnvironmentVariable("PERIAPSIS_NAVBALL_LOOK") == "1";

    /// <summary>Seconds the look sequence needs after the pad checks.</summary>
    public const double LookSeconds = 14.0;

    private static readonly (string Name, double Heading, double Pitch, bool Inverted)[] Attitudes =
    {
        ("level-090", 90, 0, false),
        ("level-000", 0, 0, false),
        ("pitch45-090", 90, 45, false),
        ("pitch80-300", 300, 80, false),
        ("pitchm30-200", 200, -30, false),
        ("inverted-090", 90, 0, true),
    };

    private void DriveLook(double t, NavballView navball)
    {
        if (!_lookWaitedForMap)
        {
            if (navball.Sharp && !navball.ShowsSharpMap && t - _lookAt < LookSharpTimeoutSeconds)
                return;
            _lookWaitedForMap = true;
            _lookAt = t;
        }
        if (!_lookPending)
        {
            var (_, heading, pitch, inverted) = Attitudes[_lookStage];
            navball.PreviewAttitude = AttitudeVectors(heading, pitch, inverted);
            _lookPending = true;
            _lookAt = t;
            return;
        }
        if (t - _lookAt < LookSettleSeconds)
            return;
        // The attitude has settled on the ball: read and photograph it.
        Capture(navball, Attitudes[_lookStage]);
        _lookPending = false;
        if (_lookStage + 1 >= Attitudes.Length)
            FinishLook(navball);
        else
            _lookStage++;
    }

    private static (SimVec3 Forward, SimVec3 Up) AttitudeVectors(double headingDegrees, double pitchDegrees, bool inverted)
    {
        var h = headingDegrees * Math.PI / 180.0;
        var p = pitchDegrees * Math.PI / 180.0;
        // Frame-local axes: east (1,0,0), up (0,1,0), north (0,0,1).
        var forward = new SimVec3(Math.Sin(h) * Math.Cos(p), Math.Sin(p), Math.Cos(h) * Math.Cos(p));
        var up = new SimVec3(-Math.Sin(h) * Math.Sin(p), Math.Cos(p), -Math.Cos(h) * Math.Sin(p));
        return (forward, inverted ? new SimVec3(-up.X, -up.Y, -up.Z) : up);
    }

    private void Capture(NavballView navball, (string Name, double Heading, double Pitch, bool Inverted) attitude)
    {
        var (forward, up) = AttitudeVectors(attitude.Heading, attitude.Pitch, attitude.Inverted);
        var f = forward.Normalized;
        var u = up.Normalized;
        var right = SimVec3.Cross(f, u).Normalized;
        var angles = NavReference.HeadingPitchRoll(f, right, u, new SimVec3(0, 0, 1), new SimVec3(1, 0, 0), new SimVec3(0, 1, 0));
        var local = navball.BallLocalUnderReticle();
        var (mapU, mapV) = NavballTextureGenerator.UvOfDirection(local.X, local.Y, local.Z);
        var lon = NavballTextureGenerator.LongitudeOfU(mapU);
        var printedHeading = Norm360((lon - NavballTextureGenerator.HeadingOffsetDegrees) / NavballTextureGenerator.HeadingSign);
        var printedPitch = (mapV - 0.5) * 180.0;
        var nearPole = Math.Abs(angles.PitchDegrees) > 85.0;
        var headingError = nearPole ? 0.0 : Math.Abs(Delta(printedHeading, angles.HeadingDegrees));
        // An inverted craft reads the pitch of its nose, not of its up: the nose lies on the level horizon here.
        var pitchError = Math.Abs(printedPitch - angles.PitchDegrees);
        var ok = headingError <= LookToleranceDegrees && pitchError <= LookToleranceDegrees;
        Failed |= !ok;
        _lookFailed |= !ok;

        var style = navball.Sharp ? "sharp" : "original";
        var finalScale = _hud.GetViewport().GetFinalTransform().Scale.X;
        var tag = $"{style}-ui{Mathf.RoundToInt(finalScale * 100f)}-{attitude.Name}";
        var screen = _hud.GetViewport().GetTexture().GetImage();
        screen.SavePng(System.IO.Path.Combine(_outDir, $"navball-look-full-{tag}.png"));
        var centre = (navball.GlobalPosition + navball.ScaledBallCentre) * finalScale;
        var radius = navball.ScaledOuterRadius * finalScale * 1.2f;
        var x0 = Mathf.Clamp(Mathf.RoundToInt(centre.X - radius), 0, screen.GetWidth() - 1);
        var y0 = Mathf.Clamp(Mathf.RoundToInt(centre.Y - radius), 0, screen.GetHeight() - 1);
        var w = Mathf.Min(Mathf.RoundToInt(radius * 2f), screen.GetWidth() - x0);
        var h = Mathf.Min(Mathf.RoundToInt(radius * 2f), screen.GetHeight() - y0);
        screen.GetRegion(new Rect2I(x0, y0, w, h)).SavePng(System.IO.Path.Combine(_outDir, $"navball-look-{tag}.png"));
        _lookRows.Add(new Dictionary<string, object?>
        {
            ["attitude"] = attitude.Name,
            ["tag"] = tag,
            ["expectedHeading"] = Math.Round(angles.HeadingDegrees, 3),
            ["expectedPitch"] = Math.Round(angles.PitchDegrees, 3),
            ["expectedRoll"] = Math.Round(angles.RollDegrees, 3),
            ["printedHeadingUnderReticle"] = Math.Round(printedHeading, 3),
            ["printedPitchUnderReticle"] = Math.Round(printedPitch, 3),
            ["headingErrorDegrees"] = Math.Round(headingError, 3),
            ["pitchErrorDegrees"] = Math.Round(pitchError, 3),
            ["headingChecked"] = !nearPole,
            ["pass"] = ok,
        });
    }

    private void FinishLook(NavballView navball)
    {
        navball.PreviewAttitude = null;
        var screenPixels = navball.BallViewportPixels;
        var onScreenDiameter = navball.BallRadiusPixels * 2f * navball.UserScale * _hud.GetViewport().GetFinalTransform().Scale.X;
        _look = new Dictionary<string, object?>
        {
            ["style"] = navball.Sharp ? "sharp" : "original",
            ["showsSharpMap"] = navball.ShowsSharpMap,
            ["shader"] = navball.Sharp && navball.ShowsSharpMap ? "procedural" : "install map",
            ["mapGenerateMilliseconds"] = Math.Round(navball.SharpGenerateMilliseconds, 1),
            ["ballViewportPixels"] = new[] { screenPixels.X, screenPixels.Y },
            ["ballDiameterOnScreenPixels"] = Math.Round(onScreenDiameter, 1),
            ["viewportPixelsPerBallPixel"] = Math.Round(screenPixels.X / (navball.BallRadiusPixels * 2f * (NavballViewCameraSize / 2f) * navball.UserScale * _hud.GetViewport().GetFinalTransform().Scale.X), 3),
            ["uiContentScale"] = Math.Round(_hud.GetViewport().GetFinalTransform().Scale.X, 3),
            ["navballUserScale"] = navball.UserScale,
            ["rows"] = _lookRows,
            ["pass"] = !_lookFailed,
        };
        _lookStage = -1;
        _done = true;
        _finish();
    }

    private const float NavballViewCameraSize = 2.3f;

    private static double Norm360(double degrees) => degrees - Math.Floor(degrees / 360.0) * 360.0;

    private static double Delta(double a, double b)
    {
        var d = Norm360(a - b);
        return d > 180.0 ? d - 360.0 : d;
    }
}
