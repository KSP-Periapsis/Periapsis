// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Text;
using Godot;
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The resources panel (plan 267): one row per resource of <see cref="ResourceSummary"/> with an icon, a caption (<see cref="ResourceRows.Caption"/>),
/// the amount over capacity, a rate while it changes, and a thin bar tinted per resource (<see cref="UiTheme.ResourceTint"/>). A toggle switches
/// between the whole vessel and "this stage" (the summary's own rule). The numbers and the rate rule are the shared ones the Unity tool uses
/// (<see cref="ResourceRows"/>); a resource at a low level shows its value in the warning or danger colour.
/// </summary>
public sealed partial class ResourcesPanel : DraggablePanel
{
    /// <summary>What one row shows (the harness reads it).</summary>
    public readonly record struct RowState(string Name, string Caption, string AmountText, double Fraction, string RateText, bool Shown);

    private sealed class Row
    {
        public string Name = "";
        public Control Root = null!;
        public Label Caption = null!;
        public Label Amount = null!;
        public Label Rate = null!;
        public ProgressBar Bar = null!;
        public readonly ResourceRows.RateTracker Tracker = new();
    }

    private readonly VBoxContainer _rows;
    private readonly Label _jetCaption;
    private readonly Label _jetValue;
    private readonly ProgressBar _jetBar;
    private readonly Control _jetRoot;
    private readonly Button _scope;
    private readonly List<Row> _list = new();
    private string _shownNames = "";
    private bool _thisStage;

    public ResourcesPanel()
    {
        MouseFilter = MouseFilterEnum.Stop; // a click on the panel must not reach the 3D view
        WindowKey = "resources"; // plan 363: movable, the place kept per game
        Visible = false;
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ResourcesPanelWidth), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var title = UiKit.Text("RESOURCES", UiTheme.FontHeading, UiTheme.Text);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _scope = UiKit.IconButton(null, Txt.Get("#PERI_res_whole_vessel"), Txt.Get("#PERI_res_scope_tip"));
        _scope.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.WarpButtonHeight));
        _scope.Pressed += () => _thisStage = !_thisStage;
        header.AddChild(title);
        header.AddChild(_scope);
        _rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _rows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(header);
        column.AddChild(_rows);
        // Plan 369: the craft's jets as one row in place of the intake-air buffer.
        var jetLine = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        jetLine.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _jetCaption = UiKit.Text(ResourceRows.JetAirCaption, UiTheme.FontCaption, UiTheme.TextDim);
        _jetCaption.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _jetValue = UiKit.Text("", UiTheme.FontBody, UiTheme.Text);
        _jetValue.HorizontalAlignment = HorizontalAlignment.Right;
        var jetIcon = UiKit.Icon(ToolIcons.Get(ToolIcons.Fan), UiTheme.ResourceIconSize, UiTheme.ResourceTint("IntakeAir"));
        jetIcon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        jetLine.AddChild(jetIcon);
        jetLine.AddChild(_jetCaption);
        jetLine.AddChild(_jetValue);
        _jetBar = UiKit.Bar(0, UiTheme.ResourceTint("IntakeAir"));
        var jetBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        jetBox.AddThemeConstantOverride("separation", UiTheme.PxI(2f));
        jetBox.AddChild(jetLine);
        jetBox.AddChild(_jetBar);
        _jetRoot = jetBox;
        column.AddChild(_jetRoot);
        AddChild(column);
    }

    /// <summary>What the jet-air row shows now (the harness reads it); null while hidden.</summary>
    public (string Caption, string Text, double Fraction)? JetRow =>
        _jetRoot.Visible ? (_jetCaption.Text, _jetValue.Text, _jetBar.Value) : null;

    /// <summary>The rows as drawn now.</summary>
    public IReadOnlyList<RowState> Rows
    {
        get
        {
            var list = new List<RowState>(_list.Count);
            foreach (var row in _list)
                list.Add(new RowState(row.Name, row.Caption.Text, row.Amount.Text, row.Bar.Value, row.Rate.Text, row.Root.Visible));
            return list;
        }
    }

    /// <summary>True while the scope toggle is on "this stage".</summary>
    public bool ThisStage => _thisStage;

    /// <summary>Updates the rows from <paramref name="summary"/> at universal time <paramref name="universalTime"/>.</summary>
    public void Refresh(ResourceSummary summary, double universalTime)
    {
        _scope.Text = _thisStage ? Txt.Get("#PERI_res_this_stage", summary.ThisStage.ToString()!) : Txt.Get("#PERI_res_whole_vessel");

        _jetRoot.Visible = summary.JetAir is not null;
        if (summary.JetAir is { } jet)
        {
            _jetValue.Text = ResourceRows.JetAirText(jet);
            _jetValue.AddThemeColorOverride("font_color", jet.AllFlamedOut ? UiTheme.Danger : jet.FlamedOutCount > 0 ? UiTheme.Warning : UiTheme.Text);
            _jetBar.Value = System.Math.Clamp(jet.LowestFraction, 0.0, 1.0);
        }

        // Rebuild only when the set of resources changes (staging drops one); values update in place otherwise.
        var names = new StringBuilder();
        foreach (var row in summary.Rows)
            names.Append(row.Name).Append('|');
        if (names.ToString() != _shownNames)
        {
            _shownNames = names.ToString();
            Rebuild(summary);
        }

        for (var i = 0; i < _list.Count && i < summary.Rows.Count; i++)
        {
            var source = summary.Rows[i];
            var row = _list[i];
            var amount = _thisStage ? source.StageAmount : source.WholeAmount;
            var capacity = _thisStage ? source.StageCapacity : source.WholeCapacity;
            var level = _thisStage ? source.StageLevel : source.WholeLevel;
            // The stage view lists only what this stage holds.
            row.Root.Visible = capacity > 0;
            var drain = row.Tracker.Update(source, _thisStage, summary, universalTime);
            if (capacity <= 0)
                continue;
            row.Amount.Text = ResourceRows.FormatAmount(amount, capacity);
            row.Amount.AddThemeColorOverride("font_color", level == LowLevel.Red ? UiTheme.Danger : level == LowLevel.Amber ? UiTheme.Warning : UiTheme.Text);
            row.Bar.Value = amount / capacity;
            row.Rate.Text = ResourceRows.RateText(drain);
            row.Rate.AddThemeColorOverride("font_color", row.Rate.Text.StartsWith('+') ? UiTheme.Good : UiTheme.Warning);
        }
    }

    private void Rebuild(ResourceSummary summary)
    {
        foreach (var row in _list)
        {
            _rows.RemoveChild(row.Root);
            row.Root.QueueFree();
        }
        _list.Clear();
        foreach (var source in summary.Rows)
        {
            var tint = UiTheme.ResourceTint(source.Name);
            var row = new Row { Name = source.Name };
            var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            line.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
            var icon = UiKit.Icon(ToolIcons.Get(source.IsElectricCharge ? ToolIcons.Bolt : ToolIcons.Drop), UiTheme.ResourceIconSize, tint);
            icon.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.Caption = UiKit.Text(ResourceRows.Caption(source.Name), UiTheme.FontCaption, UiTheme.TextDim);
            row.Caption.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.Rate = UiKit.Text("", UiTheme.FontRate, UiTheme.Warning);
            row.Amount = UiKit.Text("", UiTheme.FontBody, UiTheme.Text);
            row.Amount.HorizontalAlignment = HorizontalAlignment.Right;
            line.AddChild(icon);
            line.AddChild(row.Caption);
            line.AddChild(row.Rate);
            line.AddChild(row.Amount);
            row.Bar = UiKit.Bar(0, tint);
            var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            box.AddThemeConstantOverride("separation", UiTheme.PxI(2f));
            box.AddChild(line);
            box.AddChild(row.Bar);
            row.Root = box;
            _rows.AddChild(box);
            _list.Add(row);
        }
    }
}
