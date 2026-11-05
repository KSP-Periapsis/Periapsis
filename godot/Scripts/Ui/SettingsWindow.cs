// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Txt =Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The in-game settings window (plan 273), the Godot counterpart of the Unity <c>SettingsUI</c> and <c>SettingsPaneUI</c>: a modal kit window with four pages,
/// General (install folder, UI scale), Controls (key rebinding), Graphics (this head's options), Audio (the volumes) and Cache. Opened from the hub's bar, the flight menu and
/// Escape; closed by its Close button or Escape (unless a rebinding is listening, which takes Escape for itself).
/// </summary>
public sealed partial class SettingsWindow : Control
{
    /// <summary>The page ids, in tab order.</summary>
    public static readonly string[] PageIds = { "general", "controls", "graphics", "audio", "cache" };

    private static string[] PageTitles => new[]
    {
        Txt.Get("#PERI_settings_general"), Txt.Get("#PERI_settings_controls"), Txt.Get("#PERI_settings_graphics"), Txt.Get("#PERI_settings_audio"), Txt.Get("#PERI_settings_cache"),
    };

    private readonly SettingsService _settings;
    private readonly string _installRoot;
    private readonly Action? _changeInstall;
    private readonly GodotCachePath _cachePath;
    private readonly Action? _openDebug;
    private readonly bool _showWindowReset;
    private readonly Dictionary<string, Control> _pages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _tabs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Control> _footers = new(StringComparer.Ordinal);
    private PanelContainer? _panel;
    private VBoxContainer? _column;
    private ScrollContainer? _scroll;

    /// <param name="settings">The shared settings file.</param>
    /// <param name="installRoot">The install folder in use (the General page shows it).</param>
    /// <param name="changeInstall">Leaves for the install folder picker, or null when there is none to go back to.</param>
    /// <param name="cachePath">The cache folder rule.</param>
    /// <param name="openDebug">Opens the debug window (plan 332); null hides the General page's button.</param>
    public SettingsWindow(SettingsService settings, string installRoot, Action? changeInstall, GodotCachePath cachePath, Action? openDebug = null, bool showWindowReset = true)
    {
        _showWindowReset = showWindowReset;
        _openDebug = openDebug;
        _settings = settings;
        _installRoot = installRoot;
        _changeInstall = changeInstall;
        _cachePath = cachePath;
    }

    /// <summary>Raised when the window asks to be closed.</summary>
    public event Action? CloseRequested;

    /// <summary>The window's panel in canvas units (the harness checks it fits the visible area).</summary>
    public Rect2 PanelRect => _panel?.GetGlobalRect() ?? default;

    /// <summary>The scroll area the pages are in (the harness scrolls it); the pages' pinned footers are outside it.</summary>
    public ScrollContainer? PageScroll => _scroll;

    /// <summary>The pinned footer (Apply, Reset, Clear) of a page, or null when it has none.</summary>
    public Control? FooterFor(string id) => _footers.GetValueOrDefault(id);

    /// <summary>The page shown now.</summary>
    public string CurrentPage { get; private set; } = PageIds[0];

    /// <summary>The General page.</summary>
    public SettingsGeneralPage General { get; private set; } = null!;

    /// <summary>The Controls page.</summary>
    public SettingsControlsPage Controls { get; private set; } = null!;

    /// <summary>The Graphics page.</summary>
    public SettingsGraphicsPage Graphics { get; private set; } = null!;

    /// <summary>The Audio page (plan 477): the volume sliders.</summary>
    public SettingsAudioPage Audio { get; private set; } = null!;

    /// <summary>The Cache page.</summary>
    public SettingsCachePage Cache { get; private set; } = null!;

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var dim = new ColorRect { Color = UiTheme.ModalDim, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(centre);

        _column = new VBoxContainer { CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SettingsWidth), 0) };
        var column = _column;
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));

        var header = new HBoxContainer();
        var title = UiKit.Text(Txt.Get("#PERI_settings_title"),UiTheme.FontHeading);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(title);
        var close = UiKit.ActionButton(Txt.Get("#PERI_settings_close"));
        close.Name = "Close";
        close.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        close.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SettingsButtonWidth), UiTheme.Px(UiTheme.ActionButtonHeight));
        close.Pressed += () => CloseRequested?.Invoke();
        header.AddChild(close);
        column.AddChild(header);

        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        for (var i = 0; i < PageIds.Length; i++)
        {
            var id = PageIds[i];
            var tab = UiKit.ActionButton(PageTitles[i]);
            tab.Name = "Tab_" + id;
            tab.Pressed += () => ShowPage(id);
            _tabs[id] = tab;
            tabs.AddChild(tab);
        }
        column.AddChild(tabs);
        column.AddChild(UiKit.HorizontalDivider());

        General = new SettingsGeneralPage(_settings, _installRoot, _changeInstall, _openDebug, _showWindowReset) { Name = "General" };
        Controls = new SettingsControlsPage(_settings) { Name = "Controls" };
        Graphics = new SettingsGraphicsPage(_settings) { Name = "Graphics" };
        Audio = new SettingsAudioPage(_settings) { Name = "Audio" };
        Cache = new SettingsCachePage(_cachePath) { Name = "Cache" };
        var host = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var pages = new Control[] { General, Controls, Graphics, Audio, Cache };
        for (var i = 0; i < PageIds.Length; i++)
        {
            pages[i].SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _pages[PageIds[i]] = pages[i];
            host.AddChild(pages[i]);
        }
        var scroll = UiKit.Scroll(host);
        _scroll = scroll;
        scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.SettingsPageHeight));
        host.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        column.AddChild(scroll);
        // Plan 1488: a page's Apply / Reset / Clear row sits under the scroll area, so it never scrolls out of view.
        var footerHost = new VBoxContainer { Name = "Footers" };
        column.AddChild(footerHost);
        var footers = new Control?[] { null, Controls.Footer, Graphics.Footer, null, Cache.Footer };
        for (var i = 0; i < PageIds.Length; i++)
        {
            if (footers[i] is not { } footer)
                continue;
            _footers[PageIds[i]] = footer;
            footerHost.AddChild(footer);
        }
        _panel = UiKit.Panel(column, active: true);
        centre.AddChild(_panel);
        ShowPage(PageIds[0]);
        Fit();
        GetViewport().SizeChanged += Fit;
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= Fit;

    /// <summary>
    /// Fits the window to the visible area: a larger UI scale makes the visible area (in the canvas's own units) smaller, and the window keeps its margin to the
    /// edges instead of running off them.
    /// </summary>
    private void Fit()
    {
        if (_column is null || _scroll is null)
            return;
        var visible = GetViewport().GetVisibleRect().Size;
        var margin = UiTheme.Px(UiTheme.Margin);
        _column.CustomMinimumSize = new Vector2(Mathf.Min(UiTheme.Px(UiTheme.SettingsWidth), visible.X - margin * 4f), 0);
        _scroll.CustomMinimumSize = new Vector2(0, Mathf.Min(UiTheme.Px(UiTheme.SettingsPageHeight), Mathf.Max(120f, visible.Y - UiTheme.Px(UiTheme.SettingsChrome) - margin * 2f)));
    }

    /// <summary>Shows one page (a tab press).</summary>
    public void ShowPage(string id)
    {
        if (!_pages.ContainsKey(id))
            return;
        CurrentPage = id;
        foreach (var pair in _pages)
            pair.Value.Visible = pair.Key == id;
        foreach (var pair in _footers)
            pair.Value.Visible = pair.Key == id;
        foreach (var pair in _tabs)
            UiKit.SetButtonLook(pair.Value, pair.Key == id ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
    }

    /// <summary>The tab button of a page (the harness presses it).</summary>
    public Button TabFor(string id) => _tabs[id];

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && Controls.Listening is null)
        {
            GetViewport().SetInputAsHandled();
            CloseRequested?.Invoke();
        }
    }
}
