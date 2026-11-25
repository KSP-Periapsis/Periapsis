// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Mods;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 2030 (seam 3): the map is the host of the mods' map layers (<see cref="IModMapLayer"/>). The layers the enabled mod heads list are built once, when the map
/// is built; the map gives each one the members of <see cref="IModMapHost"/> and updates them every frame it updates its bodies. A switched-off mod has no layer, so
/// it draws nothing and lists no row.
/// </summary>
public sealed partial class MapView : IModMapHost
{
    /// <summary>The mods' map layers on this map, in the order the mods were found.</summary>
    private readonly List<IModMapLayer> _modLayers = new();

    /// <summary>The session the map shows (the mods' layers read it).</summary>
    public DemoFreePlaySession Session => _session;

    /// <summary>The root node of a body's sphere on the map, or null when the map has no such body.</summary>
    public Node3D? BodyRoot(int bodyId) => _spheres.TryGetValue(bodyId, out var entry) ? entry.Root : null;

    /// <summary>The render layer of the map's own meshes (see <see cref="IModMapHost.LayerMask"/>).</summary>
    public uint LayerMask => MapLayerMask;

    /// <summary>The scale of the abundance shell above a body (see <see cref="IModMapHost.ShellScale"/>).</summary>
    public float ShellScale => AbundanceShellScale;

    /// <summary>The stock abundance overlay's switch (see <see cref="IModMapHost.StockAbundanceOn"/>).</summary>
    public bool StockAbundanceOn
    {
        get => AbundanceOn;
        set => AbundanceOn = value;
    }

    /// <summary>
    /// Plan 2030: builds the map layers of every enabled mod head and attaches each one (its rows go to <see cref="Overlays"/> here). Called once, when the map is built.
    /// </summary>
    private void AttachModMapLayers()
    {
        foreach (var head in ModUi.Heads)
            foreach (var layer in head.MapLayers)
            {
                _modLayers.Add(layer);
                layer.Attach(this);
            }
    }

    /// <summary>The first map layer of type <typeparamref name="T"/>, or null when no enabled mod has one (the harness reads a mod's layer through it).</summary>
    public T? ModLayer<T>() where T : class, IModMapLayer => _modLayers.OfType<T>().FirstOrDefault();

    /// <summary>Plan 2030: updates every mod's map layer; called in the place the map updated its own body overlays.</summary>
    private void UpdateModMapLayers(Periapsis.Sim.World.World world)
    {
        foreach (var layer in _modLayers)
            layer.Update(world);
    }
}
