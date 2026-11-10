// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The recovery summary (plan 415, career step 02): the window every recovery ends in, from the pause menu and from the tracking station. A dim swallows the clicks behind it. Sections follow
/// the game's mode: the funds from the parts and the resources with the distance share (career), the science each recovered result brought (science and career), and each person's experience
/// with the level they reached. It decides nothing: the numbers are the session's <see cref="RecoverySummary"/>.
/// </summary>
public sealed partial class RecoverySummaryWindow : Control
{
    /// <summary>Unscaled width of the panel. [H] our choice.</summary>
    public const float Width = 520f;

    private readonly RecoverySummary _summary;
    private readonly List<string> _rowTexts = new();
    private Button? _continue;

    public RecoverySummaryWindow(RecoverySummary summary)
    {
        _summary = summary;
        Name = "RecoverySummary";
    }

    /// <summary>Raised when the player presses Continue (or Escape).</summary>
    public event Action? Closed;

    /// <summary>The Continue button.</summary>
    public Button? ContinueButton => _continue;

    /// <summary>Every line the window shows, in order (the harness compares them with <see cref="RecoverySummary.Lines"/>).</summary>
    public IReadOnlyList<string> RowTexts => _rowTexts;

    /// <summary>The summary drawn.</summary>
    public RecoverySummary Summary => _summary;

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var dim = new ColorRect { Color = UiTheme.ModalDim, MouseFilter = MouseFilterEnum.Stop };
        dim.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(dim);
        var centre = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        centre.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(centre);

        var inv = CultureInfo.InvariantCulture;
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0) };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        column.AddChild(TitleBar());
        column.AddChild(Line(_summary.VesselName, UiTheme.FontBody, UiTheme.TextDim, null));

        var body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        if (_summary.Funds is { } f)
        {
            body.AddChild(UiKit.Section(Txt.Get("#PERI_rec_funds")));
            body.AddChild(Row(Txt.Get("#PERI_rec_parts"), CareerFormat.Delta(CareerCurrency.Funds, f.PartsRefund), Txt.Get("#PERI_rec_l_parts", f.PartsRefund.ToString("N0", inv)), UiTheme.ToneColor(CareerFormat.ToneOf(f.PartsRefund))));
            body.AddChild(Row(Txt.Get("#PERI_rec_resources"), CareerFormat.Delta(CareerCurrency.Funds, f.ResourcesRefund), Txt.Get("#PERI_rec_l_resources", f.ResourcesRefund.ToString("N0", inv)), UiTheme.ToneColor(CareerFormat.ToneOf(f.ResourcesRefund))));
            var distanceValue = Txt.Get("#PERI_rec_distance_value", (f.DistanceMetres / 1000.0).ToString("N1", inv), (f.Fraction * 100.0).ToString("0.#", inv));
            body.AddChild(Row(Txt.Get("#PERI_rec_distance"), distanceValue, Txt.Get("#PERI_rec_distance") + ": " + distanceValue));
            body.AddChild(Row(Txt.Get("#PERI_rec_funds_total"), CareerFormat.Delta(CareerCurrency.Funds, f.Total), Txt.Get("#PERI_rec_l_total", f.Total.ToString("N0", inv)),UiTheme.ToneColor(CareerFormat.ToneOf(f.Total))));
        }
        if (_summary.ScienceShown)
        {
            AddSectionDivider(body);
            body.AddChild(UiKit.Section(Txt.Get("#PERI_rec_science")));
            if (_summary.Science.Count == 0)
                body.AddChild(Line(Txt.Get("#PERI_rec_no_results"), UiTheme.FontBody, UiTheme.TextDim, null));
            foreach (var s in _summary.Science)
                body.AddChild(Row(s.Caption, CareerFormat.Delta(CareerCurrency.Science, s.Points), Txt.Get("#PERI_rec_l_sci", s.Caption, s.Points.ToString("0.##", inv)), UiTheme.ToneColor(CareerFormat.ToneOf(s.Points))));
            body.AddChild(Row(Txt.Get("#PERI_rec_sci_total"), CareerFormat.Delta(CareerCurrency.Science, _summary.ScienceTotal), Txt.Get("#PERI_rec_l_sci_total", _summary.ScienceTotal.ToString("0.##", inv)),UiTheme.ToneColor(CareerFormat.ToneOf(_summary.ScienceTotal))));
        }
        if (_summary.Crew.Count > 0)
        {
            AddSectionDivider(body);
            body.AddChild(UiKit.Section(Txt.Get("#PERI_rec_crew")));
            foreach (var c in _summary.Crew)
            {
                var text = c.Name + " (" + c.Role + ")";
                string value;
                if (_summary.ExperienceShown)
                {
                    value = c.LevelledUp
                        ? Txt.Get("#PERI_rec_xp_up", c.PointsGained.ToString("0.##", inv), c.LevelBefore.ToString(inv), c.LevelAfter.ToString(inv))
                        : Txt.Get("#PERI_rec_xp", c.PointsGained.ToString("0.##", inv), c.LevelAfter.ToString(inv));
                    text += ": " + value;
                }
                else
                {
                    value = Txt.Get("#PERI_rec_back");
                    text = Txt.Get("#PERI_rec_crew_back", text);
                }
                body.AddChild(Row(c.Name + " (" + c.Role + ")", value, text, c.LevelledUp ? UiTheme.Accent : null));
            }
        }
        // A long list scrolls; the window never grows past the screen.
        var scroll = UiKit.Scroll(body);
        scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(60f));
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        var screen = GetViewport().GetVisibleRect().Size;
        var maxList = Mathf.Max(UiTheme.Px(120f), screen.Y * 0.55f);
        var wanted = body.GetCombinedMinimumSize().Y;
        scroll.CustomMinimumSize = new Vector2(0, Mathf.Min(maxList, wanted + UiTheme.Px(4f)));
        column.AddChild(scroll);

        column.AddChild(UiKit.HorizontalDivider());
        _continue = UiKit.ActionButton(Txt.Get("#PERI_rec_continue"));
        _continue.Name = "Continue";
        _continue.Pressed += () => Closed?.Invoke();
        column.AddChild(_continue);
        var summaryPanel = new PanelContainer { MouseFilter = MouseFilterEnum.Pass };
        summaryPanel.AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
        summaryPanel.AddChild(column);
        centre.AddChild(summaryPanel);
    }

    /// <summary>The section dividers drawn, in order (the harness checks they exist between the sections).</summary>
    public IReadOnlyList<ColorRect> SectionDividers => _dividers;

    private readonly List<ColorRect> _dividers = new();

    /// <summary>Plan 1040: a kit divider between two section groups (not before the first).</summary>
    private void AddSectionDivider(Control body)
    {
        if (body.GetChildCount() == 0)
            return;
        var divider = UiKit.HorizontalDivider();
        divider.Name = "SectionDivider" + _dividers.Count;
        divider.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _dividers.Add(divider);
        body.AddChild(divider);
    }

    /// <summary>Plan 427: the title bar of the other windows: the heading at the left and the Close button at the right (it ends the summary like Continue).</summary>
    private Control TitleBar()
    {
        _rowTexts.Add(Txt.Get("#PERI_rec_mission_summary", _summary.VesselName));
        var bar = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "TitleBar" };
        bar.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var heading = UiKit.Text(Txt.Get("#PERI_rec_title"),UiTheme.FontHeading, UiTheme.Text);
        heading.Name = "Heading";
        heading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bar.AddChild(heading);
        var close = new Button { Text = "X", TooltipText = Txt.Get("#PERI_l4_ui_close"), FocusMode = FocusModeEnum.None, Name = "Close", CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.TitleButtonWidth), UiTheme.Px(UiTheme.WarpButtonHeight)) };
        close.Pressed += () => Closed?.Invoke();
        bar.AddChild(close);
        return bar;
    }

    private Label Line(string text, int size, Color color, string? recorded)
    {
        var label = UiKit.Text(text, size, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        if (recorded is not null)
            _rowTexts.Add(recorded);
        return label;
    }

    private Control Row(string caption, string value, string recorded, Color? valueColor = null)
    {
        var (row, label) = UiKit.Row(caption, value);
        if (valueColor is { } color)
            label.AddThemeColorOverride("font_color", color);
        _rowTexts.Add(recorded);
        return row;
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape or Key.Enter or Key.KpEnter })
        {
            GetViewport().SetInputAsHandled();
            Closed?.Invoke();
        }
    }
}
