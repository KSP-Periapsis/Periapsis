// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Time;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The time-warp bar (plan 267): a slim pill with a menu glyph, step-back and step-forward buttons, one button per rate of
/// <see cref="TimeWarp.Steps"/> (the current one lit) and a "TIMEWARP" caption. Above it a line reads the rate in force
/// (<see cref="HudText.WarpLabel"/>: "warp 10x rails" above the physics limit) and, when the session refused the last request, which
/// rate was refused. A click asks for a rate through <c>requestRate</c>; whether the session allows it is its own rule
/// (<c>ClampWarpRate</c>), so the bar shows what came back, never what it asked for.
/// </summary>
public sealed partial class TimeWarpBar : VBoxContainer
{
    private readonly Action<double> _requestRate;
    private readonly Label _state;
    private readonly List<Button> _rateButtons = new();
    private readonly Button _back;
    private readonly Button _forward;
    private double _rate = TimeWarp.DefaultRate;
    private double? _refused;
    private bool _built;

    public TimeWarpBar(Action<double> requestRate)
    {
        _requestRate = requestRate;
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));

        _state = UiKit.Text("", UiTheme.FontRate, UiTheme.TextDim);
        _state.HorizontalAlignment = HorizontalAlignment.Right;
        AddChild(_state);

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", UiTheme.PxI(2f));
        var menu = UiKit.Icon(ToolIcons.Get(ToolIcons.Menu), UiTheme.WarpIconSize);
        menu.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(menu);
        row.AddChild(UiKit.Divider());
        _back = StepButton(ToolIcons.StepBack, "Slower: one step down the warp ladder", -1);
        row.AddChild(_back);
        foreach (var step in TimeWarp.Steps)
        {
            var rate = step;
            var button = UiKit.IconButton(null, RateText(rate), $"Warp {rate.ToString("0", CultureInfo.InvariantCulture)}x" + (TimeWarp.AllowsPhysics(rate) ? "" : " (rails only)"));
            SizeButton(button);
            button.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontRate));
            button.Name = "Rate" + rate.ToString("0", CultureInfo.InvariantCulture);
            button.Pressed += () => _requestRate(rate);
            _rateButtons.Add(button);
            row.AddChild(button);
        }
        _forward = StepButton(ToolIcons.StepForward, "Faster: one step up the warp ladder", 1);
        row.AddChild(_forward);
        row.AddChild(UiKit.Divider());
        var caption = UiKit.Text("TIMEWARP", UiTheme.FontCaption, UiTheme.TextDim);
        caption.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(caption);
        AddChild(UiKit.PillPanel(row));
        Refresh(TimeWarp.DefaultRate, null);
    }

    /// <summary>The button of a ladder step (the harness presses it).</summary>
    public Button RateButton(double rate) => _rateButtons[TimeWarp.StepIndex(rate)];

    /// <summary>The step-back (-1) or step-forward (+1) button.</summary>
    public Button Step(int direction) => direction < 0 ? _back : _forward;

    /// <summary>The rate the bar shows as in force.</summary>
    public double Rate => _rate;

    /// <summary>The line above the pill.</summary>
    public string StateText => _state.Text;

    /// <summary>True when the line reports a refused rate.</summary>
    public bool ShowsRefusal { get; private set; }

    /// <summary>Shows <paramref name="rate"/> as in force; <paramref name="refused"/> is a rate the session just refused, or null.</summary>
    public void Refresh(double rate, double? refused)
    {
        // Styles are rebuilt only when the rate or the refusal changes: the bar is refreshed every frame.
        var refusal = refused.HasValue;
        if (_built && System.Math.Abs(rate - _rate) < 1e-9 && refusal == ShowsRefusal && refused == _refused)
            return;
        _built = true;
        _rate = rate;
        _refused = refused;
        for (var i = 0; i < _rateButtons.Count; i++)
        {
            var lit = System.Math.Abs(TimeWarp.Steps[i] - rate) < 1e-9;
            UiKit.SetButtonLook(_rateButtons[i], lit ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
        }
        UiKit.SetButtonLook(_back, UiKit.ButtonLook.Idle);
        UiKit.SetButtonLook(_forward, UiKit.ButtonLook.Idle);
        var text = HudText.WarpLabel(rate);
        ShowsRefusal = refusal;
        if (refused is double r)
            text += $"   {r.ToString("0", CultureInfo.InvariantCulture)}x refused here";
        _state.Text = text;
        _state.AddThemeColorOverride("font_color", ShowsRefusal ? UiTheme.Warning : UiTheme.TextDim);
    }

    private Button StepButton(string icon, string tooltip, int direction)
    {
        var button = UiKit.IconButton(ToolIcons.Get(icon), "", tooltip);
        SizeButton(button);
        button.Name = direction < 0 ? "StepBack" : "StepForward";
        button.Pressed += () =>
        {
            var index = TimeWarp.StepIndex(_rate) + direction;
            if (index >= 0 && index < TimeWarp.Steps.Length)
                _requestRate(TimeWarp.Steps[index]);
        };
        return button;
    }

    private static void SizeButton(Button button) =>
        button.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.WarpButtonWidth), UiTheme.Px(UiTheme.WarpButtonHeight));

    private static string RateText(double rate) =>
        rate >= 1000 ? (rate / 1000).ToString("0", CultureInfo.InvariantCulture) + "k" : rate.ToString("0", CultureInfo.InvariantCulture);
}
