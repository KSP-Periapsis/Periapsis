// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Re-entry plasma (plan 646): the glowing sheet of air in front of and along a craft, drawn from the craft's outline (<see cref="CraftFlowProfile"/>) with a handful of
/// additive meshes that share one parent, so a frame costs one transform write and the shader parameters that changed:
/// <list type="bullet">
/// <item><description>a curved <b>shock shell</b> standing off ahead of the windward face and hugging the body behind it (the outer layer, violet in thin air and orange lower down), and a thin bright blue-white layer on the hull (the inner one), both lathed from the outline in the vertex shader (the radius by step is a 32 x 1 texture), streaked and flowing aft;</description></item>
/// <item><description>a <b>wake</b> tube behind the craft that narrows and fades;</description></item>
/// <item><description>eight <b>rim streamers</b> (one per sector) that curl off the shell's rim, stronger where a sector reaches out (a fin, a flap);</description></item>
/// <item><description>seen from far away (a camera many craft lengths off, the map's close views) a blue-white point at the head and a long amber trail, sized by the distance so they stay a few pixels wide;</description></item>
/// <item><description><see cref="PlasmaSparks"/>, shed by an ablating heat shield at a rate from its actual ablation.</description></item>
/// </list>
/// The strength is <see cref="AeroFxLevels.Plasma"/> (the install's <c>aeroFX*</c> keys), the colour <see cref="AeroFxLevels.Warmth"/> (air density). <see cref="Intensity"/> is the
/// value a plasma-blackout option reads.
/// </summary>
public sealed class PlasmaFxNodes
{
    /// <summary>False when <c>PERIAPSIS_PLASMA_FX=0</c> is set (the harness's "before" pictures).</summary>
    public static bool Enabled { get; set; } = System.Environment.GetEnvironmentVariable("PERIAPSIS_PLASMA_FX") != "0";

    /// <summary>Harness: <c>PERIAPSIS_PLASMA_SPARKS=&lt;units per second&gt;</c> sheds sparks as if a shield ablated at that rate (read once).</summary>
    public static double ForcedSparkRate { get; } = double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_PLASMA_SPARKS"),
        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : -1.0;

    private const string Common = @"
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

// The light a glowing layer adds: the colour deepened, and the brightest parts pushed towards yellow-white (an additive layer's alpha multiplies its colour, so a is applied once here).
vec3 heat(vec3 col, float a) {
    vec3 c = pow(col, vec3(1.45)) * a;
    c += vec3(1.0, 0.78, 0.45) * max(a - 0.9, 0.0) * 0.6;
    return c;
}
";

    /// <summary>The shell shader: a lathe of the outline in the vertex stage, streaks flowing aft and a bright bow in the fragment stage.</summary>
    public const string ShellCode = @"
shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, fog_disabled;

uniform sampler2D prof : filter_linear, repeat_disable;
uniform float len = 4.0;
uniform float bow = 1.0;
uniform float stand = 0.15;
uniform float pad_rel = 0.03;
uniform float pad_abs = 0.05;
uniform float tail = 0.0;
uniform float level = 0.0;
uniform float warmth = 1.0;
uniform float rim_mix = 0.5;
uniform float core = 0.0;
uniform float gain = 1.0;
uniform float light = 1.0;

varying float v_frac;
varying float v_bow;
" + Common + @"
float rprof(float u) {
    float t = clamp(u / max(len, 0.01), 0.0, 1.0);
    return textureLod(prof, vec2((t * 31.0 + 0.5) / 32.0, 0.5), 0.0).r;
}

float shell_r(float up) {
    float hb = 0.7 * bow + 0.001;
    float rb = (bow * (1.0 + pad_rel) + pad_abs) * sqrt(clamp((up + stand) / (stand + hb), 0.0, 1.0));
    float rp = up >= 0.0 ? (rprof(up) * (1.0 + pad_rel) + pad_abs) * smoothstep(0.0, hb, up) : 0.0;
    float r = max(rb, rp);
    r *= 1.0 - 0.55 * smoothstep(len, len + max(tail, 0.01), up);
    return r;
}

void vertex() {
    float ang = UV.x * 6.2831853;
    float total = len + tail + stand;
    float up = UV.y * total - stand;
    float r = shell_r(up);
    float h = total / 64.0;
    float dr = (shell_r(up + h) - shell_r(up - h)) / (2.0 * h);
    float c = cos(ang);
    float s = sin(ang);
    VERTEX = vec3(c * r, up, s * r);
    NORMAL = normalize(vec3(c, -dr, s));
    v_frac = clamp(up / max(len + tail, 0.01), 0.0, 1.0);
    v_bow = exp(-max(up, 0.0) / (bow * 1.4 + 0.3));
}

void fragment() {
    float n1 = ring_noise(vec2(UV.x * 36.0, UV.y * 7.0 - TIME * 5.0), 36.0);
    float n2 = ring_noise(vec2(UV.x * 72.0 + 3.0, UV.y * 15.0 - TIME * 9.0), 72.0);
    float streak = 0.5 + 0.5 * (0.6 * n1 + 0.4 * n2);
    float nv = abs(dot(normalize(NORMAL), normalize(VIEW)));
    float rim = pow(1.0 - clamp(nv, 0.0, 1.0), 1.5);
    float shape = max(mix(1.0, 0.15 + 1.9 * rim, rim_mix), 0.0);
    float along = mix(1.0, 0.28, smoothstep(0.0, 1.0, v_frac));
    float bright = (0.45 + 2.4 * v_bow) * along * streak * shape;
    vec3 violet = vec3(0.55, 0.36, 1.0);
    vec3 orange = vec3(1.0, 0.40, 0.07);
    vec3 amber = vec3(1.0, 0.52, 0.10);
    vec3 base = mix(violet, orange, warmth);
    base = mix(base, amber, smoothstep(0.1, 1.0, v_frac) * 0.6);
    vec3 hot = mix(vec3(0.45, 0.62, 1.0), vec3(1.0, 0.90, 0.78), v_bow * (0.1 + 0.3 * warmth));
    vec3 col = mix(base, hot, core * (0.45 + 0.55 * v_bow));
    float a = level * gain * bright;
    float al = clamp(a, 0.0, 1.0);
    ALBEDO = heat(col, a) * light / max(al, 0.02);
    ALPHA = al;
}
";

    /// <summary>The wake shader: a tube behind the craft that narrows to a thread, streaked along the flow.</summary>
    public const string WakeCode = @"
shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, fog_disabled;

uniform float len = 4.0;
uniform float wake_len = 8.0;
uniform float tail_r = 1.0;
uniform float level = 0.0;
uniform float warmth = 1.0;
uniform float light = 1.0;

varying float v_v;
" + Common + @"
void vertex() {
    float ang = UV.x * 6.2831853;
    float v = UV.y;
    float shrink = 1.0 - 0.93 * pow(v, 0.5);
    float wob = 0.10 * v * sin(ang * 3.0 + TIME * 4.0 + v * 7.0);
    float r = tail_r * 1.05 * shrink * (1.0 + wob);
    VERTEX = vec3(cos(ang) * r, len + v * wake_len, sin(ang) * r);
    NORMAL = normalize(vec3(cos(ang), 0.5, sin(ang)));
    v_v = v;
}

void fragment() {
    float n1 = ring_noise(vec2(UV.x * 18.0, UV.y * 5.0 - TIME * 6.0), 18.0);
    float n2 = ring_noise(vec2(UV.x * 36.0 + 9.0, UV.y * 11.0 - TIME * 10.0), 36.0);
    float streak = smoothstep(0.2, 0.95, 0.6 * n1 + 0.4 * n2);
    float nv = abs(dot(normalize(NORMAL), normalize(VIEW)));
    float soft = 0.35 + 0.65 * pow(clamp(nv, 0.0, 1.0), 0.6);
    float fade = pow(1.0 - v_v, 1.4) * smoothstep(0.0, 0.18, v_v);
    vec3 violet = vec3(0.55, 0.36, 1.0);
    vec3 orange = vec3(1.0, 0.50, 0.13);
    vec3 col = mix(mix(violet, orange, warmth), vec3(1.0, 0.62, 0.18), smoothstep(0.0, 0.8, v_v) * 0.7);
    col = mix(col, vec3(0.9, 0.9, 1.0), 0.25 * (1.0 - v_v) * (1.0 - warmth));
    float a = level * fade * soft * (0.2 + 0.8 * streak) * 1.5;
    float al = clamp(a, 0.0, 1.0);
    ALBEDO = heat(col, a) * light / max(al, 0.02);
    ALPHA = al;
}
";

    /// <summary>The rim streamer shader: a ribbon (width across, length along the flow) that curls outward from its start, per instance strength in the custom data.</summary>
    public const string StreamerCode = @"
shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, fog_disabled;

uniform float level = 0.0;
uniform float warmth = 1.0;
uniform float light = 1.0;

varying float v_w;
varying float v_ph;
" + Common + @"
void vertex() {
    float v = UV.y;
    float x = (UV.x - 0.5) * (1.0 - 0.75 * v);
    float z = 1.0 - exp(-3.4 * v);
    VERTEX = vec3(x, v, z);
    NORMAL = vec3(0.0, 0.0, 1.0);
    v_w = INSTANCE_CUSTOM.x;
    v_ph = INSTANCE_CUSTOM.y;
}

void fragment() {
    float across = abs(UV.x - 0.5) * 2.0;
    float edge = 1.0 - across * across;
    float n = ring_noise(vec2(UV.x * 5.0 + v_ph * 17.0, UV.y * 4.0 - TIME * 5.5), 1000.0);
    float fade = pow(1.0 - UV.y, 1.15) * smoothstep(0.0, 0.05, UV.y + 0.03);
    vec3 violet = vec3(0.60, 0.50, 1.0);
    vec3 orange = vec3(1.0, 0.55, 0.16);
    vec3 col = mix(vec3(0.50, 0.58, 1.0), mix(violet, orange, warmth), smoothstep(0.0, 0.75, UV.y));
    float a = level * v_w * edge * fade * (0.45 + 0.55 * n) * 2.4;
    float al = clamp(a, 0.0, 1.0);
    ALBEDO = heat(col, a) * light / max(al, 0.02);
    ALPHA = al;
}
";

    /// <summary>The distant head: a billboard point with a soft halo and a faint cross.</summary>
    public const string GlintCode = @"
shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, fog_disabled;

uniform float level = 0.0;
uniform float warmth = 1.0;

void vertex() {
    MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
    MODELVIEW_MATRIX = MODELVIEW_MATRIX * mat4(vec4(length(MODEL_MATRIX[0].xyz), 0.0, 0.0, 0.0), vec4(0.0, length(MODEL_MATRIX[1].xyz), 0.0, 0.0), vec4(0.0, 0.0, length(MODEL_MATRIX[2].xyz), 0.0), vec4(0.0, 0.0, 0.0, 1.0));
}

void fragment() {
    vec2 p = (UV - 0.5) * 2.0;
    float d = length(p);
    float core = exp(-d * d * 36.0);
    float halo = exp(-d * d * 8.0) * 0.6;
    float cross_ = exp(-abs(p.x) * 38.0) * exp(-abs(p.y) * 2.6) + exp(-abs(p.y) * 38.0) * exp(-abs(p.x) * 2.6);
    float edge = 1.0 - smoothstep(0.85, 1.0, d);
    vec3 col = mix(vec3(0.62, 0.74, 1.0), vec3(1.0, 0.97, 0.9), core);
    col = mix(col, vec3(1.0, 0.8, 0.5), 0.25 * warmth);
    float a = (core * 1.6 + halo + cross_ * 0.45) * edge * level;
    float al = clamp(a, 0.0, 1.0);
    ALBEDO = col * a / max(al, 0.02);
    ALPHA = al;
}
";

    /// <summary>The distant trail: a long streak from the head, blue-white then amber, thinning away.</summary>
    public const string TrailCode = @"
shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, fog_disabled;

uniform float level = 0.0;
uniform float warmth = 1.0;
" + Common + @"
void fragment() {
    float across = abs(UV.x - 0.5) * 2.0;
    float body = exp(-across * across * 6.0);
    float v = UV.y;
    float n = ring_noise(vec2(UV.x * 3.0, v * 28.0 - TIME * 9.0), 1000.0);
    float fade = pow(1.0 - v, 1.6) * smoothstep(0.0, 0.02, v + 0.015);
    vec3 col = mix(vec3(0.92, 0.95, 1.0), mix(vec3(0.75, 0.55, 1.0), vec3(1.0, 0.56, 0.14), warmth), smoothstep(0.0, 0.3, v));
    float a = level * body * fade * (0.55 + 0.45 * n) * 1.6;
    float al = clamp(a, 0.0, 1.0);
    ALBEDO = heat(col, a) / max(al, 0.02);
    ALPHA = al;
}
";

    private const int Rings = 48;
    private const int Segments = 48;

    private readonly ShaderMaterial _outerMat = new() { Shader = new Shader { Code = ShellCode } };
    private readonly ShaderMaterial _innerMat = new() { Shader = new Shader { Code = ShellCode } };
    private readonly ShaderMaterial _hazeMat = new() { Shader = new Shader { Code = ShellCode } };
    private readonly ShaderMaterial _wakeMat = new() { Shader = new Shader { Code = WakeCode } };
    private readonly ShaderMaterial _streamMat = new() { Shader = new Shader { Code = StreamerCode } };
    private readonly ShaderMaterial _glintMat = new() { Shader = new Shader { Code = GlintCode } };
    private readonly ShaderMaterial _trailMat = new() { Shader = new Shader { Code = TrailCode } };
    private readonly PlasmaSparks _sparks = new();
    private readonly Image _profImage = Image.CreateEmpty(CraftFlowProfile.Bins, 1, false, Image.Format.Rh);
    private ImageTexture? _profTex;
    private Node3D? _group;
    private MeshInstance3D? _outer;
    private MeshInstance3D? _inner;
    private MeshInstance3D? _haze;
    private MeshInstance3D? _wake;
    private MultiMeshInstance3D? _streamers;
    private MeshInstance3D? _glint;
    private MeshInstance3D? _trail;
    private ArrayMesh? _lathe;
    private ArrayMesh? _ribbon;
    private int _profileVersion = -1;
    private float _level;
    private float _warmth = 1f;
    private float _lastLevel = -1f;
    private float _lastWarmth = -1f;
    private float _lastLight = -1f;
    private float _lastFar = -1f;
    private float _light = 1f;
    private float _maxRadius = 1f;
    private bool _shown;
    private readonly Dictionary<string, double> _lastAblator = new(StringComparer.Ordinal);
    private double _rateClock;
    private double _rateSimClock;
    private double _sparkRate;
    private string? _sparkPart;

    /// <summary>The plasma strength drawn now, 0..1 (smoothed): the value a plasma-blackout option reads (plan 646).</summary>
    public float Intensity => _level;

    /// <summary>The colour mix drawn now: 0 violet, 1 orange (smoothed).</summary>
    public float Warmth => _warmth;

    /// <summary>True while the sheath is drawn.</summary>
    public bool Visible => _group is { Visible: true };

    /// <summary>The ablation rate the sparks follow now, resource units per second of game time (harness).</summary>
    public double SparkRate => _sparkRate;

    /// <summary>Sparks alive now (harness).</summary>
    public int SparkCount => _sparks.Alive;

    /// <summary>The scene's light on the effect (a night side keeps it a little dimmer).</summary>
    public void SetLight(float level) => _light = Mathf.Clamp(0.55f + 0.45f * level, 0.55f, 1f);

    /// <summary>Removes everything.</summary>
    public void Clear()
    {
        _group?.QueueFree();
        _group = null;
        _outer = _inner = _haze = _wake = null;
        _streamers = null;
        _glint?.QueueFree();
        _trail?.QueueFree();
        _glint = _trail = null;
        _sparks.Clear();
        _level = 0f;
        _lastLevel = _lastWarmth = _lastLight = _lastFar = -1f;
        _profileVersion = -1;
        _shown = false;
        _lastAblator.Clear();
    }

    /// <summary>
    /// One frame. <paramref name="profile"/> is the outline (the caller keeps it current), <paramref name="flowWorld"/> the way the air moves past the craft, <paramref name="levels"/>
    /// the target look, <paramref name="camera"/> for the far view, <paramref name="readouts"/> the thermal readouts (for the ablation
    /// rate), <paramref name="airspeed"/> metres per second, <paramref name="warp"/> the time warp, <paramref name="realDelta"/> the frame time.
    /// </summary>
    public void Step(VesselNodes vessel, CraftFlowProfile profile, Vector3? flowWorld, AeroFxLevels levels, Camera3D? camera,
        IReadOnlyList<Periapsis.Sim.Presentation.PartThermalReadout>? readouts, double airspeed, double warp, double realDelta)
    {
        var target = Enabled && flowWorld is not null ? (float)levels.Plasma : 0f;
        var k = (float)Math.Clamp(realDelta * 4.0, 0.0, 1.0);
        _level += (target - _level) * k;
        _warmth += ((float)levels.Warmth - _warmth) * k;
        var sparksAlive = _sparks.Alive > 0;
        if (_level > 0.004f && profile.Valid && flowWorld is { } flowRaw && flowRaw.LengthSquared() > 1e-6f)
        {
            EnsureNodes(vessel);
            if (_group is not null)
            {
                if (_profileVersion != profile.Version)
                {
                    _profileVersion = profile.Version;
                    Place(profile);
                }
                _group.GlobalTransform = vessel.Root.GlobalTransform;
                if (!_group.Visible)
                    _group.Visible = true;
                _shown = true;
                WriteUniforms();
                UpdateFar(vessel, profile, flowRaw.Normalized(), camera, airspeed);
            }
            StepSparks(vessel, profile, flowRaw.Normalized(), readouts, warp, realDelta);
        }
        else if (_shown || sparksAlive)
        {
            if (_group is { Visible: true })
                _group.Visible = false;
            _glint?.Hide();
            _trail?.Hide();
            _shown = false;
            _sparkRate = 0.0;
            _sparks.Step(null, realDelta, 0.0, 0f, Vector3.Zero, Vector3.Zero, false);
        }
    }

    // ---- sparks -------------------------------------------------------------------------------------------------------------------

    private void StepSparks(VesselNodes vessel, CraftFlowProfile profile, Vector3 flow, IReadOnlyList<Periapsis.Sim.Presentation.PartThermalReadout>? readouts,
        double warp, double realDelta)
    {
        if (vessel.Root.GetParent() is not { } parent)
            return;
        _rateClock += realDelta;
        _rateSimClock += realDelta * Math.Max(warp, 1.0);
        if (_rateClock >= 0.25)
        {
            double rate = 0.0;
            string? part = null;
            if (readouts is not null)
            {
                foreach (var r in readouts)
                {
                    if (!r.HasAblator || r.InstanceId is null)
                        continue;
                    if (_lastAblator.TryGetValue(r.InstanceId, out var before) && _rateSimClock > 1e-6)
                    {
                        var drop = Math.Max(before - r.AblatorUnits, 0.0) / _rateSimClock;
                        if (drop > rate)
                        {
                            rate = drop;
                            part = r.InstanceId;
                        }
                    }
                    _lastAblator[r.InstanceId] = r.AblatorUnits;
                }
            }
            if (ForcedSparkRate >= 0.0)
            {
                rate = ForcedSparkRate;
                part = readouts is { Count: > 0 } ? FirstAblatorPart(readouts) : null;
            }
            _sparkRate = rate;
            _sparkPart = part ?? _sparkPart;
            _rateClock = 0.0;
            _rateSimClock = 0.0;
        }
        var craft = vessel.Root.GlobalTransform;
        var emitterLocal = _sparkPart is { } id && vessel.PartHolder(id) is { } holder
            ? craft.AffineInverse() * holder.GlobalPosition
            : profile.FrontLocal + profile.AxisLocal * (0.4f * profile.Length / CraftFlowProfile.Bins);
        _sparks.EnsureNodes(parent);
        _sparks.Step(craft, realDelta, warp > 4.5 ? 0.0 : _sparkRate, _level, emitterLocal, (craft.Basis.Inverse() * flow).Normalized(), true, profile.MaxRadius);
    }

    private static string? FirstAblatorPart(IReadOnlyList<Periapsis.Sim.Presentation.PartThermalReadout> readouts)
    {
        foreach (var r in readouts)
        {
            if (r.HasAblator)
                return r.InstanceId;
        }
        return null;
    }

    // ---- nodes ----------------------------------------------------------------------------------------------------------------------

    private void WriteUniforms()
    {
        if (Math.Abs(_level - _lastLevel) > 0.004f)
        {
            foreach (var m in new[] { _outerMat, _innerMat, _hazeMat, _wakeMat, _streamMat })
                m.SetShaderParameter("level", _level);
            _lastLevel = _level;
        }
        if (Math.Abs(_warmth - _lastWarmth) > 0.004f)
        {
            foreach (var m in new[] { _outerMat, _innerMat, _hazeMat, _wakeMat, _streamMat, _glintMat, _trailMat })
                m.SetShaderParameter("warmth", _warmth);
            _lastWarmth = _warmth;
        }
        if (Math.Abs(_light - _lastLight) > 0.004f)
        {
            foreach (var m in new[] { _outerMat, _innerMat, _hazeMat, _wakeMat, _streamMat })
                m.SetShaderParameter("light", _light);
            _lastLight = _light;
        }
    }

    private void EnsureNodes(VesselNodes vessel)
    {
        var parent = vessel.Root.GetParent();
        if (parent is null)
            return;
        if (_group is { } existing && GodotObject.IsInstanceValid(existing) && ReferenceEquals(existing.GetParent(), parent))
            return;
        _group?.QueueFree();
        _glint?.QueueFree();
        _trail?.QueueFree();
        _lathe ??= BuildLathe();
        _ribbon ??= BuildRibbon();
        _profTex = ImageTexture.CreateFromImage(_profImage);
        _outerMat.SetShaderParameter("prof", _profTex);
        _innerMat.SetShaderParameter("prof", _profTex);
        _hazeMat.SetShaderParameter("prof", _profTex);
        _innerMat.SetShaderParameter("core", 1.0f);
        _innerMat.SetShaderParameter("rim_mix", 0.85f);
        _innerMat.SetShaderParameter("gain", 1.1f);
        _outerMat.SetShaderParameter("rim_mix", -0.55f);
        _outerMat.SetShaderParameter("gain", 0.85f);
        _hazeMat.SetShaderParameter("rim_mix", -0.8f);
        _hazeMat.SetShaderParameter("gain", 0.5f);
        _group = new Node3D { Name = "PlasmaFx", TopLevel = true, Visible = false };
        _outer = Layer("PlasmaOuter", _outerMat, _lathe);
        _inner = Layer("PlasmaInner", _innerMat, _lathe);
        _haze = Layer("PlasmaHaze", _hazeMat, _lathe);
        _wake = Layer("PlasmaWake", _wakeMat, _lathe);
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = _ribbon, InstanceCount = CraftFlowProfile.Sectors };
        _streamers = new MultiMeshInstance3D
        {
            Name = "PlasmaStreamers",
            Multimesh = multi,
            MaterialOverride = _streamMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 400f,
        };
        _group.AddChild(_outer);
        _group.AddChild(_inner);
        _group.AddChild(_haze);
        _group.AddChild(_wake);
        _group.AddChild(_streamers);
        parent.AddChild(_group);
        _glint = new MeshInstance3D
        {
            Name = "PlasmaGlint",
            TopLevel = true,
            Visible = false,
            Mesh = new QuadMesh { Size = Vector2.One },
            MaterialOverride = _glintMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 1000f,
        };
        _trail = new MeshInstance3D
        {
            Name = "PlasmaTrail",
            TopLevel = true,
            Visible = false,
            Mesh = new QuadMesh { Size = Vector2.One },
            MaterialOverride = _trailMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 4000f,
        };
        parent.AddChild(_glint);
        parent.AddChild(_trail);
        _lastLevel = _lastWarmth = _lastLight = _lastFar = -1f;
        _profileVersion = -1;
    }

    private static MeshInstance3D Layer(string name, ShaderMaterial material, Mesh mesh) => new()
    {
        Name = name,
        Mesh = mesh,
        MaterialOverride = material,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        ExtraCullMargin = 600f,
    };

    /// <summary>Writes what depends on the outline: the radius texture, the sizes, the wake, the streamers (all in the vessel root's frame, as the group is placed there).</summary>
    private void Place(CraftFlowProfile profile)
    {
        for (var i = 0; i < CraftFlowProfile.Bins; i++)
            _profImage.SetPixel(i, 0, new Color(profile.Radius[i], 0f, 0f));
        _profTex?.Update(_profImage);
        _maxRadius = profile.MaxRadius;
        var axis = profile.AxisLocal;
        var helper = Mathf.Abs(axis.Y) < 0.9f ? Vector3.Up : Vector3.Right;
        var x = helper.Cross(axis).Normalized();
        var z = x.Cross(axis).Normalized();
        var frame = new Transform3D(new Basis(x, axis, z), profile.FrontLocal);
        var bow = Math.Max(Math.Max(profile.Radius[0], profile.Radius[1]), 0.05f);
        var len = profile.Length;
        var tailR = Math.Max(profile.Radius[CraftFlowProfile.Bins - 1], 0.15f * profile.MaxRadius);
        var wakeLen = Math.Clamp(2.5f * profile.MaxRadius + 0.5f * len, 1.5f, 400f);
        foreach (var (mat, stand, padRel, padAbs, tail) in new[]
        {
            (_outerMat, 0.28f * bow, 0.10f, 0.12f * profile.MaxRadius, 0.7f * profile.MaxRadius),
            (_innerMat, 0.05f * bow, 0.02f, 0.025f * profile.MaxRadius, 0.35f * profile.MaxRadius),
            (_hazeMat, 0.6f * bow, 0.28f, 0.3f * profile.MaxRadius, 1.2f * profile.MaxRadius),
        })
        {
            mat.SetShaderParameter("len", len);
            mat.SetShaderParameter("bow", bow);
            mat.SetShaderParameter("stand", stand);
            mat.SetShaderParameter("pad_rel", padRel);
            mat.SetShaderParameter("pad_abs", padAbs);
            mat.SetShaderParameter("tail", tail);
        }
        _wakeMat.SetShaderParameter("len", len + 0.7f * profile.MaxRadius);
        _wakeMat.SetShaderParameter("wake_len", wakeLen);
        _wakeMat.SetShaderParameter("tail_r", tailR + 0.12f * profile.MaxRadius);
        if (_group is not null)
        {
            foreach (var node in new Node3D?[] { _outer, _inner, _haze, _wake })
            {
                if (node is not null)
                    node.Transform = frame;
            }
            if (_streamers is not null)
                _streamers.Transform = Transform3D.Identity;
        }
        PlaceStreamers(profile, x, axis.Cross(x).Normalized(), axis);
    }

    /// <summary>One ribbon per sector, from where that sector reaches farthest, curling outward and flowing aft; a sector that reaches out beyond the others (a fin) gets a stronger one.</summary>
    private void PlaceStreamers(CraftFlowProfile profile, Vector3 e1, Vector3 e2, Vector3 axis)
    {
        if (_streamers?.Multimesh is not { } multi)
            return;
        var mean = 0f;
        for (var k = 0; k < CraftFlowProfile.Sectors; k++)
            mean += profile.SectorRadius[k];
        mean = Math.Max(mean / CraftFlowProfile.Sectors, 0.05f);
        var maxR = profile.MaxRadius;
        for (var k = 0; k < CraftFlowProfile.Sectors; k++)
        {
            var angle = (k + 0.5f) / CraftFlowProfile.Sectors * Mathf.Tau - Mathf.Pi;
            var radial = (e1 * Mathf.Cos(angle) + e2 * Mathf.Sin(angle)).Normalized();
            var tangent = axis.Cross(radial).Normalized();
            var r = Math.Max(profile.SectorRadius[k], 0.2f * maxR);
            var protrusion = Mathf.Clamp((r / mean - 1.15f) * 1.6f, 0f, 1f);
            var weight = 0.7f + 0.3f * protrusion;
            var length = maxR * (2.4f + 3.2f * protrusion) + 0.2f * profile.Length * protrusion;
            var width = maxR * (0.55f + 0.5f * protrusion);
            var amplitude = maxR * (0.35f + 0.5f * protrusion);
            var start = profile.FrontLocal + axis * (profile.SectorU[k] + 0.02f * maxR) + radial * (r * 1.04f);
            multi.SetInstanceTransform(k, new Transform3D(new Basis(tangent * width, axis * length, radial * amplitude), start));
            multi.SetInstanceCustomData(k, new Color(weight, (k * 0.37f) % 1f, 0f, 0f));
        }
    }

    // ---- the far view ----------------------------------------------------------------------------------------------------------

    private void UpdateFar(VesselNodes vessel, CraftFlowProfile profile, Vector3 flow, Camera3D? camera, double airspeed)
    {
        if (_glint is null || _trail is null || camera is null)
            return;
        var head = vessel.Root.GlobalTransform * profile.FrontLocal;
        var toCam = camera.GlobalPosition - head;
        var dist = toCam.Length();
        var size = Math.Max(_maxRadius, 0.5f);
        var far = Mathf.SmoothStep(20f * size, 70f * size, dist);
        if (far <= 0.01f)
        {
            if (_glint.Visible) _glint.Visible = false;
            if (_trail.Visible) _trail.Visible = false;
            return;
        }
        var camDir = toCam / Math.Max(dist, 1e-3f);
        var glintSize = Math.Max(size * 8f, dist * 0.07f);
        _glint.GlobalTransform = new Transform3D(Basis.Identity.Scaled(new Vector3(glintSize, glintSize, glintSize)), head);
        var headDir = -flow; // from the far end of the trail to the head
        var across = headDir.Cross(camDir);
        if (across.LengthSquared() < 1e-6f)
            across = Vector3.Right;
        across = across.Normalized();
        var trailLen = (float)Math.Max(Math.Max(airspeed * 0.22, 40.0 * size), dist * 0.14);
        var trailWidth = Math.Max(size * 1.4f, dist * 0.013f);
        var zAxis = across.Cross(headDir).Normalized();
        var centre = head - headDir * (trailLen * 0.5f);
        _trail.GlobalTransform = new Transform3D(new Basis(across * trailWidth, headDir * trailLen, zAxis), centre);
        if (!_glint.Visible) _glint.Visible = true;
        if (!_trail.Visible) _trail.Visible = true;
        var level = (float)(_level * far);
        if (Math.Abs(level - _lastFar) > 0.004f)
        {
            _glintMat.SetShaderParameter("level", level);
            _trailMat.SetShaderParameter("level", level);
            _lastFar = level;
        }
    }

    // ---- meshes ---------------------------------------------------------------------------------------------------------------------

    /// <summary>A lathe grid (the vertex shader gives it its shape): UV.x round, UV.y along.</summary>
    private static ArrayMesh BuildLathe()
    {
        var verts = new Vector3[(Rings + 1) * (Segments + 1)];
        var uvs = new Vector2[verts.Length];
        var idx = new int[Rings * Segments * 6];
        for (var r = 0; r <= Rings; r++)
        {
            for (var s = 0; s <= Segments; s++)
            {
                var i = r * (Segments + 1) + s;
                var u = s / (float)Segments;
                var v = r / (float)Rings;
                verts[i] = new Vector3(Mathf.Cos(u * Mathf.Tau), v, Mathf.Sin(u * Mathf.Tau));
                uvs[i] = new Vector2(u, v);
            }
        }
        var n = 0;
        for (var r = 0; r < Rings; r++)
        {
            for (var s = 0; s < Segments; s++)
            {
                var a = r * (Segments + 1) + s;
                var b = a + 1;
                var c = a + Segments + 1;
                var d = c + 1;
                idx[n++] = a; idx[n++] = c; idx[n++] = b;
                idx[n++] = b; idx[n++] = c; idx[n++] = d;
            }
        }
        return MakeMesh(verts, uvs, idx);
    }

    /// <summary>A ribbon grid: UV.x across, UV.y along, 2 columns by 16 rows.</summary>
    private static ArrayMesh BuildRibbon()
    {
        const int rows = 16;
        var verts = new Vector3[(rows + 1) * 2];
        var uvs = new Vector2[verts.Length];
        var idx = new int[rows * 6];
        for (var r = 0; r <= rows; r++)
        {
            for (var c = 0; c < 2; c++)
            {
                verts[r * 2 + c] = new Vector3(c - 0.5f, r / (float)rows, 0f);
                uvs[r * 2 + c] = new Vector2(c, r / (float)rows);
            }
        }
        var n = 0;
        for (var r = 0; r < rows; r++)
        {
            var a = r * 2;
            idx[n++] = a; idx[n++] = a + 2; idx[n++] = a + 1;
            idx[n++] = a + 1; idx[n++] = a + 2; idx[n++] = a + 3;
        }
        return MakeMesh(verts, uvs, idx);
    }

    private static ArrayMesh MakeMesh(Vector3[] verts, Vector2[] uvs, int[] idx)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = idx;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.CustomAabb = new Aabb(new Vector3(-500, -500, -500), new Vector3(1000, 1000, 1000));
        return mesh;
    }
}

/// <summary>
/// Sparks shed by an ablating heat shield (plan 646): a pool of billboard points in the craft's frame, streaming aft fast and briefly, emitted at a rate that follows the shield's
/// actual ablation. Costs nothing with none alive; with some, one buffer write per live spark.
/// </summary>
public sealed class PlasmaSparks
{
    private const int Pool = 96;

    private const string Code = @"
shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, fog_disabled;

varying float v_age;

void vertex() {
    v_age = INSTANCE_CUSTOM.x;
    MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
    MODELVIEW_MATRIX = MODELVIEW_MATRIX * mat4(vec4(length(MODEL_MATRIX[0].xyz), 0.0, 0.0, 0.0), vec4(0.0, length(MODEL_MATRIX[1].xyz), 0.0, 0.0), vec4(0.0, 0.0, length(MODEL_MATRIX[2].xyz), 0.0), vec4(0.0, 0.0, 0.0, 1.0));
}

void fragment() {
    vec2 p = (UV - 0.5) * 2.0;
    float d = length(p);
    float core = exp(-d * d * 7.0);
    float fade = (1.0 - v_age) * (1.0 - v_age);
    vec3 col = mix(vec3(1.0, 0.92, 0.7), vec3(1.0, 0.42, 0.08), clamp(v_age * 1.6, 0.0, 1.0));
    float a = core * fade * (1.0 - smoothstep(0.9, 1.0, d)) * 1.8;
    float al = clamp(a, 0.0, 1.0);
    ALBEDO = col * a / max(al, 0.02);
    ALPHA = al;
}
";

    private readonly Vector3[] _pos = new Vector3[Pool];
    private readonly Vector3[] _vel = new Vector3[Pool];
    private readonly float[] _age = new float[Pool];
    private readonly float[] _life = new float[Pool];
    private readonly float[] _size = new float[Pool];
    private readonly Random _rng = new(646);
    private MultiMeshInstance3D? _instance;
    private double _carry;
    private int _alive;

    /// <summary>Sparks alive now.</summary>
    public int Alive => _alive;

    /// <summary>Removes the node.</summary>
    public void Clear()
    {
        _instance?.QueueFree();
        _instance = null;
        _alive = 0;
        Array.Clear(_age, 0, Pool);
        Array.Clear(_life, 0, Pool);
        _carry = 0;
    }

    /// <summary>Makes the pool's node under <paramref name="parent"/> (again when the parent changed). Its sparks are in the craft's frame, placed by the craft's transform each frame.</summary>
    public void EnsureNodes(Node parent)
    {
        if (_instance is { } existing && GodotObject.IsInstanceValid(existing) && ReferenceEquals(existing.GetParent(), parent))
            return;
        _instance?.QueueFree();
        var quad = new QuadMesh { Size = Vector2.One };
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = quad, InstanceCount = Pool, VisibleInstanceCount = 0 };
        _instance = new MultiMeshInstance3D
        {
            Name = "PlasmaSparks",
            TopLevel = true,
            Multimesh = multi,
            MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = Code } },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 5000f,
            Visible = false,
        };
        parent.AddChild(_instance);
    }

    private Transform3D _lastCraft = Transform3D.Identity;

    /// <summary>
    /// One frame: emits at <paramref name="ratePerSecond"/> units of ablation per second (times 30 sparks, at most 90 a second), moves the live ones. The sparks live in the craft's frame
    /// (<paramref name="craft"/>, its world transform; null keeps the last): they leave <paramref name="emitterLocal"/> (where the shield is) streaming aft along <paramref name="flowLocal"/>, fast and short-lived
    /// so they read as a stream beside the craft (an honest air-frame trail would be kilometres long at orbital speed).
    /// </summary>
    public void Step(Transform3D? craft, double realDelta, double ratePerSecond, float level, Vector3 emitterLocal, Vector3 flowLocal, bool emitting, float size = 1f)
    {
        if (_instance is null)
            return;
        var dt = (float)Math.Min(realDelta, 0.1);
        if (craft is { } now)
            _lastCraft = now;
        if (craft is not null && emitting && ratePerSecond > 0.0 && level > 0.05f)
        {
            _carry += Math.Min(ratePerSecond * 30.0, 90.0) * realDelta;
            while (_carry >= 1.0)
            {
                _carry -= 1.0;
                var slot = Free();
                if (slot < 0)
                    break;
                var jitter = new Vector3((float)(_rng.NextDouble() - 0.5), (float)(_rng.NextDouble() - 0.5), (float)(_rng.NextDouble() - 0.5)) * (1.1f * size);
                _pos[slot] = emitterLocal + jitter;
                _vel[slot] = flowLocal * (float)(10.0 + 30.0 * _rng.NextDouble()) * Math.Max(size, 0.6f) + new Vector3((float)(_rng.NextDouble() - 0.5), (float)(_rng.NextDouble() - 0.5), (float)(_rng.NextDouble() - 0.5)) * (5f * size);
                _age[slot] = 1e-4f;
                _life[slot] = 0.35f + 0.9f * (float)_rng.NextDouble();
                _size[slot] = 0.10f + 0.16f * (float)_rng.NextDouble();
            }
        }
        var multi = _instance.Multimesh;
        var count = 0;
        for (var i = 0; i < Pool; i++)
        {
            if (_life[i] <= 0f)
                continue;
            _age[i] += dt;
            if (_age[i] >= _life[i])
            {
                _life[i] = 0f;
                continue;
            }
            _pos[i] += _vel[i] * dt;
            _vel[i] *= 1f - 0.6f * dt;
            var s = _size[i] * Math.Max(size, 0.6f);
            multi.SetInstanceTransform(count, new Transform3D(Basis.Identity.Scaled(new Vector3(s, s, s)), _lastCraft * _pos[i]));
            multi.SetInstanceCustomData(count, new Color(_age[i] / _life[i], 0f, 0f, 0f));
            count++;
        }
        _alive = count;
        multi.VisibleInstanceCount = count;
        _instance.Visible = count > 0;
    }

    private int Free()
    {
        for (var i = 0; i < Pool; i++)
        {
            if (_life[i] <= 0f)
                return i;
        }
        return -1;
    }
}
