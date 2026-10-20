// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Reentry heat tint on one part (plan 265, the Unity head's <c>PartHeatTint</c>): the colour of <see cref="HeatTint.TintFor"/> for the
/// part's temperature over its limit, drawn as an additive overlay material on every mesh of the part, so the part's own materials are
/// untouched and the glow adds to them. A part that cools back loses the overlay. Plan 268 adds the hover highlight (<see cref="SetHighlight"/>) to the
/// same overlay slot: a mesh has only one, so the highlight is the heat overlay's next pass when both are on, and the overlay alone otherwise.
/// </summary>
public sealed class PartHeatNodes
{
    private readonly List<MeshInstance3D> _meshes = new();
    private StandardMaterial3D? _overlay;
    private HeatTintColor _applied = new(0, 0, 0, -1);
    private StandardMaterial3D? _highlight;
    private bool _highlighted;
    private bool _dirty;

    /// <summary>Plan 448: the char of an ablative shield, carried with the heat tint through a rebuild of the vessel's nodes; null for a part with none.</summary>
    public PartCharNodes? Char { get; set; }

    /// <summary>The colour last written (alpha 0 when cool).</summary>
    public HeatTintColor Applied => _applied;

    /// <summary>The overlay material, or null while the part has never been tinted.</summary>
    public StandardMaterial3D? Overlay => _overlay;

    /// <summary>True while the part is drawn highlighted (the cursor is over it).</summary>
    public bool Highlighted => _highlighted;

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
            // Plan 373: a lamp's flare and diffuser take no part in the heat tint or the hover highlight.
            if (child is MeshInstance3D { Mesh: not null } mesh && !mesh.HasMeta(PartLightNodes.EffectMeta) && !mesh.HasMeta(PartLightNodes.LensMeta))
                meshes.Add(mesh);
            Collect(child, meshes);
        }
    }

    /// <summary>Sets the tint for this frame (the ratio is kelvin over the part's limit); writes only when the colour changes.</summary>
    public void Apply(double ratio)
    {
        var color = HeatTint.TintFor(ratio);
        if (color == _applied && !_dirty)
            return;
        _applied = color;
        _dirty = false;
        if (color.A > 0f)
        {
            _overlay ??= new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                CullMode = BaseMaterial3D.CullModeEnum.Back,
            };
            _overlay.AlbedoColor = new Color(color.R, color.G, color.B, color.A);
        }
        // The highlight rides as the heat overlay's next pass, or alone.
        _highlight ??= Ui.UiKit.PartHighlightMaterial();
        if (_overlay is not null)
            _overlay.NextPass = _highlighted ? _highlight : null;
        Material? slot = color.A > 0f ? _overlay : _highlighted ? _highlight : null;
        foreach (var mesh in _meshes)
            mesh.MaterialOverlay = slot;
    }

    /// <summary>Draws the part highlighted (the cursor is over it) or not; takes effect at the next <see cref="Apply"/>.</summary>
    public void SetHighlight(bool on)
    {
        if (_highlighted == on)
            return;
        _highlighted = on;
        _dirty = true;
    }
}
