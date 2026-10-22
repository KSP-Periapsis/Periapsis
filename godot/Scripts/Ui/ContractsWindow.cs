// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The in-flight contract tracker (plan 422): the Contracts tool of the rail opens it. Each active contract with its nearest deadline and its parameters, each with a live mark ("[x]" met, "[ ]" open, "[!]"
/// failed) and the note the engine keeps ("not activated", "periapsis off"). Text only in this first version. The words are <see cref="MissionControlModel"/>'s; rows are rebuilt only when what they say changes.
/// </summary>
public sealed partial class ContractsWindow : DraggablePanel
{
    /// <summary>Unscaled width and the tallest the list grows before it scrolls. [H] our choice.</summary>
    public const float Width = 360f, MaxListHeight = 420f;

    private readonly DemoFreePlaySession _session;
    private readonly MissionControlModel _model;
    private readonly Label _header;
    private readonly System.Collections.Generic.Dictionary<(int Contract, int Parameter), Button> _targetButtons = new();
    private readonly VBoxContainer _rows;
    private readonly ScrollContainer _scroll;
    private readonly List<string> _lines = new();
    private string _shown = "\0";

    public ContractsWindow(DemoFreePlaySession session)
    {
        _session = session;
        _model = session.MissionControl;
        WindowKey = "contracts";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        Name = "ContractsWindow";
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        column.AddChild(UiKit.Text("CONTRACTS", UiTheme.FontHeading, UiTheme.Text));
        _header = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _header.Name = "Header";
        column.AddChild(_header);
        _rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Rows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        _scroll = UiKit.Scroll(_rows);
        _scroll.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 30f), 0);
        _scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        column.AddChild(_scroll);
        AddChild(column);
    }

    /// <summary>The header as drawn ("2 active contracts").</summary>
    public string HeaderText => _header.Text;

    /// <summary>Every line of the list as drawn, in order.</summary>
    public IReadOnlyList<string> Lines => _lines;

    /// <summary>Plan 484: the "Set as target" button of a survey waypoint row (for the harness), or null.</summary>
    public Button? TargetButton(int contractId, int parameterId) => _targetButtons.TryGetValue((contractId, parameterId), out var b) ? b : null;

    /// <summary>Plan 484: how many stars the title rows drew, in order (for the harness).</summary>
    public IReadOnlyList<int> StarCounts => _starCounts;

    private readonly List<int> _starCounts = new();

    /// <summary>Redraws when the contracts or their marks changed.</summary>
    public void Refresh()
    {
        var tracker = _model.Tracker();
        _header.Text = tracker.Count == 0 ? "No active contracts" : tracker.Count.ToString(CultureInfo.InvariantCulture) + (tracker.Count == 1 ? " active contract" : " active contracts");
        var signature = _model.TrackerSignature() + "|" + _session.TargetKey;
        if (signature == _shown)
            return;
        _shown = signature;
        foreach (var child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        _lines.Clear();
        _targetButtons.Clear();
        _starCounts.Clear();
        foreach (var contract in tracker)
        {
            // Plan 484: the number is in the title ("#7 ..."); the difficulty is stars in front of it.
            var titleRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            titleRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
            titleRow.AddChild(UiKit.Stars(contract.Stars, Periapsis.Sim.Contracts.ContractPrestigeRules.MaxStars, UiTheme.FontBody));
            _starCounts.Add(contract.Stars);
            var title = UiKit.Text(contract.Title, UiTheme.FontBody, UiTheme.Text);
            title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            title.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 110f), 0);
            title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            title.Name = "Title_" + contract.Id.ToString(CultureInfo.InvariantCulture);
            titleRow.AddChild(title);
            _rows.AddChild(titleRow);
            _lines.Add(contract.Title);
            if (contract.Chip.Length > 0)
            {
                _rows.AddChild(Wrapped(contract.Chip, UiTheme.FontCaption, UiTheme.TextDim));
                _lines.Add(contract.Chip);
            }
            foreach (var p in contract.Parameters)
            {
                var text = p.Mark + "  " + p.Text;
                _rows.AddChild(Wrapped(text, UiTheme.FontCaption, p.State == Periapsis.Sim.Contracts.ParameterState.Complete ? UiTheme.TextDim : UiTheme.Text));
                _lines.Add(text);
                foreach (var extra in p.Lines)
                {
                    _rows.AddChild(Wrapped("       " + extra, UiTheme.FontCaption, UiTheme.TextDim));
                    _lines.Add("       " + extra);
                }
                if (p.IsWaypoint)
                    AddTargetButton(p);
            }
        }
        // A line is about 26 unscaled pixels once wrapped; the list grows to its content and then scrolls.
        _scroll.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 30f), UiTheme.Px(System.Math.Min(MaxListHeight, 26f * (_lines.Count + tracker.Count))));
        CallDeferred(Control.MethodName.ResetSize);
    }

    /// <summary>Plan 484: a survey waypoint row's "Set as target" (or "Clear target" while it is the target).</summary>
    private void AddTargetButton(MissionControlParameter p)
    {
        var isTarget = _session.TargetWaypoint is { } target && target.ContractId == p.ContractId && target.ParameterId == p.ParameterId;
        var button = UiKit.ActionButton(isTarget ? "Clear target" : "Set as target", "Make this waypoint the target: the navball, the HUD and the map show it");
        button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        button.CustomMinimumSize = new Vector2(UiTheme.Px(140f), UiTheme.Px(UiTheme.ActionButtonHeight));
        button.Name = "WaypointTarget_" + p.ContractId.ToString(CultureInfo.InvariantCulture) + "_" + p.ParameterId.ToString(CultureInfo.InvariantCulture);
        var contractId = p.ContractId;
        var parameterId = p.ParameterId;
        button.Pressed += () =>
        {
            if (isTarget)
                _session.ClearTarget();
            else
                _session.SetTargetWaypoint(contractId, parameterId);
            _shown = "\0";
            Refresh();
        };
        _rows.AddChild(button);
        _targetButtons[(p.ContractId, p.ParameterId)] = button;
    }

    private static Label Wrapped(string text, int size, Color color)
    {
        var label = UiKit.Text(text, size, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 40f), 0);
        return label;
    }
}
