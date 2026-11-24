// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The manoeuvre panel (plan 270), the counterpart of the Unity Δv gizmo (<c>ManoeuvreDeltaVPanel</c>) and the Manoeuvre tool (<c>ManoeuvreTool</c>): the plan's nodes
/// as rows (time to burn start, Δv, burn length; a click selects, × deletes) and, for the selected node, three axis rows with a handle at either end and the
/// value between them, the node's time, the total Δv, previous/next and delete. A handle is a spring-loaded throttle: held out it keeps winding the axis on, further out
/// faster (<see cref="ManoeuvreEditing.DragRate"/>, integrated each <see cref="Tick"/>, so a held-still handle keeps working); a click steps it
/// (<see cref="ManoeuvreEditing.ClickDelta"/>, Shift coarse, Ctrl fine). The pull law is cubic (plan 413): a little pull barely moves the Δv, a long one winds on fast. A wheel notch over a handle or a value is a fine
/// step (<see cref="ManoeuvreEditing.ScrollDelta"/>), and a value can be typed (Enter applies it). The axes are signed and not clamped: pulling a handle back past zero is a retrograde burn.
/// Escape or a right press abandons a drag and restores the Δv it started from. Rules, texts and constants are the shared ones; the Unity panel calls the same code.
/// </summary>
public sealed partial class ManoeuvrePanel : DraggablePanel
{
    private sealed class NodeRow
    {
        public Control Root = null!;
        public Button Select = null!;
        public Label Text = null!;
        public Button Delete = null!;
    }

    private readonly DemoFreePlaySession _session;
    private readonly Label _title;
    private readonly Label _hint;
    private readonly VBoxContainer _rows;
    private readonly VBoxContainer _editor;
    private readonly LineEdit[] _values = new LineEdit[3];
    private readonly DeltaVHandle[][] _handles = { new DeltaVHandle[2], new DeltaVHandle[2], new DeltaVHandle[2] };
    private readonly Label _time;
    private readonly Label _total;
    private readonly List<NodeRow> _list = new();
    private readonly double[] _captured = new double[3];
    private double _accumulated;
    private DeltaVHandle? _active;

    public ManoeuvrePanel(DemoFreePlaySession session)
    {
        _session = session;
        Name = "ManoeuvrePanel";
        MouseFilter = MouseFilterEnum.Stop; // a click on the panel must not reach the 3D view or the map
        WindowKey = "manoeuvre"; // plan 363: movable, the place kept per game
        Visible = false;
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ManoeuvrePanelWidth), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));

        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var previous = PreviousButton = UiKit.IconButton(null, "<", Txt.Get("#PERI_man_previous_node"));
        previous.Name = "Previous";
        previous.Pressed += () => Step(-1);
        var next = NextButton = UiKit.IconButton(null, ">", Txt.Get("#PERI_man_next_node"));
        next.Name = "Next";
        next.Pressed += () => Step(+1);
        _title = UiKit.Text(Txt.Get("#PERI_man_title"), UiTheme.FontHeading, UiTheme.Accent);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        header.AddChild(previous);
        header.AddChild(_title);
        header.AddChild(next);
        // Plan 2021: the title bar's close X (it hides the panel; the flight's rail follows the visibility).
        var close = UiKit.CloseButton(Txt.Get("#PERI_l4_ui_close"));
        close.Pressed += () => Visible = false;
        header.AddChild(close);
        column.AddChild(header);

        _hint = UiKit.Text(Txt.Get("#PERI_man_hint"), UiTheme.FontCaption, UiTheme.TextDim);
        _hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hint.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ManoeuvrePanelWidth - 2 * UiTheme.PanelPadding), 0);
        column.AddChild(_hint);

        _rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _rows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        column.AddChild(_rows);

        _editor = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _editor.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _editor.AddChild(UiKit.HorizontalDivider());
        var colours = new[] { UiTheme.DeltaVPrograde, UiTheme.DeltaVNormal, UiTheme.DeltaVRadial };
        for (var axis = 0; axis < 3; axis++)
        {
            var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            line.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
            var minus = new DeltaVHandle(axis, -1, "-", colours[axis]) { Name = "Minus" + ManoeuvreEditing.AxisNames[axis] };
            var plus = new DeltaVHandle(axis, +1, "+", colours[axis]) { Name = "Plus" + ManoeuvreEditing.AxisNames[axis] };
            _handles[axis][0] = minus;
            _handles[axis][1] = plus;
            foreach (var handle in new[] { minus, plus })
            {
                handle.DragBegan += OnDragBegan;
                handle.DragEnded += OnDragEnded;
                handle.DragCancelled += OnDragCancelled;
                handle.Clicked += OnClicked;
                handle.Scrolled += OnScrolled;
            }
            var name = UiKit.Text(ManoeuvreEditing.AxisLabel(axis), UiTheme.FontBody, colours[axis]);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _values[axis] = ValueField(axis);
            line.AddChild(minus);
            line.AddChild(name);
            line.AddChild(_values[axis]);
            line.AddChild(plus);
            _editor.AddChild(line);
        }
        _time = UiKit.Text("", UiTheme.FontBody, UiTheme.TextDim);
        _total = UiKit.Text("", UiTheme.FontBody, UiTheme.Good);
        _editor.AddChild(_time);
        // Plan 791: move the node one orbit earlier or later (its time less or plus the period at the node).
        var orbitRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        orbitRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        OrbitEarlierButton = UiKit.ActionButton(Txt.Get("#PERI_man_orbit_earlier"), Txt.Get("#PERI_man_orbit_earlier_tip"));
        OrbitEarlierButton.Name = "OrbitEarlier";
        OrbitEarlierButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        OrbitEarlierButton.Pressed += () => StepOrbit(-1);
        OrbitLaterButton = UiKit.ActionButton(Txt.Get("#PERI_man_orbit_later"), Txt.Get("#PERI_man_orbit_later_tip"));
        OrbitLaterButton.Name = "OrbitLater";
        OrbitLaterButton.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        OrbitLaterButton.Pressed += () => StepOrbit(+1);
        orbitRow.AddChild(OrbitEarlierButton);
        orbitRow.AddChild(OrbitLaterButton);
        _editor.AddChild(orbitRow);
        _editor.AddChild(_total);
        var delete = UiKit.ActionButton(Txt.Get("#PERI_man_delete_node"), Txt.Get("#PERI_man_delete_node_tip"));
        delete.Name = "Delete";
        UiKit.SetButtonLook(delete, UiKit.ButtonLook.Idle);
        delete.AddThemeColorOverride("font_color", UiTheme.Danger);
        delete.AddThemeColorOverride("font_hover_color", UiTheme.Danger);
        delete.Pressed += () =>
        {
            CancelDrag();
            _session.RemoveSelectedManoeuvre();
        };
        _editor.AddChild(delete);
        column.AddChild(_editor);
        AddChild(column);
    }

    /// <summary>The editable value of an axis (plan 413): type a number and press Enter, or scroll over it for a fine step.</summary>
    private LineEdit ValueField(int axis)
    {
        var field = new LineEdit
        {
            Name = "Value" + ManoeuvreEditing.AxisNames[axis],
            Alignment = HorizontalAlignment.Right,
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ManoeuvreValueWidth), 0),
            SelectAllOnFocus = true,
            MaxLength = 14,
            TooltipText = Txt.Get("#PERI_man_dv_field_tip"),
        };
        field.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
        field.TextSubmitted += text =>
        {
            SubmitTyped(axis, text);
            field.ReleaseFocus();
        };
        field.GuiInput += @event =>
        {
            switch (@event)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } wheel:
                    ScrollAxis(axis, wheel.ButtonIndex == MouseButton.WheelUp ? +1 : -1, wheel.AltPressed);
                    field.AcceptEvent();
                    break;
                case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }:
                    field.ReleaseFocus();
                    field.AcceptEvent();
                    break;
            }
        };
        return field;
    }

    /// <summary>True while a value field has the keyboard (the flight keys must not be read then).</summary>
    public bool TypingInField => IsInsideTree() && GetViewport().GuiGetFocusOwner() is LineEdit edit && Array.IndexOf(_values, edit) >= 0;

    /// <summary>Types <paramref name="text"/> into an axis as the field's Enter does (the harness calls it): a number sets that component of the selected node, anything else leaves it.</summary>
    /// <returns>True when the text was a number and a node was selected.</returns>
    public bool SubmitTyped(int component, string text)
    {
        if (_session.ManoeuvrePlan.SelectedNode is not { } node || !ManoeuvreEditing.TryParseValue(text, out var value))
            return false;
        CancelDrag();
        SetComponent(node, component, value);
        return true;
    }

    /// <summary>One wheel step on an axis, as a wheel over a handle or the value does (the harness calls it); a drag in progress owns the value, so none is applied then.</summary>
    /// <returns>True when a step was applied.</returns>
    public bool ScrollAxis(int component, int notches, bool alt)
    {
        if (_active is not null || _session.ManoeuvrePlan.SelectedNode is not { } node)
            return false;
        SetComponent(node, component, ManoeuvreEditing.Component(node, component) + ManoeuvreEditing.ScrollDelta(notches, alt));
        return true;
    }

    private void SetComponent(ManoeuvreNode node, int component, double value) =>
        _session.SetManoeuvreNodeDeltaV(
            component == 0 ? value : ManoeuvreEditing.Component(node, 0),
            component == 1 ? value : ManoeuvreEditing.Component(node, 1),
            component == 2 ? value : ManoeuvreEditing.Component(node, 2));

    private void OnScrolled(DeltaVHandle handle, int notches, bool alt) => ScrollAxis(handle.Component, notches, alt);

    /// <summary>True while a handle is being dragged.</summary>
    public bool IsDragging => _active is not null;

    /// <summary>The handle of an axis (0 prograde, 1 normal, 2 radial) in a direction (-1 or +1); the harness presses it.</summary>
    public new DeltaVHandle Handle(int component, int sign) => _handles[component][sign > 0 ? 1 : 0];

    /// <summary>The title now ("Node 2/3", or "Nodes" with no node).</summary>
    public string TitleText => _title.Text;

    /// <summary>The value text of an axis now.</summary>
    public string ValueText(int component) => _values[component].Text;

    /// <summary>The total line now.</summary>
    public string TotalText => _total.Text;

    /// <summary>The time line now.</summary>
    public string TimeText => _time.Text;

    /// <summary>The text of a node's row (two lines), or null.</summary>
    public string? RowText(int index) => index >= 0 && index < _list.Count ? _list[index].Text.Text : null;

    /// <summary>The row's select button (the harness clicks it).</summary>
    public Button? RowSelect(int index) => index >= 0 && index < _list.Count ? _list[index].Select : null;

    /// <summary>The number of rows drawn.</summary>
    public int RowCount => _list.Count;

    /// <summary>True while the editor part (the axis rows) is shown.</summary>
    public bool EditorShown => _editor.Visible;

    /// <summary>The previous-node and next-node buttons (the harness presses them).</summary>
    public Button PreviousButton { get; }

    public Button NextButton { get; }

    /// <summary>Plan 791: the move-one-orbit-earlier and move-one-orbit-later buttons (the harness presses them).</summary>
    public Button OrbitEarlierButton { get; }

    public Button OrbitLaterButton { get; }

    private void StepOrbit(int direction)
    {
        CancelDrag();
        _session.StepManoeuvreNodeOrbit(direction);
    }

    private void Step(int direction)
    {
        CancelDrag();
        if (direction > 0)
            _session.ManoeuvrePlan.SelectNext();
        else
            _session.ManoeuvrePlan.SelectPrevious();
    }

    // ---- handles --------------------------------------------------------------------------------------------------------------

    private double Current(int component) =>
        _session.ManoeuvrePlan.SelectedNode is { } node ? ManoeuvreEditing.Component(node, component) : 0.0;

    private void OnDragBegan(DeltaVHandle handle)
    {
        if (_session.ManoeuvrePlan.SelectedNode is not { } node)
            return;
        for (var i = 0; i < 3; i++)
            _captured[i] = ManoeuvreEditing.Component(node, i);
        _accumulated = 0.0;
        _active = handle;
        _session.ManoeuvreDragActive = true; // plan 435
    }

    private void OnDragEnded(DeltaVHandle handle)
    {
        if (_active == handle)
        {
            _active = null;
            _session.ManoeuvreDragActive = false;
        }
    }

    private void OnDragCancelled(DeltaVHandle handle)
    {
        if (_active == handle)
        {
            _active = null;
            _session.ManoeuvreDragActive = false;
            _session.SetManoeuvreNodeDeltaV(_captured[0], _captured[1], _captured[2]);
        }
    }

    private void OnClicked(DeltaVHandle handle, bool shift, bool ctrl)
    {
        if (_session.ManoeuvrePlan.SelectedNode is not { } node)
            return;
        var pro = ManoeuvreEditing.Component(node, 0);
        var nrm = ManoeuvreEditing.Component(node, 1);
        var rad = ManoeuvreEditing.Component(node, 2);
        var delta = ManoeuvreEditing.ClickDelta(handle.Sign, shift, ctrl);
        _session.SetManoeuvreNodeDeltaV(
            handle.Component == 0 ? pro + delta : pro,
            handle.Component == 1 ? nrm + delta : nrm,
            handle.Component == 2 ? rad + delta : rad);
    }

    /// <summary>Abandons a drag in progress and restores the Δv it started from.</summary>
    public void CancelDrag()
    {
        if (_active is null)
            return;
        var handle = _active;
        _active = null;
        _session.ManoeuvreDragActive = false;
        handle.Reset();
        _session.SetManoeuvreNodeDeltaV(_captured[0], _captured[1], _captured[2]);
    }

    public override void _Input(InputEvent @event)
    {
        if (_active is not null && @event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            CancelDrag();
            GetViewport().SetInputAsHandled();
        }
    }

    // ---- per frame ------------------------------------------------------------------------------------------------------------

    /// <summary>Integrates a held handle for <paramref name="deltaSeconds"/> and refreshes the rows and readouts. Call once per frame.</summary>
    /// <param name="deltaSeconds">Frame time in seconds (the harness passes its fixed step).</param>
    public void Tick(double deltaSeconds)
    {
        var plan = _session.ManoeuvrePlan;
        if (_active is not null)
        {
            if (plan.SelectedNode is null)
            {
                CancelDrag();
            }
            else
            {
                // A held handle keeps winding on, so this is integrated here, not on pointer movement.
                _accumulated = ManoeuvreEditing.DragAdvance(_accumulated, _active.Pull, _active.Sign, deltaSeconds);
                var value = _captured[_active.Component] + _accumulated;
                _session.SetManoeuvreNodeDeltaV(
                    _active.Component == 0 ? value : _captured[0],
                    _active.Component == 1 ? value : _captured[1],
                    _active.Component == 2 ? value : _captured[2]);
            }
        }
        if (!Visible)
            return;
        Refresh();
    }

    private void Refresh()
    {
        var plan = _session.ManoeuvrePlan;
        var ut = _session.UniversalTime;
        var hintVisible = plan.Count == 0;
        var layoutChanged = _hint.Visible != hintVisible || _list.Count != plan.Count || _editor.Visible != plan.SelectedNode.HasValue;
        _hint.Visible = hintVisible;

        if (_list.Count != plan.Count)
            Rebuild(plan.Count);
        for (var i = 0; i < _list.Count; i++)
        {
            var node = plan.Nodes[i];
            var dv = ManoeuvreEditing.DeltaVMagnitude(node);
            var duration = _session.EstimateBurnDurationSeconds(dv);
            var toStart = BurnInfo.TimeToBurnStart(node, duration ?? 0.0, ut);
            _list[i].Text.Text = (i + 1) + ".  " + dv.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " m/s\n"
                + BurnInfo.StartAndDurationText(toStart, duration);
            UiKit.SetButtonLook(_list[i].Select, i == plan.SelectedIndex ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
        }

        var selected = plan.SelectedNode;
        _editor.Visible = selected.HasValue;
        // A container grows to fit its children but does not shrink by itself: give the panel its minimum size again when its rows changed.
        if (layoutChanged)
            ResetSize();
        if (selected is not { } sel)
        {
            _title.Text = Txt.Get("#PERI_man_title");
            return;
        }
        _title.Text = ManoeuvreEditing.TitleText(plan.SelectedIndex, plan.Count);
        for (var axis = 0; axis < 3; axis++)
            if (!_values[axis].HasFocus()) // a number being typed is not overwritten
                _values[axis].Text = ManoeuvreEditing.ValueText(ManoeuvreEditing.Component(sel, axis));
        _time.Text = Txt.Get("#PERI_man_node_in", HudText.FormatSpan(BurnInfo.TimeToNode(sel, ut)));
        var period = _session.ManoeuvreNodeOrbitPeriod() ?? 0.0; // one chain fold for both buttons
        OrbitEarlierButton.Disabled = ManoeuvreEditing.OrbitStepUt(sel.UniversalTime, period, -1, ut) is null;
        OrbitLaterButton.Disabled = ManoeuvreEditing.OrbitStepUt(sel.UniversalTime, period, +1, ut) is null;
        _total.Text = ManoeuvreEditing.TotalText(ManoeuvreEditing.DeltaVMagnitude(sel));
    }

    private void Rebuild(int count)
    {
        CancelDrag();
        foreach (var row in _list)
        {
            _rows.RemoveChild(row.Root);
            row.Root.QueueFree();
        }
        _list.Clear();
        for (var i = 0; i < count; i++)
        {
            var index = i;
            var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            line.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
            var select = new Button
            {
                Name = "Node" + i,
                CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.NodeRowHeight)),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                FocusMode = FocusModeEnum.None,
                ClipText = true,
                TooltipText = Txt.Get("#PERI_man_select_node"),
            };
            var text = UiKit.Text("", UiTheme.FontCaption, UiTheme.Text);
            text.MouseFilter = MouseFilterEnum.Ignore;
            text.SetAnchorsPreset(LayoutPreset.FullRect);
            text.OffsetLeft = UiTheme.Px(UiTheme.Gap);
            text.VerticalAlignment = VerticalAlignment.Center;
            select.AddChild(text);
            select.Pressed += () => _session.SelectManoeuvreNodeIndex(index);
            var delete = UiKit.IconButton(null, "x", Txt.Get("#PERI_man_delete_this_node"));
            delete.Name = "Delete" + i;
            delete.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ButtonWidth), UiTheme.Px(UiTheme.NodeRowHeight));
            delete.AddThemeColorOverride("font_color", UiTheme.Danger);
            delete.AddThemeColorOverride("font_hover_color", UiTheme.Danger);
            delete.Pressed += () =>
            {
                CancelDrag();
                _session.SelectManoeuvreNodeIndex(index);
                _session.RemoveSelectedManoeuvre();
            };
            line.AddChild(select);
            line.AddChild(delete);
            _rows.AddChild(line);
            _list.Add(new NodeRow { Root = line, Select = select, Text = text, Delete = delete });
        }
    }
}
