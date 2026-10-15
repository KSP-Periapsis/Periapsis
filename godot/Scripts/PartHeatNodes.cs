// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Reentry heat tint on one part (plan 265, the Unity head's <c>PartHeatTint</c>): the colour of <see cref="HeatTint.TintFor"/> for the
/// part's temperature over its limit, drawn as an additive overlay material on every mesh of the part, so the part's own materials are
/// untouched and the glow adds to them. A part that cools back loses the overlay.
/// </summary>
public sealed class PartHeatNodes
{
    private readonly List<MeshInstance3D> _meshes = new();
    private StandardMaterial3D? _overlay;
    private HeatTintColor _applied = new(0, 0, 0, -1);

    /// <summary>The colour last written (alpha 0 when cool).</summary>
    public HeatTintColor Applied => _applied;

    /// <summary>The overlay material, or null while the part has never been tinted.</summary>
    public StandardMaterial3D? Overlay => _overlay;

    /// <summary>The part's mesh instances.</summary>
    public IReadOnlyList<MeshInstance3D> Meshes => _meshes;

    /// <summary>Collects the part's mesh instances.</summary>
    public static PartHeatNodes Capture(Node3D holder)
    {
        var heat = new PartHeatNodes();
        Collect(holder, heat._meshes);
        return heat;
    }

    private static void Collect(Node node, List<MeshInstance3D> meshes)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D { Mesh: not null } mesh)
                meshes.Add(mesh);
            Collect(child, meshes);
        }
    }

    /// <summary>Sets the tint for this frame (the ratio is kelvin over the part's limit); writes only when the colour changes.</summary>
    public void Apply(double ratio)
    {
        var color = HeatTint.TintFor(ratio);
        if (color == _applied)
            return;
        _applied = color;
        if (color.A <= 0f)
        {
            foreach (var mesh in _meshes)
                mesh.MaterialOverlay = null;
            return;
        }
        _overlay ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            CullMode = BaseMaterial3D.CullModeEnum.Back,
        };
        _overlay.AlbedoColor = new Color(color.R, color.G, color.B, color.A);
        foreach (var mesh in _meshes)
            mesh.MaterialOverlay = _overlay;
    }
}
