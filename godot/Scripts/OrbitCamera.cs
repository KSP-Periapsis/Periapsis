// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Orbits the vessel root. Left-drag rotates, the wheel zooms. "Up" is the local radial direction at the pad (the ground
/// normal), so the view stays upright over the planet's surface, not along the Godot world Y axis, which is the sim pole.
/// </summary>
public partial class OrbitCamera : Camera3D
{
    private const double DefaultMinDistance = 3.0;
    private const double DefaultMaxDistance = 2000.0;
    private const double RadiansPerPixel = 0.005;

    /// <summary>The closest the camera may come, in metres (the hub keeps its own, plan 273).</summary>
    public double MinDistanceMetres { get; set; } = DefaultMinDistance;

    /// <summary>The furthest the camera may go, in metres (the hub reaches the whole space centre, plan 273).</summary>
    public double MaxDistanceMetres { get; set; } = DefaultMaxDistance;

    private double _yaw = 0.7;
    private double _pitch = 0.25;
    private double _distance = 30.0;
    private Vector3 _up = Vector3.Up;
    private bool _dragging;
    private Vector3? _fixedHorizontal;
    private (Vector3 Position, Vector3 Target, Vector3 Up)? _freeView;

    /// <summary>
    /// Pins the camera to a compass heading at the pad, for screenshots from a known direction (<c>-cam-heading</c>).
    /// 0 deg = camera north of the vessel looking south; 90 deg = camera east looking west; 180 deg = south; 270 deg = west.
    /// The drag still changes the pitch; the heading stays until <see cref="ClearFixedHeading"/>.
    /// </summary>
    /// <param name="degrees">Heading in degrees, measured clockwise from north when seen from above.</param>
    /// <param name="north">Surface north at the pad, Godot world, unit length.</param>
    /// <param name="east">Surface east at the pad, Godot world, unit length (north × up).</param>
    public void SetFixedHeading(double degrees, Vector3 north, Vector3 east)
    {
        var r = degrees * Math.PI / 180.0;
        _fixedHorizontal = (Math.Cos(r) * north + Math.Sin(r) * east).Normalized();
    }

    /// <summary>Puts the camera at a fixed world position looking at a target, for harness shots from far away (plan 261).</summary>
    public void SetFreeView(Vector3 position, Vector3 target, Vector3 up) => _freeView = (position, target, up);

    /// <summary>Returns from <see cref="SetFreeView"/> to the orbit.</summary>
    public void ClearFreeView() => _freeView = null;

    /// <summary>Returns to the orbit around the local up direction.</summary>
    public void ClearFixedHeading() => _fixedHorizontal = null;

    public override void _Ready()
    {
        Near = 0.05f;
        Far = 1.0e9f;
        Fov = 60.0f;
        // Layer 1 only: the map view (plan 269) draws on layer 2.
        CullMask = 1;
        Current = true;
    }

    /// <summary>Distance from the vessel in metres, kept in the save point's camera pose (plan 272).</summary>
    public double Distance
    {
        get => _distance;
        set => _distance = Math.Clamp(value, MinDistanceMetres, MaxDistanceMetres);
    }

    /// <summary>Pitch in degrees above the local horizontal (the pose record's unit).</summary>
    public double PitchDegrees
    {
        get => _pitch * 180.0 / Math.PI;
        set => _pitch = Math.Clamp(value * Math.PI / 180.0, -1.5, 1.5);
    }

    /// <summary>Yaw in degrees around the local up (the pose record's unit; the zero is this head's own).</summary>
    public double YawDegrees
    {
        get => _yaw * 180.0 / Math.PI;
        set => _yaw = value * Math.PI / 180.0;
    }

    /// <summary>Sets the local up direction (the pad's ground normal in Godot world space).</summary>
    public void SetUp(Vector3 up)
    {
        if (up.LengthSquared() > 1e-12)
            _up = up.Normalized();
    }

    /// <summary>Positions the camera around the vessel. Call once per frame after the vessel and ground are posed.</summary>
    public void UpdateOrbit(Vector3 target)
    {
        if (_freeView is { } free)
        {
            GlobalPosition = free.Position;
            LookAt(free.Target, free.Up);
            return;
        }
        if (_fixedHorizontal is { } horizontal)
        {
            var fixedOffset = (horizontal * Math.Cos(_pitch) + _up * Math.Sin(_pitch)) * _distance;
            GlobalPosition = target + fixedOffset;
            LookAt(target, _up);
            return;
        }
        var frame = new Basis(new Quaternion(Vector3.Up, _up));
        var local = new Vector3(
            Math.Cos(_pitch) * Math.Sin(_yaw),
            Math.Sin(_pitch),
            Math.Cos(_pitch) * Math.Cos(_yaw));
        var offset = frame * local * _distance;
        GlobalPosition = target + offset;
        LookAt(target, _up);
    }

    /// <summary>False while the map view is shown (plan 269): the map camera takes the drag and the wheel.</summary>
    public bool InputEnabled { get; set; } = true;

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!InputEnabled)
        {
            _dragging = false;
            return;
        }
        switch (@event)
        {
            case InputEventMouseButton button when button.ButtonIndex == MouseButton.Left:
                _dragging = button.Pressed;
                break;
            case InputEventMouseButton wheel when wheel.Pressed && wheel.ButtonIndex == MouseButton.WheelUp:
                _distance = Math.Max(MinDistanceMetres, _distance * 0.9);
                break;
            case InputEventMouseButton wheel when wheel.Pressed && wheel.ButtonIndex == MouseButton.WheelDown:
                _distance = Math.Min(MaxDistanceMetres, _distance * 1.1);
                break;
            case InputEventMouseMotion motion when _dragging:
                _yaw -= motion.Relative.X * RadiansPerPixel;
                _pitch = Math.Clamp(_pitch + motion.Relative.Y * RadiansPerPixel, -1.5, 1.5);
                break;
        }
    }
}
