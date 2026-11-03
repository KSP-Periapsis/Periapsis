// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 1426: one row of small icon buttons, one per vessel kind (craft, debris, crew, flags, asteroids), each with a hover tooltip naming the kind. A lit button means the kind is
/// shown. It reads and writes <see cref="VesselTypeFilterStore.Filter"/>, so every row (the flight's Vessels window, the Tracking Station) and both maps agree; <see cref="Sync"/>
/// redraws the buttons from the store (call it each refresh).
/// </summary>
public sealed partial class VesselTypeFilterRow : HBoxContainer
{
    private readonly Dictionary<TrackingClass, (Button Button, TextureRect Icon)> _buttons = new();

    public VesselTypeFilterRow()
    {
        Name = "TypeFilterRow";
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        foreach (var cls in VesselTypeFilter.Classes)
        {
            var button = new Button
            {
                Name = "Filter_" + cls,
                FocusMode = FocusModeEnum.None,
                CustomMinimumSize = new Vector2(UiTheme.Px(34f), UiTheme.Px(28f)),
            };
            var icon = UiKit.Icon(ToolIcons.Get(IconOf(cls)), 18f);
            icon.SetAnchorsPreset(LayoutPreset.Center);
            icon.MouseFilter = MouseFilterEnum.Ignore;
            var holder = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
            holder.SetAnchorsPreset(LayoutPreset.FullRect);
            holder.AddChild(icon);
            button.AddChild(holder);
            var kind = cls;
            button.Pressed += () => VesselTypeFilterStore.Filter.Toggle(kind);
            AddChild(button);
            _buttons[cls] = (button, icon);
        }
        Sync();
    }

    /// <summary>The button of a kind.</summary>
    public Button ButtonFor(TrackingClass cls) => _buttons[cls].Button;

    /// <summary>The icon of a kind.</summary>
    public static string IconOf(TrackingClass cls) => cls switch
    {
        TrackingClass.Craft => ToolIcons.TypeCraft,
        TrackingClass.Debris => ToolIcons.TypeDebris,
        TrackingClass.Crew => ToolIcons.Crew,
        TrackingClass.Asteroid => ToolIcons.TypeAsteroid,
        _ => ToolIcons.TypeFlag,
    };

    /// <summary>Redraws every button from the store: lit and bright when the kind is shown, dim when not; the tooltip says what a press does.</summary>
    public void Sync()
    {
        var filter = VesselTypeFilterStore.Filter;
        foreach (var (cls, pair) in _buttons)
        {
            var shown = filter.Shows(cls);
            UiKit.SetButtonLook(pair.Button, shown ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
            pair.Icon.Modulate = shown ? UiTheme.IconTint : UiTheme.TextDisabled;
            pair.Button.TooltipText = VesselTypeFilter.Label(cls) + (shown ? ": shown (press to hide)" : ": hidden (press to show)");
        }
    }
}
