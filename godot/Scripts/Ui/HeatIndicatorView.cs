// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The overheat indicator (plan 268), the counterpart of the Unity <c>HeatIndicator</c>: one kit pill under the altitude readout with the hottest part's
/// line (<see cref="HeatWarning.Text"/>) and a thin bar of its temperature over its limit. Hidden below <see cref="HeatWarning.ShowRatio"/> of the limit (70 %), amber from there, red (with the
/// glow) from 80 %; the thresholds, the colours' meaning and the text are the shared <see cref="HeatWarning"/> rule.
/// </summary>
public sealed partial class HeatIndicatorView : Control
{
    private readonly PanelContainer _pill;
    private readonly Label _label;
    private readonly ProgressBar _bar;
    private HeatWarningLevel _level = HeatWarningLevel.Hidden;

    public HeatIndicatorView()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(2f));
        _label = UiKit.Text("", UiTheme.FontBody, UiTheme.Warning);
        _label.HorizontalAlignment = HorizontalAlignment.Center;
        _label.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.HeatWidth - 2f * UiTheme.PanelPadding), 0);
        _bar = UiKit.Bar(0, UiTheme.Warning);
        _bar.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.HeatBarHeight));
        column.AddChild(_label);
        column.AddChild(_bar);
        _pill = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _pill.AddChild(column);
        AddChild(_pill);
        _pill.AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
    }

    /// <summary>The level now drawn.</summary>
    public HeatWarningLevel Level => _level;

    /// <summary>The line's text, or null while hidden.</summary>
    public string? Text => _pill.Visible ? _label.Text : null;

    /// <summary>The bar's fraction (temperature over limit, held at 1).</summary>
    public double BarFraction => _bar.Value;

    /// <summary>The colour of the text and the bar.</summary>
    public Color Tint => _label.GetThemeColor("font_color");

    /// <summary>The size of the drawn pill (zero while hidden), for placing it.</summary>
    public Vector2 PillSize => _pill.Visible ? _pill.Size : Vector2.Zero;

    /// <summary>Shows what <see cref="HeatWarning.Describe"/> says: the level, the line's text and the hottest part's ratio.</summary>
    public void Set(HeatWarningLevel level, string? text, double ratio)
    {
        _level = level;
        _pill.Visible = level != HeatWarningLevel.Hidden && text is not null;
        if (!_pill.Visible)
            return;
        var tint = level == HeatWarningLevel.Danger ? UiTheme.Danger : UiTheme.Warning;
        _label.Text = text;
        _label.AddThemeColorOverride("font_color", tint);
        _bar.Value = System.Math.Clamp(ratio, 0.0, 1.0);
        _bar.AddThemeStyleboxOverride("fill", UiKit.BarFillStyle(tint));
        _pill.AddThemeStyleboxOverride("panel", UiKit.PanelStyle(level == HeatWarningLevel.Danger));
    }
}
