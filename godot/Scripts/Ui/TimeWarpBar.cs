// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using Godot;
using Periapsis.Sim.Time;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The time-warp bar (plan 267, cut down in plan 321): a slim pill with a step-back button, the rate in force as a label (<c>WARP 10x</c>) and a step-forward button.
/// No rate ladder, menu glyph or caption. A click steps one rung of <see cref="TimeWarp.Steps"/> through <c>requestRate</c>; whether the session allows it is its own
/// rule (<c>ClampWarpRate</c>), so the label shows what came back, never what was asked for. A refused rate replaces the label for a moment (<c>10x refused</c>, in the
/// warning colour) until the session's memory of it ends (<see cref="UiTheme.WarpRefusedShownSeconds"/>). The label has a fixed width, so the buttons never move.
/// </summary>
public sealed partial class TimeWarpBar : VBoxContainer
{
    private readonly Action<double> _requestRate;
    private readonly Label _label;
    private readonly Button _back;
    private readonly Button _forward;
    private double _rate = TimeWarp.DefaultRate;
    private double? _refused;
    private bool _built;

    public TimeWarpBar(Action<double> requestRate)
    {
        _requestRate = requestRate;
        MouseFilter = MouseFilterEnum.Ignore;

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        _back = StepButton(ToolIcons.StepBack, "Slower: one step down the warp ladder", -1);
        row.AddChild(_back);
        _label = UiKit.Text("", UiTheme.FontRate, UiTheme.Text);
        _label.HorizontalAlignment = HorizontalAlignment.Center;
        _label.VerticalAlignment = VerticalAlignment.Center;
        _label.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.WarpLabelWidth), 0);
        _label.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(_label);
        _forward = StepButton(ToolIcons.StepForward, "Faster: one step up the warp ladder", 1);
        row.AddChild(_forward);
        AddChild(UiKit.PillPanel(row));
        Refresh(TimeWarp.DefaultRate, null);
    }

    /// <summary>The step-back (-1) or step-forward (+1) button.</summary>
    public Button Step(int direction) => direction < 0 ? _back : _forward;

    /// <summary>The rate the bar shows as in force.</summary>
    public double Rate => _rate;

    /// <summary>The label: <c>WARP 10x</c>, or <c>10x refused</c> while a refusal is shown.</summary>
    public string StateText => _label.Text;

    /// <summary>True when the label reports a refused rate.</summary>
    public bool ShowsRefusal { get; private set; }

    /// <summary>The label text for a rate in force.</summary>
    public static string RateLabel(double rate) =>
        // Plan 436: physics warp (2x to 5x, the Alt keys) reads PHYS, apart from on-rails WARP.
        Periapsis.Data.Localization.OwnText.Get(rate > 1.0 + 1e-9 && TimeWarp.AllowsPhysics(rate) ? "#PERI_tw_phys" : "#PERI_tw_warp", rate.ToString("0", CultureInfo.InvariantCulture));

    /// <summary>Shows <paramref name="rate"/> as in force; <paramref name="refused"/> is a rate the session just refused, or null.</summary>
    public void Refresh(double rate, double? refused)
    {
        // The label is rewritten only when the rate or the refusal changes: the bar is refreshed every frame.
        var refusal = refused.HasValue;
        if (_built && Math.Abs(rate - _rate) < 1e-9 && refusal == ShowsRefusal && refused == _refused)
            return;
        _built = true;
        _rate = rate;
        _refused = refused;
        ShowsRefusal = refusal;
        _label.Text = refused is double r ? Periapsis.Data.Localization.OwnText.Get("#PERI_tw_refused", r.ToString("0", CultureInfo.InvariantCulture)) : RateLabel(rate);
        _label.AddThemeColorOverride("font_color", ShowsRefusal ? UiTheme.Warning : TimeWarp.AllowsPhysics(rate) ? UiTheme.Text : UiTheme.Accent);
        UiKit.SetButtonLook(_back, UiKit.ButtonLook.Idle);
        UiKit.SetButtonLook(_forward, UiKit.ButtonLook.Idle);
    }

    private Button StepButton(string icon, string tooltip, int direction)
    {
        var button = UiKit.IconButton(ToolIcons.Get(icon), "", tooltip);
        button.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.WarpButtonWidth), UiTheme.Px(UiTheme.WarpButtonHeight));
        button.Name = direction < 0 ? "StepBack" : "StepForward";
        UiKit.WithHotkey(button, direction < 0 ? "flight.warp_slower" : "flight.warp_faster", inText: false);
        button.Pressed += () =>
        {
            var index = TimeWarp.StepIndex(_rate) + direction;
            if (index >= 0 && index < TimeWarp.Steps.Length)
                _requestRate(TimeWarp.Steps[index]);
        };
        return button;
    }
}
