// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The science dialog (plan 405): what an experiment just produced, or what a part holds. A kit window, movable by its title: the experiment's title, the part, then one block per
/// result (subject line, result text, data amount, the value estimate and the buttons the session allows: Keep, Transmit, Reset, Discard, Lab, Take data, Move to ...). A disabled
/// button names its reason. The dialog decides nothing: a click runs <see cref="DemoFreePlaySession.ExecuteScienceDialogAction"/>, the model is built again, and the window closes
/// when it has nothing left to show or Keep / Close was pressed. The HUD opens it from <see cref="DemoFreePlaySession.PendingScienceDialog"/>.
/// </summary>
public sealed partial class ScienceDialog : DraggablePanel
{
    private readonly DemoFreePlaySession _session;
    private readonly VBoxContainer _body;
    private readonly ScrollContainer _scroll;
    private readonly Label _title;
    private readonly Label _part;
    private readonly Label _status;
    private readonly List<(int Module, int DataIndex, string Id, Button Button)> _buttons = new();
    private readonly List<string> _resultTexts = new();
    private ScienceDialogRequest? _request;
    private bool _placed;

    public ScienceDialog(DemoFreePlaySession session)
    {
        _session = session;
        WindowKey = "science-dialog";
        MouseFilter = MouseFilterEnum.Stop;
        var style = UiKit.PanelStyle(active: true);
        style.BgColor = new Color(style.BgColor.R, style.BgColor.G, style.BgColor.B, 0.98f); // opaque: it lies over the part windows
        AddThemeStyleboxOverride("panel", style);
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.WindowWidth * 1.75f), 0);
        Visible = false;
        Name = "ScienceDialog";

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        var bar = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
        _title = UiKit.Text("", UiTheme.FontHeading, UiTheme.Text);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _title.ClipText = true;
        bar.AddChild(_title);
        var close = new Button { Text = "X", TooltipText = Periapsis.Data.Localization.OwnText.Get("#PERI_l4_ui_close"), FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.TitleButtonWidth), UiTheme.Px(UiTheme.WarpButtonHeight)) };
        close.Name = "Close";
        close.Pressed += Dismiss;
        bar.AddChild(close);
        Handle = bar;
        column.AddChild(bar);
        _part = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        column.AddChild(_part);
        _body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _body.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        _scroll = UiKit.Scroll(_body);
        _scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(120f));
        _scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        column.AddChild(_scroll);
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.Warning);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_status);
        AddChild(column);
    }

    /// <summary>The request on show, or null.</summary>
    public ScienceDialogRequest? Request => _request;

    /// <summary>True while the dialog is open.</summary>
    public bool IsOpen => Visible && _request is not null;

    /// <summary>The window title as drawn.</summary>
    public string TitleText => _title.Text;

    /// <summary>The last refusal a click got, or empty.</summary>
    public string StatusText => _status.Text;

    /// <summary>The result texts of the blocks as drawn.</summary>
    public IReadOnlyList<string> ResultTexts => _resultTexts;

    /// <summary>Plan 770: the efficiency line of the last block as drawn ("Transmits: 50 %"), or empty.</summary>
    public string EfficiencyText { get; private set; } = "";

    /// <summary>Plan 770: the orange transmit warning of the last block as drawn, or empty.</summary>
    public string WarningText { get; private set; } = "";

    /// <summary>Every button as drawn: the entry's module and data index, the button id and the control.</summary>
    public IReadOnlyList<(int Module, int DataIndex, string Id, Button Button)> Buttons => _buttons;

    /// <summary>The button with this id in entry <paramref name="entry"/> (0-based), or null.</summary>
    public Button? ButtonFor(string id, int entry = 0)
    {
        var seen = -1;
        var last = (Module: int.MinValue, DataIndex: int.MinValue);
        foreach (var b in _buttons)
        {
            if ((b.Module, b.DataIndex) != last)
            {
                last = (b.Module, b.DataIndex);
                seen++;
            }
            if (seen == entry && b.Id == id)
                return b.Button;
        }
        return null;
    }

    /// <summary>Shows the dialog for a request (replacing what was open).</summary>
    public void Open(ScienceDialogRequest request)
    {
        _request = request;
        _status.Text = "";
        Visible = true;
        if (!Rebuild())
            Dismiss();
        else
            CallDeferred(nameof(Fit));
    }

    /// <summary>Rebuilds the blocks from the session (after a click). False when there is nothing to show now.</summary>
    public bool Rebuild()
    {
        foreach (var child in _body.GetChildren())
        {
            _body.RemoveChild(child);
            child.QueueFree();
        }
        _buttons.Clear();
        _resultTexts.Clear();
        EfficiencyText = "";
        WarningText = "";
        if (_request is null || _session.BuildScienceDialog(_request) is not { } model || model.Entries.Count == 0)
            return false;
        _title.Text = model.Title;
        _part.Text = model.PartTitle + (string.IsNullOrEmpty(model.Footer) ? "" : "  -  " + model.Footer);
        var first = true;
        foreach (var entry in model.Entries)
        {
            if (!first)
                _body.AddChild(UiKit.HorizontalDivider());
            first = false;
            if (model.Entries.Count > 1)
                _body.AddChild(UiKit.Text(entry.Title, UiTheme.FontBody, UiTheme.Text));
            _body.AddChild(Wrapped(entry.SubjectLine, UiTheme.TextDim, UiTheme.FontCaption));
            if (!string.IsNullOrEmpty(entry.ResultText))
                _body.AddChild(Wrapped(entry.ResultText, UiTheme.Text, UiTheme.FontBody));
            _resultTexts.Add(entry.ResultText);
            _body.AddChild(Wrapped(entry.DataLine, UiTheme.Text, UiTheme.FontBody));
            if (!string.IsNullOrEmpty(entry.ValueLine))
                _body.AddChild(Wrapped(entry.ValueLine, UiTheme.TextDim, UiTheme.FontCaption));
            if (!string.IsNullOrEmpty(entry.TransmitEfficiency))
            {
                var efficiency = Wrapped(entry.TransmitEfficiency, UiTheme.TextDim, UiTheme.FontCaption);
                efficiency.Name = "TransmitEfficiency";
                _body.AddChild(efficiency);
                EfficiencyText = entry.TransmitEfficiency;
            }
            if (!string.IsNullOrEmpty(entry.TransmitWarning))
            {
                var warning = Wrapped(entry.TransmitWarning, UiTheme.Warning, UiTheme.FontBody);
                warning.Name = "TransmitWarning";
                _body.AddChild(warning);
                WarningText = entry.TransmitWarning;
            }
            var row = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("h_separation", UiTheme.PxI(UiTheme.Gap));
            row.AddThemeConstantOverride("v_separation", UiTheme.PxI(UiTheme.Gap));
            foreach (var b in entry.Buttons)
            {
                var button = UiKit.ActionButton(b.Text);
                button.Name = "Button_" + b.Id;
                UiKit.SetButtonLook(button, b.Enabled ? UiKit.ButtonLook.Idle : UiKit.ButtonLook.Disabled);
                var module = entry.Module;
                var index = entry.DataIndex;
                var id = b.Id;
                button.Pressed += () => Run(module, index, id);
                row.AddChild(button);
                _buttons.Add((module, index, id, button));
            }
            _body.AddChild(row);
        }
        CallDeferred(nameof(Fit));
        return true;
    }

    // The scroll area is as tall as its blocks, to at most 60 % of the screen (the blocks scroll beyond that); the window is then placed.
    private void Fit()
    {
        if (!IsInsideTree() || !Visible)
            return;
        var most = GetViewportRect().Size.Y * 0.6f;
        _scroll.CustomMinimumSize = new Vector2(0, Math.Min(_body.GetCombinedMinimumSize().Y + 4f, most));
        ResetSize();
        if (!_placed)
            CallDeferred(nameof(Place));
    }

    /// <summary>Runs a click as a press on the button would (a harness shortcut for the path the player takes).</summary>
    public string? Run(int module, int dataIndex, string buttonId)
    {
        if (_request is null)
            return "closed";
        var error = _session.ExecuteScienceDialogAction(_request, module, dataIndex, buttonId);
        _status.Text = error ?? "";
        if (error is null && buttonId == ScienceDialogButton.Keep)
        {
            Dismiss();
            return null;
        }
        if (error is null && !Rebuild())
            Dismiss();
        return error;
    }

    /// <summary>Closes the dialog and drops its request; the HUD shows the next waiting one.</summary>
    public void Dismiss()
    {
        Visible = false;
        _request = null;
        _session.DismissScienceDialog();
    }

    private static Label Wrapped(string text, Color color, int size)
    {
        var label = UiKit.Text(text, size, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.WindowWidth * 1.75f - 2f * UiTheme.PanelPadding - 12f), 0);
        return label;
    }

    private void Place()
    {
        if (!IsInsideTree())
            return;
        _placed = true;
        if (Moved)
        {
            ApplyAnchor();
            return;
        }
        var screen = GetViewportRect().Size;
        MoveTo(new Vector2((screen.X - Size.X) * 0.5f, (screen.Y - Size.Y) * 0.35f));
    }
}
