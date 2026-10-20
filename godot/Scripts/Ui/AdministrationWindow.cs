// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The Administration (plan 424, career step 12): the strategies. A strip of the strategies in force on top; on the left the strategies by department with a marker for the ones in force and a lock
/// reason for the ones not yet offered; on the right the chosen strategy's words, cost, duration and effects, a commitment slider (steps of the install's slider, up to what the building's level
/// allows) with the effect and cost at that commitment, and an Activate or Cancel button that says why it is off. A movable window (<see cref="DraggablePanel"/>, key <c>administration</c>). It
/// decides nothing: the rows, the detail and every refusal are <see cref="AdministrationModel"/> and <see cref="StrategyEngine"/>'s.
/// </summary>
public sealed partial class AdministrationWindow : DraggablePanel
{
    /// <summary>Smallest unscaled width of the window. [H] our choice.</summary>
    public const float Width = 860f;

    /// <summary>Largest unscaled width and height. [H] our choice.</summary>
    public const float MaxWidth = 1400f, MaxHeight = 1000f;

    /// <summary>Share of the screen the window takes. [H] our choice, as the other building windows.</summary>
    public const float ScreenShare = 0.7f;

    /// <summary>Share of the screen's height the window takes. [H] our choice: taller than wide, so the list shows more rows.</summary>
    public const float HeightShare = 0.84f;

    /// <summary>Unscaled width of a strategy chip in the strip. [H] our choice.</summary>
    public const float ChipWidth = 300f;

    /// <summary>Unscaled width of the strategy list. [H] our choice.</summary>
    public const float ListWidth = 320f;

    private readonly DemoFreePlaySession _session;
    private readonly Label _header;
    private readonly HBoxContainer _activeStrip;
    private readonly VBoxContainer _list;
    private readonly Label _detailTitle;
    private readonly Label _detailDepartment;
    private readonly Label _detailDescription;
    private readonly Label _detailEffects;
    private readonly Label _detailCost;
    private readonly Label _detailTerms;
    private readonly Label _commitmentLabel;
    private readonly HSlider _slider;
    private readonly Button _activate;
    private readonly Button _cancel;
    private readonly Label _reason;
    private readonly Label _status;
    private readonly VBoxContainer _detailBox;
    private string _selected = "";
    private string _shown = "";
    private double _commitment;
    private double _sinceRefresh;
    private bool _updating;
    private readonly List<string> _titles = new();
    private readonly List<string> _activeTexts = new();

    public AdministrationWindow(DemoFreePlaySession session)
    {
        _session = session;
        WindowKey = "administration";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        Name = "AdministrationWindow";
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle(active: true));
        CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        var bar = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
        var heading = UiKit.Text("ADMINISTRATION", UiTheme.FontHeading, UiTheme.Text);
        heading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bar.AddChild(heading);
        var close = new Button { Text = "X", TooltipText = "Close", FocusMode = FocusModeEnum.None, Name = "Close", CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.TitleButtonWidth), UiTheme.Px(UiTheme.WarpButtonHeight)) };
        close.Pressed += () => Visible = false;
        bar.AddChild(close);
        Handle = bar;
        column.AddChild(bar);

        _header = Wrapped("Header", UiTheme.FontCaption, UiTheme.TextDim);
        column.AddChild(_header);
        column.AddChild(UiKit.Section("In force"));
        _activeStrip = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "ActiveStrip" };
        _activeStrip.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        column.AddChild(_activeStrip);

        var body = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        _list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Strategies", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        var listScroll = UiKit.Scroll(_list);
        listScroll.CustomMinimumSize = new Vector2(UiTheme.Px(ListWidth), UiTheme.Px(220f));
        listScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        body.AddChild(listScroll);

        _detailBox = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Detail", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _detailBox.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        _detailTitle = UiKit.Text("", UiTheme.FontHeading, UiTheme.Text);
        _detailTitle.Name = "DetailTitle";
        _detailBox.AddChild(_detailTitle);
        _detailDepartment = Wrapped("DetailDepartment", UiTheme.FontCaption, UiTheme.TextDim);
        _detailBox.AddChild(_detailDepartment);
        _detailDescription = Wrapped("DetailDescription", UiTheme.FontBody, UiTheme.Text);
        _detailBox.AddChild(_detailDescription);
        _detailBox.AddChild(UiKit.HorizontalDivider());
        _commitmentLabel = UiKit.Text("", UiTheme.FontBody, UiTheme.Text);
        _commitmentLabel.Name = "CommitmentLabel";
        _detailBox.AddChild(_commitmentLabel);
        _slider = UiKit.Slider(0.05 * 100.0, 5.0, 100.0, 5.0);
        _slider.Name = "CommitmentSlider";
        _detailBox.AddChild(_slider);
        _detailEffects = Wrapped("DetailEffects", UiTheme.FontBody, UiTheme.Text);
        _detailBox.AddChild(_detailEffects);
        _detailCost = Wrapped("DetailCost", UiTheme.FontBody, UiTheme.Text);
        _detailBox.AddChild(_detailCost);
        _detailTerms = Wrapped("DetailTerms", UiTheme.FontCaption, UiTheme.TextDim);
        _detailBox.AddChild(_detailTerms);
        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        buttons.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _activate = UiKit.ActionButton("Activate", "Put this strategy in force at the chosen commitment");
        _activate.Name = "Activate";
        _cancel = UiKit.ActionButton("Cancel strategy", "Stop this strategy");
        _cancel.Name = "CancelStrategy";
        buttons.AddChild(_activate);
        buttons.AddChild(_cancel);
        _detailBox.AddChild(buttons);
        _reason = Wrapped("Reason", UiTheme.FontCaption, UiTheme.TextDim);
        _detailBox.AddChild(_reason);
        body.AddChild(_detailBox);
        column.AddChild(body);

        _status = Wrapped("Status", UiTheme.FontCaption, UiTheme.TextDim);
        column.AddChild(_status);
        AddChild(column);

        _slider.ValueChanged += value =>
        {
            if (_updating)
                return;
            _commitment = value / 100.0;
            UpdateDetail();
        };
        _activate.Pressed += OnActivate;
        _cancel.Pressed += OnCancel;
        VisibilityChanged += () =>
        {
            if (Visible)
                Refresh();
        };
    }

    private Label Wrapped(string name, int size, Color color)
    {
        var label = UiKit.Text("", size, color);
        label.Name = name;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.CustomMinimumSize = new Vector2(UiTheme.Px(200f), 0);
        return label;
    }

    // ---- what the harness reads ----------------------------------------------------------------------------------------------------

    public string HeaderText => _header.Text;

    /// <summary>The strategy buttons as drawn, in order.</summary>
    public IReadOnlyList<string> StrategyTexts => _titles;

    /// <summary>The strip of strategies in force as drawn.</summary>
    public IReadOnlyList<string> ActiveTexts => _activeTexts;

    public string SelectedName => _selected;

    public string DetailTitleText => _detailTitle.Text;

    public string EffectsText => _detailEffects.Text;

    public string CostText => _detailCost.Text;

    public string TermsText => _detailTerms.Text;

    public string CommitmentText => _commitmentLabel.Text;

    public string ReasonText => _reason.Text;

    public string StatusText => _status.Text;

    public HSlider CommitmentSlider => _slider;

    public Button ActivateButton => _activate;

    public Button CancelButton => _cancel;

    /// <summary>The list button of the strategy called <paramref name="name"/>, or null.</summary>
    public Button? StrategyButton(string name) => _list.FindChild("Strategy_" + name, true, false) as Button;

    /// <summary>Chooses a strategy, as a click on its row does.</summary>
    public void Select(string name)
    {
        _selected = name;
        _commitment = 0.0;
        _shown = "";
        Refresh();
    }

    /// <summary>Opens or closes the window (refreshing it when it opens).</summary>
    public void Toggle(bool? open = null)
    {
        Visible = open ?? !Visible;
        if (Visible)
        {
            SizeToViewport();
            Refresh();
        }
    }

    /// <summary>Sizes the window to a share of the screen (within the maximum) and, unless the player has moved it, centres it.</summary>
    public void SizeToViewport()
    {
        var view = GetViewport().GetVisibleRect().Size;
        var size = new Vector2(
            Mathf.Clamp(view.X * ScreenShare, UiTheme.Px(Width), UiTheme.Px(MaxWidth)),
            Mathf.Clamp(view.Y * HeightShare, UiTheme.Px(460f), UiTheme.Px(MaxHeight)));
        CustomMinimumSize = size;
        Size = size;
        if (!Moved)
            Position = ((view - size) * 0.5f).Round();
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;
        _sinceRefresh += delta;
        if (_sinceRefresh < 0.25)
            return;
        _sinceRefresh = 0.0;
        Refresh();
    }

    // ---- drawing --------------------------------------------------------------------------------------------------------------------

    /// <summary>Redraws from the session when something changed.</summary>
    public void Refresh()
    {
        var model = AdministrationModel.Build(_session);
        _header.Text = model.Header;
        if (model.Notice is not null)
        {
            Clear(_list);
            Clear(_activeStrip);
            _titles.Clear();
            _activeTexts.Clear();
            _detailBox.Visible = false;
            _shown = "";
            return;
        }
        _detailBox.Visible = true;
        if (_selected.Length == 0 && model.Departments.Count > 0 && model.Departments.SelectMany(d => d.Strategies).FirstOrDefault() is { } first)
            _selected = first.Name;
        var signature = model.Signature + "|" + _selected;
        if (signature != _shown)
        {
            _shown = signature;
            Rebuild(model);
        }
        UpdateDetail();
    }

    private void Rebuild(AdministrationModel model)
    {
        Clear(_list);
        Clear(_activeStrip);
        _titles.Clear();
        _activeTexts.Clear();
        foreach (var department in model.Departments)
        {
            var title = UiKit.Text(department.Title.ToUpperInvariant() + (department.Head.Length > 0 ? "  -  " + department.Head : ""), UiTheme.FontCaption, UiTheme.TextDim);
            title.Name = "Department_" + department.Name;
            title.TooltipText = department.Description;
            title.MouseFilter = MouseFilterEnum.Pass;
            _list.AddChild(title);
            foreach (var row in department.Strategies)
            {
                var text = row.Title + (row.Active ? "   [in force " + ((row.Commitment ?? 0.0) * 100.0).ToString("0", CultureInfo.InvariantCulture) + " %]" : row.LockReason is not null ? "   [locked]" : "");
                var button = UiKit.ActionButton(text, row.LockReason ?? "");
                button.Name = "Strategy_" + row.Name;
                button.Alignment = HorizontalAlignment.Left;
                UiKit.SetButtonLook(button, row.Name == _selected ? UiKit.ButtonLook.Active : row.LockReason is not null ? UiKit.ButtonLook.Dim : UiKit.ButtonLook.Idle);
                var name = row.Name;
                button.Pressed += () => Select(name);
                _list.AddChild(button);
                _titles.Add(text);
            }
        }
        if (model.Active.Count == 0)
        {
            var none = UiKit.Text("No strategy is in force.", UiTheme.FontBody, UiTheme.TextDim);
            none.Name = "NoneActive";
            _activeStrip.AddChild(none);
        }
        foreach (var row in model.Active)
        {
            var text = row.Title + " - " + ((row.Commitment ?? 0.0) * 100.0).ToString("0", CultureInfo.InvariantCulture) + " %";
            var chip = UiKit.ActionButton(text, "Show this strategy");
            chip.Name = "Active_" + row.Name;
            chip.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            chip.ClipText = false;
            chip.CustomMinimumSize = new Vector2(UiTheme.Px(ChipWidth), UiTheme.Px(UiTheme.ActionButtonHeight));
            UiKit.SetButtonLook(chip, UiKit.ButtonLook.Active);
            var name = row.Name;
            chip.Pressed += () => Select(name);
            _activeStrip.AddChild(chip);
            _activeTexts.Add(text);
        }
    }

    private void UpdateDetail()
    {
        var wanted = _commitment > 0.0 ? _commitment : (double?)null;
        if (AdministrationModel.DetailOf(_session, _selected, wanted) is not { } detail)
        {
            _detailBox.Visible = false;
            return;
        }
        if (_commitment <= 0.0)
            _commitment = detail.DefaultCommitment;
        var inv = CultureInfo.InvariantCulture;
        _detailTitle.Text = detail.Title;
        _detailDepartment.Text = detail.Department;
        _detailDescription.Text = detail.Description;
        // The slider: from one step to the building's largest, in the install's steps; fixed when the strategy has no slider or the building allows one value.
        var shown = detail.Active ? DetailCommitmentOf(detail) : _commitment;
        _updating = true;
        _slider.MinValue = detail.MinCommitment * 100.0;
        _slider.MaxValue = System.Math.Max(detail.MaxCommitment, detail.MinCommitment) * 100.0;
        _slider.Step = detail.HasSlider ? detail.MinCommitment * 100.0 : 5.0;
        _slider.Editable = detail.HasSlider && !detail.Active && detail.MaxCommitment > detail.MinCommitment + 1e-9;
        _slider.SetValueNoSignal(System.Math.Clamp(shown * 100.0, _slider.MinValue, _slider.MaxValue));
        _updating = false;
        _commitmentLabel.Text = "Commitment: " + shown.ToString("P0", inv) + (detail.Active ? " (fixed while in force)" : " (up to " + (detail.MaxCommitment * 100.0).ToString("0", inv) + " % at this level of the building)");
        _detailEffects.Text = string.Join("\n", detail.EffectLines);
        _detailCost.Text = detail.CostLine;
        _detailTerms.Text = detail.RequiresLine + ". " + detail.DurationLine;
        _activate.Visible = !detail.Active;
        _cancel.Visible = detail.Active;
        _activate.Disabled = detail.ActivationRefusal is not null;
        _cancel.Disabled = detail.DeactivationRefusal is not null;
        _reason.Text = detail.Active ? detail.DeactivationRefusal ?? "" : detail.ActivationRefusal ?? "";
    }

    private double DetailCommitmentOf(AdministrationDetail detail) => _session.Strategies?.ActiveOf(detail.Name)?.Entry.Commitment ?? _commitment;

    private void OnActivate()
    {
        var refusal = _session.Strategies?.Activate(_selected, _session.Strategies.Snap(_session.StrategyCatalogue!.Find(_selected)!, _commitment));
        _status.Text = refusal ?? (AdministrationModel.DetailOf(_session, _selected)?.Title ?? _selected) + " is in force.";
        _shown = "";
        Refresh();
    }

    private void OnCancel()
    {
        var title = AdministrationModel.DetailOf(_session, _selected)?.Title ?? _selected;
        var refusal = _session.Strategies?.Deactivate(_selected);
        _status.Text = refusal ?? title + " was cancelled.";
        _shown = "";
        _commitment = 0.0;
        Refresh();
    }

    private static void Clear(Control box)
    {
        foreach (var child in box.GetChildren())
        {
            box.RemoveChild(child);
            child.QueueFree();
        }
    }
}
