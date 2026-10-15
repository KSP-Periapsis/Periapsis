// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// One text panel: altitude, surface speed, vertical speed, throttle, stage, UT and warp. Numbers come from
/// <c>FlightHudSnapshot</c>; the vertical speed is derived from the altitude over simulated time, because the snapshot does
/// not carry it.
/// </summary>
public partial class Hud : CanvasLayer
{
    private Label? _label;

    public override void _Ready()
    {
        _label = new Label { Position = new Vector2(14, 12) };
        _label.AddThemeFontSizeOverride("font_size", 18);
        _label.AddThemeColorOverride("font_color", new Color(0.9f, 0.95f, 1.0f));
        _label.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.8f));
        _label.AddThemeConstantOverride("shadow_offset_x", 1);
        _label.AddThemeConstantOverride("shadow_offset_y", 1);
        AddChild(_label);
    }

    /// <summary>Refreshes the panel.</summary>
    public void Refresh(HudValues v)
    {
        if (_label is null)
            return;
        var inv = CultureInfo.InvariantCulture;
        _label.Text =
            $"Altitude     {v.AltitudeMetres.ToString("F1", inv),10} m\n" +
            $"Surface      {v.SurfaceSpeedMetresPerSecond.ToString("F1", inv),10} m/s\n" +
            $"Vertical     {v.VerticalSpeedMetresPerSecond.ToString("F1", inv),10} m/s\n" +
            $"Throttle     {v.Throttle * 100.0,9:F0} %\n" +
            $"Stage        {v.Stage,10}\n" +
            $"UT           {v.UniversalTime.ToString("F1", inv),10} s\n" +
            $"Warp         {v.Warp.ToString("F0", inv),9} x";
    }
}

/// <summary>The numbers the HUD shows, already converted from the snapshot.</summary>
public readonly record struct HudValues(
    double AltitudeMetres,
    double SurfaceSpeedMetresPerSecond,
    double VerticalSpeedMetresPerSecond,
    double Throttle,
    int Stage,
    double UniversalTime,
    double Warp);
