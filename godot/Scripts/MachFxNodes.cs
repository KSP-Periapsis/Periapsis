// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The condensation streaks and shock sheath round a craft in fast air (plan 610): ONE flow-aligned open cone per vessel, drawn with one additive shader
/// (<see cref="Code"/>), apex at the nose and opening towards the wake. White streaks round Mach 1 in thick air, turning orange as the
/// Mach number climbs (the levels are <see cref="AeroFxRules"/>, from the install's <c>aeroFX*</c> keys). Per frame it costs one transform and three shader
/// parameters written only when they changed; the part-by-part glow is the heat tint (<see cref="PartHeatNodes"/>), which this does not repeat.
/// </summary>
public sealed class MachFxNodes
{
    /// <summary>False when <c>PERIAPSIS_MACH_FX=0</c> is set (the harness's "before" pictures).</summary>
    public static bool Enabled { get; set; } = System.Environment.GetEnvironmentVariable("PERIAPSIS_MACH_FX") != "0";

    /// <summary>Harness: <c>PERIAPSIS_MACH_FX_FORCE="cond:plasma:orange"</c> draws those levels whatever the flight is (read once).</summary>
    public static AeroFxLevels? Forced { get; } = ParseForced(System.Environment.GetEnvironmentVariable("PERIAPSIS_MACH_FX_FORCE"));

    private static AeroFxLevels? ParseForced(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Split(':') is not { Length: 3 } f)
            return null;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        return double.TryParse(f[0], System.Globalization.NumberStyles.Float, ci, out var c)
            && double.TryParse(f[1], System.Globalization.NumberStyles.Float, ci, out var p)
            && double.TryParse(f[2], System.Globalization.NumberStyles.Float, ci, out var o)
            ? new AeroFxLevels(c, p, o) : null;
    }

    /// <summary>The shader: streaks scrolling along the cone, brighter at the rim, fading at the nose and far in the wake.</summary>
    public const string Code = @"
shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, fog_disabled;

uniform float cond = 0.0;
uniform float plasma = 0.0;
uniform float orange = 0.0;
uniform float light = 1.0;

float hash(vec2 p) {
    p = mod(p, 61.0);
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float ring_noise(vec2 p, float per) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    float x0 = mod(i.x, per);
    float x1 = mod(i.x + 1.0, per);
    return mix(mix(hash(vec2(x0, i.y)), hash(vec2(x1, i.y)), u.x),
               mix(hash(vec2(x0, i.y + 1.0)), hash(vec2(x1, i.y + 1.0)), u.x), u.y);
}

void fragment() {
    float along = clamp(UV.y, 0.0, 1.0);
    float n1 = ring_noise(vec2(UV.x * 24.0, along * 2.2 - TIME * 7.0), 24.0);
    float n2 = ring_noise(vec2(UV.x * 48.0 + 5.0, along * 5.0 - TIME * 11.0), 48.0);
    float streak = smoothstep(0.45, 0.95, 0.65 * n1 + 0.35 * n2);
    float rim = 1.0 - abs(dot(normalize(NORMAL), normalize(VIEW)));
    rim = 0.35 + 0.65 * pow(clamp(rim, 0.0, 1.0), 1.4);
    float profile = smoothstep(0.0, 0.1, along) * (1.0 - smoothstep(0.45, 1.0, along));
    vec3 white = vec3(0.90, 0.95, 1.0);
    vec3 hot = vec3(1.0, 0.42, 0.10);
    vec3 col = mix(white, hot, orange);
    float white_part = cond * (0.25 + 0.75 * streak);
    float hot_part = plasma * (0.55 + 0.45 * streak) * (1.0 - 0.5 * along);
    float a = (white_part + hot_part) * profile * rim * 1.3;
    // The plasma core is a little yellower than its rim.
    col = mix(col, vec3(1.0, 0.78, 0.35), 0.35 * plasma * (1.0 - along));
    ALBEDO = col * a * light;
    ALPHA = clamp(a, 0.0, 1.0);
}
";

    private readonly ShaderMaterial _material = new() { Shader = new Shader { Code = Code } };
    private MeshInstance3D? _cone;
    private float _cond;
    private float _plasma;
    private float _orange;
    private float _lastCond = -1f;
    private float _lastPlasma = -1f;
    private float _lastOrange = -1f;
    private float _lastLight = -1f;
    private float _light = 1f;
    private float _radius = 2f;
    private int _radiusPartCount = -1;
    private int _radiusAge;

    /// <summary>The levels last drawn after smoothing (harness).</summary>
    public AeroFxLevels Drawn => new(_cond, _plasma, _orange);

    /// <summary>The cone's world transform last set (harness).</summary>
    public Transform3D ConeTransform => _cone?.GlobalTransform ?? Transform3D.Identity;

    /// <summary>True while the cone is drawn.</summary>
    public bool Visible => _cone is { Visible: true };

    /// <summary>Harness: the radius the cone is sized by, metres.</summary>
    public float Radius => _radius;

    /// <summary>The scene's light on the effect (a night side dims it).</summary>
    public void SetLight(float level) => _light = Mathf.Clamp(0.35f + 0.65f * level, 0.35f, 1f);

    /// <summary>Removes the cone.</summary>
    public void Clear()
    {
        _cone?.QueueFree();
        _cone = null;
        _cond = _plasma = _orange = 0f;
        _lastCond = _lastPlasma = _lastOrange = -1f;
    }

    /// <summary>
    /// One frame. <paramref name="airflowWorld"/> is the direction the air moves past the craft (the craft's nose is against it); <paramref name="levels"/> the target look;
    /// <paramref name="realDelta"/> the frame time, for the smoothing.
    /// </summary>
    public void Step(VesselNodes vessel, Vector3? airflowWorld, AeroFxLevels levels, double realDelta)
    {
        if (!Enabled || airflowWorld is not { } flowRaw || flowRaw.LengthSquared() < 1e-6f)
            levels = default;
        var k = (float)Math.Clamp(realDelta * 6.0, 0.0, 1.0);
        _cond += ((float)levels.Condensation - _cond) * k;
        _plasma += ((float)levels.Plasma - _plasma) * k;
        _orange += ((float)levels.Orange - _orange) * k;
        var on = _cond > 0.004f || _plasma > 0.004f;
        if (!on)
        {
            if (_cone is { Visible: true })
                _cone.Visible = false;
            return;
        }
        var flow = airflowWorld!.Value.Normalized();
        EnsureCone(vessel);
        if (_cone is not { } cone)
            return;
        RefreshRadius(vessel);
        // Plasma makes the sheath blunter and closer round the craft; the white streaks stream longer behind it.
        var blunt = Mathf.Clamp(_plasma, 0f, 1f);
        var length = _radius * (3.0f - 1.0f * blunt);
        var width = _radius * (0.7f + 0.6f * blunt);
        var y = -flow;
        var helper = Mathf.Abs(y.Y) < 0.9f ? Vector3.Up : Vector3.Right;
        var x = helper.Cross(y).Normalized();
        var z = x.Cross(y).Normalized();
        var apex = vessel.Root.GlobalPosition + y * (_radius * 0.9f);
        var centre = apex - y * (length * 0.5f);
        cone.GlobalTransform = new Transform3D(new Basis(x * width, y * length, z * width), centre);
        if (!cone.Visible)
            cone.Visible = true;
        // Writes only on change: a shader parameter write dirties the material.
        if (Math.Abs(_cond - _lastCond) > 0.004f)
        {
            _material.SetShaderParameter("cond", _cond);
            _lastCond = _cond;
        }
        if (Math.Abs(_plasma - _lastPlasma) > 0.004f)
        {
            _material.SetShaderParameter("plasma", _plasma);
            _lastPlasma = _plasma;
        }
        if (Math.Abs(_orange - _lastOrange) > 0.004f)
        {
            _material.SetShaderParameter("orange", _orange);
            _lastOrange = _orange;
        }
        if (Math.Abs(_light - _lastLight) > 0.004f)
        {
            _material.SetShaderParameter("light", _light);
            _lastLight = _light;
        }
    }

    private void EnsureCone(VesselNodes vessel)
    {
        var parent = vessel.Root.GetParent();
        if (parent is null)
            return;
        if (_cone is { } existing && GodotObject.IsInstanceValid(existing) && ReferenceEquals(existing.GetParent(), parent))
            return;
        _cone?.QueueFree();
        _cone = new MeshInstance3D
        {
            Name = "MachFx",
            TopLevel = true,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = _material,
            ExtraCullMargin = 200f,
            Visible = false,
            Mesh = new CylinderMesh { TopRadius = 0f, BottomRadius = 1f, Height = 1f, RadialSegments = 32, Rings = 1, CapTop = false, CapBottom = false },
        };
        parent.AddChild(_cone);
        _lastCond = _lastPlasma = _lastOrange = _lastLight = -1f;
    }

    /// <summary>The craft's size for the cone: the farthest part from the pivot plus a margin, found again when the part count changes and every couple of seconds.</summary>
    private void RefreshRadius(VesselNodes vessel)
    {
        var parts = vessel.PartNodes;
        if (parts.Count == _radiusPartCount && ++_radiusAge < 120)
            return;
        _radiusPartCount = parts.Count;
        _radiusAge = 0;
        var centre = vessel.Root.GlobalPosition;
        var far = 0.0;
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i] is { Visible: true } node)
                far = Math.Max(far, (double)centre.DistanceSquaredTo(node.GlobalPosition));
        }
        _radius = (float)Math.Clamp(Math.Sqrt(far) + 1.0, 1.5, 80.0);
    }
}
