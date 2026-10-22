// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Data.Settings;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The settings window's General page (plan 273): the install folder (shown, and a way back to the folder picker), the UI scale (shared with the other
/// heads' settings file; applied when the slider is let go) and where the settings file is. The scale is the window's content scale
/// (<see cref="DisplayApplier"/>), so the whole HUD and every window follow.
/// </summary>
public sealed partial class SettingsGeneralPage : VBoxContainer
{
    private readonly SettingsService _settings;
    private readonly string _installRoot;
    private readonly Action? _changeInstall;
    private readonly Action? _openDebug;
    private LineEdit _install = null!;
    private HSlider _scale = null!;
    private Label _scaleText = null!;

    /// <param name="settings">The shared settings file.</param>
    /// <param name="installRoot">The install folder in use.</param>
    /// <param name="changeInstall">Leaves for the install folder picker; null hides the button (a run started from the command line has no picker to go back to).</param>
    /// <param name="openDebug">Opens the debug window (plan 332); null hides the button.</param>
    public SettingsGeneralPage(SettingsService settings, string installRoot, Action? changeInstall, Action? openDebug = null)
    {
        _openDebug = openDebug;
        _settings = settings;
        _installRoot = installRoot;
        _changeInstall = changeInstall;
    }

    /// <summary>The install folder as shown.</summary>
    public string InstallText => _install.Text;

    /// <summary>The UI scale slider (the harness drags it).</summary>
    public HSlider ScaleSlider => _scale;

    /// <summary>The text beside the slider (<c>125 %</c>).</summary>
    public string ScaleText => _scaleText.Text;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));

        AddChild(UiKit.Section("Install"));
        _install = new LineEdit { Text = _installRoot, Editable = false, SelectingEnabled = true, Name = "InstallPath" };
        AddChild(UiKit.FormRow("Install folder", _install));
        if (_changeInstall is not null)
        {
            var change = UiKit.ActionButton("Change install folder");
            change.Name = "ChangeInstall";
            change.Pressed += _changeInstall;
            AddChild(UiKit.FormRow("", change));
        }

        AddChild(UiKit.HorizontalDivider());
        AddChild(UiKit.Section("Interface"));
        _scale = new HSlider
        {
            MinValue = UiSettings.MinUiScale,
            MaxValue = UiSettings.MaxUiScale,
            Step = 0.05,
            CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.SliderHeight)),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.None,
            Name = "UiScale",
        };
        _scale.SetValueNoSignal(_settings.UiScale);
        _scaleText = UiKit.Text(SettingsFormat.FormatUiScale(_settings.UiScale), UiTheme.FontBody);
        _scaleText.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SliderValueWidth + 12), 0);
        _scaleText.VerticalAlignment = VerticalAlignment.Center;
        var scaleBox = new HBoxContainer();
        scaleBox.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        scaleBox.AddChild(_scale);
        scaleBox.AddChild(_scaleText);
        AddChild(UiKit.FormRow("UI scale", scaleBox));
        // While the handle moves only the number follows; the size changes when it is let go (the window under the cursor would move the handle otherwise).
        _scale.ValueChanged += value => _scaleText.Text = SettingsFormat.FormatUiScale(value);
        _scale.DragEnded += _ => ApplyScale();
        AddChild(UiKit.Text("Applies to the HUD and every window. The other heads read the same setting.", UiTheme.FontCaption, UiTheme.TextDim));

        // Plan 436: the navball's place along the bottom and its size; its readouts, burn arc and boxes follow.
        _navballX = NavballSlider("NavballX", 0.0, 1.0, 0.01, _settings.NavballX ?? NavballRules.FractionOf(NavballRules.Left(1600.0, 282.0, null, UiTheme.NavballShiftLeft), 1600.0, 282.0), out var navXText, v => Mathf.RoundToInt((float)(v * 100.0)) + " %");
        _navballSize = NavballSlider("NavballSize", NavballRules.MinSize, NavballRules.MaxSize, 0.05, _settings.NavballSize, out var navSizeText, v => Mathf.RoundToInt((float)(v * 100.0)) + " %");
        AddChild(UiKit.FormRow("Navball position", NavballRow(_navballX, navXText)));
        AddChild(UiKit.FormRow("Navball size", NavballRow(_navballSize, navSizeText)));
        var fine = new CheckBox { Text = "Fine low throttle", ButtonPressed = _settings.FineLowThrottle, Name = "FineLowThrottle", FocusMode = FocusModeEnum.None };
        fine.Toggled += on => _settings.SetFineLowThrottle(on);
        AddChild(UiKit.FormRow("Throttle keys", fine));
        AddChild(UiKit.Text("Shift and Ctrl change the throttle in small steps near 0 % and larger ones higher up, for precise low thrust. Z and X are unchanged.", UiTheme.FontCaption, UiTheme.TextDim));

        if (_openDebug is not null)
        {
            AddChild(UiKit.HorizontalDivider());
            AddChild(UiKit.Section("Debug"));
            var debug = UiKit.ActionButton("Open debug window");
            debug.Name = "OpenDebug";
            debug.Pressed += _openDebug;
            AddChild(UiKit.FormRow("Alt+F12", debug));
        }

        AddChild(UiKit.HorizontalDivider());
        AddChild(UiKit.Section("Settings file"));
        var path = new LineEdit { Text = _settings.Path, Editable = false, SelectingEnabled = true, Name = "SettingsPath" };
        AddChild(UiKit.FormRow("Stored in", path));
    }

    private HSlider _navballX = null!, _navballSize = null!;

    /// <summary>The navball position slider (the harness moves it).</summary>
    public HSlider NavballXSlider => _navballX;

    /// <summary>The navball size slider.</summary>
    public HSlider NavballSizeSlider => _navballSize;

    /// <summary>Stores the navball position and size the sliders show (what letting a handle go does).</summary>
    public void ApplyNavball() => _settings.SetNavball(_navballX.Value, _navballSize.Value);

    private HSlider NavballSlider(string name, double min, double max, double step, double value, out Label text, Func<double, string> format)
    {
        var slider = new HSlider
        {
            MinValue = min, MaxValue = max, Step = step,
            CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.SliderHeight)),
            SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.None, Name = name,
        };
        slider.SetValueNoSignal(value);
        var label = UiKit.Text(format(value), UiTheme.FontBody);
        label.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SliderValueWidth + 12), 0);
        label.VerticalAlignment = VerticalAlignment.Center;
        text = label;
        slider.ValueChanged += v => label.Text = format(v);
        slider.DragEnded += _ => ApplyNavball();
        return slider;
    }

    private static HBoxContainer NavballRow(HSlider slider, Label text) => VolumeRow(slider, text);

    private static HBoxContainer VolumeRow(HSlider slider, Label text)
    {
        var box = new HBoxContainer();
        box.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        box.AddChild(slider);
        box.AddChild(text);
        return box;
    }

    /// <summary>Stores and applies the scale the slider shows (what letting the handle go does).</summary>
    public void ApplyScale() => _settings.SetUiScale(_scale.Value);
}
