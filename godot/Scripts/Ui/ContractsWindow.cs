// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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

    /// <summary>
    /// Plan 486: true in flight, where each condition is read against the vessel the player flies and lights green while it holds (the editor and the space centre have no flight to read: nothing lights there, except the
    /// parameters already complete).
    /// </summary>
    public bool Live { get; set; }

    /// <summary>Plan 486: true where nobody else refreshes the window (the editor and the space centre): it redraws itself while it is shown.</summary>
    public bool AutoRefresh { get; set; }

    /// <summary>Plan 771: where the window reads its marks from when it is not the flight's (the editor gives the craft being built); null reads nothing.</summary>
    public System.Func<Periapsis.Sim.Contracts.VesselObservation?>? ObservationSource { get; set; }

    private ulong _lastLiveMs;

    public override void _Process(double delta)
    {
        if (AutoRefresh && Visible)
            Refresh();
    }

    /// <summary>The lines drawn in green (a met condition or a completed parameter), for the harness.</summary>
    public IReadOnlyList<string> GreenLines => _greenLines;

    private readonly List<string> _greenLines = new();

    /// <summary>Redraws when the contracts or their marks changed.</summary>
    public void Refresh()
    {
        // The live reading builds the vessel's observation: five times a second is plenty for a row that changes colour.
        var now = Time.GetTicksMsec();
        if ((Live || ObservationSource is not null) && _shown != "\0" && now - _lastLiveMs < 200)
            return;
        _lastLiveMs = now;
        var tracker = ObservationSource is { } source ? _model.Tracker(source()) : _model.Tracker(Live);
        _header.Text = tracker.Count == 0 ? "No active contracts" : tracker.Count.ToString(CultureInfo.InvariantCulture) + (tracker.Count == 1 ? " active contract" : " active contracts");
        var signature = MissionControlModel.TrackerSignature(tracker) + "|" + _session.TargetKey + "|" + CanViewInStation;
        if (signature == _shown)
            return;
        _shown = signature;
        foreach (var child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        _lines.Clear();
        _greenLines.Clear();
        _targetButtons.Clear();
        _viewButtons.Clear();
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
                // Plan 486: a completed parameter and a situation goal the vessel is in now are green; the original colours completed ones.
                var done = p.State == Periapsis.Sim.Contracts.ParameterState.Complete;
                var text = p.Mark + "  " + p.Text;
                _rows.AddChild(Wrapped(text, UiTheme.FontCaption, done || p.LiveMet ? UiTheme.Good : UiTheme.Text));
                _lines.Add(text);
                if (done || p.LiveMet)
                    _greenLines.Add(text);
                // Plan 486: the conditions (situation, altitude, speed, density, orbit limits) are rows of their own and light up while they hold; the lines of the same text give way to them.
                var conditionTexts = p.ConditionRows.Select(c => c.Text).ToHashSet(System.StringComparer.Ordinal);
                foreach (var condition in p.ConditionRows)
                {
                    var conditionText = (condition.Met ? "[x]   " : "[ ]   ") + condition.Text;
                    _rows.AddChild(Wrapped("   " + conditionText, UiTheme.FontCaption, condition.Met ? UiTheme.Good : UiTheme.TextDim));
                    _lines.Add("   " + conditionText);
                    if (condition.Met)
                        _greenLines.Add("   " + conditionText);
                }
                foreach (var extra in p.Lines.Where(l => !conditionTexts.Contains(l)))
                {
                    _rows.AddChild(Wrapped("       " + extra, UiTheme.FontCaption, UiTheme.TextDim));
                    _lines.Add("       " + extra);
                }
                if (p.IsWaypoint)
                    AddTargetButton(p);
            }
            if (CanViewInStation && _session.Contracts?.Book.Find(contract.Id) is { } tracked && MissionControlModel.HasWaypoints(tracked))
                AddViewInStationButton(contract.Id);
        }
        // A line is about 26 unscaled pixels once wrapped; the list grows to its content and then scrolls.
        // Plan 551: and never past the bottom of the screen (a small screen under a window placed low): the header and the margin take about 90 unscaled pixels.
        var wanted = UiTheme.Px(System.Math.Min(MaxListHeight, 26f * (_lines.Count + tracker.Count)));
        if (IsInsideTree())
            wanted = (float)Mathf.Min(wanted, Mathf.Max(UiTheme.Px(100f), GetViewportRect().Size.Y - GlobalPosition.Y - UiTheme.Px(90f + UiTheme.Margin)));
        _scroll.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 30f), wanted);
        CallDeferred(Control.MethodName.ResetSize);
    }

    /// <summary>Plan 636: true where the tracking station can be opened from the panel (the space centre); the panel then offers "View in tracking station" for a contract with a place or an orbit to see.</summary>
    public bool CanViewInStation { get; set; }

    /// <summary>Plan 636: raised with the contract's id when "View in tracking station" is pressed.</summary>
    public event System.Action<int>? ViewInTrackingStationRequested;

    private readonly Dictionary<int, Button> _viewButtons = new();

    /// <summary>The "View in tracking station" button of a contract (for the harness), or null.</summary>
    public Button? ViewInStationButton(int contractId) => _viewButtons.TryGetValue(contractId, out var b) ? b : null;

    private void AddViewInStationButton(int contractId)
    {
        var button = UiKit.ActionButton("View in tracking station", "Open the tracking station on this contract's orbit, waypoints or area");
        button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        button.CustomMinimumSize = new Vector2(UiTheme.Px(200f), UiTheme.Px(UiTheme.ActionButtonHeight));
        button.Name = "ViewInStation_" + contractId.ToString(CultureInfo.InvariantCulture);
        button.Pressed += () => ViewInTrackingStationRequested?.Invoke(contractId);
        _rows.AddChild(button);
        _viewButtons[contractId] = button;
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
