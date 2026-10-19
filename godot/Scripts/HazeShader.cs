// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 351: distance haze on the ground and the sea. The rules are <see cref="Periapsis.Sim.Presentation.AerialPerspectiveRules"/> (one closed-form optical depth per pixel, the haze
/// colour the sky colour toward the horizon); this file holds the global shader parameters the terrain and water shaders read, and the GLSL both include. A surface's lit colour
/// is multiplied by one minus the haze and the haze colour added as emission, so the haze is applied after lighting without Godot's scene fog (one value for the whole frame, which cannot
/// follow the camera's height over the ground). Buildings and craft are not hazed (they are within a few kilometres of the camera, where the haze is a few per cent).
/// </summary>
public static class HazeShader
{
    private static bool _added;

    /// <summary>Registers the global parameters (once). Must run before a shader that declares them is compiled.</summary>
    public static void EnsureGlobals()
    {
        if (_added)
            return;
        _added = true;
        RenderingServer.GlobalShaderParameterAdd("haze_a", RenderingServer.GlobalShaderParameterType.Vec4, new Vector4(0f, 8400f, 0f, 0.85f));
        RenderingServer.GlobalShaderParameterAdd("haze_w", RenderingServer.GlobalShaderParameterType.Float, 0f);
        RenderingServer.GlobalShaderParameterAdd("haze_up", RenderingServer.GlobalShaderParameterType.Vec3, Vector3.Up);
        RenderingServer.GlobalShaderParameterAdd("haze_col", RenderingServer.GlobalShaderParameterType.Vec3, new Vector3(0.5f, 0.6f, 0.8f));
    }

    /// <summary>Sets this frame's haze (extinction 0 = none).</summary>
    public static void Set(double extinctionPerMetre, double scaleHeightMetres, double cameraAltitudeMetres, double maxOpacity, double weight, Vector3 upWorld, Vector3 colourLinear)
    {
        EnsureGlobals();
        RenderingServer.GlobalShaderParameterSet("haze_a", new Vector4((float)extinctionPerMetre, (float)scaleHeightMetres, (float)cameraAltitudeMetres, (float)maxOpacity));
        RenderingServer.GlobalShaderParameterSet("haze_w", (float)weight);
        RenderingServer.GlobalShaderParameterSet("haze_up", upWorld);
        RenderingServer.GlobalShaderParameterSet("haze_col", colourLinear);
    }

    /// <summary>The GLSL: the three globals and <c>haze_opacity(view-space position, view matrix)</c>, the share of the surface's colour the haze replaces (0 to the maximum).</summary>
    public const string Chunk = @"
global uniform vec4 haze_a;
global uniform float haze_w;
global uniform vec3 haze_up;
global uniform vec3 haze_col;

// The optical depth of a straight ray through an exponential air column: extinction haze_a.x per metre at sea level, scale height haze_a.y, camera at altitude haze_a.z; `p` is the
// surface's position relative to the camera (view space), `view_matrix` turns the world up direction into view space. AerialPerspectiveRules.OpticalDepth is the CPU twin.
float haze_opacity(vec3 p, mat4 view_matrix) {
    if (haze_a.x <= 0.0) { return 0.0; }
    float s = length(p);
    if (s < 1.0) { return 0.0; }
    vec3 up_v = normalize((view_matrix * vec4(haze_up, 0.0)).xyz);
    float x = clamp(dot(p, up_v) / haze_a.y, -30.0, 30.0);
    float f = abs(x) < 0.001 ? 1.0 - 0.5 * x : (1.0 - exp(-x)) / x;
    float tau = haze_a.x * exp(-min(haze_a.z, 50.0 * haze_a.y) / haze_a.y) * s * f;
    // Plan 379: the raw opacity (capped) times the weight (strength times the fade toward space), AerialPerspectiveRules.Drawn.
    return min(1.0 - exp(-tau), haze_a.w) * haze_w;
}
";
}
