// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Orbits the vessel root. A drag with the right button (the Unity head's orbit button; the left one also works) rotates, the wheel zooms. "Up" is the local radial direction at the pad (the ground
/// normal), so the view stays upright over the planet's surface, not along the Godot world Y axis, which is the sim pole.
/// </summary>
public partial class OrbitCamera : Camera3D
{
    private const double DefaultMinDistance = 3.0;
    private const double DefaultMaxDistance = 2000.0;

    /// <summary>The closest the camera may come, in metres (the hub keeps its own, plan 273).</summary>
    public double MinDistanceMetres { get; set; } = DefaultMinDistance;

    /// <summary>The furthest the camera may go, in metres (the hub reaches the whole space centre, plan 273).</summary>
    public double MaxDistanceMetres { get; set; } = DefaultMaxDistance;

    private double _yaw = 0.7;
    private double _pitch = 0.25;
    private double _distance = 30.0;
    private Vector3 _up = Vector3.Up;
    private bool _dragLeft;
    private bool _dragRight;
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

    /// <summary>
    /// Turns the camera to a compass bearing from its target (plan 279; <see cref="CameraFramingRules"/> defines the bearing): the horizontal part of its offset
    /// points along <c>cos(b) north + sin(b) east</c>. <see cref="SetUp"/> must have been called with the site's up first.
    /// </summary>
    /// <param name="degrees">The bearing from the target to the camera, degrees clockwise from north.</param>
    /// <param name="north">Surface north, Godot world, unit length.</param>
    /// <param name="east">Surface east, Godot world, unit length.</param>
    public void SetBearing(double degrees, Vector3 north, Vector3 east)
    {
        var r = degrees * Math.PI / 180.0;
        var horizontal = Math.Cos(r) * north + Math.Sin(r) * east;
        var frame = SurfaceBasis();
        var sideways = frame * Vector3.Right;
        var forward = frame * Vector3.Back;
        _yaw = Math.Atan2(horizontal.Dot(sideways), horizontal.Dot(forward));
    }

    /// <summary>Plan 830: the camera's frame at the current up, tied to the surface (yaw 0 = camera north of the target), so the view does not turn as the body spins under the scene.</summary>
    private Basis SurfaceBasis()
    {
        var (right, back) = CameraFramingRules.SurfaceFrame(
            new Periapsis.Sim.Math.Vec3(_up.X, _up.Y, _up.Z), new Periapsis.Sim.Math.Vec3(0, 1, 0));
        return new Basis(
            new Vector3((float)right.X, (float)right.Y, (float)right.Z),
            _up,
            new Vector3((float)back.X, (float)back.Y, (float)back.Z));
    }

    /// <summary>True once the player turned or zoomed the camera since <see cref="ClearUserMoved"/> (the hub then stops reframing on its own).</summary>
    public bool UserMoved { get; private set; }

    /// <summary>Forgets that the player moved the camera.</summary>
    public void ClearUserMoved() => UserMoved = false;

    /// <summary>Puts the camera at a fixed world position looking at a target, for harness shots from far away (plan 261).</summary>
    public void SetFreeView(Vector3 position, Vector3 target, Vector3 up) => _freeView = (position, target, up);

    /// <summary>
    /// Plan 403: the pose of the first-person view (<c>Iva/IvaView</c>) in Godot world space; while set, <see cref="UpdateOrbit"/> places the camera there and the orbit is idle. The view
    /// sets it each frame and clears it on leaving.
    /// </summary>
    public Transform3D? FirstPersonPose { get; set; }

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

    /// <summary>The local up direction the orbit is upright about (the harness reads it).</summary>
    public Vector3 Up => _up;

    /// <summary>Sets the local up direction (the pad's ground normal in Godot world space).</summary>
    public void SetUp(Vector3 up)
    {
        if (up.LengthSquared() > 1e-12)
            _up = up.Normalized();
    }

    /// <summary>Plan 333: keeps the orbit out of the ground and buildings. Takes the target and the position the orbit wants (Godot world) and returns the position to use; null for none.</summary>
    public Func<Vector3, Vector3, Vector3>? Constrain { get; set; }

    /// <summary>Positions the camera around the vessel. Call once per frame after the vessel and ground are posed.</summary>
    public void UpdateOrbit(Vector3 target)
    {
        if (FirstPersonPose is { } firstPerson)
        {
            GlobalTransform = firstPerson;
            return;
        }
        if (_freeView is { } free)
        {
            // Plan 1662: the basis from the direction, not LookAt: LookAt refuses a target "equal" to the position within a tolerance relative to their size, so far from the scene
            // origin (a pack moon about 10^11 m away) a target 100 m ahead was refused and the camera kept its last turn (Hale's pictures looked into space).
            var look = free.Target - free.Position;
            GlobalTransform = look.LengthSquared() > 0
                ? new Transform3D(Basis.LookingAt(look, free.Up), free.Position)
                : new Transform3D(GlobalBasis, free.Position);
            return;
        }
        if (_fixedHorizontal is { } horizontal)
        {
            var fixedOffset = (horizontal * Math.Cos(_pitch) + _up * Math.Sin(_pitch)) * _distance;
            GlobalPosition = Constrain is null ? target + fixedOffset : Constrain(target, target + fixedOffset);
            LookAt(target, _up);
            return;
        }
        var frame = SurfaceBasis();
        var local =new Vector3(
            Math.Cos(_pitch) * Math.Sin(_yaw),
            Math.Sin(_pitch),
            Math.Cos(_pitch) * Math.Cos(_yaw));
        var offset = frame * local * _distance;
        GlobalPosition = Constrain is null ? target + offset : Constrain(target, target + offset);
        LookAt(target, _up);
    }

    /// <summary>Multiplies the distance by <paramref name="multiplier"/> inside the limits, as the zoom keys do (plan 308).</summary>
    public void ZoomBy(double multiplier)
    {
        _distance = Math.Clamp(_distance * multiplier, MinDistanceMetres, MaxDistanceMetres);
        UserMoved = true;
    }

    /// <summary>False while the map view is shown (plan 269): the map camera takes the drag and the wheel.</summary>
    public bool InputEnabled { get; set; } = true;

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!InputEnabled)
        {
            _dragLeft = false;
            _dragRight = false;
            return;
        }
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _dragLeft = button.Pressed;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } button:
                _dragRight = button.Pressed;
                break;
            case InputEventMouseButton wheel when wheel.Pressed && wheel.ButtonIndex == MouseButton.WheelUp:
                _distance = Math.Max(MinDistanceMetres, _distance * 0.9);
                UserMoved = true;
                break;
            case InputEventMouseButton wheel when wheel.Pressed && wheel.ButtonIndex == MouseButton.WheelDown:
                _distance = Math.Min(MaxDistanceMetres, _distance * 1.1);
                UserMoved = true;
                break;
            case InputEventMouseMotion motion when _dragLeft || _dragRight:
                _yaw = CameraFramingRules.YawAfterDrag(_yaw, motion.Relative.X);
                _pitch = CameraFramingRules.PitchAfterDrag(_pitch, motion.Relative.Y);
                UserMoved = true;
                break;
        }
    }
}
