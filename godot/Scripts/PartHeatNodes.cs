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
    /// <summary>Plan 1409: what a part is in a resource transfer.</summary>
    public enum TransferMark { None, From, To }

    private readonly List<MeshInstance3D> _meshes = new();
    private StandardMaterial3D? _overlay;
    private HeatTintColor _applied = new(0, 0, 0, -1);
    private StandardMaterial3D? _highlight;
    private bool _highlighted;
    private TransferMark _mark;
    private StandardMaterial3D? _fromMaterial;
    private StandardMaterial3D? _toMaterial;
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
        // Plan 1409: a transfer mark replaces the hover colour with its own.
        StandardMaterial3D? shown = _mark switch
        {
            TransferMark.From => _fromMaterial ??= Ui.UiKit.PartTintMaterial(Ui.UiTheme.TransferFromTint),
            TransferMark.To => _toMaterial ??= Ui.UiKit.PartTintMaterial(Ui.UiTheme.TransferToTint),
            _ => _highlighted ? _highlight : _stressBucket >= 0 ? StressMaterial(_stressBucket) : null,
        };
        if (_overlay is not null)
            _overlay.NextPass = shown;
        Material? slot = color.A > 0f ? _overlay : shown;
        foreach (var mesh in _meshes)
            mesh.MaterialOverlay = slot;
    }

    /// <summary>Plan 1409: the part's role in a resource transfer (its own colour), None for no mark.</summary>
    public TransferMark Mark => _mark;

    /// <summary>Plan 1409: marks the part as a transfer's source or target, or clears it; writes nothing when unchanged, takes effect at the next <see cref="Apply"/>.</summary>
    public void SetMark(TransferMark mark)
    {
        if (_mark == mark)
            return;
        _mark = mark;
        _dirty = true;
    }

    // Plan 1618: the stress overlay's tint, in StressBuckets steps from green (no load) to red (at the limit), shared by every part.
    private const int StressBuckets = 10;
    private static readonly StandardMaterial3D?[] StressMaterials = new StandardMaterial3D?[StressBuckets + 1];
    private int _stressBucket = -1;

    /// <summary>True while the part carries a stress overlay tint.</summary>
    public bool StressShown => _stressBucket >= 0;

    private static StandardMaterial3D StressMaterial(int bucket)
    {
        if (StressMaterials[bucket] is { } made)
            return made;
        var t = bucket / (float)StressBuckets;
        var colour = new Color(Mathf.Min(1f, 2f * t), Mathf.Min(1f, 2f * (1f - t)), 0.1f, 0.45f);
        return StressMaterials[bucket] = Ui.UiKit.PartTintMaterial(colour);
    }

    /// <summary>Plan 1618: tints the part by its joint's load over its limit (null: no stress tint); writes nothing when the step is unchanged, takes effect at the next <see cref="Apply"/>.</summary>
    public void SetStress(double? ratio)
    {
        var bucket = ratio is { } r ? (int)System.Math.Round(System.Math.Clamp(r, 0.0, 1.0) * StressBuckets) : -1;
        if (bucket == _stressBucket)
            return;
        _stressBucket = bucket;
        _dirty = true;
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
