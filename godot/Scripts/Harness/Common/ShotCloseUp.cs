// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1947: the harness close-up camera. <c>-shot-vessel &lt;name|last-dropped&gt;</c> frames one sim vessel from above and to the side, <c>-shot-distance &lt;m&gt;</c>
/// sets how far the camera stands from the vessel's root (default 3 m). The camera looks down at the target at a fixed elevation, so a small object on a deck
/// is seen against the deck rather than against the grate above it.
/// </summary>
public static class ShotCloseUp
{
    /// <summary>The value of <c>-shot-vessel</c> that names the vessel the drop spawned (plan 1937/1943's sim item).</summary>
    public const string LastDropped = "last-dropped";

    /// <summary>Default distance from the target, metres.</summary>
    public const double DefaultDistanceMetres = 3.0;

    /// <summary>Elevation of the camera above the horizon, degrees: above the target, so the object's top and the deck it lies on are both in view.</summary>
    public const double ElevationDegrees = 40.0;

    /// <summary>The distance the command line asks for (<c>-shot-distance</c>), or the default. A value that is not a positive number is the default.</summary>
    public static double Distance(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var metres) && metres > 0 && double.IsFinite(metres)
            ? metres
            : DefaultDistanceMetres;

    /// <summary>
    /// The camera pose for a close-up of <paramref name="target"/> with <paramref name="up"/> the local vertical there (away from the body centre, see
    /// <see cref="Vertical"/>): <paramref name="distanceMetres"/> away, <see cref="ElevationDegrees"/> above the horizon of that vertical, on the side of the
    /// +X/+Z diagonal projected onto the local horizon. The camera's up is the local vertical, so the deck is level in the picture.
    /// </summary>
    public static (Vector3 Position, Vector3 Target, Vector3 Up) Pose(Vector3 target, Vector3 up, double distanceMetres, Vector3? awayFrom = null)
    {
        var vertical = up.Normalized();
        // Plan 1949: the side the camera stands on is away from <paramref name="awayFrom"/> (another vessel, so it does not stand between the camera and the
        // target); without one it is the +X/+Z diagonal. Each side has its vertical part removed.
        var side = awayFrom is { } away ? Horizontal(target - away, vertical) : Vector3.Zero;
        if (side.LengthSquared() < 1e-6f)
            side = Horizontal(new Vector3(1f, 0f, 1f), vertical);
        if (side.LengthSquared() < 1e-6f)
            side = Horizontal(Vector3.Forward, vertical);
        var elevation = Mathf.DegToRad((float)ElevationDegrees);
        var direction = side * Mathf.Cos(elevation) + vertical * Mathf.Sin(elevation);
        return (target + direction * (float)distanceMetres, target, vertical);
    }

    /// <summary><paramref name="v"/> with its part along <paramref name="vertical"/> removed, normalised when it has a length (else zero).</summary>
    private static Vector3 Horizontal(Vector3 v, Vector3 vertical)
    {
        var flat = v - vertical * v.Dot(vertical);
        return flat.LengthSquared() > 1e-6f ? flat.Normalized() : Vector3.Zero;
    }


    /// <summary>
    /// The local vertical at <paramref name="target"/>: the unit direction from the body's centre to the target (both Godot world metres). Falls back to
    /// Godot's up when the centre is unknown or sits on the target.
    /// </summary>
    public static Vector3 Vertical(Vector3 target, Vector3? bodyCentre)
    {
        if (bodyCentre is not { } centre)
            return Vector3.Up;
        var radial = target - centre;
        return radial.LengthSquared() > 1e-9f ? radial.Normalized() : Vector3.Up;
    }

    /// <summary>
    /// The index of the vessel <paramref name="name"/> names: <see cref="LastDropped"/> is <paramref name="lastDroppedIndex"/> (the vessel holding the dropped part,
    /// -1 when none), anything else is the first vessel whose rails name matches it. -1 when no vessel does.
    /// </summary>
    public static int FindVessel(string name, IReadOnlyList<WorldVessel> vessels, int lastDroppedIndex)
    {
        if (string.Equals(name, LastDropped, StringComparison.OrdinalIgnoreCase))
            return lastDroppedIndex;
        // Plan 1949: a number is the vessel's index in the frame (0 is the first vessel, the craft in the drop scenarios).
        if (int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
            return index >= 0 && index < vessels.Count ? index : -1;
        for (var i = 0; i < vessels.Count; i++)
        {
            if (string.Equals(vessels[i].Vessel.Name, name, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }
}
