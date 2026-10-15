// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Parts;

namespace Periapsis.GodotHead;

/// <summary>
/// The lights of one <c>ModuleLight</c> part (plan 265, the Unity head's <c>PartLightPresenter</c>). <see cref="ModelBuilder"/> builds
/// every light of a model switched off; this turns on the ones of a part that has the module while the session says its light is on. A
/// part with a model light but no <c>ModuleLight</c> never gets a presenter, so its lights stay off.
/// </summary>
public sealed class PartLightNodes
{
    /// <summary>The name <see cref="ModelBuilder"/> gives every light node.</summary>
    public const string LightNodeName = "light";

    private readonly List<Light3D> _lights;

    private PartLightNodes(List<Light3D> lights) => _lights = lights;

    /// <summary>The part's light nodes.</summary>
    public IReadOnlyList<Light3D> Lights => _lights;

    /// <summary>Whether the lights are on now.</summary>
    public bool IsOn { get; private set; }

    /// <summary>The part's light presenter, or null when it has no <c>ModuleLight</c> or its model carries no light.</summary>
    public static PartLightNodes? Capture(Node3D holder, PartDefinition definition)
    {
        if (ModuleLightSpec.TryRead(definition) is null)
            return null;
        var lights = new List<Light3D>();
        Collect(holder, lights);
        return lights.Count == 0 ? null : new PartLightNodes(lights);
    }

    private static void Collect(Node node, List<Light3D> lights)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is Light3D light && light.Name == LightNodeName)
                lights.Add(light);
            Collect(child, lights);
        }
    }

    /// <summary>Turns every light of the part on or off.</summary>
    public void Apply(bool on)
    {
        IsOn = on;
        foreach (var light in _lights)
            light.Visible = on;
    }
}
