// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Data.Settings;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>One directional light along the snapshot's sun direction (from the primary vessel toward the star).</summary>
public sealed class SunLight
{
    private readonly DirectionalLight3D _light;
    private double _shadowDistance = GraphicsSettings.DefaultShadowDistanceMetres;
    private int _cascades = 4;
    private int _quality = GraphicsSettings.ShadowQualityOff;

    /// <summary>Plan 1650: the sun made last (the scene's), whose direction the body overlays' night side follows.</summary>
    public static SunLight? Latest { get; private set; }

    public SunLight(Node3D parent)
    {
        Latest = this;
        // Layer 1 only: the map view (plan 269) draws on layer 2 with its own light.
        _light = new DirectionalLight3D { Name = "Sun", ShadowEnabled = false, LightCullMask = 1 };
        // Plan 280: four splits over the whole draw distance, blended so a cascade edge is not a visible line. The engine's default distance is 100 m
        // and the settings window's setting (ShadowDistance) replaces it.
        _light.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
        _light.DirectionalShadowBlendSplits = true;
        ApplyShadowDistance();
        parent.AddChild(_light);
    }

    /// <summary>Whether the sun casts realtime shadows (the Godot head's graphics option, plan 273). Off by default.</summary>
    public bool Shadows
    {
        get => _light.ShadowEnabled;
        set => _light.ShadowEnabled = value;
    }

    /// <summary>The cascade count in use (2 or 4).</summary>
    public int Cascades => _cascades;

    /// <summary>The shadow quality level last set by <see cref="ShadowQuality"/> (Off until then).</summary>
    public int ShadowQualityLevel => _quality;

    /// <summary>The shadow-map size in texels the last level asked for (0 when the level is Off or none was set).</summary>
    public int ShadowMapTexels { get; private set; }

    /// <summary>Whether the last level asked for soft edges.</summary>
    public bool SoftShadows { get; private set; }

    /// <summary>
    /// Sets a shadow quality level through the shared table (<see cref="ShadowQualityRules"/>, plan 313): on or off, 2 or 4 cascades, the directional shadow atlas size and hard or soft
    /// filtering. The atlas and the filter are project-wide in Godot (one sun), so they are set on the rendering server.
    /// </summary>
    public void SetShadowQuality(int level)
    {
        var profile = ShadowQualityRules.Profile(level);
        _quality = profile.Level;
        _light.ShadowEnabled = profile.Enabled;
        if (!profile.Enabled)
        {
            ShadowMapTexels = 0;
            SoftShadows = false;
            return;
        }
        _cascades = profile.Cascades;
        // Plan 359: always four splits. Godot's two-split mode draws a dark line across the ground and sea at about twice the shadow distance (a row parallel to the
        // screen's bottom edge, deepest with the fade starting late; absent with four splits, with the blend off, or with the fade starting at 60 %). The profile's
        // cascade count stays the table's quality hint (<see cref="Cascades"/>); the splits themselves are the same fixed reaches at every level.
        _light.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
        _light.ShadowBlur = 1.0f;
        RenderingServer.DirectionalShadowAtlasSetSize(profile.Cascades == 2 ? profile.MapSizeTexels * 2 : profile.MapSizeTexels, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(profile.Soft ? RenderingServer.ShadowQuality.SoftMedium : RenderingServer.ShadowQuality.Hard);
        ShadowMapTexels = profile.MapSizeTexels;
        SoftShadows = profile.Soft;
        ApplyShadowDistance();
    }

    /// <summary>
    /// How far from the camera the sun's shadows are drawn, in metres (the shared <see cref="GraphicsSettings.ShadowDistanceMetres"/> setting, plan 280). Clamped to the
    /// setting's range.
    /// </summary>
    public double ShadowDistance
    {
        get => _shadowDistance;
        set
        {
            _shadowDistance = GraphicsSettings.ClampShadowDistance(value);
            ApplyShadowDistance();
        }
    }

    /// <summary>
    /// How much of the sun the craft sees past the planet, 0..1 (plan 283, <see cref="Periapsis.Sim.Presentation.AtmosphereRules.SunVisibility(Periapsis.Sim.Math.Vec3, Periapsis.Sim.Math.Vec3, double, double)"/>):
    /// the light's energy. The light casts no shadow of the planet, so without this a craft on the night side was lit through the ground.
    /// </summary>
    public double Level
    {
        get => _light.LightEnergy;
        set => _light.LightEnergy = (float)System.Math.Clamp(value, 0.0, 1.0);
    }

    /// <summary>
    /// Plan 480: the colour of the sun after the air it crosses (<see cref="Periapsis.Sim.Presentation.AtmosphereRules.SunlightColour"/>, brightest channel 1: white above the air, orange near the horizon).
    /// It is the light's colour, so everything the sun lights, the water's glint included, reddens with the sun's disc instead of staying white.
    /// </summary>
    public Periapsis.Sim.Math.Vec3 Tint
    {
        get => new(_light.LightColor.R, _light.LightColor.G, _light.LightColor.B);
        set => _light.LightColor = new Color((float)System.Math.Clamp(value.X, 0.0, 1.0), (float)System.Math.Clamp(value.Y, 0.0, 1.0), (float)System.Math.Clamp(value.Z, 0.0, 1.0));
    }

    /// <summary>The light's world direction toward the sun (unit).</summary>
    public Vector3 DirectionToSun => _light.GlobalBasis.Z.Normalized();

    private void ApplyShadowDistance()
    {
        _light.DirectionalShadowMaxDistance = (float)_shadowDistance;
        // Plan 329: the near cascades keep a fixed reach in metres however far the setting goes (a cascade's resolution is its reach over the map size, so a
        // first cascade of hundreds of metres made a rover's shadow mush): about 40 m, 200 m and 2 km, and the last one takes the rest. Short distances
        // squeeze them under the maximum (at 600 m: 0.067, 0.33, 0.9 of it).
        var d = System.Math.Max(_shadowDistance, 1.0);
        _light.DirectionalShadowSplit1 = (float)System.Math.Min(0.15, 40.0 / d);
        _light.DirectionalShadowSplit2 = (float)System.Math.Min(0.4, 200.0 / d);
        _light.DirectionalShadowSplit3 = (float)System.Math.Min(0.9, 2000.0 / d);
        // Godot fades the shadow out over the last part of the distance (default: from 80 %). Hold it to the last tenth so it is there almost to the setting.
        _light.DirectionalShadowFadeStart = 0.9f;
    }

    /// <summary>Plan 339 harness: points the light along a world direction toward the sun at full level (a ground view on a body far from the home one).</summary>
    public void SetWorldDirectionToSun(Vector3 toSun)
    {
        var forward = -toSun.Normalized();
        var up = System.Math.Abs(forward.Dot(Vector3.Up)) > 0.999 ? Vector3.Forward : Vector3.Up;
        _light.Basis = Basis.LookingAt(forward, up);
        Level = 1.0;
    }

    /// <summary>Points the light so its forward (−Z) runs from the sun toward the vessel.</summary>
    /// <param name="sunDirectionCameraLocal">The snapshot's camera-local unit direction toward the sun, or null if unknown.</param>
    public void Update(Float3? sunDirectionCameraLocal)
    {
        if (sunDirectionCameraLocal is not { } s)
            return;
        var toSun = GodotFrames.Direction(s).Normalized();
        var forward = -toSun;
        var up = System.Math.Abs(forward.Dot(Vector3.Up)) > 0.999 ? Vector3.Forward : Vector3.Up;
        _light.Basis = Basis.LookingAt(forward, up);
    }
}
