// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.SpaceObjects;
using Periapsis.Sim.World;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Comets in the flight view (plan 799, docs/41 section 11): the nucleus is drawn by <see cref="AsteroidNodes"/> like any rock; this draws the coma and two tails of every comet whose effect has
/// started (<see cref="CometVfx"/>: closer to the star than its start distance). Each comet is one coma billboard and two tail quads, additive and unlit, three nodes and three small materials; a comet
/// whose effect has not started or has faded away hides them and costs one distance and one fade per frame. Sizes are millions of metres, so a comet's whole effect is scaled about the camera down to
/// <see cref="PlacementCapMetres"/> when it is farther (the picture is the same, the numbers stay inside what a float holds). The tails point away from the star; the dust tail is pale and wide, the ion tail
/// blue and narrow. Both fade out as the camera enters the coma, so a craft beside the nucleus sees rock, not fog.
/// </summary>
public sealed class CometNodes
{
    /// <summary>A comet farther from the camera than this is drawn at this distance, scaled to look the same, metres [H].</summary>
    public const double PlacementCapMetres = 3.0e8;

    private const string ComaShader = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled;
uniform vec4 tint : source_color = vec4(0.85, 0.92, 1.0, 1.0);
uniform float strength = 1.0;
void vertex() {
    MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
    MODELVIEW_MATRIX = MODELVIEW_MATRIX * mat4(vec4(length(MODEL_MATRIX[0].xyz), 0.0, 0.0, 0.0), vec4(0.0, length(MODEL_MATRIX[1].xyz), 0.0, 0.0), vec4(0.0, 0.0, length(MODEL_MATRIX[2].xyz), 0.0), vec4(0.0, 0.0, 0.0, 1.0));
}
void fragment() {
    float r = length(UV * 2.0 - 1.0);
    float a = pow(clamp(1.0 - r, 0.0, 1.0), 2.0) + 0.7 * pow(clamp(1.0 - r * 5.0, 0.0, 1.0), 2.0);
    ALBEDO = tint.rgb;
    ALPHA = a * strength * tint.a;
}";

    private const string TailShader = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, fog_disabled;
uniform vec4 tint : source_color = vec4(0.9, 0.85, 0.7, 1.0);
uniform float strength = 1.0;
void fragment() {
    float along = 1.0 - UV.y;
    float across = UV.x * 2.0 - 1.0;
    float half_width = mix(1.0, 0.2, along);
    float a = pow(clamp(1.0 - abs(across) / half_width, 0.0, 1.0), 1.5) * pow(clamp(1.0 - along, 0.0, 1.0), 1.5) * smoothstep(0.0, 0.12, along);
    ALBEDO = tint.rgb;
    ALPHA = a * strength * tint.a;
}";

    private sealed class Effect
    {
        public MeshInstance3D Coma = null!;
        public MeshInstance3D Dust = null!;
        public MeshInstance3D Ion = null!;
        public ShaderMaterial ComaMaterial = null!;
        public ShaderMaterial DustMaterial = null!;
        public ShaderMaterial IonMaterial = null!;
    }

    private readonly Node3D _parent;
    private readonly Dictionary<int, Effect> _effects = new();
    private Shader? _comaShader;
    private Shader? _tailShader;
    private QuadMesh? _comaMesh;
    private QuadMesh? _tailMesh;

    public CometNodes(Node3D parent) => _parent = parent;

    /// <summary>How many comets had their effect drawn at the last <see cref="Update"/>.</summary>
    public int Count { get; private set; }

    /// <summary>The coma node of the comet with world index <paramref name="index"/>, or null when it is not drawn (the harness reads where it is).</summary>
    public MeshInstance3D? ComaFor(int index) => _effects.TryGetValue(index, out var e) && e.Coma.Visible ? e.Coma : null;

    /// <summary>The dust tail node of the comet with world index <paramref name="index"/>, or null when it is not drawn.</summary>
    public MeshInstance3D? DustTailFor(int index) => _effects.TryGetValue(index, out var e) && e.Dust.Visible ? e.Dust : null;

    /// <summary>Hides every effect (the flight is put away behind the hub).</summary>
    public void HideAll()
    {
        foreach (var e in _effects.Values)
            SetVisible(e, false);
        Count = 0;
    }

    /// <summary>Poses the coma and tails of every comet of the frame whose effect is on; hides the rest.</summary>
    public void Update(RenderFrameSnapshot frame, SimWorld world, DemoFreePlaySession session)
    {
        var used = 0;
        double homeSma = 0.0;
        double pressureKPa = -1.0;
        foreach (var body in world.Bodies)
        {
            if (body.Id == session.PadBodyId && body.Ephemeris is { } eph)
                homeSma = eph.Elements.SemiMajorAxis;
        }
        for (var i = DemoFreePlaySession.PrimaryVesselIndex + 1; i < frame.Vessels.Count && i < world.Vessels.Count; i++)
        {
            var entry = world.Vessels[i];
            if (entry.Kind != VesselKind.SpaceObject || entry.SpaceObject is not { Comet: { } comet } || homeSma <= 0.0)
                continue;
            var elements = entry.Vessel.Elements;
            if (FindBody(world, elements.BodyRefId) is not { } star)
                continue;
            var local = TwoBody.StateFromElements(star.Mu, elements, world.UniversalTime);
            // Plan 1092: a comet captured into a body's sphere of influence keeps its tail away from the star, and the effect's start distance counts from the star.
            var state = CometStarFrame.AboutStar(local, star, id => FindBody(world, id), world.UniversalTime);
            var r = state.Position.Magnitude;
            if (r <= 0.0 || local.Position.Magnitude <= 0.0)
                continue;
            if (pressureKPa < 0.0)
                pressureKPa = session.PrimaryAmbientPressureAtm * CometRules.KPaPerAtm;
            var gravity = star.Mu / (local.Position.SqrMagnitude);
            var fade = CometVfx.Fade(gravity, local.Velocity.Magnitude, pressureKPa);
            var shape = CometVfx.Shape(comet, r, homeSma, fade);
            if (shape.IsNone)
            {
                if (_effects.TryGetValue(i, out var off))
                    SetVisible(off, false);
                continue;
            }

            var vessel = frame.Vessels[i];
            var position = GodotFrames.Position(GodotFrames.LocalSim(vessel)); // camera-local: the scaling is about the camera, the scene origin is added after
            var distance = position.Length();
            var away = GodotFrames.Direction(state.Position.Normalized);
            var scale = distance > PlacementCapMetres ? (float)(PlacementCapMetres / distance) : 1f;
            // Inside the coma the haze would fill the screen: fade it out as the camera comes within a fraction of its radius.
            var near = (float)Smooth(distance / shape.ComaRadius, 0.02, 0.4);
            if (near <= 0.001f)
            {
                if (_effects.TryGetValue(i, out var hidden))
                    SetVisible(hidden, false);
                continue;
            }

            if (!_effects.TryGetValue(i, out var effect))
            {
                effect = Make(i, comet);
                _effects[i] = effect;
            }
            var p = GodotFrames.SceneOrigin + position * scale;
            var s = scale;

            effect.Coma.Transform = new Transform3D(Basis.Identity.Scaled(Vector3.One * (float)shape.ComaRadius * s), p);
            effect.ComaMaterial.SetShaderParameter("strength", 0.9f * near);

            var view = distance > 1e-3 ? position / (float)distance : Vector3.Forward;
            var across = away.Cross(view);
            if (across.LengthSquared() < 1e-6f)
                across = away.Cross(Vector3.Up);
            across = across.Normalized();
            var depth = across.Cross(away).Normalized();
            effect.Dust.Transform = new Transform3D(new Basis(across * (float)shape.TailWidth * s, away * (float)shape.TailLength * s, depth), p);
            effect.Ion.Transform = new Transform3D(new Basis(across * (float)shape.IonTailWidth * s, away * (float)shape.IonTailLength * s, depth), p);
            effect.DustMaterial.SetShaderParameter("strength", 0.55f * near);
            effect.IonMaterial.SetShaderParameter("strength", 1.0f * near);
            SetVisible(effect, true);
            used++;
        }

        foreach (var pair in _effects)
        {
            if (pair.Key >= world.Vessels.Count || world.Vessels[pair.Key].SpaceObject is not { IsComet: true })
                SetVisible(pair.Value, false);
        }
        Count = used;
    }

    /// <summary>Frees every node (the host leaves the flight scene).</summary>
    public void Release()
    {
        foreach (var e in _effects.Values)
        {
            e.Coma.QueueFree();
            e.Dust.QueueFree();
            e.Ion.QueueFree();
        }
        _effects.Clear();
        Count = 0;
    }

    private static Periapsis.Sim.Bodies.BodyRecord? FindBody(SimWorld world, int id)
    {
        foreach (var b in world.Bodies)
        {
            if (b.Id == id)
                return b;
        }
        return null;
    }

    private static double Smooth(double x, double low, double high)
    {
        var t = Math.Max(0.0, Math.Min(1.0, (x - low) / (high - low)));
        return t * t * (3.0 - 2.0 * t);
    }

    private static void SetVisible(Effect e, bool visible)
    {
        if (e.Coma.Visible != visible)
        {
            e.Coma.Visible = visible;
            e.Dust.Visible = visible;
            e.Ion.Visible = visible;
        }
    }

    private Effect Make(int index, CometInfo comet)
    {
        _comaShader ??= new Shader { Code = ComaShader };
        _tailShader ??= new Shader { Code = TailShader };
        _comaMesh ??= new QuadMesh { Size = new Vector2(2f, 2f) };
        _tailMesh ??= new QuadMesh { Size = new Vector2(1f, 1f), CenterOffset = new Vector3(0f, 0.5f, 0f) };
        var e = new Effect
        {
            ComaMaterial = new ShaderMaterial { Shader = _comaShader },
            DustMaterial = new ShaderMaterial { Shader = _tailShader },
            IonMaterial = new ShaderMaterial { Shader = _tailShader },
        };
        // Colours: the install's dust tail colour is a pale cream and its ion tails are blues (CometDefs.cfg, docs/41 section 2.2); alpha is ours, the install's are for another renderer [H].
        e.ComaMaterial.SetShaderParameter("tint", new Color(0.85f, 0.92f, 1.0f, 1f));
        e.DustMaterial.SetShaderParameter("tint", new Color(0.99f, 0.94f, 0.74f, 1f));
        var ion = CometIonColors.For(comet);
        e.IonMaterial.SetShaderParameter("tint", new Color((float)ion.R, (float)ion.G, (float)ion.B, 1f));
        e.Coma = Node(index, "CometComa", _comaMesh, e.ComaMaterial);
        e.Dust = Node(index, "CometDustTail", _tailMesh, e.DustMaterial);
        e.Ion = Node(index, "CometIonTail", _tailMesh, e.IonMaterial);
        return e;
    }

    private MeshInstance3D Node(int index, string name, Mesh mesh, Material material)
    {
        var node = new MeshInstance3D { Name = name + index, Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        _parent.AddChild(node);
        return node;
    }
}
