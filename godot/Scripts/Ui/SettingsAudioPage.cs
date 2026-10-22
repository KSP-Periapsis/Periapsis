// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Data.Settings;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The settings window's Audio page (plan 477, moved out of General): master, effects, interface and music volume. The number follows the handle while it moves;
/// the volumes are stored when it is let go. The master scales the other three, and 0 % master is silent (<see cref="Periapsis.Sim.Presentation.SoundRules.Gain"/>).
/// </summary>
public sealed partial class SettingsAudioPage : VBoxContainer
{
    private readonly SettingsService _settings;
    private HSlider _master = null!, _effects = null!, _ui = null!, _music = null!;
    private Label _masterText = null!, _effectsText = null!, _uiText = null!, _musicText = null!;

    public SettingsAudioPage(SettingsService settings) => _settings = settings;

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        AddChild(UiKit.Section("Volume"));
        var audio = _settings.Sound;
        _master = VolumeSlider("MasterVolume", audio.Master, out _masterText);
        _effects = VolumeSlider("EffectsVolume", audio.Effects, out _effectsText);
        _ui = VolumeSlider("UiVolume", audio.Ui, out _uiText);
        _music = VolumeSlider("MusicVolume", audio.Music, out _musicText);
        AddChild(UiKit.FormRow("Master volume", VolumeRow(_master, _masterText)));
        AddChild(UiKit.FormRow("Effects volume", VolumeRow(_effects, _effectsText)));
        AddChild(UiKit.FormRow("Interface volume", VolumeRow(_ui, _uiText)));
        AddChild(UiKit.FormRow("Music volume", VolumeRow(_music, _musicText)));
        var soundNote = UiKit.Text("Engines, wind, parachutes and staging follow the effects volume, button clicks the interface volume, the hub and editor tracks the music volume; the master scales all three, and 0 % is silent. The other heads read the same settings.", UiTheme.FontCaption, UiTheme.TextDim);
        soundNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        soundNote.CustomMinimumSize = new Vector2(0, 0);
        soundNote.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(soundNote);
    }

    private HSlider VolumeSlider(string name, double value, out Label text)
    {
        var slider = new HSlider
        {
            MinValue = 0.0,
            MaxValue = 1.0,
            Step = 0.05,
            CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.SliderHeight)),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ShrinkCenter,
            FocusMode = FocusModeEnum.None,
            Name = name,
        };
        slider.SetValueNoSignal(value);
        var label = UiKit.Text(SoundSettings.FormatPercent(value), UiTheme.FontBody);
        label.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SliderValueWidth + 12), 0);
        label.VerticalAlignment = VerticalAlignment.Center;
        text = label;
        // The number follows the handle; the value is stored when the handle is let go.
        slider.ValueChanged += v => label.Text = SoundSettings.FormatPercent(v);
        slider.DragEnded += _ => ApplyVolumes();
        return slider;
    }

    private static HBoxContainer VolumeRow(HSlider slider, Label text)
    {
        var box = new HBoxContainer();
        box.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        box.AddChild(slider);
        box.AddChild(text);
        return box;
    }

    /// <summary>The master slider (the harness drags it).</summary>
    public HSlider MasterSlider => _master;

    /// <summary>The text beside the master slider (<c>50 %</c>).</summary>
    public string MasterText => _masterText.Text;

    /// <summary>The effects slider.</summary>
    public HSlider EffectsSlider => _effects;

    /// <summary>The interface slider.</summary>
    public HSlider UiSlider => _ui;

    /// <summary>The music slider.</summary>
    public HSlider MusicSlider => _music;

    /// <summary>Stores the volumes the sliders show (what letting a handle go does).</summary>
    public void ApplyVolumes() => _settings.SetSound(_master.Value, _effects.Value, _ui.Value, _music.Value);
}
