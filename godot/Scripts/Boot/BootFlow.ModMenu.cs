// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1626 (ADR-020, experimental): the native mod DLL layer at the start menu. The layer's provider is made when the first game loads, so the menu
/// shown at start-up has none; a return to the menu from a game enters the main menu scene in the provider (its addons and scenario modules) and shows
/// its windows over the menu through an <see cref="ExternalSceneHost"/> (no toolbar: the original's menu has none [P]). Nothing happens with the layer off.
/// </summary>
public partial class BootFlow
{
    private ExternalSceneHost? _modMenuHost;

    /// <summary>The menu's mod layer (the harness reads it), or null when the layer is off or no game ran yet.</summary>
    internal ExternalSceneHost? ModMenuHost => _modMenuHost;

    private void EnterModMainMenu()
    {
        if (ExternalModules.Provider is null)
            return;
        if (_modMenuHost is null)
        {
            var layer = new CanvasLayer { Layer = 26, Name = "MenuModLayer" };
            AddChild(layer);
            _modMenuHost = new ExternalSceneHost();
            layer.AddChild(_modMenuHost);
        }
        ExternalModules.Provider.SupplyGameState(null, false);
        _modMenuHost.Activate(ExternalScene.MainMenu);
    }
}
