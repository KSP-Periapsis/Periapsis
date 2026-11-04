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

    /// <summary>One model object a motion clip (a jet's nozzle, plan 501) moves, with its transform as the model stores it.</summary>
    public sealed class MotionTarget
    {
        internal string Path = "";
        internal Node3D Node = null!;
        internal ClipTransformPose Rest;
    }

    /// <summary>One light a motion clip animates: the light node the model builder put under the clip's target object.</summary>
    public sealed class MotionLight
    {
        internal PartGlow.LightTarget Target = null!;
        internal Light3D Light = null!;
        internal double BaseEnergy;
        internal double AppliedIntensity = -1.0;

        /// <summary>The light node, for the harness.</summary>
        public Light3D Node => Light;
    }

    /// <summary>The nodes one <see cref="PartGlow.MotionChannel"/> moves.</summary>
    public sealed class MotionSlot
    {
        internal PartGlow.MotionChannel Channel = null!;
        internal readonly List<MotionTarget> Targets = new();
        internal readonly List<MotionLight> Lights = new();
        internal double AppliedPosition = -1.0;

        /// <summary>The motion channel.</summary>
        public PartGlow.MotionChannel Source => Channel;

        /// <summary>The nodes whose transform the clip drives.</summary>
        public IReadOnlyList<Node3D> TargetNodes => Targets.ConvertAll(t => t.Node);

        /// <summary>The lights the clip drives.</summary>
        public IReadOnlyList<MotionLight> LightNodes => Lights;
    }

    private readonly PartGlow _glow;
    private readonly List<Slot> _slots = new();
    private readonly List<MotionSlot> _motionSlots = new();

    /// <summary>The throttle clips that move the model or a light (a jet's nozzle and exhaust light, plan 501).</summary>
    public IReadOnlyList<MotionSlot> MotionSlots => _motionSlots;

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
            if (channel.Colour is not null)
            {
                nodes.CaptureColour(clone, channel, bySurface);
                continue;
            }
            if (channel.Own != PartGlow.OwnGlowRegion.None)
            {
                nodes.CaptureOwn(clone, channel, bySurface);
                continue;
            }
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
        foreach (var motion in glow.Motions)
            nodes.CaptureMotion(tree, clone, motion);
        return nodes._slots.Count == 0 && nodes._motionSlots.Count == 0 ? null : nodes;
    }

    /// <summary>
    /// Plan 690: the project's own glow of a part whose model has no glow clip. The surfaces that glow are the ones that carry an emissive mask (the models have the masks of their
    /// glow where only the clip that drives them is missing); a part with no mask glows on every mesh (a nose cone) or on the meshes whose centre lies in the lowest
    /// <see cref="GlowDesign.NozzleRegionFraction"/> of its height (an engine), lit as a whole by their own texture. Each surface gets its own material copy, black until the channel lights it.
    /// </summary>
    private void CaptureOwn(Node3D clone, PartGlow.Channel channel, Dictionary<(MeshInstance3D, int), Slot> bySurface)
    {
        var meshes = new List<(MeshInstance3D Instance, double CentreY)>();
        double minY = double.MaxValue, maxY = double.MinValue;
        void Visit(Node node, Transform3D toClone)
        {
            foreach (var child in node.GetChildren())
            {
                if (child is not Node3D spatial)
                    continue;
                var local = toClone * spatial.Transform;
                if (spatial is MeshInstance3D { Mesh: { } mesh } instance)
                {
                    var box = local * mesh.GetAabb();
                    minY = Math.Min(minY, box.Position.Y);
                    maxY = Math.Max(maxY, box.End.Y);
                    meshes.Add((instance, box.GetCenter().Y));
                }
                Visit(spatial, local);
            }
        }
        Visit(clone, Transform3D.Identity);
        if (meshes.Count == 0)
            return;
        var limit = minY + (maxY - minY) * GlowDesign.NozzleRegionFraction;
        var target = channel.Targets[0];
        // First choice: the surfaces that carry an emissive mask (the models have the masks of their glow even where the clip that drives them is missing).
        // Second: with no mask on the part, every mesh of a nose cone, or the meshes in the nozzle region of an engine, lit as a whole by their own texture.
        var masked = false;
        var bellNamed = false;
        foreach (var (instance, _) in meshes)
        {
            var mesh = instance.Mesh!;
            for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            {
                if ((instance.GetSurfaceOverrideMaterial(surface) ?? mesh.SurfaceGetMaterial(surface)) is StandardMaterial3D { EmissionEnabled: true, EmissionTexture: not null })
                {
                    masked = true;
                    // An engine glows on its bell: when a masked mesh is named for one (the Mainsail's "Nozzle"), only those meshes glow, not the pistons and cowls that share a mask.
                    bellNamed |= IsBellName(instance.Name);
                }
            }
        }
        foreach (var (instance, centre) in meshes)
        {
            if (!masked && channel.Own == PartGlow.OwnGlowRegion.Nozzle && centre > limit)
                continue;
            if (masked && bellNamed && channel.Own == PartGlow.OwnGlowRegion.Nozzle && !IsBellName(instance.Name))
                continue;
            var mesh = instance.Mesh!;
            for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
            {
                if ((instance.GetSurfaceOverrideMaterial(surface) ?? mesh.SurfaceGetMaterial(surface)) is not StandardMaterial3D source)
                    continue;
                if (masked && (!source.EmissionEnabled || source.EmissionTexture is null))
                    continue;
                if (!bySurface.TryGetValue((instance, surface), out var slot))
                {
                    var copy = (StandardMaterial3D)source.Duplicate();
                    if (!masked)
                    {
                        copy.EmissionEnabled = true;
                        copy.EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply;
                        copy.EmissionTexture = source.AlbedoTexture;
                    }
                    copy.Emission = new Color(0, 0, 0);
                    copy.EmissionEnergyMultiplier = (float)GlowDesign.OwnEmissionEnergy;
                    instance.SetSurfaceOverrideMaterial(surface, copy);
                    slot = new Slot { Material = copy, Mesh = instance, Surface = surface };
                    bySurface[(instance, surface)] = slot;
                    _slots.Add(slot);
                }
                slot.Sources.Add((channel, target));
            }
        }
    }

    /// <summary>
    /// Plan 1403: a module colour (<c>ModuleColorChanger</c> driven by part state). Emissive: every surface that carries an emissive mask, except the excluded renderer (or only the included one);
    /// base colour (an unlit tint such as <c>_TintColor</c>): the surfaces of the included renderer, drawn added like the glow plane of plan 448. A renderer is a mesh whose own name or whose parent
    /// object's name is the module's renderer name.
    /// </summary>
    private void CaptureColour(Node3D clone, PartGlow.Channel channel, Dictionary<(MeshInstance3D, int), Slot> bySurface)
    {
        var colour = channel.Colour!;
        var target = channel.Targets[0];
        // Plan 1447: a model node is also known by the name it was authored with (Godot renames a second sibling of the same name: the several thruster transforms of an RCS block).
        static bool NodeIs(Node node, string name) =>
            string.Equals(node.Name, name, StringComparison.OrdinalIgnoreCase)
            || (node.HasMeta(ModelBuilder.ModelNodeNameMeta) && string.Equals(node.GetMeta(ModelBuilder.ModelNodeNameMeta).AsString(), name, StringComparison.OrdinalIgnoreCase));
        // Plan 1452: one nozzle of an RCS block. The sim's n-th nozzle is the n-th leaf (depth first) below the objects named by the block's thruster transform name; only the meshes in that leaf's
        // subtree (or the leaf's own mesh) take the colour. A block with fewer nozzles than the driver's index has no such leaf and the driver stays unmatched.
        Node? anchor = null;
        if (colour.NodeIndex >= 0 && colour.IncludedRenderer is { } nozzleName)
        {
            var leaves = new List<Node>();
            void Leaves(Node node, bool inside)
            {
                var here = inside || NodeIs(node, nozzleName);
                var kids = node.GetChildren();
                if (here && kids.Count == 0)
                    leaves.Add(node);
                foreach (var child in kids)
                    Leaves(child, here);
            }
            Leaves(clone, false);
            if (colour.NodeIndex >= leaves.Count)
                return;
            anchor = leaves[colour.NodeIndex];
        }
        bool Named(MeshInstance3D instance, string name)
        {
            if (anchor is not null)
            {
                for (Node? up = instance; up is not null; up = up.GetParent())
                    if (ReferenceEquals(up, anchor))
                        return true;
                return false;
            }
            if (NodeIs(instance, name) || (instance.GetParent() is { } parent && NodeIs(parent, name)))
                return true;
            if (!colour.IncludeDescendants)
                return false;
            for (var up = instance.GetParent(); up is not null && !ReferenceEquals(up, clone.GetParent()); up = up.GetParent())
                if (NodeIs(up, name))
                    return true;
            return false;
        }
        // Plan 1472: a colour changer's renderer filter is a comma-separated list (the plural keys); a surface is named when it is any of them.
        bool NamedAny(MeshInstance3D instance, string names)
        {
            foreach (var name in names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (Named(instance, name))
                    return true;
            return false;
        }
        var any = false;
        void Visit(Node node)
        {
            foreach (var child in node.GetChildren())
            {
                if (child is MeshInstance3D { Mesh: { } mesh } instance
                    && (colour.IncludedRenderer is null || NamedAny(instance, colour.IncludedRenderer))
                    && (colour.ExcludedRenderer is null || !NamedAny(instance, colour.ExcludedRenderer)))
                {
                    for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
                    {
                        if ((instance.GetSurfaceOverrideMaterial(surface) ?? mesh.SurfaceGetMaterial(surface)) is not StandardMaterial3D source)
                            continue;
                        // Plan 1447: a module that names the renderer it colours (an RCS block's nozzle) colours it whole, with or without an emission mask.
                        if (!colour.DrivesBaseColor && (!source.EmissionEnabled || source.EmissionTexture is null) && colour.IncludedRenderer is null)
                            continue;
                        any = true;
                        if (!bySurface.TryGetValue((instance, surface), out var slot))
                        {
                            var copy = (StandardMaterial3D)source.Duplicate();
                            if (!colour.DrivesBaseColor && !copy.EmissionEnabled)
                            {
                                copy.EmissionEnabled = true;
                                copy.Emission = new Color(0, 0, 0);
                            }
                            if (colour.DrivesBaseColor)
                            {
                                copy.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
                                copy.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                                copy.BlendMode = BaseMaterial3D.BlendModeEnum.Add;
                                copy.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
                                copy.DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled;
                                copy.AlbedoColor = new Color(0, 0, 0);
                            }
                            instance.SetSurfaceOverrideMaterial(surface, copy);
                            slot = new Slot { Material = copy, Mesh = instance, Surface = surface, BaseColor = colour.DrivesBaseColor };
                            bySurface[(instance, surface)] = slot;
                            _slots.Add(slot);
                        }
                        slot.Sources.Add((channel, target));
                    }
                }
                Visit(child);
            }
        }
        Visit(clone);
        if (!any)
            UnmaskedTargets++;
    }

    private static bool IsBellName(string name) =>
        name.Contains("nozzle", StringComparison.OrdinalIgnoreCase) || name.Contains("bell", StringComparison.OrdinalIgnoreCase);

    private void CaptureMotion(GodotClipTree tree, Node3D clone, PartGlow.MotionChannel motion)
    {
        var owner = ClipTargets.ResolveOwner(tree, clone, motion.OwnerPath);
        var slot = new MotionSlot { Channel = motion };
        var paths = new HashSet<string>(StringComparer.Ordinal);
        if (motion.MovesTransforms)
        {
            foreach (var curve in motion.Clip.Curves)
            {
                if (curve.Kind == AnimationCurveKind.Transform && curve.Keys.Count > 0)
                    paths.Add(curve.TargetPath);
            }
        }
        var seen = new HashSet<Node3D>();
        foreach (var path in paths)
        {
            var node = ClipTargets.ResolveCurveTarget(tree, clone, owner, path);
            if (node is null || !seen.Add(node))
                continue;
            var (position, rotation, scale) = GodotFrames.ToModelTrs(node.Transform);
            slot.Targets.Add(new MotionTarget
            {
                Path = path,
                Node = node,
                Rest = new ClipTransformPose(new Periapsis.Sim.Math.Vec3(position.X, position.Y, position.Z),
                    new Periapsis.Sim.Math.Quat(rotation.X, rotation.Y, rotation.Z, rotation.W), new Periapsis.Sim.Math.Vec3(scale.X, scale.Y, scale.Z)),
            });
        }
        foreach (var lightTarget in motion.Lights)
        {
            var node = ClipTargets.ResolveCurveTarget(tree, clone, owner, lightTarget.Path);
            if (node is null)
                continue;
            foreach (var child in node.GetChildren())
            {
                if (child is Light3D light && light.Name == PartLightNodes.LightNodeName)
                {
                    slot.Lights.Add(new MotionLight { Target = lightTarget, Light = light, BaseEnergy = light.LightEnergy });
                    break;
                }
            }
        }
        if (slot.Targets.Count > 0 || slot.Lights.Count > 0)
            _motionSlots.Add(slot);
    }

    private void ApplyMotion(in GlowInputs inputs)
    {
        foreach (var slot in _motionSlots)
        {
            // The clip of the mode that is not running leaves the model as the running mode's clip posed it (the engine's own weight is zero).
            if (slot.Channel.Spec.Kind != GlowDriverKind.EngineMode && !PartGlow.ModeMatches(slot.Channel.EngineMode, inputs.SecondaryMode))
                continue;
            var position = slot.Channel.Position;
            if (Math.Abs(position - slot.AppliedPosition) < 1e-6)
                continue;
            slot.AppliedPosition = position;
            if (slot.Channel.Spins)
            {
                // Plan 690 (owner design): a spin turns each target about its own Z axis (the axis the stock fan clip rotates about) by the phase of the loop. The stock
                // clip is not sampled: its keys are 160 degrees apart, which no interpolation of keys turns into a smooth spin.
                foreach (var target in slot.Targets)
                {
                    var turned = target.Rest.Rotation * Periapsis.Sim.Math.Quat.FromAxisAngle(Periapsis.Sim.Math.Vec3.UnitZ, position * 2.0 * Math.PI);
                    target.Node.Transform = GodotFrames.ModelNodeTransform(
                        new Vector3(target.Rest.Position.X, target.Rest.Position.Y, target.Rest.Position.Z),
                        new Quaternion((float)turned.X, (float)turned.Y, (float)turned.Z, (float)turned.W),
                        new Vector3(target.Rest.Scale.X, target.Rest.Scale.Y, target.Rest.Scale.Z));
                }
            }
            else if (slot.Targets.Count > 0)
            {
                var rest = new Dictionary<string, ClipTransformPose>(StringComparer.Ordinal);
                foreach (var target in slot.Targets)
                    rest[target.Path] = target.Rest;
                var sampled = ClipPose.SampleAll(slot.Channel.Clip, slot.Channel.Time, rest, out _);
                foreach (var target in slot.Targets)
                {
                    if (!sampled.TryGetValue(target.Path, out var pose))
                        continue;
                    target.Node.Transform = GodotFrames.ModelNodeTransform(
                        new Vector3(pose.Position.X, pose.Position.Y, pose.Position.Z),
                        new Quaternion(pose.Rotation.X, pose.Rotation.Y, pose.Rotation.Z, pose.Rotation.W),
                        new Vector3(pose.Scale.X, pose.Scale.Y, pose.Scale.Z));
                }
            }
            foreach (var light in slot.Lights)
            {
                if (slot.Channel.IntensityOf(light.Target) is { } intensity)
                {
                    light.AppliedIntensity = intensity;
                    light.Light.LightEnergy = (float)intensity;
                    light.Light.Visible = intensity > 1e-3;
                }
                if (slot.Channel.ColorOf(light.Target) is { } colour)
                    light.Light.LightColor = new Color(Math.Clamp(colour.R, 0f, 1f), Math.Clamp(colour.G, 0f, 1f), Math.Clamp(colour.B, 0f, 1f));
            }
        }
    }

    /// <summary>Advances the shared rule by <paramref name="deltaSeconds"/> and writes each driven material's emission (only when it changed).</summary>
    public void Apply(double deltaSeconds, in GlowInputs inputs)
    {
        _glow.Step(deltaSeconds, inputs);
        if (_motionSlots.Count > 0)
            ApplyMotion(inputs);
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
