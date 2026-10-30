// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The condensation collars of a craft crossing Mach 1 in thick air (plan 646, replacing plan 610's long cone): at most three short white rings of mist right behind
/// the craft's sharpest steps along the flow (<see cref="CraftFlowProfile.Collars"/>: a diameter step, a fairing shoulder), brief and only in the narrow transonic band
/// (<see cref="AeroFxRules"/>). One shared torus mesh and one material for all three; per frame a collar costs one transform, and the shader parameters are written only
/// when they changed. The look follows the Prandtl-Glauert photographs: a soft dense white disc that tears away downstream.
/// </summary>
public sealed class MachFxNodes
{
    /// <summary>False when <c>PERIAPSIS_MACH_FX=0</c> is set (the harness's "before" pictures).</summary>
    public static bool Enabled { get; set; } = System.Environment.GetEnvironmentVariable("PERIAPSIS_MACH_FX") != "0";

    /// <summary>Harness: <c>PERIAPSIS_MACH_FX_FORCE="cond:plasma:orange[:warmth]"</c> draws those levels whatever the flight is (read once).</summary>
    public static AeroFxLevels? Forced { get; } = ParseForced(System.Environment.GetEnvironmentVariable("PERIAPSIS_MACH_FX_FORCE"));

    private static AeroFxLevels? ParseForced(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Split(':') is not { Length: >= 3 } f)
            return null;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var warm = 1.0;
        if (f.Length > 3 && !double.TryParse(f[3], System.Globalization.NumberStyles.Float, ci, out warm))
            return null;
        return double.TryParse(f[0], System.Globalization.NumberStyles.Float, ci, out var c)
            && double.TryParse(f[1], System.Globalization.NumberStyles.Float, ci, out var p)
            && double.TryParse(f[2], System.Globalization.NumberStyles.Float, ci, out var o)
            ? new AeroFxLevels(c, p, o, warm) : null;
    }

    /// <summary>The collar shader: a soft white ring, denser where it faces the viewer, torn into streaks that stream aft, flickering a little.</summary>
    public const string Code = @"
shader_type spatial;
render_mode blend_mix, unshaded, cull_disabled, depth_draw_never, fog_disabled;

uniform float level = 0.0;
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
    // UV.x runs round the ellipsoid, UV.y from the front pole to the aft pole: a mist torn into streaks that stream aft, dense where it faces the viewer, soft at its edge.
    float n1 = ring_noise(vec2(UV.x * 18.0, UV.y * 6.0 - TIME * 2.2), 18.0);
    float n2 = ring_noise(vec2(UV.x * 36.0 + 7.0, UV.y * 12.0 - TIME * 4.0), 36.0);
    float cloud = 0.25 + 0.75 * smoothstep(0.15, 0.85, 0.6 * n1 + 0.4 * n2);
    float facing = abs(dot(normalize(NORMAL), normalize(VIEW)));
    float body = pow(clamp(facing, 0.0, 1.0), 1.6);
    float t = UV.y; // 0 at the narrow front rim (the step), 1 at the open aft rim
    // Fades to nothing at both rims (owner, 2026-10-29: the open aft rim was a hard edge).
    float aft = smoothstep(0.0, 0.15, t) * (1.0 - smoothstep(0.3, 1.0, t));
    float flick = 0.85 + 0.15 * sin(TIME * 11.0 + UV.x * 6.0);
    float a = level * body * cloud * flick * aft * 0.9;
    vec3 col = mix(vec3(0.80, 0.86, 0.95), vec3(1.0), body) * light;
    ALBEDO = col;
    ALPHA = clamp(a, 0.0, 1.0);
}
";

    private const int MaxCollars = 3;

    private readonly ShaderMaterial _material = new() { Shader = new Shader { Code = Code } };
    private readonly MeshInstance3D?[] _collars = new MeshInstance3D?[MaxCollars];
    private readonly Transform3D[] _local = new Transform3D[MaxCollars];
    private readonly int[] _shown = new int[MaxCollars];
    private int _profileVersion = -1;
    private int _count;
    private float _level;
    private float _lastLevel = -1f;
    private float _lastLight = -1f;
    private float _light = 1f;
    private Mesh? _mesh;

    /// <summary>The level last drawn after smoothing (harness).</summary>
    public AeroFxLevels Drawn => new(_level, 0, 0);

    /// <summary>How many collars are drawn now (harness).</summary>
    public int VisibleCount
    {
        get
        {
            var n = 0;
            for (var i = 0; i < MaxCollars; i++)
            {
                if (_collars[i] is { Visible: true })
                    n++;
            }
            return n;
        }
    }

    /// <summary>The scene's light on the effect (a night side dims it).</summary>
    public void SetLight(float level) => _light = Mathf.Clamp(0.35f + 0.65f * level, 0.35f, 1f);

    /// <summary>Removes the collars.</summary>
    public void Clear()
    {
        for (var i = 0; i < MaxCollars; i++)
        {
            _collars[i]?.QueueFree();
            _collars[i] = null;
        }
        _level = 0f;
        _lastLevel = -1f;
        _profileVersion = -1;
        _count = 0;
    }

    /// <summary>
    /// One frame. <paramref name="profile"/> is the craft's outline (kept up to date by the caller while any air effect is on), <paramref name="levels"/> the target look,
    /// <paramref name="realDelta"/> the frame time, for the smoothing.
    /// </summary>
    public void Step(VesselNodes vessel, CraftFlowProfile profile, bool hasFlow, AeroFxLevels levels, double realDelta)
    {
        var target = Enabled && hasFlow ? (float)levels.Condensation : 0f;
        var k = (float)Math.Clamp(realDelta * 9.0, 0.0, 1.0);
        _level += (target - _level) * k;
        if (_level <= 0.004f || !profile.Valid || profile.Collars.Count == 0)
        {
            Hide();
            return;
        }
        EnsureNodes(vessel);
        if (_profileVersion != profile.Version)
        {
            _profileVersion = profile.Version;
            Place(profile);
        }
        var root = vessel.Root.GlobalTransform;
        for (var i = 0; i < _count; i++)
        {
            if (_collars[i] is not { } node)
                continue;
            node.GlobalTransform = root * _local[i];
            if (!node.Visible)
                node.Visible = true;
        }
        for (var i = _count; i < MaxCollars; i++)
        {
            if (_collars[i] is { Visible: true } node)
                node.Visible = false;
        }
        // Writes only on change: a shader parameter write dirties the material.
        if (Math.Abs(_level - _lastLevel) > 0.004f)
        {
            _material.SetShaderParameter("level", _level);
            _lastLevel = _level;
        }
        if (Math.Abs(_light - _lastLight) > 0.004f)
        {
            _material.SetShaderParameter("light", _light);
            _lastLight = _light;
        }
    }

    private void Hide()
    {
        for (var i = 0; i < MaxCollars; i++)
        {
            if (_collars[i] is { Visible: true } node)
                node.Visible = false;
        }
    }

    /// <summary>How far downwind of its step a collar's centre sits, as a fraction of the collar's radius [H] (plan 757; owner: a modest offset, never off the body).</summary>
    public const float DownwindOffsetFraction = 0.25f;

    /// <summary>Harness: prints each collar's place when it is worked out.</summary>
    public static bool LogPlacement { get; set; } = System.Environment.GetEnvironmentVariable("PERIAPSIS_AEROFX_SCENE") is { Length: > 0 };

    /// <summary>Each collar in the vessel root's frame: just behind its step, as wide as the larger side plus a little, flat along the axis.</summary>
    private void Place(CraftFlowProfile profile)
    {
        _count = Math.Min(profile.Collars.Count, MaxCollars);
        var axis = profile.AxisLocal;
        var helper = Mathf.Abs(axis.Y) < 0.9f ? Vector3.Up : Vector3.Right;
        var x = helper.Cross(axis).Normalized();
        var z = x.Cross(axis).Normalized();
        for (var i = 0; i < _count; i++)
        {
            var step = profile.Collars[i];
            // The mesh is a unit bell (plan 735): y 0 to 1 aft along the flow, radius 0.2 to 1. A cone opening backwards from the step,
            // 1.5 radii wide at its mouth and only a few metres long whatever the craft's size (owner, 2026-10-29: 3.4 radii drew a plane's cone tens of metres long).
            var r = step.Radius;
            var length = Mathf.Clamp(1.2f * r, 1f, 3f);
            // Plan 757: centred on the craft's own cross-section at the step (not on the line through the front point along the flow, which leaves a craft whose
            // nose is off the flow), pushed a little downwind: the air bends the cone, never takes it off the body.
            var origin = axis * (profile.FrontLocal.Dot(axis) + step.U + DownwindOffsetFraction * r) + step.Centre;
            if (LogPlacement)
                GD.Print($"[machfx-place] i {i} U {step.U:F3} r {r:F3} origin {origin.X:F3} {origin.Y:F3} {origin.Z:F3} axis {axis.X:F4} {axis.Y:F4} {axis.Z:F4} front {profile.FrontLocal.X:F3} {profile.FrontLocal.Y:F3} {profile.FrontLocal.Z:F3}");
            _local[i] = new Transform3D(new Basis(x * (1.5f * r), axis * length, z * (1.5f * r)), origin);
        }
    }

    /// <summary>A thin-walled bell, open at both ends: along +Y from 0 (narrow rim, radius 0.2) to 1 (mouth, radius 1), flaring like a shock collar. UV.x round, UV.y along.</summary>
    private static ArrayMesh BuildBell()
    {
        const int around = 40, rings = 12;
        var verts = new Vector3[(around + 1) * (rings + 1)];
        var norms = new Vector3[verts.Length];
        var uvs = new Vector2[verts.Length];
        var idx = new System.Collections.Generic.List<int>();
        for (var j = 0; j <= rings; j++)
        {
            var t = j / (float)rings;
            var rad = 0.2f + 0.8f * Mathf.Pow(t, 0.85f);
            for (var i = 0; i <= around; i++)
            {
                var a = i / (float)around * Mathf.Tau;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var k = j * (around + 1) + i;
                verts[k] = new Vector3(dir.X * rad, t, dir.Z * rad);
                norms[k] = new Vector3(dir.X, -0.4f, dir.Z).Normalized();
                uvs[k] = new Vector2(i / (float)around, t);
            }
        }
        for (var j = 0; j < rings; j++)
        {
            for (var i = 0; i < around; i++)
            {
                var a = j * (around + 1) + i;
                var b = a + around + 1;
                idx.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private void EnsureNodes(VesselNodes vessel)
    {
        var parent = vessel.Root.GetParent();
        if (parent is null)
            return;
        _mesh ??= BuildBell();
        for (var i = 0; i < MaxCollars; i++)
        {
            if (_collars[i] is { } existing && GodotObject.IsInstanceValid(existing) && ReferenceEquals(existing.GetParent(), parent))
                continue;
            _collars[i]?.QueueFree();
            _collars[i] = new MeshInstance3D
            {
                Name = "MachCollar" + i,
                TopLevel = true,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = _material,
                ExtraCullMargin = 20f,
                Visible = false,
                Mesh = _mesh,
            };
            parent.AddChild(_collars[i]);
            _lastLevel = _lastLight = -1f;
            _profileVersion = -1;
        }
    }
}
