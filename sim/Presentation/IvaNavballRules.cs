// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1536: the markers of the first-person room's navball prop as pure maths. A room's prop has one quad per marker, all at one rest spot on the ball, so the room draws a
/// marker symbol where this says: the flight navball's own placement (<see cref="NavballPose.MarkerDirection"/>), shown while the direction is on the viewer's side of the ball.
/// </summary>
public static class IvaNavballRules
{
    /// <summary>The marker symbols, as the flight navball has them.</summary>
    public enum Marker
    {
        Prograde,
        Retrograde,
        Normal,
        AntiNormal,
        RadialOut,
        RadialIn,
        Target,
        AntiTarget,
        Manoeuvre,
    }

    /// <summary>The side of a marker's square, as a share of the ball's radius [H]: the install's quad is 0.39, the flight ball's symbol 0.52.</summary>
    public const double MarkerSideOfRadius = 0.45;

    /// <summary>How far in front of the ball's surface a marker floats, as a share of the radius (it must not sink into the ball).</summary>
    public const double MarkerLiftOfRadius = 0.02;

    /// <summary>One marker's place: its unit direction in the display frame and whether it is drawn.</summary>
    public readonly record struct Placement(Marker Marker, Vec3 Display, bool Shown);

    /// <summary>The markers the ball can carry, in a fixed order.</summary>
    public static IReadOnlyList<Marker> All { get; } = Array.AsReadOnly(Enum.GetValues<Marker>());

    /// <summary>
    /// The nine markers' places for the attitude <paramref name="orientation"/> in <paramref name="frame"/>. Prograde, retrograde, the normals and the radials are always defined; the target
    /// pair and the manoeuvre only while the frame carries a target or a node. A marker is shown on the front hemisphere only.
    /// </summary>
    public static IReadOnlyList<Placement> Place(in NavballPose.NavballOrientation orientation, NavReferenceFrame frame)
    {
        var list = new List<Placement>(9);
        foreach (var marker in All)
        {
            if (DirectionOf(frame, marker) is { } direction)
                Add(list, marker, orientation, frame, direction);
            else
                list.Add(new Placement(marker, new Vec3(0, 0, -1), false));
        }
        return list;
    }

    /// <summary>The world direction a marker stands for in <paramref name="frame"/>, or null for the target pair and the manoeuvre while there is no target or node.</summary>
    public static Vec3? DirectionOf(NavReferenceFrame frame, Marker marker) => marker switch
    {
        Marker.Prograde => frame.Prograde,
        Marker.Retrograde => frame.Retrograde,
        Marker.Normal => frame.Normal,
        Marker.AntiNormal => frame.AntiNormal,
        Marker.RadialOut => frame.RadialOut,
        Marker.RadialIn => frame.RadialIn,
        Marker.Target => frame.TargetDirection,
        Marker.AntiTarget => frame.TargetDirection is { } target ? -target : null,
        _ => frame.ManoeuvreDirection,
    };

    private static void Add(List<Placement> list, Marker marker, in NavballPose.NavballOrientation orientation, NavReferenceFrame frame, Vec3 direction)
    {
        var display = NavballPose.MarkerDirection(orientation, frame, direction);
        var length = display.Magnitude;
        if (length > 1e-12)
            display /= length;
        list.Add(new Placement(marker, display, length > 1e-12 && NavballPose.IsFrontHemisphere(display)));
    }
}
