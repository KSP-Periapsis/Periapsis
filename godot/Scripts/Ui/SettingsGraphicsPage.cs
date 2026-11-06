// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Settings;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The settings window's Graphics page (plans 273 and 313): the Godot head's own options (<see cref="GodotGraphicsSettings"/>): the window mode, the window's resolution, vertical sync, antialiasing and the sun's shadow quality level (the shared <see cref="ShadowQualityRules"/> table). A choice is stored in the head's own section of
/// the shared settings file and applied (<see cref="DisplayApplier"/>, the sun light) together when the player presses Apply (plan 477); the overlay options apply when chosen (plan 1493: the resolution is staged like the rest, with no keep or revert countdown). The Unity head
/// keeps its own graphics category (resolution, quality level) and does not read these, as they do not mean the same there.
/// </summary>
public sealed partial class SettingsGraphicsPage : VBoxContainer
{
    /// <summary>Plan 1468: the words of a settings name list (<c>GraphicsQualityRules.Names</c> and its kin, English identifiers in <c>data/</c>) in the player's language; a number or a name nobody translates stays.</summary>
    internal static string[] Words(System.Collections.Generic.IReadOnlyList<string> names)
    {
        var words = new string[names.Count];
        for (var i = 0; i < words.Length; i++)
            words[i] = names[i] switch
            {
                "Off" => Txt.Get("#PERI_sim_wp_off"),
                "Low" => Txt.Get("#PERI_set_low"),
                "Medium" => Txt.Get("#PERI_set_medium"),
                "High" => Txt.Get("#PERI_set_high"),
                "Never" => Txt.Get("#PERI_set_never"),
                "Planes only" => Txt.Get("#PERI_set_planes_only"),
                "Always" => Txt.Get("#PERI_set_always"),
                _ => names[i],
            };
        return words;
    }

    private static readonly string[] WindowModes = { Txt.Get("#PERI_gfx_windowed"), Txt.Get("#PERI_gfx_fullscreen"), Txt.Get("#PERI_gfx_borderless") };
    private static readonly string[] OnOff = { Txt.Get("#PERI_gfx_off"), Txt.Get("#PERI_gfx_on") };
    private static readonly string[] Antialiasing = { Txt.Get("#PERI_gfx_off"), "2x", "4x", "8x" };
    // Plan 471: FSR's own ratios (Performance 50, Balanced 59, Quality 67, Ultra quality 77) and the window's pixels.
    private static readonly string[] RenderScales = { "50 %", "59 %", "67 %", "77 %", "100 %" };
    private static readonly double[] ScaleValues = { 0.5, 0.59, 0.67, 0.77, 1.0 };
    private static readonly string[] Corners = { Txt.Get("#PERI_gfx_top_left"), Txt.Get("#PERI_gfx_top_right"), Txt.Get("#PERI_gfx_bottom_left"), Txt.Get("#PERI_gfx_bottom_right") };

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
    private Label _resolutionNote = null!;

    public SettingsGraphicsPage(SettingsService settings) => _settings = settings;

    /// <summary>The graphics quality preset choice (Low, Medium, High; plan 345).</summary>
    public HBoxContainer QualityRow => _quality;

    /// <summary>The 3D render scale choice (plan 345).</summary>
    public HBoxContainer RenderScaleRow => _renderScale;

    /// <summary>The upscaler choice (Off, FSR 1, FSR 2.2; plan 471).</summary>
    public HBoxContainer UpscalerRow => _upscaler;

    /// <summary>The Txt.Get("#PERI_gfx_maximum_active_lights") choice (plan 373): how many part lights are real lights at once.</summary>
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

    /// <summary>The Txt.Get("#PERI_gfx_max_frame_rate") row (plan 360).</summary>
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

    /// <summary>The note under the resolution row.</summary>
    public string ResolutionNote => _resolutionNote.Text;

    /// <summary>Stores and applies the distance the slider shows (what letting the handle go does).</summary>
    public void ApplyShadowDistance() => _settings.SetShadowDistance(GraphicsSettings.SliderToShadowDistance(_shadowDistance.Value));

    private static string DistanceText(double slider) => $"{GraphicsSettings.SliderToShadowDistance(slider):F0} m";

    /// <summary>
    /// Picks <paramref name="index"/> of <see cref="ResolutionSizes"/> as the picker's choice does: the size is staged like the other display options (plan 1493) and the window takes it, and
    /// the shared settings file stores it, when the player presses Apply. No countdown or keep prompt: this is not an operating system.
    /// </summary>
    public void PickResolution(int index)
    {
        if (index < 0 || index >= _sizes.Count)
            return;
        var size = _sizes[index];
        _resolution.Select(index);
        Stage(g => g.WithResolution(size.Width, size.Height));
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

    // Plan 477: the display, quality and sun rows are staged: a press changes what the row shows and what is pending, and Apply stores and applies them together once (switching the upscaler
    // rebuilds the render targets, so a change that is applied at every press stalls at every press). The edits are kept as functions and replayed on whatever is stored at Apply, so a
    // setting another screen changed meanwhile (the heading box, the plane layout) is not overwritten by a stale copy of the whole.
    private readonly List<Func<GodotGraphicsSettings, GodotGraphicsSettings>> _edits = new();
    private bool _distancePending;
    private Button _applyButton = null!;
    private Label _pendingNote = null!;

    private Control? _footer;

    /// <summary>The Apply row (pending note and the Apply button), shown by the settings window under the scroll area (plan 1488).</summary>
    public Control Footer => _footer ??= BuildFooter();

    private Control BuildFooter()
    {
        var applyRow = new HBoxContainer { Name = "GraphicsFooter" };
        applyRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _pendingNote = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _pendingNote.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _pendingNote.VerticalAlignment = VerticalAlignment.Center;
        _applyButton = UiKit.ActionButton(Txt.Get("#PERI_gfx_apply"), Txt.Get("#PERI_gfx_store_and_apply_the_display_quality"));
        _applyButton.Name = "ApplyGraphics";
        _applyButton.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        _applyButton.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SettingsCaptionWidth), UiTheme.Px(UiTheme.SettingsRowHeight));
        _applyButton.Pressed += Apply;
        applyRow.AddChild(_pendingNote);
        applyRow.AddChild(_applyButton);
        return applyRow;
    }

    /// <summary>The Apply button (plan 477): disabled while nothing is pending.</summary>
    public Button ApplyButton => _applyButton;

    /// <summary>The line next to Apply: what is pending.</summary>
    public string PendingText => _pendingNote.Text;

    /// <summary>True while a staged change waits for Apply.</summary>
    public bool Pending => _edits.Count > 0 || _distancePending;

    /// <summary>
    /// Stores and applies every staged change together (the Apply button): the staged edits on the stored graphics settings, then the shadow distance. Nothing when nothing is pending. Overlay options are applied when chosen and are not part of it
    /// (the resolution is: plan 1493).
    /// </summary>
    public void Apply()
    {
        if (!Pending)
            return;
        if (_edits.Count > 0)
        {
            var graphics = _settings.Graphics;
            foreach (var edit in _edits)
                graphics = edit(graphics);
            _edits.Clear();
            _settings.SetGraphics(graphics);
        }
        if (_distancePending)
            ApplyShadowDistance();
        _distancePending = false;
        ShowPending();
        SyncRows(_settings.Graphics);
    }

    /// <summary>Drops every staged change and shows what is stored (what closing the settings window does).</summary>
    public void Discard()
    {
        _edits.Clear();
        _distancePending = false;
        if (_windowMode is null)
            return;
        SyncRows(_settings.Graphics);
        _shadowDistance.SetValueNoSignal(GraphicsSettings.ShadowDistanceToSlider(_settings.ShadowDistanceMetres));
        _shadowDistanceText.Text = DistanceText(_shadowDistance.Value);
        ShowPending();
    }

    private void ShowPending()
    {
        _applyButton.Disabled = !Pending;
        UiKit.SetButtonLook(_applyButton, Pending ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Disabled);
        _pendingNote.Text = Pending ? Txt.Get("#PERI_gfx_changes_are_not_applied_yet") : Txt.Get("#PERI_gfx_everything_shown_is_applied");
    }

    /// <summary>Puts every staged row on <paramref name="g"/> (no press, no store).</summary>
    private void SyncRows(GodotGraphicsSettings g)
    {
        UiKit.SetSegment(_windowMode, g.WindowMode);
        if (g.HasResolution && IndexOfSize((g.ResolutionWidth, g.ResolutionHeight)) is var shownSize and >= 0)
            _resolution.Select(shownSize);
        UiKit.SetSegment(_vsync, g.VSync ? 1 : 0);
        UiKit.SetSegment(_maxFps, Math.Max(0, new List<int>(FrameCapRules.MaxFpsOptions).IndexOf(g.MaxFps)));
        UiKit.SetSegment(_shadows, g.ShadowQuality);
        UiKit.SetSegment(_msaa, Math.Max(0, Array.IndexOf(GodotGraphicsSettings.MsaaLevels.ToArray(), g.Msaa)));
        UiKit.SetSegment(_renderScale, ClosestScale(g.RenderScale));
        UiKit.SetSegment(_upscaler, g.Upscaler);
        UiKit.SetSegment(_quality, Math.Max(0, g.Quality));
        UiKit.SetSegment(_lights, LightIndex(g.MaxActiveLights));
        _resolution.Disabled = g.WindowMode != GodotGraphicsSettings.WindowModeWindowed;
    }

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var current = _settings.Graphics;

        // Plan 1488: the Apply row is the page's footer, pinned by the window under the scroll area (it scrolled out of view before).
        _ = Footer;
        // Closing the window (or going to another page) drops what was staged and not applied.
        VisibilityChanged += () =>
        {
            if (!IsVisibleInTree())
                Discard();
        };

        AddChild(UiKit.Section(Txt.Get("#PERI_gfx_display")));
        _windowMode = UiKit.Segmented(WindowModes, current.WindowMode, i =>
        {
            Stage(g => g.WithWindowMode(i));
            _resolution.Disabled = i != GodotGraphicsSettings.WindowModeWindowed;
        });
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_window_mode"), _windowMode));

        // Plan 313: the window's size, from the sizes the screen fits; a pick is staged and applied by Apply (plan 1493).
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
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_resolution"), _resolution));
        _resolutionNote = UiKit.Text(Txt.Get("#PERI_gfx_the_resolution_applies_to_a_window_n"), UiTheme.FontCaption, UiTheme.TextDim);
        AddChild(_resolutionNote);

        _vsync = UiKit.Segmented(OnOff, current.VSync ? 1 : 0, i => Stage(g => g.WithVSync(i == 1)));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_vertical_sync"), _vsync));
        // Plan 360: the gameplay frame cap, used when vertical sync is off (menus are held at 240 then).
        _maxFps = UiKit.Segmented(Words(FrameCapRules.Names), Math.Max(0, new List<int>(FrameCapRules.MaxFpsOptions).IndexOf(current.MaxFps)), i => Stage(g => g.WithMaxFps(FrameCapRules.MaxFpsOptions[i])));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_max_frame_rate"), _maxFps));

        AddChild(UiKit.HorizontalDivider());
        AddChild(UiKit.Section(Txt.Get("#PERI_gfx_quality")));
        // Plan 345: a preset sets the options below it (shadows, antialiasing, render scale) and the terrain and water detail; any of them can still be changed after.
        _quality = UiKit.Segmented(Words(GraphicsQualityRules.Names), Math.Max(0, current.Quality), i => Stage(g => g.WithQuality(i)));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_quality_preset"), _quality));
        _renderScale = UiKit.Segmented(RenderScales, ClosestScale(current.RenderScale), i => Stage(g => g.WithRenderScale(ScaleValues[i])));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_render_scale"), _renderScale));
        // Plan 471: how a scale under 100 % is drawn back to the window's size. FSR 2.2 is temporal (sharper, antialiased, can ghost) and also antialiases at 100 %; it takes no multisampling.
        _upscaler = UiKit.Segmented(Words(GodotGraphicsSettings.UpscalerNames), current.Upscaler, i => Stage(g => g.WithUpscaler(i)));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_upscaler"), _upscaler));
        _msaa = UiKit.Segmented(Antialiasing, Array.IndexOf(new List<int>(GodotGraphicsSettings.MsaaLevels).ToArray(), current.Msaa), i => Stage(g => g.WithMsaa(GodotGraphicsSettings.MsaaLevels[i])));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_antialiasing"), _msaa));
        // Plan 313: Off, Low, Medium, High through the shared table (hard or soft, cascades, map size).
        _shadows = UiKit.Segmented(Words(ShadowQualityRules.Names), current.ShadowQuality, i => Stage(g => g.WithShadowQuality(i)));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_sun_shadows"), _shadows));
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
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_shadow_distance"), distanceBox));
        _shadowDistance.ValueChanged += value =>
        {
            var snapped = GraphicsSettings.ShadowDistanceToSlider(GraphicsSettings.SliderToShadowDistance(value));
            if (System.Math.Abs(snapped - value) > 1e-9)
            {
                _shadowDistance.SetValueNoSignal(snapped); // plan 1501: the handle rests on a 500 m step
                value = snapped;
            }
            _shadowDistanceText.Text = DistanceText(value);
            _distancePending = true; // plan 477: stored with the rest by Apply
            ShowPending();
        };

        // Plan 373: how many part lights (lamps, gear lights) are real lights at once; the rest only show their glow. A preset sets it (Low 8, Medium 16, High 32).
        _lights = UiKit.Segmented(LightCounts, LightIndex(current.MaxActiveLights), i => Stage(g => g.WithMaxActiveLights(GodotGraphicsSettings.MaxLightsOptions[i])));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_maximum_active_lights"), _lights));

        // Plan 332: the frame-rate counter, over every screen.
        AddChild(UiKit.HorizontalDivider());
        AddChild(UiKit.Section(Txt.Get("#PERI_gfx_overlay")));
        _fps = UiKit.Segmented(OnOff, current.ShowFps ? 1 : 0, i => Change(g => g.WithShowFps(i == 1)));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_show_fps"), _fps));
        _fpsCorner = UiKit.Segmented(Corners, current.FpsCorner, i => Change(g => g.WithFpsCorner(i)));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_fps_corner"), _fpsCorner));
        // Plan 337: the latitude, longitude and height over the terrain next to the attitude line.
        _coordinates = UiKit.Segmented(OnOff, current.ShowCoordinates ? 1 : 0, i => Change(g => g.WithShowCoordinates(i == 1)));
        AddChild(UiKit.FormRow(Txt.Get("#PERI_gfx_flight_coordinates"), _coordinates));

        AddChild(UiKit.Text(Txt.Get("#PERI_gfx_display_quality_and_sun_options_appl"), UiTheme.FontCaption, UiTheme.TextDim));
        ShowPending();
    }

    /// <summary>Stages a change (plan 477): the rows show it, Apply stores and applies it. A preset rewrites the options under it, so every row follows.</summary>
    public void Stage(Func<GodotGraphicsSettings, GodotGraphicsSettings> change)
    {
        _edits.Add(change);
        var shown = _settings.Graphics;
        foreach (var edit in _edits)
            shown = edit(shown);
        SyncRows(shown);
        ShowPending();
    }

    /// <summary>A change applied when chosen (the overlay options: cheap, and what they do is visible at once).</summary>
    private void Change(Func<GodotGraphicsSettings, GodotGraphicsSettings> change)
    {
        _settings.SetGraphics(change(_settings.Graphics));
    }
}
