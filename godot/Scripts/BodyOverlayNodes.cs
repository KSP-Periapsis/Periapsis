// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Scene;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1650: a body's cloud layers and night lights from an installed overlay source (<see cref="BodyOverlays"/>), drawn as sphere shells under the
/// body's root: a cloud shell per layer at the datum radius plus its altitude (both faces drawn, so it shows from below), lit by the scene's sun light like the
/// ground; a light shell just above the datum, added on the night side of that light only and faded out near the ground. The images use the colour map's layout, so the UV
/// turn is the globe's. Kept simple on purpose: no volumetric clouds, detail texture or cloud shadows.
/// </summary>
public sealed class BodyOverlayNodes
{
    /// <summary>The light shell sits this share of the radius above the datum (above the far globe, under the low cloud) [H].</summary>
    public const double LightsShellFraction = 0.001;

    /// <summary>Plan 1675: one tile of the night lights' detail covers this many metres of ground (the config gives no scale) [H].</summary>
    public const double LightDetailTileMetres = 8000;

    /// <summary>
    /// Plan 1675: the tiling detail's coordinates: the shell's own direction projected on the cube face it points at (the two other axes over the
    /// dominant one, 0 to 1), times the repeats per face, with the gradients of the unscaled direction so a face edge does not pick the smallest mip.
    /// </summary>
    private const string DetailChunk = @"
uniform float metres_per_unit = 1.0;
vec4 detail_sample(sampler2D tex, vec3 dir, float repeats) {
    vec3 a = abs(dir);
    vec2 f;
    if (a.x >= a.y && a.x >= a.z) { f = dir.zy / a.x; }
    else if (a.y >= a.z) { f = dir.xz / a.y; }
    else { f = dir.xy / a.z; }
    vec2 uv = (f * 0.5 + 0.5) * repeats;
    vec2 g = vec2(length(dFdx(dir)), length(dFdy(dir))) * repeats * 0.5;
    return textureGrad(tex, uv, vec2(g.x, 0.0), vec2(0.0, g.y));
}
";

    private const string CloudCode = @"
shader_type spatial;
render_mode blend_mix, cull_disabled, depth_draw_never, shadows_disabled, ambient_light_disabled;
uniform sampler2D cloud_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform sampler2D detail_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white;
uniform float detail_scale = 0.0;
uniform float detail_dist = 0.0;
uniform vec4 tint = vec4(1.0);
uniform float u_shift = 0.0;
// Plan 2094: the layer fades out as the camera comes within fade_metres of it (0 = no fade: the map's camera is never near). camera_radius and layer_radius are in the shell's own units.
uniform float camera_radius = 0.0;
uniform float layer_radius = 1.0;
uniform float fade_metres = 0.0;
varying vec3 outward;
varying vec3 local_dir;
" + DetailChunk + @"
void vertex() { outward = normalize((MODELVIEW_MATRIX * vec4(VERTEX, 0.0)).xyz); local_dir = VERTEX; }
void fragment() {
    vec2 uv = vec2(0.5 - UV.x + u_shift, 1.0 - UV.y);
    vec4 c = texture(cloud_tex, uv);
    if (detail_scale > 0.0) {
        // Plan 2156: in fragment() VERTEX is the view-space position, so length(VERTEX) is the distance from the camera (not the shell's radius, which plan 2094 took it for): checked by drawing it as a colour.
        // Plan 1675: the config's detail multiplies the coarse map near the camera and fades out with distance (gone at 1 / detail_dist metres) [H: the mod's documented keys, blend not checked against it].
        vec4 d = detail_sample(detail_tex, normalize(local_dir), detail_scale);
        c *= mix(d, vec4(1.0), clamp(length(VERTEX) * metres_per_unit * detail_dist, 0.0, 1.0));
    }
    ALBEDO = c.rgb * tint.rgb;
    float fade = fade_metres > 0.0 ? smoothstep(0.0, fade_metres, abs(camera_radius - layer_radius) * metres_per_unit) : 1.0;
    ALPHA = clamp(c.a * tint.a, 0.0, 1.0) * fade;
    NORMAL = normalize(outward);
}
void light() {
    // Lit by the scene's sun like the ground under it, by the shell's outward normal (seen from below too), with a soft terminator.
    float d = dot(NORMAL, LIGHT);
    DIFFUSE_LIGHT += LIGHT_COLOR * ATTENUATION * mix(0.02, 1.0, smoothstep(-0.1, 0.3, d)) / 3.14159;
}";

    private const string LightsCode = @"
shader_type spatial;
render_mode blend_add, cull_back, depth_draw_never, unshaded, shadows_disabled;
uniform sampler2D lights_tex : filter_linear_mipmap, repeat_enable;
uniform vec3 sun_dir_local = vec3(0.0, 1.0, 0.0);
uniform vec3 colour = vec3(1.0, 0.78, 0.45);
uniform float near_fade_metres = 30000.0;
uniform sampler2D detail_tex : filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white;
uniform float detail_scale = 0.0;
uniform float detail_dist = 2e-6;
varying vec3 local_n;
" + DetailChunk + @"
void vertex() { local_n = normalize(VERTEX); }
void fragment() {
    vec2 uv = vec2(0.5 - UV.x, 1.0 - UV.y);
    float m = texture(lights_tex, uv).a;
    if (detail_scale > 0.0) {
        // Plan 1675: the lit pattern (brightest channel of the light detail) inside the coarse mask, fading to the plain mask far away [H].
        vec4 d = detail_sample(detail_tex, normalize(local_n), detail_scale);
        float p = max(d.r, max(d.g, d.b));
        m *= mix(p * 2.0, 1.0, clamp(length(VERTEX) * metres_per_unit * detail_dist, 0.0, 1.0));
    }
    float d = dot(normalize(local_n), normalize(sun_dir_local));
    float night = smoothstep(0.05, -0.2, d);
    float dist = length(VERTEX);
    float far = smoothstep(near_fade_metres, near_fade_metres * 2.5, dist);
    ALBEDO = colour * m * night * far * 1.6;
}";

    private static Shader? _cloudShader;
    private static Shader? _lightsShader;
    private static readonly Dictionary<BodyImage, ImageTexture> Textures = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Plan 2094: a cloud layer is drawn as a sphere of 256 by 128 facets, whose faces lie up to 45 m under the layer's radius on a 600 km body, so a camera flying through the layer
    /// crossed a facet at 3,956 m on a layer at 4,000 m and the sky changed in one frame (the horizon line and a 17 % step in the sky's brightness). The layer is faded out over this distance
    /// above and below it (the original game's 2D layers fade with the camera's distance from them too) [H: the distance].
    /// </summary>
    public const double FadeMetres = 600.0;

    /// <summary>
    /// Plan 2094: the shells of one body (the atmosphere's sky shell, the cloud layers, the city lights) all have the body's centre as the middle of their bounds, which is what Godot sorts transparent objects by:
    /// the order among them was a tie that a small camera move decided either way, so the sky's colour and the clouds' weight switched with the camera. An explicit order from far to near: the sky shell
    /// (<see cref="SkyShellPriority"/>), the cloud layers high to low, the lights.
    /// </summary>
    public const int SkyShellPriority = -100;
    public const int LightsPriority = -40;

    /// <summary>A higher layer is drawn first (a smaller number): -50 for the ground up to -90 for 40 km.</summary>
    public static int CloudPriority(double altitudeMetres) => -50 - (int)System.Math.Clamp(altitudeMetres / 1000.0, 0.0, 40.0);

    private sealed record Shell(MeshInstance3D Node, ShaderMaterial Material, double SpeedRadiansPerSecond, double RadiusUnits = 0);

    private readonly List<Shell> _shells = new();

    /// <summary>Clouds drawn by this body, and whether it has lights (the harness reads them).</summary>
    public int CloudCount { get; private set; }

    public bool HasLights { get; private set; }

    /// <summary>Every attached body's layers, by body name (harness).</summary>
    public static Dictionary<string, (int Clouds, bool Lights)> Attached { get; } = new();

    /// <summary>
    /// Adds the layers of <paramref name="bodyName"/> under <paramref name="root"/>, or returns null when it has none.
    /// </summary>
    /// <param name="unitsPerMetre">1 in flight; 1 / radius under the map's unit sphere.</param>
    /// <param name="layers">Render layers for the shells (the map's), or 0 for the default.</param>
    public static BodyOverlayNodes? Attach(Node3D root, string bodyName, double radiusMetres, BodyOverlays.Result overlays, double unitsPerMetre = 1.0, uint layers = 0)
    {
        var clouds = overlays.Clouds.TryGetValue(bodyName, out var c) ? c : null;
        var lights = overlays.Lights.TryGetValue(bodyName, out var l) ? l : null;
        if (clouds is null && lights is null)
            return null;
        _cloudShader ??= new Shader { Code = CloudCode };
        _lightsShader ??= new Shader { Code = LightsCode };
        var result = new BodyOverlayNodes();
        if (lights is not null)
        {
            var material = new ShaderMaterial { Shader = _lightsShader };
            material.SetShaderParameter("lights_tex", TextureOf(lights.Mask));
            // The map's units are not metres and its camera is never near the ground: no fade there.
            material.SetShaderParameter("near_fade_metres", layers != 0 ? 1e-6f : 30000f);
            material.SetShaderParameter("metres_per_unit", (float)(1.0 / unitsPerMetre));
            if (lights.LightDetail is { } detail)
            {
                material.SetShaderParameter("detail_tex", TextureOf(detail));
                material.SetShaderParameter("detail_scale", (float)(radiusMetres / LightDetailTileMetres));
            }
            material.RenderPriority = LightsPriority;
            var r = radiusMetres * (1 + LightsShellFraction) * unitsPerMetre;
            result._shells.Add(new Shell(AddShell(root, "CityLights", r, material, layers), material, 0));
            result.HasLights = true;
        }
        foreach (var layer in clouds ?? (IReadOnlyList<BodyCloudLayer>)System.Array.Empty<BodyCloudLayer>())
        {
            var material = new ShaderMaterial { Shader = _cloudShader };
            material.SetShaderParameter("cloud_tex", TextureOf(layer.Image));
            material.SetShaderParameter("metres_per_unit", (float)(1.0 / unitsPerMetre));
            if (layer.Detail is { } detail && layer.DetailScale > 0)
            {
                material.SetShaderParameter("detail_tex", TextureOf(detail));
                material.SetShaderParameter("detail_scale", (float)layer.DetailScale);
                material.SetShaderParameter("detail_dist", (float)layer.DetailDistancePerMetre);
            }
            material.SetShaderParameter("tint",new Color((float)layer.Colour[0], (float)layer.Colour[1], (float)layer.Colour[2], (float)layer.Colour[3]));
            material.RenderPriority = CloudPriority(layer.AltitudeMetres);
            var shellRadius = radiusMetres + layer.AltitudeMetres;
            material.SetShaderParameter("layer_radius", (float)(shellRadius * unitsPerMetre));
            result._shells.Add(new Shell(AddShell(root, "Clouds " + layer.Name, shellRadius * unitsPerMetre, material, layers), material,
                shellRadius > 0 ? layer.EquatorialSpeedMetresPerSecond / shellRadius : 0, shellRadius * unitsPerMetre));
            result.CloudCount++;
        }
        Attached[bodyName] = (result.CloudCount, result.HasLights);
        return result;
    }

    /// <summary>
    /// Points the night side away from the scene's sun (<paramref name="toSunGlobal"/>, the direction its light comes from: the same light the ground
    /// is lit by, so the lights and the dark ground agree) and turns the clouds for <paramref name="universalTime"/>.
    /// </summary>
    public void Update(Node3D root, Vector3 toSunGlobal, double universalTime, Vector3? cameraGlobal = null)
    {
        if (toSunGlobal.LengthSquared() < 1e-12f)
            return;
        var sunLocal = (root.GlobalTransform.Basis.Inverse() * toSunGlobal).Normalized();
        // Plan 2094: the camera's height over the body's centre, for the cloud layers' fade (none without a camera: the map's).
        var cameraRadius = cameraGlobal is { } cam ? root.ToLocal(cam).Length() : 0.0;
        foreach (var shell in _shells)
        {
            shell.Material.SetShaderParameter("sun_dir_local", sunLocal);
            if (shell.RadiusUnits > 0)
            {
                // Written only when it changed: a write dirties the material.
                // Further than twice the fade distance from the layer the fade is 1 whatever the number: it is held there, so a far body's layers are not rewritten every frame.
                var fade = cameraGlobal is null ? 0f : (float)FadeMetres;
                var held = System.Math.Clamp(cameraRadius, shell.RadiusUnits - 2 * FadeMetres, shell.RadiusUnits + 2 * FadeMetres);
                if (System.Math.Abs(held - LastCameraRadius(shell)) > 0.01 || fade != LastFade(shell))
                {
                    shell.Material.SetShaderParameter("camera_radius", (float)held);
                    shell.Material.SetShaderParameter("fade_metres", fade);
                    _written[shell] = (held, fade);
                }
            }
            if (shell.SpeedRadiansPerSecond != 0)
            {
                var turns = shell.SpeedRadiansPerSecond * universalTime / Mathf.Tau;
                shell.Material.SetShaderParameter("u_shift", (float)(turns - System.Math.Floor(turns)));
            }
        }
    }

    private readonly Dictionary<Shell, (double Radius, float Fade)> _written = new();

    private double LastCameraRadius(Shell shell) => _written.TryGetValue(shell, out var w) ? w.Radius : double.NaN;

    private float LastFade(Shell shell) => _written.TryGetValue(shell, out var w) ? w.Fade : -1f;

    /// <summary>Plan 2094 harness: the fade alpha factor the cloud layers have for a camera at this height over the datum (0 on the layer, 1 beyond <see cref="FadeMetres"/>), as the shader works it out.</summary>
    public static double FadeAt(double cameraAboveLayerMetres)
    {
        var x = System.Math.Clamp(System.Math.Abs(cameraAboveLayerMetres) / FadeMetres, 0.0, 1.0);
        return x * x * (3.0 - 2.0 * x);
    }

    private static MeshInstance3D AddShell(Node3D root, string name, double radius, ShaderMaterial material, uint layers)
    {
        var mesh = new SphereMesh { Radius = (float)radius, Height = (float)(2 * radius), RadialSegments = 256, Rings = 128 };
        var node = new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        if (layers != 0)
            node.Layers = layers;
        root.AddChild(node);
        return node;
    }

    private static ImageTexture TextureOf(BodyImage image)
    {
        if (Textures.TryGetValue(image, out var t))
            return t;
        var img = Image.CreateFromData(image.Width, image.Height, false, Image.Format.Rgba8, image.Rgba);
        img.GenerateMipmaps();
        t = ImageTexture.CreateFromImage(img);
        Textures[image] = t;
        return t;
    }
}
