// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The crew tool's panel (plan 285), the Godot counterpart of the Unity head's crew tool. The content is the shared <see cref="CrewPanelModel"/>: aboard, a row per
/// person (name, role, an EVA button that sends that person outside); outside, who and how they move, with a Board button. A press goes to the session
/// (<c>GoEva</c>, <c>Board</c>), the same calls the keys make through <see cref="CrewInputRules"/>; a refusal is said through <see cref="Message"/>.
/// </summary>
public sealed partial class CrewPanel : PanelContainer
{
    private readonly DemoFreePlaySession _session;
    private readonly Func<string> _goOutsideKeyName;
    private readonly Label _header;
    private readonly VBoxContainer _rows;
    private readonly List<(string Name, Button Eva)> _evaButtons = new();
    private Button? _board;
    private string _shown = "";

    /// <summary>Where a refusal goes (the flight messages); null drops it.</summary>
    public Action<string>? Message { get; set; }

    /// <param name="session">The session the buttons command.</param>
    /// <param name="goOutsideKeyName">The display name of the go-outside key (the header names it).</param>
    public CrewPanel(DemoFreePlaySession session, Func<string> goOutsideKeyName)
    {
        _session = session;
        _goOutsideKeyName = goOutsideKeyName;
        MouseFilter = MouseFilterEnum.Stop; // a click on the panel must not reach the 3D view
        Visible = false;
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ResourcesPanelWidth), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(UiKit.Text("CREW", UiTheme.FontHeading, UiTheme.Text));
        _header = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _header.Name = "Header";
        _header.ClipText = true;
        column.AddChild(_header);
        _rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Rows" };
        _rows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(_rows);
        AddChild(column);
    }

    /// <summary>The header line as drawn.</summary>
    public string HeaderText => _header.Text;

    /// <summary>The EVA button of a person aboard, or null.</summary>
    public Button? EvaButtonFor(string name)
    {
        foreach (var (rowName, button) in _evaButtons)
        {
            if (rowName == name)
                return button;
        }
        return null;
    }

    /// <summary>The Board button while a person outside is controlled, or null.</summary>
    public Button? BoardButton => _board;

    /// <summary>The names of the rows as drawn (aboard), in order.</summary>
    public IReadOnlyList<string> RowNames
    {
        get
        {
            var names = new List<string>();
            foreach (var (name, _) in _evaButtons)
                names.Add(name);
            return names;
        }
    }

    /// <summary>Redraws from the session when the model changed.</summary>
    public void Refresh()
    {
        var model = CrewPanelModel.Build(_session, _goOutsideKeyName());
        if (model.Signature == _shown)
            return;
        _shown = model.Signature;
        _header.Text = model.Header;
        foreach (var child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        _evaButtons.Clear();
        _board = null;

        switch (model.Mode)
        {
            case CrewPanelMode.Outside:
                _rows.AddChild(UiKit.Text(model.Hint, UiTheme.FontBody, UiTheme.Text));
                _board = UiKit.ActionButton("Board", "Climb back into the nearest free seat (;)");
                _board.Name = "Board";
                _board.Pressed += () =>
                {
                    if (_session.Board() is { } failed)
                        Message?.Invoke("Cannot board: " + failed);
                };
                _rows.AddChild(_board);
                break;
            case CrewPanelMode.Aboard:
                foreach (var row in model.Rows)
                {
                    var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Row_" + row.Name };
                    var name = UiKit.Text(row.Name, UiTheme.FontBody, UiTheme.Text);
                    name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                    name.ClipText = true;
                    var role = UiKit.Text(row.Role, UiTheme.FontCaption, UiTheme.TextDim);
                    var eva = UiKit.IconButton(null, "EVA", "Send " + row.Name + " outside");
                    eva.Name = "Eva_" + row.Name;
                    var who = row.Name;
                    eva.Pressed += () =>
                    {
                        if (_session.GoEva(who) is { } failed)
                            Message?.Invoke("Cannot go outside: " + failed);
                    };
                    line.AddChild(name);
                    line.AddChild(role);
                    line.AddChild(eva);
                    _rows.AddChild(line);
                    _evaButtons.Add((row.Name, eva));
                }
                break;
        }
        // A container does not shrink on its own when its content does (the rows of a person who left): ask for the smallest size again.
        CallDeferred(Control.MethodName.ResetSize);
    }
}
