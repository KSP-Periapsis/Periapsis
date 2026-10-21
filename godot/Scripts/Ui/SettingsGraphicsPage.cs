// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Settings;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The settings window's Graphics page (plans 273 and 313): the Godot head's own options (<see cref="GodotGraphicsSettings"/>): the window mode, the window's resolution (with a
/// revert countdown), vertical sync, antialiasing and the sun's shadow quality level (the shared <see cref="ShadowQualityRules"/> table). A choice is stored in the head's own section of
/// the shared settings file and applied at once (<see cref="DisplayApplier"/>, the sun light); a new resolution is applied at once but stored only when the player keeps it. The Unity head
/// keeps its own graphics category (resolution, quality level) and does not read these, as they do not mean the same there.
/// </summary>
public sealed partial class SettingsGraphicsPage : VBoxContainer
{
    private static readonly string[] WindowModes = { "Windowed", "Fullscreen", "Borderless" };
    private static readonly string[] OnOff = { "Off", "On" };
    private static readonly string[] Antialiasing = { "Off", "2x", "4x", "8x" };
    // Plan 471: FSR's own ratios (Performance 50, Balanced 59, Quality 67, Ultra quality 77) and the window's pixels.
    private static readonly string[] RenderScales = { "50 %", "59 %", "67 %", "77 %", "100 %" };
    private static readonly double[] ScaleValues = { 0.5, 0.59, 0.67, 0.77, 1.0 };
    private static readonly string[] Corners = { "Top left", "Top right", "Bottom left", "Bottom right" };

    private readonly SettingsService _settings;
    private HBoxContainer _windowMode = null!;
    private HBoxContainer _vsync = null!;
    private HBoxContainer _maxFps = null!;
    private HBoxContainer _msaa = null!;
    private HBoxContainer _quality = null!;
    private HBoxContainer _renderScale = null!;
    private HBoxContainer _upscaler = null!;
    private HBoxContainer _shadows = null!;
    private HBoxContainer _lights = null!;
    private HBoxContainer _fps = null!;
    private HBoxContainer _fpsCorner = null!;
    private HBoxContainer _coordinates = null!;
    private HSlider _shadowDistance = null!;
    private Label _shadowDistanceText = null!;
    private OptionButton _resolution = null!;
    private IReadOnlyList<(int Width, int Height)> _sizes = Array.Empty<(int, int)>();
    private PanelContainer _revertPanel = null!;
    private Label _revertText = null!;
    private Button _keepButton = null!;
    private Button _revertButton = null!;
    private Label _resolutionNote = null!;
    private RevertCountdown? _countdown;
    private (int Width, int Height) _restoreSize;
    private (int Width, int Height) _pendingSize;

    public SettingsGraphicsPage(SettingsService settings) => _settings = settings;

    /// <summary>The graphics quality preset choice (Low, Medium, High; plan 345).</summary>
    public HBoxContainer QualityRow => _quality;

    /// <summary>The 3D render scale choice (plan 345).</summary>
    public HBoxContainer RenderScaleRow => _renderScale;

    /// <summary>The upscaler choice (Off, FSR 1, FSR 2.2; plan 471).</summary>
    public HBoxContainer UpscalerRow => _upscaler;

    /// <summary>The "Maximum active lights" choice (plan 373): how many part lights are real lights at once.</summary>
    public HBoxContainer MaxLightsRow => _lights;

    private static readonly string[] LightCounts = GodotGraphicsSettings.MaxLightsOptions.Select(n => n.ToString()).ToArray();

    private static int LightIndex(int count) => Math.Max(0, GodotGraphicsSettings.MaxLightsOptions.ToList().IndexOf(GodotGraphicsSettings.ClampMaxLights(count)));

    private static int ClosestScale(double scale)
    {
        var best = 0;
        for (var i = 1; i < ScaleValues.Length; i++)
        {
            if (Math.Abs(ScaleValues[i] - scale) < Math.Abs(ScaleValues[best] - scale))
                best = i;
        }
        return best;
    }

    /// <summary>The window-mode choice (the harness presses its buttons).</summary>
    public HBoxContainer WindowModeRow => _windowMode;

    /// <summary>The vertical-sync choice.</summary>
    public HBoxContainer VSyncRow => _vsync;

    /// <summary>The "Max frame rate" row (plan 360).</summary>
    public HBoxContainer MaxFpsRow => _maxFps;

    /// <summary>The antialiasing choice.</summary>
    public HBoxContainer AntialiasingRow => _msaa;

    /// <summary>The sun-shadow quality choice (Off, Low, Medium, High; plan 313).</summary>
    public HBoxContainer ShadowsRow => _shadows;

    /// <summary>The frame-rate counter choice (Off, On; plan 332).</summary>
    public HBoxContainer FpsRow => _fps;

    /// <summary>The corner of the frame-rate counter (plan 332).</summary>
    public HBoxContainer FpsCornerRow => _fpsCorner;

    /// <summary>The shadow-distance slider (0 to 1, the shared square-root spacing of <see cref="GraphicsSettings.ShadowDistanceToSlider"/>).</summary>
    public HSlider ShadowDistanceSlider => _shadowDistance;

    /// <summary>The resolution picker (plan 313).</summary>
    public OptionButton ResolutionPicker => _resolution;

    /// <summary>The sizes the picker lists, in its order.</summary>
    public IReadOnlyList<(int Width, int Height)> ResolutionSizes => _sizes;

    /// <summary>True while a new resolution waits for the player's answer.</summary>
    public bool ResolutionPending => _countdown is { Running: true };

    /// <summary>The prompt's text (the countdown), empty when none is showing.</summary>
    public string RevertPromptText => _revertPanel.Visible ? _revertText.Text : "";

    /// <summary>The note under the resolution row.</summary>
    public string ResolutionNote => _resolutionNote.Text;

    /// <summary>The prompt's Keep button.</summary>
    public Button KeepButton => _keepButton;

    /// <summary>The prompt's Revert button.</summary>
    public Button RevertButton => _revertButton;

    /// <summary>Stores and applies the distance the slider shows (what letting the handle go does).</summary>
    public void ApplyShadowDistance() => _settings.SetShadowDistance(GraphicsSettings.SliderToShadowDistance(_shadowDistance.Value));

    private static string DistanceText(double slider) => $"{GraphicsSettings.SliderToShadowDistance(slider):F0} m";

    /// <summary>
    /// Picks <paramref name="index"/> of <see cref="ResolutionSizes"/> as the picker's choice does: the size is applied to the window at once and a countdown starts. Unless the player keeps it
    /// before it runs out, the previous size comes back and nothing is stored (a size the player cannot work with must not stick).
    /// </summary>
    public void PickResolution(int index)
    {
        if (index < 0 || index >= _sizes.Count)
            return;
        var size = _sizes[index];
        _resolution.Select(index);
        // The size to go back to is the confirmed one: a second pick during the countdown does not make the first, unconfirmed, size the way back.
        if (!ResolutionPending)
            _restoreSize = DisplayApplier.CurrentWindowSize();
        if (size == _restoreSize)
        {
            _countdown?.Revert();
            _revertPanel.Visible = false;
            return;
        }
        _pendingSize = size;
        DisplayApplier.ApplyWindowSize(size.Width, size.Height);
        _countdown = new RevertCountdown();
        _resolutionNote.Text = "Resolution applied, not saved until kept.";
        ShowCountdown();
    }

    /// <summary>The player keeps the new resolution: it is stored (shared file, Godot section) and the prompt closes.</summary>
    public void KeepResolution()
    {
        if (_countdown is not { Running: true } countdown)
            return;
        countdown.Confirm();
        _settings.SetGraphics(_settings.Graphics.WithResolution(_pendingSize.Width, _pendingSize.Height));
        _resolutionNote.Text = $"Kept {ResolutionRules.Format(_pendingSize.Width, _pendingSize.Height)} and saved.";
        _revertPanel.Visible = false;
    }

    /// <summary>The player (or the clock, <paramref name="expired"/>) rejects the new resolution: the previous size comes back and nothing is stored.</summary>
    public void RevertResolution(bool expired = false)
    {
        if (_countdown is not { Running: true } countdown && !expired)
            return;
        _countdown?.Revert();
        DisplayApplier.ApplyWindowSize(_restoreSize.Width, _restoreSize.Height);
        var index = IndexOfSize(_restoreSize);
        if (index >= 0)
            _resolution.Select(index);
        _resolutionNote.Text = expired ? "Not kept in time; the previous resolution is back." : "Resolution change reverted.";
        _revertPanel.Visible = false;
    }

    /// <summary>Advances the countdown by <paramref name="deltaSeconds"/> of real time (the page does this every frame); on expiry the change is reverted.</summary>
    public void AdvanceCountdown(double deltaSeconds)
    {
        if (_countdown is not { Running: true } countdown)
            return;
        if (countdown.Tick(deltaSeconds))
        {
            RevertResolution(expired: true);
            return;
        }
        ShowCountdown();
    }

    private void ShowCountdown()
    {
        if (_countdown is null)
            return;
        _revertText.Text = $"Keep {ResolutionRules.Format(_pendingSize.Width, _pendingSize.Height)}? Reverting in {_countdown.LabelSeconds} s...";
        _revertPanel.Visible = true;
    }

    private int IndexOfSize((int Width, int Height) size)
    {
        for (var i = 0; i < _sizes.Count; i++)
        {
            if (_sizes[i] == size)
                return i;
        }
        return -1;
    }

    public override void _Process(double delta)
    {
        // Real time: a countdown that rescues an unreadable display must not be stretched or frozen by the time scale.
        if (_countdown is { Running: true })
            AdvanceCountdown(delta / Math.Max(Engine.TimeScale, 0.0001));
    }

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var current = _settings.Graphics;

        AddChild(UiKit.Section("Display"));
        _windowMode = UiKit.Segmented(WindowModes, current.WindowMode, i =>
        {
            Change(g => g.WithWindowMode(i));
            _resolution.Disabled = i != GodotGraphicsSettings.WindowModeWindowed;
        });
        AddChild(UiKit.FormRow("Window mode", _windowMode));

        // Plan 313: the window's size, from the sizes the screen fits, with the revert countdown.
        var candidates = new List<(int Width, int Height)>(DisplayApplier.AvailableResolutions());
        var now = DisplayApplier.CurrentWindowSize();
        var wantedSize = current.HasResolution ? (current.ResolutionWidth, current.ResolutionHeight) : now;
        candidates.Add(wantedSize);
        candidates.Add(now);
        _sizes = ResolutionRules.Available(candidates);
        _resolution = new OptionButton
        {
            Name = "ResolutionPicker", FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(UiTheme.Px(180), UiTheme.Px(UiTheme.SettingsRowHeight)),
            SizeFlagsHorizontal = SizeFlags.ShrinkEnd,
        };
        foreach (var size in _sizes)
            _resolution.AddItem(ResolutionRules.Format(size.Width, size.Height));
        _resolution.Select(IndexOfSize(wantedSize));
        _resolution.Disabled = current.WindowMode != GodotGraphicsSettings.WindowModeWindowed;
        _resolution.ItemSelected += index => PickResolution((int)index);
        AddChild(UiKit.FormRow("Resolution", _resolution));
        _resolutionNote = UiKit.Text("The resolution applies to a window, not to a fullscreen mode.", UiTheme.FontCaption, UiTheme.TextDim);
        AddChild(_resolutionNote);
        var revertRow = new HBoxContainer();
        revertRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _revertText = UiKit.Text("", UiTheme.FontBody);
        _revertText.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _revertText.VerticalAlignment = VerticalAlignment.Center;
        _keepButton = UiKit.ActionButton("Keep");
        _keepButton.Name = "KeepResolution";
        _keepButton.Pressed += KeepResolution;
        _revertButton = UiKit.ActionButton("Revert");
        _revertButton.Name = "RevertResolution";
        _revertButton.Pressed += () => RevertResolution();
        revertRow.AddChild(_revertText);
        revertRow.AddChild(_keepButton);
        revertRow.AddChild(_revertButton);
        _revertPanel = UiKit.Panel(revertRow, true);
        _revertPanel.Name = "RevertPrompt";
        _revertPanel.Visible = false;
        AddChild(_revertPanel);

        _vsync = UiKit.Segmented(OnOff, current.VSync ? 1 : 0, i => Change(g => g.WithVSync(i == 1)));
        AddChild(UiKit.FormRow("Vertical sync", _vsync));
        // Plan 360: the gameplay frame cap, used when vertical sync is off (menus are held at 240 then).
        _maxFps = UiKit.Segmented(FrameCapRules.Names, Math.Max(0, new List<int>(FrameCapRules.MaxFpsOptions).IndexOf(current.MaxFps)), i => Change(g => g.WithMaxFps(FrameCapRules.MaxFpsOptions[i])));
        AddChild(UiKit.FormRow("Max frame rate", _maxFps));

        AddChild(UiKit.HorizontalDivider());
        AddChild(UiKit.Section("Quality"));
        // Plan 345: a preset sets the options below it (shadows, antialiasing, render scale) and the terrain and water detail; any of them can still be changed after.
        _quality = UiKit.Segmented(GraphicsQualityRules.Names, Math.Max(0, current.Quality), i => Change(g => g.WithQuality(i)));
        AddChild(UiKit.FormRow("Quality preset", _quality));
        _renderScale = UiKit.Segmented(RenderScales, ClosestScale(current.RenderScale), i => Change(g => g.WithRenderScale(ScaleValues[i])));
        AddChild(UiKit.FormRow("Render scale", _renderScale));
        // Plan 471: how a scale under 100 % is drawn back to the window's size. FSR 2.2 is temporal (sharper, antialiased, can ghost) and also antialiases at 100 %; it takes no multisampling.
        _upscaler = UiKit.Segmented(GodotGraphicsSettings.UpscalerNames.ToArray(), current.Upscaler, i => Change(g => g.WithUpscaler(i)));
        AddChild(UiKit.FormRow("Upscaler", _upscaler));
        _msaa = UiKit.Segmented(Antialiasing, Array.IndexOf(new List<int>(GodotGraphicsSettings.MsaaLevels).ToArray(), current.Msaa), i => Change(g => g.WithMsaa(GodotGraphicsSettings.MsaaLevels[i])));
        AddChild(UiKit.FormRow("Antialiasing", _msaa));
        // Plan 313: Off, Low, Medium, High through the shared table (hard or soft, cascades, map size).
        _shadows = UiKit.Segmented(ShadowQualityRules.Names, current.ShadowQuality, i => Change(g => g.WithShadowQuality(i)));
        AddChild(UiKit.FormRow("Sun shadows", _shadows));
        // Plan 280: how far from the camera the sun's shadows are drawn. The same setting as the Unity head's slider; applied when the handle is let go.
        _shadowDistance = UiKit.Slider(GraphicsSettings.ShadowDistanceToSlider(_settings.ShadowDistanceMetres));
        _shadowDistance.Name = "ShadowDistance";
        _shadowDistance.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _shadowDistanceText = UiKit.Text(DistanceText(_shadowDistance.Value), UiTheme.FontBody);
        _shadowDistanceText.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SliderValueWidth + 12), 0);
        _shadowDistanceText.VerticalAlignment = VerticalAlignment.Center;
        var distanceBox = new HBoxContainer();
        distanceBox.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        distanceBox.AddChild(_shadowDistance);
        distanceBox.AddChild(_shadowDistanceText);
        AddChild(UiKit.FormRow("Shadow distance", distanceBox));
        _shadowDistance.ValueChanged += value => _shadowDistanceText.Text = DistanceText(value);
        _shadowDistance.DragEnded += _ => ApplyShadowDistance();

        // Plan 373: how many part lights (lamps, gear lights) are real lights at once; the rest only show their glow. A preset sets it (Low 8, Medium 16, High 32).
        _lights = UiKit.Segmented(LightCounts, LightIndex(current.MaxActiveLights), i => Change(g => g.WithMaxActiveLights(GodotGraphicsSettings.MaxLightsOptions[i])));
        AddChild(UiKit.FormRow("Maximum active lights", _lights));

        // Plan 332: the frame-rate counter, over every screen.
        AddChild(UiKit.HorizontalDivider());
        AddChild(UiKit.Section("Overlay"));
        _fps = UiKit.Segmented(OnOff, current.ShowFps ? 1 : 0, i => Change(g => g.WithShowFps(i == 1)));
        AddChild(UiKit.FormRow("Show FPS", _fps));
        _fpsCorner = UiKit.Segmented(Corners, current.FpsCorner, i => Change(g => g.WithFpsCorner(i)));
        AddChild(UiKit.FormRow("FPS corner", _fpsCorner));
        // Plan 337: the latitude, longitude and height over the terrain next to the attitude line.
        _coordinates = UiKit.Segmented(OnOff, current.ShowCoordinates ? 1 : 0, i => Change(g => g.WithShowCoordinates(i == 1)));
        AddChild(UiKit.FormRow("Flight coordinates", _coordinates));

        AddChild(UiKit.Text("Applies at once. The Unity head keeps its own graphics options.", UiTheme.FontCaption, UiTheme.TextDim));
    }

    private void Change(Func<GodotGraphicsSettings, GodotGraphicsSettings> change)
    {
        _settings.SetGraphics(change(_settings.Graphics));
        // A preset rewrites the options under it: the rows show what is now stored.
        var now = _settings.Graphics;
        UiKit.SetSegment(_shadows, now.ShadowQuality);
        UiKit.SetSegment(_msaa, Math.Max(0, Array.IndexOf(GodotGraphicsSettings.MsaaLevels.ToArray(), now.Msaa)));
        UiKit.SetSegment(_renderScale, ClosestScale(now.RenderScale));
        UiKit.SetSegment(_upscaler, now.Upscaler);
        UiKit.SetSegment(_quality, Math.Max(0, now.Quality));
        UiKit.SetSegment(_lights, LightIndex(now.MaxActiveLights));
    }
}
