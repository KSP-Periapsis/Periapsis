// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 412 diagnostic: <c>PERIAPSIS_MENU_SHOT=&lt;file.png&gt;</c> saves one picture of the start menu over its planet scene once the planet is drawn and its relief maps are applied, then quits;
/// <c>PERIAPSIS_MENU_SHOT_PAGE=new</c> opens the New Game page first. It reports the frame time of the last second (the menu's cap holds). The planet's turn is pinned, so the picture repeats.
/// </summary>
public sealed partial class MenuShot : Node
{
    private readonly BootFlow _flow;
    private readonly StartMenu _menu;
    private readonly MenuScene _scene;
    private readonly string _path;
    private readonly string? _page;
    private double _settled;
    private double _elapsed;
    private int _frames;
    private double _window;
    private bool _paged;

    public MenuShot(BootFlow flow, StartMenu menu, MenuScene scene, string path, string? page)
    {
        _flow = flow;
        _menu = menu;
        _scene = scene;
        _path = path;
        _page = page;
        Name = "MenuShot";
    }

    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (!_paged && _page == "new")
        {
            _paged = true;
            _menu.OpenNewGame();
        }
        if (!_scene.PlanetShown)
        {
            if (_elapsed > 120)
            {
                GD.PrintErr("[Periapsis.Godot] menu shot: the planet was not drawn within 120 s");
                GetTree().Quit(3);
            }
            return;
        }
        if (!_scene.Pinned)
            _scene.PinAngle(1.9);
        _settled += delta;
        // Frame time over the first second after the planet and its relief are in.
        if (_scene.ReliefReady)
        {
            _window += delta;
            _frames++;
        }
        if (_scene.ReliefReady && _window > 2.0)
        {
            GD.Print($"[Periapsis.Godot] menu shot: relief ready, {_frames / _window:F0} fps over {_window:F1} s, saving {_path}");
            _flow.SaveShot(_path);
            GetTree().Quit();
        }
    }
}
