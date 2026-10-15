// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>One directional light along the snapshot's sun direction (from the primary vessel toward the star).</summary>
public sealed class SunLight
{
    private readonly DirectionalLight3D _light;

    public SunLight(Node3D parent)
    {
        // Layer 1 only: the map view (plan 269) draws on layer 2 with its own light.
        _light = new DirectionalLight3D { Name = "Sun", ShadowEnabled = false, LightCullMask = 1 };
        parent.AddChild(_light);
    }

    /// <summary>Whether the sun casts realtime shadows (the Godot head's graphics option, plan 273). Off by default.</summary>
    public bool Shadows
    {
        get => _light.ShadowEnabled;
        set => _light.ShadowEnabled = value;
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
