// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Txt = Periapsis.Data.Localization.OwnText;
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
    private readonly bool _showWindowReset;
    private LineEdit _install = null!;
    private HSlider _scale = null!;
    private Label _scaleText = null!;

    /// <param name="settings">The shared settings file.</param>
    /// <param name="installRoot">The install folder in use.</param>
    /// <param name="changeInstall">Leaves for the install folder picker; null hides the button (a run started from the command line has no picker to go back to).</param>
    /// <param name="openDebug">Opens the debug window (plan 332); null hides the button.</param>
    public SettingsGeneralPage(SettingsService settings, string installRoot, Action? changeInstall, Action? openDebug = null, bool showWindowReset = true)
    {
        _showWindowReset = showWindowReset;
        _openDebug = openDebug;
        _settings = settings;
        _installRoot = installRoot;
        _changeInstall = changeInstall;
    }

    /// <summary>The install folder as shown.</summary>
    public string InstallText => _install.Text;

    /// <summary>The Reset window positions button (plan 363, moved here by plan 1488).</summary>
    public Button ResetWindowsButton { get; private set; } = null!;

    /// <summary>The UI scale slider (the harness drags it).</summary>
    public HSlider ScaleSlider => _scale;

    /// <summary>The text beside the slider (<c>125 %</c>).</summary>
    public string ScaleText => _scaleText.Text;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));

        AddChild(UiKit.Section(Txt.Get("#PERI_set_install")));
        _install = new LineEdit { Text = _installRoot, Editable = false, SelectingEnabled = true, Name = "InstallPath" };
        AddChild(UiKit.FormRow(Txt.Get("#PERI_set_install_folder"), _install));
        if (_changeInstall is not null)
        {
            var change = UiKit.ActionButton(Txt.Get("#PERI_menu_change_install"));
            change.Name = "ChangeInstall";
            change.Pressed += _changeInstall;
            AddChild(UiKit.FormRow("", change));
        }

        AddChild(UiKit.HorizontalDivider());
        AddChild(UiKit.Section(Txt.Get("#PERI_set_interface")));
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
        AddChild(UiKit.FormRow(Txt.Get("#PERI_set_ui_scale"), scaleBox));
        // While the handle moves only the number follows; the size changes when it is let go (the window under the cursor would move the handle otherwise).
        _scale.ValueChanged += value => _scaleText.Text = SettingsFormat.FormatUiScale(value);
        _scale.DragEnded += _ => ApplyScale();
        AddChild(Note(Txt.Get("#PERI_set_ui_scale_note")));

        // Plan 436: the navball's place along the bottom and its size; its readouts, burn arc and boxes follow.
        _navballX = NavballSlider("NavballX", 0.0, 1.0, 0.01, _settings.NavballX ?? NavballRules.FractionOf(NavballRules.Left(1600.0, 282.0, null, UiTheme.NavballShiftLeft), 1600.0, 282.0), out var navXText, v => Mathf.RoundToInt((float)(v * 100.0)) + " %");
        _navballSize = NavballSlider("NavballSize", NavballRules.MinSize, NavballRules.MaxSize, 0.05, _settings.NavballSize, out var navSizeText, v => Mathf.RoundToInt((float)(v * 100.0)) + " %");
        AddChild(UiKit.FormRow(Txt.Get("#PERI_set_navball_pos"), NavballRow(_navballX, navXText)));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_set_navball_size"), NavballRow(_navballSize, navSizeText)));
        // Plan 1490: the ball's colour map, drawn by this head (sharp at any size) or the install's own.
        var style = new OptionButton { Name = "NavballStyle", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        style.AddItem(Txt.Get("#PERI_set_navball_style_sharp"));
        style.AddItem(Txt.Get("#PERI_set_navball_style_original"));
        style.Select(_settings.NavballSharp ? 0 : 1);
        style.ItemSelected += index => _settings.SetNavballSharp(index == 0);
        AddChild(UiKit.FormRow(Txt.Get("#PERI_set_navball_style"), style));
        var fine = new CheckBox { Text = "Fine low throttle", ButtonPressed = _settings.FineLowThrottle, Name = "FineLowThrottle", FocusMode = FocusModeEnum.None };
        fine.Toggled += on => _settings.SetFineLowThrottle(on);
        AddChild(UiKit.FormRow(Txt.Get("#PERI_set_throttle_keys"), fine));
        AddChild(Note(Txt.Get("#PERI_set_throttle_note")));
        // Plan 1488: Reset window positions moved here from the pause menu.
        // The layout is part of a game's save, so the main menu (no game) does not offer the reset.
        ResetWindowsButton = UiKit.ActionButton(Txt.Get("#PERI_pause_reset_windows"), Txt.Get("#PERI_pause_reset_windows_tip"));
        ResetWindowsButton.Name = "ResetWindows";
        ResetWindowsButton.Pressed += () =>
        {
            WindowLayoutStore.ResetAll();
            ResetWindowsButton.Text = Txt.Get("#PERI_pause_windows_reset");
        };
        if (_showWindowReset)
            AddChild(UiKit.FormRow("", ResetWindowsButton));

        // Plans 1485 and 1494: the two physics tick rates (read once when a flight starts, so a change applies to the next flight). Low never exceeds high:
        // picking one that crosses the other moves the other with it, so the two rows are re-selected after every pick.
        var physicsHigh = new OptionButton { Name = "PhysicsRateHigh", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var physicsLow = new OptionButton { Name = "PhysicsRateLow", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var box in new[] { physicsHigh, physicsLow })
        {
            foreach (var option in PhysicsSettings.TickHzOptions)
                box.AddItem(option.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " Hz");
        }
        static void ShowRate(OptionButton box, double hz)
        {
            var index = -1;
            for (var i = 0; i < PhysicsSettings.TickHzOptions.Length; i++)
            {
                if (Math.Abs(PhysicsSettings.TickHzOptions[i] - hz) < 1e-6)
                    index = i;
            }
            if (index < 0)
            {
                // A rate the file holds that the list does not offer (a hand edit): shown as it is until another is picked.
                var text = hz.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " Hz";
                if (box.ItemCount > PhysicsSettings.TickHzOptions.Length)
                    box.SetItemText(PhysicsSettings.TickHzOptions.Length, text);
                else
                    box.AddItem(text);
                index = PhysicsSettings.TickHzOptions.Length;
            }
            box.Select(index);
        }
        void ShowRates()
        {
            ShowRate(physicsHigh, PhysicsSettings.SanitiseTickHz(_settings.PhysicsTickHighHz, PhysicsSettings.DefaultTickHighHz));
            ShowRate(physicsLow, PhysicsSettings.SanitiseTickHz(_settings.PhysicsTickLowHz, PhysicsSettings.DefaultTickLowHz));
        }
        ShowRates();
        physicsHigh.ItemSelected += index =>
        {
            if (index >= 0 && index < PhysicsSettings.TickHzOptions.Length)
                _settings.SetPhysicsTickHighHz(PhysicsSettings.TickHzOptions[index]);
            ShowRates();
        };
        physicsLow.ItemSelected += index =>
        {
            if (index >= 0 && index < PhysicsSettings.TickHzOptions.Length)
                _settings.SetPhysicsTickLowHz(PhysicsSettings.TickHzOptions[index]);
            ShowRates();
        };
        AddChild(UiKit.FormRow(Txt.Get("#PERI_set_physics_high"), physicsHigh));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_set_physics_low"), physicsLow));
        AddChild(Note(Txt.Get("#PERI_set_physics_note")));

        // Plan 1573: the conic patch limit (how many sphere changes the predicted and planned paths follow).
        var conic = new OptionButton { Name = "ConicPatchLimit", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var option in SettingsService.ConicPatchLimitOptions)
            conic.AddItem(option.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var storedLimit = _settings.ConicPatchLimit;
        var shown = Array.IndexOf(SettingsService.ConicPatchLimitOptions, storedLimit);
        if (shown < 0)
        {
            conic.AddItem(storedLimit.ToString(System.Globalization.CultureInfo.InvariantCulture));
            shown = conic.ItemCount - 1;
        }
        conic.Select(shown);
        conic.ItemSelected += index =>
        {
            if (index >= 0 && index < SettingsService.ConicPatchLimitOptions.Length)
                _settings.SetConicPatchLimit(SettingsService.ConicPatchLimitOptions[index]);
        };
        AddChild(UiKit.FormRow(Txt.Get("#PERI_set_conic_limit"), conic));
        AddChild(Note(Txt.Get("#PERI_set_conic_limit_note")));

        if (_openDebug is not null)
        {
            AddChild(UiKit.HorizontalDivider());
            AddChild(UiKit.Section(Txt.Get("#PERI_set_debug")));
            var debug = UiKit.ActionButton(Txt.Get("#PERI_set_open_debug"));
            debug.Name = "OpenDebug";
            debug.Pressed += _openDebug;
            AddChild(UiKit.FormRow("Alt+F12", debug));
        }

        if (Updates.UpdateService.Instance is { } updates)
            AddUpdatesSection(updates);

        AddChild(UiKit.HorizontalDivider());
        AddChild(UiKit.Section(Txt.Get("#PERI_set_file")));
        var path = new LineEdit { Text = _settings.Path, Editable = false, SelectingEnabled = true, Name = "SettingsPath" };
        AddChild(UiKit.FormRow(Txt.Get("#PERI_set_stored_in"), path));
    }

    // ---- updates (plan 718) -------------------------------------------------------------------------------------------------------

    private Updates.UpdateService? _updates;
    private CheckBox? _updateCheck;
    private Label? _channelName;
    private Button? _channelButton;
    private Label? _updateStatus;
    private Button? _checkNow;
    private Button? _updateButton;
    private Button? _restoreButton;

    /// <summary>The "Check for updates at start" box (harness).</summary>
    public CheckBox? UpdateCheckBox => _updateCheck;

    /// <summary>The name of the channel followed: Stable, Dev or the experimental channel's title (harness).</summary>
    public Label? ChannelNameLabel => _channelName;

    /// <summary>The button that opens the channel picker (harness).</summary>
    public Button? ChannelButton => _channelButton;

    /// <summary>The updates status line (harness).</summary>
    public string UpdateStatusText => _updateStatus?.Text ?? "";

    /// <summary>The Check now button (harness).</summary>
    public Button? CheckNowButton => _checkNow;

    /// <summary>The Update button, shown only while a newer version is known (harness).</summary>
    public Button? UpdateButton => _updateButton;

    /// <summary>The Restore previous version button, shown only while a previous build is kept (harness).</summary>
    public Button? RestoreButton => _restoreButton;

    private void AddUpdatesSection(Updates.UpdateService updates)
    {
        _updates = updates;
        AddChild(UiKit.HorizontalDivider());
        AddChild(UiKit.Section(Txt.Get("#PERI_set_updates")));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_set_installed_version"), UiKit.Text(Periapsis.Sim.Diagnostics.BuildInfo.DisplayWithChannel, UiTheme.FontBody)));
        _updateCheck = new CheckBox { Text = Txt.Get("#PERI_set_check_start"), ButtonPressed = _settings.Updates.CheckAtStart, Name = "UpdateCheckAtStart", FocusMode = FocusModeEnum.None };
        _updateCheck.Toggled += on => _settings.SetUpdates(_settings.Updates.WithCheckAtStart(on));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_set_check_label"), _updateCheck));
        // Plan 1602: the channel followed, and a button that opens the channel picker (Stable, Dev and the experimental channels that are listed).
        _channelName = UiKit.Text("", UiTheme.FontBody);
        _channelName.Name = "UpdateChannelName";
        _channelName.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _channelButton = UiKit.ActionButton(Txt.Get("#PERI_upd_channel_change"));
        _channelButton.Name = "UpdateChannelChange";
        _channelButton.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        _channelButton.CustomMinimumSize = new Vector2(UiTheme.Px(120f), UiTheme.Px(UiTheme.ActionButtonHeight));
        _channelButton.Pressed += () => Updates.UpdateChannelPicker.Open(this, updates);
        var channelRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkEnd };
        channelRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 2f));
        channelRow.AddChild(_channelName);
        channelRow.AddChild(_channelButton);
        AddChild(UiKit.FormRow(Txt.Get("#PERI_set_channel"), channelRow));
        AddChild(Note(Txt.Get("#PERI_upd_channel_note")));
        _updateStatus = UiKit.Text("", UiTheme.FontBody);
        _updateStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _updateStatus.Name = "UpdateStatus";
        AddChild(_updateStatus);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _checkNow = UiKit.ActionButton(Txt.Get("#PERI_set_check_now"));
        _checkNow.Name = "UpdateCheckNow";
        _checkNow.Pressed += () => updates.Check(manual: true);
        _updateButton = UiKit.ActionButton(Txt.Get("#PERI_set_update"));
        _updateButton.Name = "UpdateNow";
        _updateButton.Pressed += updates.BeginInstall;
        _restoreButton = UiKit.ActionButton(Txt.Get("#PERI_set_restore_previous"));
        _restoreButton.Name = "UpdateRestore";
        _restoreButton.Pressed += updates.RestorePrevious;
        row.AddChild(_checkNow);
        row.AddChild(_updateButton);
        row.AddChild(_restoreButton);
        AddChild(UiKit.FormRow("", row));
        updates.StateChanged += RefreshUpdates;
        TreeExiting += () => updates.StateChanged -= RefreshUpdates;
        RefreshUpdates();
    }

    private void RefreshUpdates()
    {
        if (_updates is null || _updateStatus is null)
            return;
        var busy = _updates.Phase is Updates.UpdatePhase.Checking or Updates.UpdatePhase.Downloading or Updates.UpdatePhase.Preparing or Updates.UpdatePhase.Restarting;
        var text = _updates.Message;
        if (_updates.Phase == Updates.UpdatePhase.Downloading)
            text += " " + Mathf.RoundToInt((float)(_updates.Progress * 100.0)) + " %";
        if (text.Length == 0)
            text = _updates.Offer is { } offer ? Txt.Get("#PERI_set_version_available", offer.Version.ToString()) : (_updates.Updatable ? "" : Txt.Get("#PERI_set_dev_build"));
        _updateStatus.Text = text;
        _updateStatus.AddThemeColorOverride("font_color", _updates.MessageIsError ? UiTheme.Danger : UiTheme.TextDim);
        var followed = _updates.FollowedChannel;
        _channelName!.Text = followed switch
        {
            "stable" => Txt.Get("#PERI_upd_channel_stable_name"),
            "dev" => Txt.Get("#PERI_upd_channel_dev_name"),
            _ => _updates.Listing.Channel(followed)?.Title ?? followed,
        };
        _checkNow!.Disabled = busy;
        _updateButton!.Visible = _updates.Offer is not null;
        _updateButton.Text = _updates.Offer is { } o ? Txt.Get("#PERI_set_update_to", o.Version.ToString()) : Txt.Get("#PERI_set_update");
        _updateButton.Disabled = busy;
        var previous = _updates.PreviousVersion;
        _restoreButton!.Visible = previous is not null;
        if (previous is not null)
            _restoreButton.Text = Txt.Get("#PERI_set_restore_version", previous.ToString()!);
        _restoreButton.Disabled = busy;
    }

    /// <summary>
    /// Plan 1498: a dim caption under a row, wrapped at the page's width. An unwrapped label's minimum width is its whole text, and the longest note (the updates one) made
    /// the whole settings window 1700 pixels wide, wider than the screen at 1152x648.
    /// </summary>
    private static Label Note(string text)
    {
        var label = UiKit.Text(text, UiTheme.FontCaption, UiTheme.TextDim);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return label;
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
