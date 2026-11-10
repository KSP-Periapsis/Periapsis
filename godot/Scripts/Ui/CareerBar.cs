// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The career top bar (plan 427, career step 13): one pill for the space centre, the assembly buildings and the flight, so a balance is drawn the same way on every screen. It shows what the game's mode
/// has (science alone in a science game, funds, science and reputation in a career game, nothing in sandbox): each value with the change that just happened beside it (green for a gain, red for a loss,
/// held a few seconds and faded; <see cref="CareerDeltaTracker"/>), reputation with the way it last moved and its recent log as the tooltip, and, when a strategy is in force, a small marker that
/// says <c>CONVERTING</c> (or <c>STRATEGY</c>) with the strategies and what they do as its tooltip. What is shown and how it is written is the shared <see cref="CareerSummary"/> and
/// <see cref="CareerFormat"/>; this control only draws it.
/// </summary>
public sealed partial class CareerBar : PanelContainer
{
    private readonly Label _fundsValue = UiKit.Text("0", UiTheme.FontBody);
    private readonly Label _scienceValue = UiKit.Text("0.0", UiTheme.FontBody);
    private readonly Label _reputationValue = UiKit.Text("0", UiTheme.FontBody);
    private readonly Label _fundsDelta = UiKit.Text("", UiTheme.FontCaption);
    private readonly Label _scienceDelta = UiKit.Text("", UiTheme.FontCaption);
    private readonly Label _reputationDelta = UiKit.Text("", UiTheme.FontCaption);
    private readonly TrendArrow _trend = new() { Name = "ReputationTrend" };
    private readonly Label _strategyLabel = UiKit.Text("", UiTheme.FontCaption, UiTheme.Accent);
    private readonly Control _fundsCell;
    private readonly Control _scienceCell;
    private readonly Control _reputationCell;
    private readonly PanelContainer _strategyChip;
    private readonly CareerDeltaTracker _deltas = new();
    private CareerSummary _summary = CareerSummary.None;

    public CareerBar()
    {
        Name = "CareerBar";
        MouseFilter = MouseFilterEnum.Stop; // a click on it must not reach the 3D view
        Visible = false;
        var box = UiKit.PanelStyle(false, UiTheme.PillRadius);
        box.ContentMarginLeft = box.ContentMarginRight = UiTheme.Px(UiTheme.PanelPadding);
        box.ContentMarginTop = box.ContentMarginBottom = UiTheme.Px(UiTheme.Gap);
        AddThemeStyleboxOverride("panel", box);

        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 2f));
        _scienceCell = Cell(CareerFormat.Caption(CareerCurrency.Science), _scienceValue, _scienceDelta, "ScienceValue", "ScienceDelta", Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cb_tip_science"), null, "99,999.9", "+9,999.9");
        _fundsCell = Cell(CareerFormat.Caption(CareerCurrency.Funds), _fundsValue, _fundsDelta, "FundsValue", "FundsDelta", Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cb_tip_funds"));
        _reputationCell = Cell(CareerFormat.Caption(CareerCurrency.Reputation), _reputationValue, _reputationDelta, "ReputationValue", "ReputationDelta", CareerFormat.Caption(CareerCurrency.Reputation), _trend, "9,999", "+999");
        row.AddChild(_scienceCell);
        row.AddChild(_fundsCell);
        row.AddChild(_reputationCell);

        var chipBox = UiKit.PanelStyle(false, UiTheme.PillRadius);
        chipBox.ContentMarginLeft = chipBox.ContentMarginRight = UiTheme.Px(UiTheme.Gap * 1.2f);
        chipBox.ContentMarginTop = chipBox.ContentMarginBottom = UiTheme.Px(UiTheme.Gap * 0.3f);
        _strategyChip = new PanelContainer { MouseFilter = MouseFilterEnum.Pass, Visible = false, Name = "StrategyMarker", SizeFlagsVertical = SizeFlags.ShrinkCenter };
        _strategyChip.AddThemeStyleboxOverride("panel", chipBox);
        _strategyLabel.Name = "StrategyText";
        _strategyChip.AddChild(_strategyLabel);
        row.AddChild(_strategyChip);
        AddChild(row);
    }

    private static VBoxContainer Cell(string caption, Label value, Label delta, string valueName, string deltaName, string tooltip, Control? trend = null, string widestValue = "9,999,999", string widestDelta = "+9,999,999")
    {
        var cell = new VBoxContainer { MouseFilter = MouseFilterEnum.Pass, TooltipText = tooltip };
        // Plan 491: a cell reserves the width of its caption plus the widest change beside it, or of its widest value, so the gain that shows for a few seconds (and fades) never pushes the numbers sideways.
        var font = value.GetThemeFont("font");
        var gap = UiTheme.PxI(UiTheme.Gap);
        var captionSize = UiTheme.PxI(UiTheme.FontCaption);
        var headWidth = font.GetStringSize(caption.ToUpperInvariant(), HorizontalAlignment.Left, -1, captionSize).X + gap + font.GetStringSize(widestDelta, HorizontalAlignment.Left, -1, captionSize).X;
        var valueWidth = font.GetStringSize(widestValue, HorizontalAlignment.Left, -1, UiTheme.PxI(UiTheme.FontBody)).X + (trend is null ? 0f : UiTheme.PxI(UiTheme.Gap * 0.6f) + UiTheme.Px(UiTheme.FontBody));
        cell.CustomMinimumSize = new Vector2(Mathf.Ceil(Mathf.Max(headWidth, valueWidth)), 0);
        cell.AddThemeConstantOverride("separation", 0);
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        head.AddChild(UiKit.Text(caption.ToUpperInvariant(), UiTheme.FontCaption, UiTheme.TextDim));
        delta.Name = deltaName;
        delta.Visible = false;
        head.AddChild(delta);
        cell.AddChild(head);
        value.Name = valueName;
        if (trend is null)
            cell.AddChild(value);
        else
        {
            var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            line.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.6f));
            line.AddChild(value);
            trend.Visible = false;
            line.AddChild(trend);
            cell.AddChild(line);
        }
        return cell;
    }

    /// <summary>Raised when what is drawn changed its size or shape (a value, a delta, a cell shown or hidden): the host that centres the bar places it again.</summary>
    public event Action? LayoutChanged;

    /// <summary>The summary last drawn.</summary>
    public CareerSummary Summary => _summary;


    private const double PollSeconds = 0.1;
    private double _sinceBuild = double.PositiveInfinity;

    /// <summary>Makes the next <see cref="Poll"/> draw at once (a game or its mode changed).</summary>
    public void Invalidate() => _sinceBuild = double.PositiveInfinity;


    /// <summary>Draws the summary <paramref name="build"/> makes, at most ten times a second (the summary builds strings; the change deltas age by the time that passed meanwhile): the head's per-frame call.</summary>
    public void Poll(Func<CareerSummary> build, double deltaSeconds)
    {
        _sinceBuild += deltaSeconds;
        if (_sinceBuild < PollSeconds)
            return;
        Show(build(), double.IsInfinity(_sinceBuild) ? 0.0 : _sinceBuild);
        _sinceBuild = 0.0;
    }

    /// <summary>Draws <paramref name="summary"/> (the change deltas age by <paramref name="deltaSeconds"/>).</summary>
    public void Show(CareerSummary summary, double deltaSeconds)
    {
        _summary = summary;
        _deltas.Update(summary, deltaSeconds);
        var changed = false;
        changed |= Set(this, summary.Any);
        changed |= Set(_scienceCell, summary.ShowScience);
        changed |= Set(_fundsCell, summary.ShowFunds);
        changed |= Set(_reputationCell, summary.ShowReputation);
        changed |= Set(_strategyChip, summary.Any && summary.ShowStrategies);
        if (!summary.Any)
        {
            if (changed)
                LayoutChanged?.Invoke();
            return;
        }
        changed |= Put(_scienceValue, CareerFormat.Value(CareerCurrency.Science, summary.Science));
        changed |= Put(_fundsValue, CareerFormat.Value(CareerCurrency.Funds, summary.Funds));
        changed |= Put(_reputationValue, CareerFormat.Value(CareerCurrency.Reputation, summary.Reputation));
        changed |= ShowDelta(_scienceDelta, CareerCurrency.Science);
        changed |= ShowDelta(_fundsDelta, CareerCurrency.Funds);
        changed |= ShowDelta(_reputationDelta, CareerCurrency.Reputation);
        var direction = summary.Trend == CareerTrend.Up ? 1 : summary.Trend == CareerTrend.Down ? -1 : 0;
        var shown = direction != 0 && summary.ShowReputation;
        if (_trend.Visible != shown)
        {
            _trend.Visible = shown;
            changed = true;
        }
        _trend.Direction = direction; // plan 426's arrow: a polygon in the good or the bad colour, no font glyph
        _reputationCell.TooltipText = summary.ReputationTip;
        if (summary.ShowStrategies)
        {
            changed |= Put(_strategyLabel, summary.StrategyCaption);
            _strategyChip.TooltipText = summary.StrategyTip;
        }
        if (changed)
            LayoutChanged?.Invoke();
    }

    private bool ShowDelta(Label label, CareerCurrency currency)
    {
        var delta = _deltas.Delta(currency);
        var changed = false;
        if (delta is { } d)
        {
            changed |= Put(label, CareerFormat.Delta(currency, d));
            label.AddThemeColorOverride("font_color", UiTheme.ToneColor(CareerFormat.ToneOf(d)));
            label.Modulate = new Color(1f, 1f, 1f, (float)_deltas.Strength(currency));
        }
        changed |= Set(label, delta is not null);
        return changed;
    }

    private static bool Set(CanvasItem item, bool visible)
    {
        if (item.Visible == visible)
            return false;
        item.Visible = visible;
        return true;
    }

    private static bool Put(Label label, string text)
    {
        if (label.Text == text)
            return false;
        label.Text = text;
        return true;
    }

    /// <summary>The science balance as drawn, or null while that cell is not shown.</summary>
    public string? ScienceText => Visible && _scienceCell.Visible ? _scienceValue.Text : null;

    /// <summary>The funds as drawn, or null while that cell is not shown.</summary>
    public string? FundsText => Visible && _fundsCell.Visible ? _fundsValue.Text : null;

    /// <summary>The reputation as drawn, or null while that cell is not shown.</summary>
    public string? ReputationText => Visible && _reputationCell.Visible ? _reputationValue.Text : null;

    /// <summary>The change shown beside a balance ("+1,200"), or null when none is.</summary>
    public string? DeltaText(CareerCurrency currency) => DeltaLabel(currency) is { Visible: true } label ? label.Text : null;

    /// <summary>The colour the change beside a balance is drawn in.</summary>
    public Color? DeltaColor(CareerCurrency currency) => DeltaLabel(currency) is { Visible: true } label ? label.GetThemeColor("font_color") : null;

    private Label DeltaLabel(CareerCurrency currency) => currency switch
    {
        CareerCurrency.Funds => _fundsDelta,
        CareerCurrency.Science => _scienceDelta,
        _ => _reputationDelta,
    };

    /// <summary>The reputation arrow as drawn: 1 up, -1 down, 0 when reputation has not moved (plan 426's `TrendArrow`).</summary>
    public int TrendDirection => _trend.Visible ? _trend.Direction : 0;

    /// <summary>The strategy marker's text, or null while no strategy is in force.</summary>
    public string? StrategyText => Visible && _strategyChip.Visible ? _strategyLabel.Text : null;

    /// <summary>The strategy marker's tooltip.</summary>
    public string StrategyTooltip => _strategyChip.TooltipText;

    /// <summary>The reputation cell's tooltip (the value and its latest changes).</summary>
    public string ReputationTooltip => _reputationCell.TooltipText;
}
