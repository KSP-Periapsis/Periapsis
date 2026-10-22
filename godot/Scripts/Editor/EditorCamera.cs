// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// The vessel editor's camera (plan 274): orbits a target point. Right-drag orbits, middle-drag (or Shift and right-drag) pans, the wheel zooms, Page Up and
/// Page Down raise and lower the target, and <see cref="CentreOn"/> moves the target to a point (a double click on a part). It sees only the editor's own visual
/// layer (<see cref="EditorPartModels.EditorLayer"/>), so the space centre drawn behind the editor never shows, and carries its own environment.
/// <see cref="SetFreeView"/> pins it to a position and target for the harness's shots and aimed rays.
/// </summary>
public sealed partial class EditorCamera : Camera3D
{
    private const double RadiansPerPixel = 0.005;
    private const double PanPerPixelPerMetre = 0.0012;
    private const double HeightStepMetres = 0.5;
    private double _minDistance = 1.0;
    private double _maxDistance = 200.0;
    private double _minHeight = double.NegativeInfinity;
    private double _maxHeight = double.PositiveInfinity;

    private double _yaw = -0.5;
    private double _pitch = 0.2;
    private double _distance = 14.0;
    private Vector3 _target = Vector3.Zero;
    private bool _orbiting;
    private bool _panning;
    private (Vector3 Position, Vector3 Target)? _free;

    /// <summary>False while a window is open over the editor.</summary>
    public bool InputEnabled { get; set; } = true;

    /// <summary>The point the camera looks at (Godot world).</summary>
    public Vector3 Target
    {
        get => _target;
        set
        {
            _target = value;
            ClampTarget();
        }
    }

    /// <summary>Distance from the target in metres.</summary>
    public double Distance
    {
        get => _distance;
        set => _distance = Math.Clamp(value, _minDistance, _maxDistance);
    }

    /// <summary>Yaw in degrees about the world's up.</summary>
    public double YawDegrees
    {
        get => _yaw * 180.0 / Math.PI;
        set => _yaw = value * Math.PI / 180.0;
    }

    /// <summary>Pitch in degrees above the horizontal.</summary>
    public double PitchDegrees
    {
        get => _pitch * 180.0 / Math.PI;
        set => _pitch = Math.Clamp(value * Math.PI / 180.0, -1.5, 1.5);
    }

    /// <summary>The nearest and farthest the camera may be from its target, in metres.</summary>
    public (double Min, double Max) DistanceLimits => (_minDistance, _maxDistance);

    /// <summary>The lowest and highest the orbit target may be, in metres above the floor (infinite until a room is framed).</summary>
    public (double Min, double Max) HeightLimits => (_minHeight, _maxHeight);

    /// <summary>
    /// Frames a room (plan 276): the shared layout's start pitch, distance limits, distance, orbit target height and the vertical range the target may move through. The target
    /// keeps its horizontal place; its height becomes the frame's. The camera cannot then be taken out of the room's height range or nearer or farther than the building allows.
    /// </summary>
    public void FrameRoom(Periapsis.Data.Scene.EditorCameraFrame frame)
    {
        _pitch = Math.Clamp(frame.PitchDegrees * Math.PI / 180.0, -1.5, 1.5);
        _minDistance = frame.MinDistance;
        _maxDistance = frame.MaxDistance;
        _minHeight = frame.MinOrbitY;
        _maxHeight = frame.MaxOrbitY;
        Distance = frame.Distance;
        _target = new Vector3(_target.X, frame.OrbitCentreY, _target.Z);
        ClampTarget();
    }

    private void ClampTarget() => _target = new Vector3(_target.X, Math.Clamp(_target.Y, _minHeight, _maxHeight), _target.Z);

    /// <summary>Moves the target to <paramref name="point"/> (kept inside the room's height range).</summary>
    public void CentreOn(Vector3 point)
    {
        _target = point;
        ClampTarget();
    }

    /// <summary>Pins the camera to a position looking at a target (harness shots).</summary>
    public void SetFreeView(Vector3 position, Vector3 target) => _free = (position, target);

    /// <summary>Returns to the orbit.</summary>
    public void ClearFreeView() => _free = null;

    /// <summary>The interior's ambient light (plan 318, the shared <see cref="Periapsis.Data.Scene.EditorLightRules"/> constants): the hall's baked bounce light that the realtime lights do not carry.</summary>
    public void UseInteriorAmbient()
    {
        var (r, g, b) = Periapsis.Data.Scene.EditorLightRules.AmbientColour;
        Environment!.AmbientLightColor = new Color((float)r, (float)g, (float)b);
        Environment.AmbientLightEnergy = (float)Periapsis.Data.Scene.EditorLightRules.AmbientEnergy;
        // Plan 480: the sky is only the picture through the doors. Left as the reflection source it painted every shiny part blue (a day sky overhead), inside a hall that is lit by its own lamps.
        Environment.ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled;
    }

    public override void _Ready()
    {
        Near = 0.05f;
        Far = 2000f;
        Fov = 50f;
        CullMask = EditorPartModels.EditorLayer;
        Environment = new Godot.Environment
        {
            // Plan 409: through the open doors and windows the player sees a day sky and a far ground line, not a flat colour. The editor has no clock or sun of its own, so it is a fixed daytime sky
            // (the hub's noon look: a saturated blue overhead, a pale haze at the horizon); the ambient light stays the flat colour plan 383 tuned, the sky is only drawn as the background.
            BackgroundMode = System.Environment.GetEnvironmentVariable("PERIAPSIS_EDITOR_SKY") == "off" ? Godot.Environment.BGMode.Color : Godot.Environment.BGMode.Sky, // the harness's before pictures
            BackgroundColor = new Color(0.10f, 0.12f, 0.15f),
            Sky = new Sky
            {
                SkyMaterial = new ProceduralSkyMaterial
                {
                    SkyTopColor = new Color(0.20f, 0.42f, 0.82f),
                    SkyHorizonColor = new Color(0.66f, 0.79f, 0.93f),
                    SkyCurve = 0.18f,
                    GroundHorizonColor = new Color(0.58f, 0.64f, 0.66f),
                    GroundBottomColor = new Color(0.30f, 0.36f, 0.28f),
                    GroundCurve = 0.04f,
                    SunAngleMax = 0f,
                },
                RadianceSize = Sky.RadianceSizeEnum.Size32,
            },
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.62f, 0.66f, 0.72f),
            AmbientLightEnergy = 0.7f,
        };
    }

    public override void _Process(double delta)
    {
        using var _ = Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ed.camera");
        Pose();
    }

    /// <summary>Places the camera for this frame.</summary>
    public void Pose()
    {
        if (_free is { } free)
        {
            GlobalPosition = free.Position;
            LookAt(free.Target, Vector3.Up);
            return;
        }
        var offset = new Vector3(
            Math.Cos(_pitch) * Math.Sin(_yaw),
            Math.Sin(_pitch),
            Math.Cos(_pitch) * Math.Cos(_yaw)) * _distance;
        GlobalPosition = _target + offset;
        LookAt(_target, Vector3.Up);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!InputEnabled)
        {
            _orbiting = _panning = false;
            return;
        }
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right } right:
                _orbiting = right.Pressed;
                _panning = right.Pressed && right.ShiftPressed;
                if (_panning)
                    _orbiting = false;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle } middle:
                _panning = middle.Pressed;
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                Distance = _distance * 0.9;
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                Distance = _distance * 1.1;
                break;
            case InputEventMouseMotion motion when _orbiting:
                _yaw -= motion.Relative.X * RadiansPerPixel;
                _pitch = Math.Clamp(_pitch + motion.Relative.Y * RadiansPerPixel, -1.5, 1.5);
                break;
            case InputEventMouseMotion motion when _panning:
                var step = _distance * PanPerPixelPerMetre;
                _target += (-GlobalBasis.X * motion.Relative.X + GlobalBasis.Y * motion.Relative.Y) * step;
                ClampTarget();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Pageup }:
                _target += Vector3.Up * HeightStepMetres;
                ClampTarget();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Pagedown }:
                _target -= Vector3.Up * HeightStepMetres;
                ClampTarget();
                break;
        }
    }
}
