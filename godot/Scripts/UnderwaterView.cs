// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 709: what the flight camera sees under the sea. A child of the camera: a screen-covering quad that, while the camera is below sea level, blends a
/// water colour over the scene by the distance of each pixel (the sea floor fades out within tens of metres, the sky and the far world are the water's own
/// colour), darker the deeper the camera is. The sea surface seen from below is the water shader's back face. Above the sea the quad is hidden.
/// </summary>
public partial class UnderwaterView : MeshInstance3D
{
    /// <summary>Distance (m) at which the water hides 63 % of the scene in clear shallow water.</summary>
    public const float ShallowVisibilityMetres = 40f;

    /// <summary>Distance (m) at which it does in deep water.</summary>
    public const float DeepVisibilityMetres = 12f;

    /// <summary>Depth (m) at which the water has reached its deep look.</summary>
    public const double DeepDepthMetres = 120.0;

    private readonly Func<Vector3, double?> _heightAboveSea;
    private readonly ShaderMaterial _material;

    /// <summary>The camera's depth under the sea (m), 0 when it is above it; for the harness.</summary>
    public double DepthMetres { get; private set; }

    /// <summary>True while the quad is drawn.</summary>
    public bool Active => Visible;

    private static Shader? _shader;

    public UnderwaterView(Func<Vector3, double?> heightAboveSea)
    {
        _heightAboveSea = heightAboveSea;
        Name = "UnderwaterView";
        _material = new ShaderMaterial { Shader = _shader ??= new Shader { Code = Code, ResourceName = "Underwater" }, ResourceName = "Underwater" };
        Mesh = new QuadMesh { Size = new Vector2(2f, 2f) };
        MaterialOverride = _material;
        ExtraCullMargin = 16384f;
        CastShadow = ShadowCastingSetting.Off;
        Visible = false;
    }

    public override void _Ready() => Position = new Vector3(0f, 0f, -1f);

    public override void _Process(double delta) => Update();

    /// <summary>Reads the camera's height over the sea and shows or hides the quad (also called by the harness).</summary>
    public void Update()
    {
        var height = GetParent() is Camera3D camera ? _heightAboveSea(camera.GlobalPosition) : null;
        DepthMetres = height is { } h && h < 0 ? -h : 0.0;
        var under = DepthMetres > 0;
        if (under != Visible)
        {
            Visible = under;
            WaterShader.SetCameraUnder(under);
        }
        if (under)
            _material.SetShaderParameter("depth_t", (float)Math.Clamp(DepthMetres / DeepDepthMetres, 0.0, 1.0));
    }

    private static readonly string Code = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, depth_test_disabled, cull_disabled;

uniform sampler2D depth_tex : hint_depth_texture, repeat_disable, filter_nearest;
uniform vec3 shallow_colour = vec3(0.06, 0.36, 0.40);
uniform vec3 deep_colour = vec3(0.004, 0.03, 0.09);
uniform float shallow_visibility = 40.0;
uniform float deep_visibility = 12.0;
uniform float depth_t = 0.0;

void vertex() {
    // Full screen: the quad's clip position ignores the camera; z = 1 is the near plane under reverse-z.
    POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

void fragment() {
    float depth = texture(depth_tex, SCREEN_UV).r;
    float dist = 100000.0;
    if (depth > 0.0) {
        vec4 ndc = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
        dist = length(ndc.xyz / ndc.w);
    }
    float visibility = mix(shallow_visibility, deep_visibility, depth_t);
    float fog = 1.0 - exp(-dist / visibility);
    // A small constant veil even on what is close: the water's own tint.
    float alpha = clamp(0.18 + 0.82 * fog, 0.0, 0.985);
    ALBEDO = mix(shallow_colour, deep_colour, depth_t);
    ALPHA = alpha;
}
";
}
