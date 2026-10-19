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
/// The lights of one part (plans 265 and 373): a <c>ModuleLight</c> lamp (spotlight, navigation, strip, dome and ground lights, the landing gear's own lamp) and the
/// cabin and docking-port lights of a <c>ModuleColorChanger</c> in the <c>Light</c> action group (cockpits, pods, crew cabins). The session's light switch drives all of
/// them; this class turns the switch into what is drawn.
/// <para>
/// <b>A fade.</b> The switch is on or off; the picture is not. A light comes up and goes down at its config's speed (<c>lightBrightenSpeed</c> and <c>lightDimSpeed</c>, 2.5
/// full brightnesses a second; a colour changer's <c>animRate</c>, 0.8 a second), so <see cref="Level"/> is the brightness now, 0..1, and everything below follows it.
/// </para>
/// <para>
/// <b>What is drawn.</b> (1) The model's light node (<see cref="ModelBuilder"/> builds every light off): spot or point, the model's colour, range and cone angle, at the
/// light's own transform, with the energy the lit state has (<see cref="PrepareTemplate"/>: the final key of the clip's intensity curve, because a stored intensity of 0 is
/// the dark state of seven of the fourteen lamp models). (2) The glow: the lamp's lens (its clip's <c>_EmissiveColor</c>, or the light's colour on the lens when the
/// model has no such clip) and the flare quad (<see cref="EffectMeta"/>), which is drawn only while lit and never highlighted or picked. (3) For a colour changer, the
/// emissive colour of every emissive surface of the part, along the config's red, green and blue curves.
/// </para>
/// <para>
/// <b>A limit.</b> Of the lit lamps only the best <c>MaximumActiveLights</c> are real lights (<see cref="ActiveLightSelector"/>, chosen by <see cref="VesselNodes"/>); a lamp
/// beyond the limit keeps its glow and flare and throws no light (<see cref="SetReal"/>).
/// </para>
/// </summary>
public sealed class PartLightNodes
{
    /// <summary>The name <see cref="ModelBuilder"/> gives every light node.</summary>
    public const string LightNodeName = "light";

    /// <summary>
    /// Metadata on a mesh that is a light's glow, flare or cone (an additive surface of a lamp part): drawn only while the light is lit, and never part of the hover or
    /// selection highlight or of a click's target.
    /// </summary>
    public const string EffectMeta = "light_effect";

    /// <summary>Metadata on a mesh that is a lamp's diffuser (the object <c>lightMeshRendererName</c> names, when it is a small lens and not the part's body): always drawn, never highlighted or picked.</summary>
    public const string LensMeta = "light_lens";

    private const string LitEnergyMeta = "lit_energy";
    private const double LevelEpsilon = 0.002;

    private sealed class EmissiveSlot
    {
        public StandardMaterial3D Material = null!;
        public Color Applied = new(-1, -1, -1);
    }

    private readonly List<Light3D> _lights;
    private readonly List<bool> _real = new();
    private readonly List<MeshInstance3D> _effects = new();
    private readonly List<EmissiveSlot> _lensSlots = new();
    private readonly List<EmissiveSlot> _colourSlots = new();
    private readonly ModuleLightSpec? _module;
    private readonly ColorChangerSpec? _colour;
    private PartGlowNodes? _lensGlow;
    private double _colourLevel;
    private bool _effectsShown;

    private PartLightNodes(List<Light3D> lights, ModuleLightSpec? module, ColorChangerSpec? colour)
    {
        _lights = lights;
        _module = module;
        _colour = colour;
        foreach (var light in lights)
        {
            _real.Add(true);
            if (!light.HasMeta(LitEnergyMeta))
                light.SetMeta(LitEnergyMeta, light.LightEnergy);
        }
    }

    /// <summary>The part's light nodes.</summary>
    public IReadOnlyList<Light3D> Lights => _lights;

    /// <summary>Whether the light is switched on (the target the level moves toward).</summary>
    public bool IsOn { get; private set; }

    /// <summary>The lamp's brightness now, 0..1: the switch, faded at the config's speed.</summary>
    public double Level { get; private set; }

    /// <summary>The cabin light's position now, 0..1 (a colour changer; 0 when the part has none).</summary>
    public double ColourLevel => _colourLevel;

    /// <summary>True when the lamp and cabin light have reached the switch (no fade is running).</summary>
    public bool Settled => IsOn ? Level >= 1.0 - 1e-9 && (_colour is null || _colourLevel >= 1.0 - 1e-9)
        : Level <= 1e-9 && (_colour is null || _colourLevel <= 1e-9);

    /// <summary>The flare, glow and cone meshes of the lamp (drawn only while lit).</summary>
    public IReadOnlyList<MeshInstance3D> EffectMeshes => _effects;

    /// <summary>The emissive surfaces the cabin light drives (copies of the part's own materials).</summary>
    public int CabinSurfaces => _colourSlots.Count;

    /// <summary>The emissive surfaces of the lamp's lens the light drives, from its clip or, without one, from the light's colour.</summary>
    public int LensSurfaces => _lensGlow?.Slots.Count ?? _lensSlots.Count;

    /// <summary>The emissive colour the first cabin surface shows now, or null when the part has none (the harness reads it).</summary>
    public Color? CabinColour => _colourSlots.Count > 0 ? _colourSlots[0].Material.Emission : null;

    /// <summary>The emissive colour the first lens surface shows now, or null when the lamp has none.</summary>
    public Color? LensColour =>
        _lensGlow is { Slots.Count: > 0 } glow ? glow.Slots[0].Material.Emission : _lensSlots.Count > 0 ? _lensSlots[0].Material.Emission : null;

    /// <summary>The energy of light <paramref name="index"/> at full brightness (the lit state of its model).</summary>
    public double LitEnergy(int index) => _lights[index].HasMeta(LitEnergyMeta) ? _lights[index].GetMeta(LitEnergyMeta).AsDouble() : _lights[index].LightEnergy;

    /// <summary>The brightness of light <paramref name="index"/> now: its lit energy times the level. 0 while off.</summary>
    public double Energy(int index) => LitEnergy(index) * Level;

    /// <summary>The range of light <paramref name="index"/>, metres.</summary>
    public double Range(int index) => _lights[index] switch
    {
        SpotLight3D spot => spot.SpotRange,
        OmniLight3D omni => omni.OmniRange,
        _ => 0.0,
    };

    /// <summary>Whether light <paramref name="index"/> is a real light (the budget chose it) rather than glow only.</summary>
    public bool IsReal(int index) => _real[index];

    /// <summary>
    /// Makes light <paramref name="index"/> a real light or glow only. The node is shown when it is real and has any brightness; the glow does not depend on it.
    /// </summary>
    public void SetReal(int index, bool real)
    {
        _real[index] = real;
        var visible = real && Level > LevelEpsilon;
        if (_lights[index].Visible != visible)
            _lights[index].Visible = visible;
    }

    /// <summary>Makes the model's light nodes and the lamp's flare ready (energy of the lit state, flares and glows hidden) on a freshly built part template. Editor and flight use the same call.</summary>
    public static void PrepareTemplate(Node3D clone, PartDefinition definition, ModelExtract? model)
    {
        var module = ModuleLightSpec.TryRead(definition);
        if (module is null)
            return;
        var lights = new List<Light3D>();
        Collect(clone, lights);
        foreach (var light in lights)
        {
            var objectName = light.GetParent() is Node parent && parent.HasMeta(ModelBuilder.ModelNodeNameMeta) ? parent.GetMeta(ModelBuilder.ModelNodeNameMeta).AsString() : "";
            var lit = model is not null && string.Equals(objectName, module.Value.LightName, StringComparison.Ordinal)
                ? ModelLights.LitIntensity(model, objectName, module.Value.AnimationName, (float)light.LightEnergy)
                : light.LightEnergy;
            light.SetMeta(LitEnergyMeta, lit);
            light.LightEnergy = lit;
        }

        var meshes = new List<MeshInstance3D>();
        CollectMeshes(clone, meshes);
        foreach (var mesh in meshes)
        {
            if (!IsAdditive(mesh))
                continue;
            mesh.SetMeta(EffectMeta, true);
            mesh.Visible = false;
        }
        MarkLens(clone, module.Value, meshes);
    }

    private static void MarkLens(Node3D clone, ModuleLightSpec module, List<MeshInstance3D> meshes)
    {
        if (module.LightMeshRendererName is not { } lensName || GodotClipTree.Find(clone, lensName) is not { } lensNode)
            return;
        // The renderer a lamp names is sometimes the whole part (the navigation light's body is "light_03"): only a small lens is a diffuser.
        var whole = BoxOf(meshes, clone);
        var lensMeshes = new List<MeshInstance3D>();
        foreach (var child in lensNode.GetChildren())
        {
            if (child is MeshInstance3D { Mesh: not null } mesh && !mesh.HasMeta(EffectMeta))
                lensMeshes.Add(mesh);
        }
        if (lensMeshes.Count == 0)
            return;
        var lens = BoxOf(lensMeshes, clone);
        if (MaxSide(lens) > 0.5 * MaxSide(whole))
            return;
        foreach (var mesh in lensMeshes)
            mesh.SetMeta(LensMeta, true);
    }

    private static double MaxSide(Aabb box) => Math.Max(box.Size.X, Math.Max(box.Size.Y, box.Size.Z));

    /// <summary>The box of the meshes in the clone's space.</summary>
    private static Aabb BoxOf(List<MeshInstance3D> meshes, Node3D clone)
    {
        Aabb? box = null;
        foreach (var mesh in meshes)
        {
            if (mesh.Mesh is null || mesh.HasMeta(EffectMeta))
                continue;
            var local = TransformToClone(mesh, clone) * mesh.Mesh.GetAabb();
            box = box is { } b ? b.Merge(local) : local;
        }
        return box ?? new Aabb(Vector3.Zero, Vector3.One);
    }

    private static Transform3D TransformToClone(Node3D node, Node3D clone)
    {
        var t = Transform3D.Identity;
        Node? current = node;
        while (current is Node3D n && !ReferenceEquals(n, clone))
        {
            t = n.Transform * t;
            current = n.GetParent();
        }
        return t;
    }

    private static bool IsAdditive(MeshInstance3D mesh)
    {
        if (mesh.Mesh is not { } m)
            return false;
        for (var i = 0; i < m.GetSurfaceCount(); i++)
        {
            if ((mesh.GetSurfaceOverrideMaterial(i) ?? m.SurfaceGetMaterial(i)) is not BaseMaterial3D { BlendMode: BaseMaterial3D.BlendModeEnum.Add })
                return false;
        }
        return m.GetSurfaceCount() > 0;
    }

    /// <summary>
    /// The light presenter of a part, or null when it has no <c>ModuleLight</c> with a light node and no cabin light with an emissive surface. The part's template must
    /// have gone through <see cref="PrepareTemplate"/>.
    /// </summary>
    public static PartLightNodes? Capture(Node3D holder, Node3D clone, PartDefinition definition, ModelExtract? model)
    {
        var module = ModuleLightSpec.TryRead(definition);
        var colour = ColorChangerSpec.TryRead(definition);
        if (module is null && colour is null)
            return null;
        var lights = new List<Light3D>();
        if (module is not null)
            Collect(holder, lights);
        var nodes = new PartLightNodes(lights, lights.Count > 0 ? module : null, colour);

        if (lights.Count > 0)
        {
            var meshes = new List<MeshInstance3D>();
            CollectMeshes(holder, meshes);
            foreach (var mesh in meshes)
            {
                if (mesh.HasMeta(EffectMeta))
                    nodes._effects.Add(mesh);
            }
            nodes._lensGlow = PartGlowNodes.CaptureLight(clone, definition, model);
            if (nodes._lensGlow is null && module?.LightMeshRendererName is { } lensName && GodotClipTree.Find(clone, lensName) is { } lensNode)
                CopyEmissive(lensNode, nodes._lensSlots, onlyLens: true);
        }
        if (colour is not null)
            CopyEmissive(clone, nodes._colourSlots, onlyLens: false);

        return lights.Count == 0 && nodes._colourSlots.Count == 0 ? null : nodes;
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

    private static void CollectMeshes(Node node, List<MeshInstance3D> meshes)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D { Mesh: not null } mesh)
                meshes.Add(mesh);
            CollectMeshes(child, meshes);
        }
    }

    /// <summary>Gives every emissive-masked surface under <paramref name="root"/> a material copy of its own (the part model's materials are shared by every instance) and lists them.</summary>
    private static void CopyEmissive(Node root, List<EmissiveSlot> slots, bool onlyLens)
    {
        var meshes = new List<MeshInstance3D>();
        if (onlyLens)
        {
            foreach (var child in root.GetChildren())
            {
                if (child is MeshInstance3D { Mesh: not null } mesh)
                    meshes.Add(mesh);
            }
        }
        else
        {
            CollectMeshes(root, meshes);
        }
        foreach (var mesh in meshes)
        {
            if (mesh.HasMeta(EffectMeta) || mesh.Mesh is not { } m)
                continue;
            for (var surface = 0; surface < m.GetSurfaceCount(); surface++)
            {
                if ((mesh.GetSurfaceOverrideMaterial(surface) ?? m.SurfaceGetMaterial(surface)) is not StandardMaterial3D { EmissionEnabled: true, EmissionTexture: not null } source)
                    continue;
                var copy = (StandardMaterial3D)source.Duplicate();
                mesh.SetSurfaceOverrideMaterial(surface, copy);
                slots.Add(new EmissiveSlot { Material = copy });
            }
        }
    }

    /// <summary>
    /// Turns the lights on or off at once, no fade (the vessel editor and the harness). The same as <see cref="Apply(bool, double)"/> with a step long enough to finish.
    /// </summary>
    public void Apply(bool on) => Apply(on, 1e6);

    /// <summary>
    /// Moves the lamp and the cabin light toward the switch by <paramref name="deltaSeconds"/> and writes what changed: the light nodes' energy and visibility (a light the budget
    /// did not choose stays dark), the flare, the lens and the cabin surfaces.
    /// </summary>
    public void Apply(bool on, double deltaSeconds)
    {
        IsOn = on;
        if (_lights.Count > 0 || _lensGlow is not null || _lensSlots.Count > 0)
        {
            var module = _module;
            var speed = module is null ? double.PositiveInfinity : on ? module.Value.BrightenSpeed : module.Value.DimSpeed;
            Level = ActiveLightSelector.Fade(Level, on, speed, deltaSeconds);
        }
        if (_colour is { } colour)
            _colourLevel = ActiveLightSelector.Fade(_colourLevel, on, colour.PositionSpeed, deltaSeconds);

        var lit = Level > LevelEpsilon;
        for (var i = 0; i < _lights.Count; i++)
        {
            var light = _lights[i];
            var energy = (float)Energy(i);
            if (Math.Abs(light.LightEnergy - energy) > 1e-4f)
                light.LightEnergy = energy;
            var visible = _real[i] && lit;
            if (light.Visible != visible)
                light.Visible = visible;
        }

        if (_effects.Count > 0)
        {
            foreach (var mesh in _effects)
            {
                if (mesh.Visible != lit)
                    mesh.Visible = lit;
                if (lit)
                    mesh.Transparency = (float)(1.0 - Math.Min(1.0, Level));
            }
            _effectsShown = lit;
        }

        _lensGlow?.Apply(deltaSeconds, new GlowInputs(false, 0.0, 0.0, Level));
        if (_lensSlots.Count > 0 && _lights.Count > 0)
        {
            var c = _lights[0].LightColor;
            Write(_lensSlots, new Color(Math.Min(1f, c.R * (float)Level), Math.Min(1f, c.G * (float)Level), Math.Min(1f, c.B * (float)Level)));
        }
        if (_colour is { } changer && _colourSlots.Count > 0)
        {
            var (r, g, b) = changer.ColourAt(_colourLevel);
            Write(_colourSlots, new Color(Math.Min(1f, r), Math.Min(1f, g), Math.Min(1f, b)));
        }
    }

    /// <summary>Sets the fade state saved from an earlier instance of the same part (a rebuild after staging); the next <see cref="Apply(bool, double)"/> writes it.</summary>
    public void Restore(double level, double colourLevel)
    {
        Level = Math.Clamp(level, 0.0, 1.0);
        _colourLevel = Math.Clamp(colourLevel, 0.0, 1.0);
    }

    /// <summary>True while the flare quads are drawn.</summary>
    public bool EffectsShown => _effectsShown;

    private static void Write(List<EmissiveSlot> slots, Color colour)
    {
        foreach (var slot in slots)
        {
            if (slot.Applied == colour)
                continue;
            slot.Applied = colour;
            slot.Material.Emission = colour;
        }
    }
}
