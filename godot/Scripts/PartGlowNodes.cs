// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The runtime emissive glow of one part (plan 295, the Unity head's <c>PartGlowPresenter</c>): the shared <see cref="PartGlow"/> rule gives the
/// colour each driven model object's emissive material shows (engines glow with throttle, nose cones and intakes with heat), and this class writes it into
/// the material's emission. <see cref="ModelBuilder"/> shares one material between every instance of a part model, so each driven surface gets its own copy
/// here (a surface override on the part's own mesh): one engine of a cluster glowing must not light its neighbours. The emission operator is multiply since
/// plan 284, so the colour set here times the part's emissive mask is what is drawn, and black draws nothing.
/// </summary>
public sealed class PartGlowNodes
{
    /// <summary>One material copy a glow writes, with every (channel, target) that colours it.</summary>
    public sealed class Slot
    {
        internal StandardMaterial3D Material = null!;
        internal MeshInstance3D Mesh = null!;
        internal int Surface;

        /// <summary>True for a slot whose clip drives the base colour (an unlit glow plane, plan 448) rather than the emission.</summary>
        public bool BaseColor { get; internal init; }
        internal readonly List<(PartGlow.Channel Channel, PartGlow.Target Target)> Sources = new();

        /// <summary>The colour last written (the sum of its sources, clamped at 1 per component).</summary>
        public Color Applied { get; internal set; } = new Color(-1, -1, -1);

        /// <summary>The material copy.</summary>
        public StandardMaterial3D MaterialCopy => Material;

        /// <summary>The model object path (relative to its clip's owner) of the first source, for the harness.</summary>
        public string SourcePath => Sources[0].Target.Path;
    }

    private readonly PartGlow _glow;
    private readonly List<Slot> _slots = new();

    /// <summary>Targets the clips name that resolved to no node of the built model.</summary>
    public int UnresolvedTargets { get; private set; }

    /// <summary>Targets that resolved to a node but to no emissive-masked surface (nothing to colour).</summary>
    public int UnmaskedTargets { get; private set; }

    /// <summary>The shared rule instance (positions, channels).</summary>
    public PartGlow Glow => _glow;

    /// <summary>The material copies the glow writes.</summary>
    public IReadOnlyList<Slot> Slots => _slots;

    private PartGlowNodes(PartGlow glow) => _glow = glow;

    /// <summary>Builds the glow of a part, or returns null when the part has no emissive glow animation or none of its targets has an emissive surface.</summary>
    public static PartGlowNodes? Capture(Node3D clone, PartDefinition definition, ModelExtract? model)
    {
        if (model is null || PartGlow.Create(definition, model.Animations) is not { } glow)
            return null;
        return Capture(clone, glow);
    }

    /// <summary>Plan 373: the lens glow of a light part, the clip its <c>ModuleLight</c> names (<see cref="PartGlow.CreateForLight"/>), or null when it has none.</summary>
    public static PartGlowNodes? CaptureLight(Node3D clone, PartDefinition definition, ModelExtract? model)
    {
        if (model is null || PartGlow.CreateForLight(definition, model.Animations) is not { } glow)
            return null;
        return Capture(clone, glow);
    }

    private static PartGlowNodes? Capture(Node3D clone, PartGlow glow)
    {
        var nodes = new PartGlowNodes(glow);
        var tree = new GodotClipTree();
        var bySurface = new Dictionary<(MeshInstance3D, int), Slot>();
        foreach (var channel in glow.Channels)
        {
            var owner = ClipTargets.ResolveOwner(tree, clone, channel.OwnerPath);
            foreach (var target in channel.Targets)
            {
                var node = ClipTargets.ResolveCurveTarget(tree, clone, owner, target.Path);
                if (node is null)
                {
                    nodes.UnresolvedTargets++;
                    continue;
                }
                var masked = false;
                foreach (var child in node.GetChildren())
                {
                    if (child is not MeshInstance3D { Mesh: { } mesh } instance)
                        continue;
                    for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
                    {
                        if ((instance.GetSurfaceOverrideMaterial(surface) ?? mesh.SurfaceGetMaterial(surface)) is not StandardMaterial3D source)
                            continue;
                        // Plan 448: a clip on the base colour (the Ion engine's glow plane) colours an unlit plane, which needs no emissive mask.
                        if (!target.DrivesBaseColor && (!source.EmissionEnabled || source.EmissionTexture is null))
                            continue;
                        masked = true;
                        if (!bySurface.TryGetValue((instance, surface), out var slot))
                        {
                            // The material is shared with every instance of the model: copy it for this part.
                            var copy = (StandardMaterial3D)source.Duplicate();
                            if (target.DrivesBaseColor)
                            {
                                // A glow plane is added to what is behind it, so black at rest draws nothing [H].
                                copy.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
                                copy.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                                copy.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
                                copy.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
                                copy.DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled;
                            }
                            instance.SetSurfaceOverrideMaterial(surface, copy);
                            slot = new Slot { Material = copy, Mesh = instance, Surface = surface, BaseColor = target.DrivesBaseColor };
                            bySurface[(instance, surface)] = slot;
                            nodes._slots.Add(slot);
                        }
                        slot.Sources.Add((channel, target));
                    }
                }
                if (!masked)
                    nodes.UnmaskedTargets++;
            }
        }
        return nodes._slots.Count == 0 ? null : nodes;
    }

    /// <summary>Advances the shared rule by <paramref name="deltaSeconds"/> and writes each driven material's emission (only when it changed).</summary>
    public void Apply(double deltaSeconds, in GlowInputs inputs)
    {
        _glow.Step(deltaSeconds, inputs);
        foreach (var slot in _slots)
        {
            float r = 0f, g = 0f, b = 0f;
            foreach (var (channel, target) in slot.Sources)
            {
                var c = channel.ColorOf(target);
                r += c.R;
                g += c.G;
                b += c.B;
            }
            var color = new Color(Math.Min(r, 1f), Math.Min(g, 1f), Math.Min(b, 1f));
            if (color == slot.Applied)
                continue;
            slot.Applied = color;
            if (slot.BaseColor)
                slot.Material.AlbedoColor = color;
            else
                slot.Material.Emission = color;
        }
    }
}
