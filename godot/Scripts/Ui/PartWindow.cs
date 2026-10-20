// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// One part's action window (plan 268): a kit panel with a title bar (the part's name, a pin and a close button; drag the bar to move it) over the
/// sections of a <see cref="PartWindowModel"/> in the model's order: the deploy toggle, resources (a bar each), the thrust limit (a slider), the info
/// lines, the crew and the action buttons. The window decides nothing: a click on a button or a move of the slider calls <see cref="Execute"/> with the
/// row's action id, and the next <see cref="SetModel"/> shows what the session did. When a new model has the same structure as the last
/// (<see cref="PartWindowModel.StructureKey"/>) only the values are rewritten in place, so a button is never rebuilt between a press and its release.
/// </summary>
public sealed partial class PartWindow : DraggablePanel
{
    private readonly Label _title;
    private readonly Button _pin;
    private readonly Button _close;
    private readonly HBoxContainer _titleBar;
    private readonly VBoxContainer _body;
    private readonly Dictionary<string, Label> _infoLabels = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Label Text, Godot.Range Bar)> _resourceRows = new(StringComparer.Ordinal);
    private readonly HashSet<string> _fillDragging = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _buttons = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _variantButtons = new(StringComparer.Ordinal);
    private readonly List<string> _variantOrder = new();
    private Button? _deploy;
    private string? _deployActionId;
    private HSlider? _thrust;
    private Label? _thrustText;
    private bool _thrustDragging;
    private string _structure = string.Empty;
    private readonly Dictionary<string, (PartWindowSliderRow Row, Label Text, HSlider Slider)> _sliderRows = new(StringComparer.Ordinal);
    private readonly List<string> _sliderOrder = new();
    private readonly HashSet<string> _sliderDragging = new(StringComparer.Ordinal);

    /// <summary>A round step for a slider over a range (plan 432): a power of ten with at least 500 notches (180 degrees: 0.1; 1.6 m: 0.001), so 40 degrees can be set exactly.</summary>
    internal static double SliderStep(double min, double max)
    {
        var range = System.Math.Max(1e-9, max - min);
        return System.Math.Pow(10.0, System.Math.Floor(System.Math.Log10(range / 500.0)));
    }

    /// <summary>The slider of a servo or rotor row (plan 432) by its action id, or null.</summary>
    public HSlider? SliderFor(string actionId) => _sliderRows.TryGetValue(actionId, out var row) ? row.Slider : null;

    /// <summary>The slider rows as drawn (plan 432): the action ids in order.</summary>
    public IReadOnlyList<string> SliderIds => _sliderOrder;

    /// <summary>The text above a slider row (plan 432), or null.</summary>
    public string? SliderText(string actionId) => _sliderRows.TryGetValue(actionId, out var row) ? row.Text.Text : null;

    /// <summary>The vessel the part is on.</summary>
    public int VesselIndex { get; }

    /// <summary>The part instance id.</summary>
    public string PartId { get; }

    /// <summary>True while the window is pinned: a click elsewhere in the world does not close it.</summary>
    public bool Pinned { get; private set; }

    /// <summary>The window's title as drawn.</summary>
    public string Title => _title.Text;

    /// <summary>What a click on a row runs: the action id and the value (the thrust limit's, 0 otherwise). Set by the owner.</summary>
    public Action<string, double>? Execute { get; set; }

    /// <summary>The close button was pressed (the owner closes the window).</summary>
    public event Action<PartWindow>? CloseRequested;

    /// <summary>The title bar, for the harness to press and drag.</summary>
    public Control TitleBar => _titleBar;

    /// <summary>The close button.</summary>
    public Button CloseButton => _close;

    /// <summary>The pin button.</summary>
    public Button PinButton => _pin;

    /// <summary>The deploy toggle, or null.</summary>
    public Button? DeployButton => _deploy;

    /// <summary>The thrust-limit slider, or null.</summary>
    public HSlider? ThrustSlider => _thrust;

    /// <summary>The label under the thrust slider ("50%"), or null.</summary>
    public string? ThrustText => _thrustText?.Text;

    /// <summary>The action button of an action id, or null.</summary>
    public Button? ButtonFor(string actionId) => _buttons.TryGetValue(actionId, out var button) ? button : null;

    /// <summary>The bar (flight) or slider (editor) of a resource row, or null.</summary>
    public Godot.Range? ResourceControl(string resource) => _resourceRows.TryGetValue(resource, out var row) ? row.Bar : null;

    /// <summary>The variant selector's button of a variant name (plan 380), or null.</summary>
    public Button? VariantButton(string variantName) => _variantButtons.TryGetValue(variantName, out var button) ? button : null;

    /// <summary>The variant selector's names, in the order drawn (plan 380); empty for a part with no variants.</summary>
    public IReadOnlyList<string> VariantNames => _variantOrder;

    /// <summary>The action ids of the buttons, in the order drawn.</summary>
    public IReadOnlyList<string> ButtonIds => _buttonOrder;

    private readonly List<string> _buttonOrder = new();

    /// <summary>The info lines as drawn: key and text.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> InfoLines
    {
        get
        {
            var list = new List<KeyValuePair<string, string>>();
            foreach (var key in _infoOrder)
                list.Add(new KeyValuePair<string, string>(key, _infoLabels[key].Text));
            return list;
        }
    }

    private readonly List<string> _infoOrder = new();

    /// <summary>The resource rows as drawn: the text and the bar's fraction.</summary>
    public IReadOnlyList<(string Text, double Fraction)> ResourceLines
    {
        get
        {
            var list = new List<(string, double)>();
            foreach (var name in _resourceOrder)
                list.Add((_resourceRows[name].Text.Text, _resourceRows[name].Bar.Value));
            return list;
        }
    }

    private readonly List<string> _resourceOrder = new();

    public PartWindow(int vesselIndex, string partId)
    {
        VesselIndex = vesselIndex;
        PartId = partId;
        WindowKey = "part:" + partId; // plan 363: the place kept per game
        MouseFilter = MouseFilterEnum.Stop; // a click on the window must not reach the 3D view
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.WindowWidth), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));

        _titleBar = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
        _titleBar.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _title = UiKit.Text("", UiTheme.FontBody, UiTheme.Text);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _title.ClipText = true;
        _title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _pin = TitleButton("Pin", "Keep this window open when the world is clicked");
        _pin.Pressed += () => SetPinned(!Pinned);
        _close = TitleButton("X", "Close");
        _close.Pressed += () => CloseRequested?.Invoke(this);
        _titleBar.AddChild(_title);
        _titleBar.AddChild(_pin);
        _titleBar.AddChild(_close);
        Handle = _titleBar;

        _body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _body.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        column.AddChild(_titleBar);
        column.AddChild(_body);
        AddChild(column);
    }

    /// <summary>Pins or unpins the window.</summary>
    public void SetPinned(bool pinned)
    {
        Pinned = pinned;
        UiKit.SetButtonLook(_pin, pinned ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
    }

    /// <summary>Shows a model: rebuilds the sections when the structure changed, rewrites the values otherwise.</summary>
    public void SetModel(PartWindowModel model)
    {
        _title.Text = model.Title;
        var key = model.StructureKey();
        if (key != _structure)
        {
            _structure = key;
            Rebuild(model);
        }
        else
        {
            Update(model);
        }
        _deployActionId = model.Deploy?.ActionId;
    }

    private void Rebuild(PartWindowModel m)
    {
        foreach (var child in _body.GetChildren())
        {
            _body.RemoveChild(child);
            child.QueueFree();
        }
        _infoLabels.Clear();
        _infoOrder.Clear();
        _resourceRows.Clear();
        _resourceOrder.Clear();
        _fillDragging.Clear();
        _buttons.Clear();
        _buttonOrder.Clear();
        _variantButtons.Clear();
        _variantOrder.Clear();
        _deploy = null;
        _thrust = null;
        _thrustText = null;
        _thrustDragging = false;
        _sliderRows.Clear();
        _sliderOrder.Clear();
        _sliderDragging.Clear();

        if (m.Variant is { } variant)
        {
            // Plan 380: one button per variant, the current one lit; a click selects it (the symmetry set follows, the model redraws).
            Section("Variant");
            foreach (var option in variant.Options)
            {
                var id = PartWindowModel.EditorActionVariantPrefix + option.Name;
                var button = UiKit.ActionButton(option.Label);
                UiKit.SetButtonLook(button, option.Selected ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
                button.Pressed += () => Execute?.Invoke(id, 0.0);
                _body.AddChild(button);
                _variantButtons[option.Name] = button;
                _variantOrder.Add(option.Name);
            }
            if (!string.IsNullOrEmpty(variant.Detail))
                _body.AddChild(UiKit.Text(variant.Detail, UiTheme.FontCaption, UiTheme.TextDim));
        }

        if (m.Deploy is { } deploy)
        {
            if (m.Variant is not null)
                Divider();
            Section("Deploy");
            _deploy = UiKit.ActionButton(deploy.Text);
            UiKit.SetButtonLook(_deploy, !deploy.Enabled ? UiKit.ButtonLook.Disabled : deploy.Extended ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
            _deploy.Pressed += () =>
            {
                if (_deployActionId is { } id)
                    Execute?.Invoke(id, 0.0);
            };
            _body.AddChild(_deploy);
        }

        if (m.Resources.Count > 0)
        {
            Divider();
            Section("Resources");
            foreach (var resource in m.Resources)
            {
                var text = UiKit.Text(resource.Text, UiTheme.FontBody, UiTheme.Text);
                Godot.Range bar;
                if (resource.Editable)
                {
                    var slider = UiKit.Slider(resource.Fraction);
                    var name = resource.Name;
                    var max = resource.MaxAmount;
                    slider.DragStarted += () => _fillDragging.Add(name);
                    slider.DragEnded += _ => _fillDragging.Remove(name);
                    slider.ValueChanged += value =>
                    {
                        text.Text = PartWindowModel.ResourceText(name, value * max, max);
                        Execute?.Invoke(PartWindowModel.EditorActionFillPrefix + name, System.Math.Round(value * max, 4));
                    };
                    bar = slider;
                }
                else
                {
                    bar = UiKit.Bar(resource.Fraction, UiTheme.ResourceTint(resource.Name));
                }
                var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
                box.AddThemeConstantOverride("separation", UiTheme.PxI(2f));
                box.AddChild(text);
                box.AddChild(bar);
                _body.AddChild(box);
                _resourceRows[resource.Name] = (text, bar);
                _resourceOrder.Add(resource.Name);
            }
        }

        if (m.Thrust is { } thrust)
        {
            Divider();
            _body.AddChild(UiKit.Text("Thrust limit", UiTheme.FontBody, UiTheme.Text));
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
            _thrust = UiKit.Slider(thrust.Limit);
            _thrust.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _thrustText = UiKit.Text(thrust.Text, UiTheme.FontBody, UiTheme.Text);
            _thrustText.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.SliderValueWidth), 0);
            _thrustText.HorizontalAlignment = HorizontalAlignment.Right;
            _thrust.DragStarted += () => _thrustDragging = true;
            _thrust.DragEnded += _ => _thrustDragging = false;
            _thrust.ValueChanged += value =>
            {
                _thrustText!.Text = PartWindowModel.PercentText(value);
                Execute?.Invoke(DemoFreePlaySession.ActionThrustLimit, System.Math.Round(value, 2));
            };
            row.AddChild(_thrust);
            row.AddChild(_thrustText);
            _body.AddChild(row);
        }

        if (m.Sliders.Count > 0)
        {
            // Plan 432: a servo's or rotor's sliders (target, speed, soft limits, drive, increment, preview): each over its own range, a change runs the row's id with the value in the range's unit.
            Divider();
            if (m.SlidersTitle is { Length: > 0 } slidersTitle)
                Section(slidersTitle);
            foreach (var row in m.Sliders)
            {
                var id = row.Id;
                var text = UiKit.Text(row.Text, UiTheme.FontBody, UiTheme.Text);
                var slider = UiKit.Slider(row.Value, row.Min, row.Max, SliderStep(row.Min, row.Max));
                slider.DragStarted += () => _sliderDragging.Add(id);
                slider.DragEnded += _ => _sliderDragging.Remove(id);
                slider.ValueChanged += value =>
                {
                    var current = _sliderRows[id].Row;
                    text.Text = (current with { Value = value }).Text;
                    Execute?.Invoke(id, System.Math.Round(value, 6));
                };
                var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
                box.AddThemeConstantOverride("separation", UiTheme.PxI(2f));
                box.AddChild(text);
                box.AddChild(slider);
                _body.AddChild(box);
                _sliderRows[id] = (row, text, slider);
                _sliderOrder.Add(id);
            }
        }

        if (m.Info.Count > 0)
        {
            Divider();
            foreach (var info in m.Info)
            {
                var label = UiKit.Text(info.Text, UiTheme.FontBody, UiTheme.Text);
                label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                label.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.WindowWidth - 2f * UiTheme.PanelPadding), 0);
                _body.AddChild(label);
                _infoLabels[info.Key] = label;
                _infoOrder.Add(info.Key);
            }
        }

        if (m.Crew.Count > 0)
        {
            Divider();
            Section("Crew");
            foreach (var name in m.Crew)
                _body.AddChild(UiKit.Text(name, UiTheme.FontBody, UiTheme.Text));
        }

        if (m.Actions.Count > 0)
        {
            Divider();
            Section("Actions");
            foreach (var action in m.Actions)
            {
                var id = action.Id;
                var button = UiKit.ActionButton(action.Text);
                UiKit.SetButtonLook(button, action.Enabled ? UiKit.ButtonLook.Idle : UiKit.ButtonLook.Disabled);
                button.Pressed += () => Execute?.Invoke(id, 0.0);
                _body.AddChild(button);
                _buttons[id] = button;
                _buttonOrder.Add(id);
            }
        }

        if (!string.IsNullOrEmpty(m.Note))
        {
            Divider();
            _body.AddChild(UiKit.Text(m.Note!, UiTheme.FontCaption, UiTheme.TextDim));
        }
    }

    private void Update(PartWindowModel m)
    {
        if (m.Deploy is { } deploy && _deploy is not null)
        {
            _deploy.Text = deploy.Text;
            UiKit.SetButtonLook(_deploy, !deploy.Enabled ? UiKit.ButtonLook.Disabled : deploy.Extended ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
        }
        foreach (var resource in m.Resources)
        {
            if (!_resourceRows.TryGetValue(resource.Name, out var row))
                continue;
            if (resource.Editable && _fillDragging.Contains(resource.Name))
                continue; // the slider is in the hand: its own value stands
            row.Text.Text = resource.Text;
            row.Bar.SetValueNoSignal(resource.Fraction);
        }
        if (m.Thrust is { } thrust && _thrust is not null && !_thrustDragging)
        {
            _thrust.SetValueNoSignal(thrust.Limit);
            _thrustText!.Text = thrust.Text;
        }
        foreach (var row in m.Sliders)
        {
            if (!_sliderRows.TryGetValue(row.Id, out var shown) || _sliderDragging.Contains(row.Id))
                continue; // the slider is in the hand: its own value stands
            shown.Slider.MinValue = row.Min;
            shown.Slider.MaxValue = row.Max;
            shown.Slider.Step = SliderStep(row.Min, row.Max);
            shown.Slider.SetValueNoSignal(row.Value);
            shown.Text.Text = row.Text;
            _sliderRows[row.Id] = (row, shown.Text, shown.Slider);
        }
        foreach (var info in m.Info)
        {
            if (_infoLabels.TryGetValue(info.Key, out var label) && label.Text != info.Text)
                label.Text = info.Text;
        }
    }

    private void Section(string text)
    {
        _body.AddChild(UiKit.Section(text));
    }

    private void Divider()
    {
        if (_body.GetChildCount() > 0)
            _body.AddChild(UiKit.HorizontalDivider());
    }

    private static Button TitleButton(string text, string tooltip)
    {
        var button = new Button
        {
            Text = text,
            TooltipText = tooltip,
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.TitleButtonWidth), UiTheme.Px(UiTheme.WarpButtonHeight)),
        };
        button.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontButton));
        return button;
    }
}
