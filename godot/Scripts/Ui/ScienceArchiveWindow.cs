// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Science;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The science archive (plan 406, career step 06): the research building's window. The balance and totals on top, three filters (body, situation, experiment) and a toggle for subjects that still
/// have something to earn, then every subject the game has met grouped by body and situation, one row per biome and experiment with a bar for what is collected and the amounts collected and
/// remaining. A movable window (<see cref="DraggablePanel"/>, key <c>science-archive</c>). It decides nothing: the rows, their order and their words are <see cref="ScienceArchiveModel"/>'s.
/// </summary>
public sealed partial class ScienceArchiveWindow : DraggablePanel
{
    /// <summary>Unscaled width of the window. [H] our choice, wider than a part window for the row text and its bar.</summary>
    public const float Width = 760f;

    /// <summary>Tallest the list grows before it scrolls, in unscaled pixels. [H] our choice.</summary>
    public const float MaxListHeight = 900f;

    /// <summary>Fewest rows' worth of height the list keeps, unscaled pixels.</summary>
    public const float MinListHeight = 240f;

    /// <summary>Share of the screen's height the list may take (plan 412: the window is larger than a part window, with a maximum, not full screen).</summary>
    public const float ListScreenShare = 0.62f;

    private const string AnyText = "All";

    private readonly DemoFreePlaySession _session;
    private readonly Label _header;
    private readonly Label _empty;
    private readonly OptionButton _body;
    private readonly OptionButton _situation;
    private readonly OptionButton _experiment;
    private readonly Button _onlyRemaining;
    private readonly VBoxContainer _rows;
    private readonly ScrollContainer _scroll;
    private ScienceArchiveFilter _filter = ScienceArchiveFilter.All;
    private string _shown = "";
    private bool _building;
    private readonly List<string> _rowTexts = new();

    public ScienceArchiveWindow(DemoFreePlaySession session)
    {
        _session = session;
        WindowKey = "science-archive";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        Name = "ScienceArchiveWindow";
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle(active: true));
        CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        var bar = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
        var heading = UiKit.Text("SCIENCE ARCHIVE", UiTheme.FontHeading, UiTheme.Text);
        heading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bar.AddChild(heading);
        var close = new Button { Text = "X", TooltipText = "Close", FocusMode = FocusModeEnum.None, Name = "Close", CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.TitleButtonWidth), UiTheme.Px(UiTheme.WarpButtonHeight)) };
        close.Pressed += () => Visible = false;
        bar.AddChild(close);
        Handle = bar;
        column.AddChild(bar);

        _header = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _header.Name = "Header";
        _header.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _header.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 2f * UiTheme.PanelPadding), 0);
        column.AddChild(_header);

        var filters = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        filters.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _body = Choice("BodyFilter", "Body");
        _situation = Choice("SituationFilter", "Situation");
        _experiment = Choice("ExperimentFilter", "Experiment");
        filters.AddChild(_body);
        filters.AddChild(_situation);
        filters.AddChild(_experiment);
        column.AddChild(filters);
        _onlyRemaining = UiKit.ActionButton("Only subjects with science left", "Hide the subjects that are used up");
        _onlyRemaining.Name = "OnlyRemaining";
        _onlyRemaining.ToggleMode = true;
        column.AddChild(_onlyRemaining);

        _empty = UiKit.Text("", UiTheme.FontBody, UiTheme.TextDim);
        _empty.Name = "Empty";
        _empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _empty.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 2f * UiTheme.PanelPadding), 0);
        column.AddChild(_empty);
        _rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Rows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        _scroll = UiKit.Scroll(_rows);
        _scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(120f));
        column.AddChild(_scroll);
        AddChild(column);

        _body.ItemSelected += _ => FilterChanged();
        _situation.ItemSelected += _ => FilterChanged();
        _experiment.ItemSelected += _ => FilterChanged();
        _onlyRemaining.Toggled += _ => FilterChanged();
        VisibilityChanged += () =>
        {
            if (Visible)
                Refresh();
        };
    }

    private static OptionButton Choice(string name, string tooltip) => new()
    {
        Name = name, TooltipText = tooltip, FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true,
    };

    /// <summary>The headline as drawn (balance and totals, or the sandbox line).</summary>
    public string HeaderText => _header.Text;

    /// <summary>The row lines as drawn, in order (group headings are not rows).</summary>
    public IReadOnlyList<string> RowTexts => _rowTexts;

    /// <summary>How many subject rows are drawn.</summary>
    public int RowCount => _rowTexts.Count;

    /// <summary>The body filter's control (the harness picks from it).</summary>
    public OptionButton BodyChoice => _body;

    /// <summary>The situation filter's control.</summary>
    public OptionButton SituationChoice => _situation;

    /// <summary>The experiment filter's control.</summary>
    public OptionButton ExperimentChoice => _experiment;

    /// <summary>The toggle that hides used-up subjects.</summary>
    public Button OnlyRemainingButton => _onlyRemaining;

    /// <summary>The filter in force.</summary>
    public ScienceArchiveFilter Filter => _filter;

    /// <summary>Opens or closes the window (refreshing it when it opens).</summary>
    public void Toggle(bool? open = null)
    {
        Visible = open ?? !Visible;
        if (Visible)
            Refresh();
    }

    private void FilterChanged()
    {
        if (_building)
            return;
        var model = _session.BuildScienceArchive();
        _filter = new ScienceArchiveFilter(
            Pick(_body, model.Bodies),
            _situation.Selected > 0 && _situation.Selected - 1 < model.Situations.Count ? model.Situations[_situation.Selected - 1] : null,
            _experiment.Selected > 0 && _experiment.Selected - 1 < model.Experiments.Count ? model.Experiments[_experiment.Selected - 1].Id : null,
            null,
            _onlyRemaining.ButtonPressed);
        _shown = "";
        Refresh();
    }

    private static string? Pick(OptionButton choice, IReadOnlyList<string> values) =>
        choice.Selected > 0 && choice.Selected - 1 < values.Count ? values[choice.Selected - 1] : null;

    /// <summary>Redraws from the session: the choices, then the rows when they changed.</summary>
    public void Refresh()
    {
        var model = _session.BuildScienceArchive(_filter);
        _header.Text = model.Header;
        _building = true;
        Fill(_body, model.Bodies, _filter.Body);
        Fill(_situation, model.Situations.Select(x => x.Words()).ToList(), _filter.Situation?.Words());
        Fill(_experiment, model.Experiments.Select(e => e.Title).ToList(), model.Experiments.Where(e => e.Id == _filter.ExperimentId).Select(e => e.Title).FirstOrDefault());
        _building = false;
        _empty.Visible = model.Rows.Count == 0;
        _empty.Text = !model.Enabled ? "" : model.AllRows.Count == 0 ? "Nothing collected yet. Run an experiment and bring the data home." : "No subject matches the filter.";
        _scroll.Visible = model.Rows.Count > 0;
        var signature = Signature(model);
        if (signature == _shown)
            return;
        _shown = signature;
        foreach (var child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        _rowTexts.Clear();
        string? group = null;
        foreach (var row in model.Rows)
        {
            var title = ScienceArchiveModel.GroupTitle(row);
            if (title != group)
            {
                group = title;
                var heading = UiKit.Text(title.ToUpperInvariant(), UiTheme.FontCaption, UiTheme.Accent);
                heading.Name = "Group_" + _rows.GetChildCount();
                _rows.AddChild(heading);
            }
            AddRow(row);
        }
        _scroll.CustomMinimumSize = new Vector2(0, ListHeight(model.Rows.Count));
        CallDeferred(Control.MethodName.ResetSize);
    }

    /// <summary>The list's height for <paramref name="rows"/> rows: what they need, from the minimum up to the smaller of the maximum and a share of the screen.</summary>
    private double ListHeight(int rows)
    {
        var screen = IsInsideTree() ? GetViewport().GetVisibleRect().Size.Y : 1080f;
        var most = Mathf.Max(UiTheme.Px(MinListHeight), Mathf.Min(UiTheme.Px(MaxListHeight), screen * ListScreenShare));
        return Mathf.Clamp(UiTheme.Px(rows * 80f), UiTheme.Px(MinListHeight), most);
    }

    private static void Fill(OptionButton choice, IReadOnlyList<string> values, string? selected)
    {
        var wanted = new List<string> { AnyText };
        wanted.AddRange(values);
        var same = choice.ItemCount == wanted.Count;
        for (var i = 0; same && i < wanted.Count; i++)
            same = choice.GetItemText(i) == wanted[i];
        if (!same)
        {
            choice.Clear();
            foreach (var text in wanted)
                choice.AddItem(text);
        }
        var index = selected is null ? 0 : wanted.IndexOf(selected);
        choice.Selected = index < 0 ? 0 : index;
    }

    private static string Signature(ScienceArchiveModel model)
    {
        var text = new StringBuilder();
        text.Append(model.Enabled ? 'e' : 'd');
        foreach (var r in model.Rows)
            text.Append(r.SubjectId).Append(':').Append(r.Earned.ToString("R", CultureInfo.InvariantCulture)).Append(';');
        return text.ToString();
    }

    private void AddRow(ScienceArchiveRow row)
    {
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Pass, Name = "Row_" + _rowTexts.Count, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 2);
        box.TooltipText = row.ResultText.Length > 0 ? row.ResultText : row.SubjectId;
        var text = ScienceArchiveModel.RowText(row);
        var label = UiKit.Text(text, UiTheme.FontBody, row.Remaining > 1e-9 ? UiTheme.Text : UiTheme.TextDim);
        label.Name = "Text";
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 2f * UiTheme.PanelPadding - 24f), 0);
        box.AddChild(label);
        var bar = UiKit.Bar(row.Fraction, row.Remaining > 1e-9 ? UiTheme.Accent : UiTheme.Good);
        bar.Name = "Bar";
        box.AddChild(bar);
        var left = UiKit.Text(row.Remaining > 1e-9 ? row.Remaining.ToString("0.##", CultureInfo.InvariantCulture) + " remaining" : "complete", UiTheme.FontCaption, UiTheme.TextDim);
        left.Name = "Remaining";
        box.AddChild(left);
        _rows.AddChild(box);
        _rowTexts.Add(text + " | " + left.Text);
    }
}
