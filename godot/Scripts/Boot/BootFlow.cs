// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Godot;
using Periapsis.Data.Content;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The main scene (plan 272): the boot flow. With no command line it routes by the shared <see cref="BootRouting"/> rule, no valid install to the
/// <see cref="PathPicker"/> (the folder is remembered in the shared content-root settings, the file the Unity head reads too), a valid one to the
/// <see cref="StartMenu"/>, and a menu choice to a <see cref="Boot"/> (flight) built from a <see cref="BootRequest"/>. Any launch argument
/// (<c>-install</c>, <c>-craft</c>, <c>-harness</c>, <c>-site</c>, <c>-shot</c>, <c>-run</c>) skips the menu and boots straight into flight as before, so the
/// harness scenarios keep working. <c>-harness boot</c> runs <see cref="BootCheck"/> over the flow itself.
/// </summary>
/// <remarks>
/// <c>-content-settings &lt;file&gt;</c> replaces the content-root settings file (default: the shared per-user file, or <c>PERIAPSIS_CONTENT_ROOT_SETTINGS</c>) and
/// <c>-saves &lt;dir&gt;</c> the saves root (default: the per-OS saves folder, or <c>PERIAPSIS_SAVES_ROOT</c>). Tests and harness runs always pass both so the
/// player's own settings and games are not touched; <see cref="BootCheck"/> refuses to run without them.
/// </remarks>
public partial class BootFlow : Node
{
    private static readonly string[] DirectArguments = { "-install", "-craft", "-harness", "-site", "-shot", "-run" };

    private string[] _args = Array.Empty<string>();
    private string? _settingsPath;
    private string _savesRoot = "";
    private string _installRoot = "";
    private readonly CanvasLayer _layer = new() { Layer = 10 };
    private Control? _screen;
    private Boot? _boot;
    private BootRequest? _pending;
    private bool _menuMode;
    private BootCheck? _check;

    /// <summary>The screen shown now (the picker or the menu), or null in flight.</summary>
    public Control? Screen => _screen;

    /// <summary>The flight now running, or null while a screen is shown.</summary>
    public Boot? Flight => _boot;

    /// <summary>The saves root games are listed from and written to.</summary>
    public string SavesRoot => _savesRoot;

    public override void _Ready()
    {
        AddChild(_layer);
        _args = OS.GetCmdlineUserArgs();
        _settingsPath = ReadArg("-content-settings");
        _savesRoot = SavesLocation.ResolveForCurrentOs(ReadArg("-saves"));
        var harness = ReadArg("-harness");
        var bootHarness = string.Equals(harness, BootCheck.Scenario, StringComparison.OrdinalIgnoreCase);
        if (!bootHarness && HasDirectArgument())
        {
            // The command line decides, as before plan 272: straight into flight, no menu.
            StartFlight(null);
            return;
        }

        _menuMode = true;
        if (bootHarness)
        {
            _check = BootCheck.Create(this, _args);
            if (_check is null)
            {
                GetTree().Quit(2);
                return;
            }
            AddChild(_check);
        }
        Route();
    }

    /// <summary>
    /// The routing decision at start-up and after the install folder changes: no valid install shows the picker, a valid one the menu.
    /// </summary>
    public void Route()
    {
        var settings = ContentRootSettingsStore.Load(_settingsPath);
        var destination = BootRouting.Decide(settings.InstallPath, BootEntry.None);
        if (destination == BootDestination.PathPicker)
        {
            ShowPicker(settings.InstallPath);
            return;
        }
        _installRoot = InstallValidator.Validate(settings.InstallPath).InstallRoot ?? settings.InstallPath!;
        ShowMenu(null);
    }

    /// <summary>Enters flight from a request: the menu's choice or a quickload.</summary>
    public void StartFlight(BootRequest? request)
    {
        ClearScreen();
        if (_boot is not null)
        {
            RemoveChild(_boot);
            _boot.QueueFree();
        }
        _boot = new Boot
        {
            Request = request,
            EnterRequested = next =>
            {
                _pending = next;
                Callable.From(EnterPending).CallDeferred();
            },
            ReturnToMenu = _menuMode ? reason => Callable.From(() => BackToMenu(reason)).CallDeferred() : null,
        };
        AddChild(_boot);
    }

    private void EnterPending()
    {
        if (_pending is { } next)
        {
            _pending = null;
            StartFlight(next);
        }
    }

    private void BackToMenu(string reason)
    {
        if (_boot is not null)
        {
            RemoveChild(_boot);
            _boot.QueueFree();
            _boot = null;
        }
        ShowMenu(reason);
    }

    private void ShowPicker(string? current)
    {
        ClearScreen();
        var picker = new PathPicker();
        picker.Confirmed += root =>
        {
            ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(root), _settingsPath);
            GD.Print($"[Periapsis.Godot] install remembered: {root}");
            Route();
        };
        picker.ExitRequested += () => GetTree().Quit();
        _layer.AddChild(picker);
        _screen = picker;
        if (!string.IsNullOrWhiteSpace(current))
            Callable.From(() => picker.SetPath(current)).CallDeferred();
        _check?.OnScreen(picker);
    }

    private void ShowMenu(string? message)
    {
        ClearScreen();
        var folder = new GameFolder(_savesRoot);
        var menu = new StartMenu(folder);
        menu.NewGameRequested += name =>
        {
            var slug = folder.CreateGame(name);
            folder.TouchLastPlayed(slug);
            GD.Print($"[Periapsis.Godot] new game '{name}' created, slug {slug}");
            StartFlight(new BootRequest(_installRoot, _savesRoot, slug, null, DefaultNewGameCraft(_installRoot)));
        };
        menu.ResumeRequested += (slug, point) =>
        {
            folder.TouchLastPlayed(slug);
            GD.Print($"[Periapsis.Godot] loading {slug}/{point}");
            StartFlight(new BootRequest(_installRoot, _savesRoot, slug, point, null));
        };
        menu.ChangeInstallRequested += () => ShowPicker(_installRoot);
        menu.ExitRequested += () => GetTree().Quit();
        _layer.AddChild(menu);
        _screen = menu;
        if (message is not null)
            Callable.From(() => menu.ShowMessage(message, true)).CallDeferred();
        _check?.OnScreen(menu);
    }

    private void ClearScreen()
    {
        if (_screen is null)
            return;
        _layer.RemoveChild(_screen);
        _screen.QueueFree();
        _screen = null;
    }

    /// <summary>
    /// The craft a new game launches until the space-centre hub and the craft picker arrive (plan 273): the install's <c>Ships/VAB/Kerbal X.craft</c>,
    /// else the first craft of that folder, else null (the boot's own default).
    /// </summary>
    public static string? DefaultNewGameCraft(string installRoot)
    {
        var vab = Path.Combine(installRoot, "Ships", "VAB");
        var preferred = Path.Combine(vab, "Kerbal X.craft");
        if (File.Exists(preferred))
            return preferred;
        if (!Directory.Exists(vab))
            return null;
        var crafts = Directory.GetFiles(vab, "*.craft");
        Array.Sort(crafts, StringComparer.OrdinalIgnoreCase);
        return crafts.Length > 0 ? crafts[0] : null;
    }

    private bool HasDirectArgument()
    {
        foreach (var name in DirectArguments)
        {
            foreach (var arg in _args)
            {
                if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    /// <summary>Saves the viewport to <paramref name="path"/> (the boot check's screenshots).</summary>
    public void SaveShot(string path)
    {
        var error = GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print(error == Error.Ok
            ? $"[Periapsis.Godot] screenshot saved: {path}"
            : $"[Periapsis.Godot] screenshot failed ({error}): {path}");
    }

    /// <summary>The value after <paramref name="name"/> on the user command line, or null.</summary>
    public string? ReadArg(string name)
    {
        for (var i = 0; i < _args.Length - 1; i++)
        {
            if (string.Equals(_args[i], name, StringComparison.OrdinalIgnoreCase))
                return _args[i + 1];
        }
        return null;
    }

    /// <summary>The content-root settings file in use (null: the shared default).</summary>
    public string? SettingsPath => _settingsPath;
}
