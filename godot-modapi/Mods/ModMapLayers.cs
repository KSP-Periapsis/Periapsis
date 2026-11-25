// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Mods;

/// <summary>
/// Plan 2030 (seam 3): what the map gives a mod's map layer: the things a layer draws on or lists in the map, and no private field of the map. The map implements it
/// once; a layer reads what it needs from it when it is attached.
/// </summary>
public interface IModMapHost
{
    /// <summary>The flight session the map shows.</summary>
    DemoFreePlaySession Session { get; }

    /// <summary>The map's overlays: a layer registers its rows here, and the rail's Overlays tool lists them.</summary>
    OverlayRegistry Overlays { get; }

    /// <summary>The body the map focuses on (the camera's), or -1 for none.</summary>
    int FocusBodyId { get; }

    /// <summary>The root node of a body's sphere on the map, or null when the map shows no such body.</summary>
    Node3D? BodyRoot(int bodyId);

    /// <summary>The render layer the map's own meshes are on: a layer's meshes use it so the map's camera sees them.</summary>
    uint LayerMask { get; }

    /// <summary>The radius of a body's shell (the stock abundance shell's scale of the sphere): a layer's shell sits just above it.</summary>
    float ShellScale { get; }

    /// <summary>
    /// The map's stock abundance overlay switch. A mod's resource layer takes the stock overlay's place while it is on, and gives it back when it goes off.
    /// </summary>
    bool StockAbundanceOn { get; set; }
}

/// <summary>
/// Plan 2030 (seam 3): a layer a mod draws on the map (for example the scanned ground on a body's sphere). A mod head lists its layers in
/// <see cref="IModUiHead.MapLayers"/>; the map builds them once: <see cref="Attach"/> at the map's construction (the layer registers its rows here),
/// <see cref="Update"/> every frame the map updates its bodies.
/// </summary>
public interface IModMapLayer
{
    /// <summary>Called once when the map is built, with the map as the host: the layer keeps what it needs and registers its overlay rows.</summary>
    void Attach(IModMapHost host);

    /// <summary>Called every frame the map updates its bodies (the same cadence as the map's own body work); a layer keeps its own cadence for heavy work.</summary>
    void Update(Periapsis.Sim.World.World world);
}
