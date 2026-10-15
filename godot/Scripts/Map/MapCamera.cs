// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// The map's camera (plan 269): looks at the map origin (the focus) from <see cref="OrbitMetres"/> metres, which the limits of the shared
/// <see cref="MapCameraRules"/> keep inside the map's range. Yaw and pitch turn it, the wheel zooms by the rule's notch; "up" is the sim pole (Godot +Y), the
/// ecliptic seen from above at zero pitch. It sees layer 2 only (<see cref="MapView.MapLayerMask"/>), so the flight scene is not drawn under the map.
/// The depth range follows the distance: near a thousandth of it, far wide enough for the star from any body.
/// </summary>
public partial class MapCamera : Camera3D
{
    private const double MaxPitch = 1.5;

    /// <summary>Distance from the focus in sim metres.</summary>
    public double OrbitMetres { get; set; } = 1_500_000.0;

    public double Yaw { get; set; } = 0.6;
    public double Pitch { get; set; } = 0.5;

    public override void _Ready()
    {
        Fov = 60.0f;
        CullMask = MapView.MapLayerMask;
        Near = 0.001f;
        Far = 2.0e6f;
    }

    /// <summary>Turns the camera by a mouse movement in pixels.</summary>
    public void Drag(Vector2 relative)
    {
        Yaw -= relative.X * UiTheme.MapRadiansPerPixel;
        Pitch = System.Math.Clamp(Pitch + relative.Y * UiTheme.MapRadiansPerPixel, -MaxPitch, MaxPitch);
    }

    /// <summary>Zooms one wheel notch: <paramref name="scrollSign"/> +1 in, -1 out, by <see cref="MapCameraRules.WheelZoomMultiplier"/>.</summary>
    public void ZoomNotch(int scrollSign, bool craftFocus, double nearbyRadiusMetres)
    {
        var display = OrbitMetres * MapCameraRules.MapDisplayFactor;
        OrbitMetres = MapCameraRules.ClampOrbitMetres(
            OrbitMetres * MapCameraRules.WheelZoomMultiplier(craftFocus, display, scrollSign), true, craftFocus, nearbyRadiusMetres);
    }

    /// <summary>Places the camera about the origin of the map space for the current distance and angles, and sets the depth range.</summary>
    public void Rig()
    {
        var distance = OrbitMetres * MapCameraRules.MapDisplayFactor;
        var local = new Vector3(
            System.Math.Cos(Pitch) * System.Math.Sin(Yaw),
            System.Math.Sin(Pitch),
            System.Math.Cos(Pitch) * System.Math.Cos(Yaw));
        GlobalPosition = local * distance;
        LookAt(Vector3.Zero, Vector3.Up);
        Near = (float)System.Math.Max(distance * 0.001, 1e-6);
        Far = (float)System.Math.Max(distance * 100.0, 2.0e6);
    }
}
