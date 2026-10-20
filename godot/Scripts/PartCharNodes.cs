// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The char of an ablative heat shield (plan 448): as the ablator burns away the shield's lit surfaces darken by the shared <see cref="PartChar"/> rule (the colour
/// the part's own <c>ModuleColorChanger</c> for <c>_BurnColor</c> gives at the ablator left). <see cref="ModelBuilder"/> shares one material between every instance
/// of a part model, so each lit surface gets its own copy here (a surface override on the part's own mesh) whose albedo is the original times the char.
/// </summary>
public sealed class PartCharNodes
{
    private sealed class Slot
    {
        public StandardMaterial3D Material = null!;
        public Color Original;
    }

    private readonly CharSpec _spec;
    private readonly List<Slot> _slots = new();
    private double _applied = -1.0;

    private PartCharNodes(CharSpec spec) => _spec = spec;

    /// <summary>The ablator fraction last applied (-1 before the first frame).</summary>
    public double AppliedFraction => _applied;

    /// <summary>The char multiplier last written to the surfaces (1 before the first frame).</summary>
    public (float R, float G, float B) AppliedMultiplier { get; private set; } = (1f, 1f, 1f);

    /// <summary>Number of surface material copies the char darkens.</summary>
    public int SurfaceCount => _slots.Count;

    /// <summary>The first surface's current albedo, for the harness; null with no surface.</summary>
    public Color? FirstAlbedo => _slots.Count > 0 ? _slots[0].Material.AlbedoColor : null;

    /// <summary>The first surface's albedo before any char, for the harness; null with no surface.</summary>
    public Color? FirstOriginal => _slots.Count > 0 ? _slots[0].Original : null;

    /// <summary>Builds the char of a part, or returns null when its config has no char colour changer or the model has no lit surface.</summary>
    public static PartCharNodes? Capture(Node3D clone, PartDefinition definition)
    {
        if (CharSpec.TryRead(definition) is not { } spec)
            return null;
        var nodes = new PartCharNodes(spec);
        var copies = new Dictionary<StandardMaterial3D, StandardMaterial3D>();
        nodes.Visit(clone, copies);
        return nodes._slots.Count == 0 ? null : nodes;
    }

    private void Visit(Node node, Dictionary<StandardMaterial3D, StandardMaterial3D> copies)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D { Mesh: { } mesh } instance && !instance.HasMeta(PartLightNodes.EffectMeta) && !instance.HasMeta(PartLightNodes.LensMeta))
            {
                for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
                {
                    if ((instance.GetSurfaceOverrideMaterial(surface) ?? mesh.SurfaceGetMaterial(surface)) is not StandardMaterial3D source
                        || source.ShadingMode == BaseMaterial3D.ShadingModeEnum.Unshaded)
                        continue;
                    // One copy per source material of this part (its surfaces share it), none shared with another vessel.
                    if (!copies.TryGetValue(source, out var copy))
                    {
                        copy = (StandardMaterial3D)source.Duplicate();
                        copies[source] = copy;
                        _slots.Add(new Slot { Material = copy, Original = copy.AlbedoColor });
                    }
                    instance.SetSurfaceOverrideMaterial(surface, copy);
                }
            }
            Visit(child, copies);
        }
    }

    /// <summary>Darkens the surfaces for the ablator left (0..1 of full); writes only when the fraction changed.</summary>
    public void Apply(double ablatorFraction)
    {
        if (Math.Abs(ablatorFraction - _applied) < 1e-4)
            return;
        _applied = ablatorFraction;
        var m = PartChar.Multiplier(_spec, ablatorFraction);
        AppliedMultiplier = m;
        foreach (var slot in _slots)
            slot.Material.AlbedoColor = new Color(slot.Original.R * m.R, slot.Original.G * m.G, slot.Original.B * m.B, slot.Original.A);
    }
}
