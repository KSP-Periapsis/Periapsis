// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Craft;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The vessel editor's tool strip (plan 276), the counterpart of the Unity <c>EditorToolStrip</c>: Place (pick parts off the craft and put them back), Move and Rotate (select a part and drag
/// the offset gizmo's arrows or rings), and Re-root (plan 393: a click makes that part the root of the craft). It shows and sets the draft's own <see cref="EditorAssemblyDraft.HangarTool"/>, so the shared rules and the gizmo read one state.
/// </summary>
public sealed partial class EditorToolStrip : Control
{
    private static readonly EditorHangarTool[] Tools = { EditorHangarTool.Place, EditorHangarTool.Move, EditorHangarTool.Rotate, EditorHangarTool.ReRoot };

    private readonly Func<EditorAssemblyDraft> _draft;
    private HBoxContainer? _row;
    private Button? _clear;
    private Button? _markers;
    private Button? _lift;
    private Button? _thrust;

    public EditorToolStrip(Func<EditorAssemblyDraft> draft) => _draft = draft;

    /// <summary>Raised after the user chose a tool (the draft's tool is already set).</summary>
    public event Action<EditorHangarTool>? ToolChosen;

    /// <summary>Raised when Clear is pressed (plan 309): the editor asks before it empties the draft.</summary>
    public event Action? ClearRequested;

    /// <summary>Plan 751: raised when the Subassembly button is pressed: the editor opens its save window for the selected part.</summary>
    public event Action? SubassemblyRequested;

    private Button? _subassembly;

    /// <summary>The Subassembly button (plan 751).</summary>
    public Button? SubassemblyButton => _subassembly;

    /// <summary>Raised when the CoM/CoT button is pressed (plan 309): the editor shows or hides the two markers.</summary>
    public event Action? MarkersToggled;

    /// <summary>Raised when the CoL button is pressed (plan 353): the editor shows or hides the centre-of-lift marker.</summary>
    public event Action? LiftToggled;

    /// <summary>Raised when the CoT button is pressed (plan 573): the editor shows or hides the centre-of-thrust marker and its direction arrow.</summary>
    public event Action? ThrustToggled;

    /// <summary>The CoT button (plan 573).</summary>
    public Button? ThrustButton => _thrust;

    /// <summary>Lights the CoT button while the centre-of-thrust marker is shown.</summary>
    public void SetThrustShown(bool shown)
    {
        if (_thrust is not null)
            UiKit.SetButtonLook(_thrust, shown ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
    }

    /// <summary>The CoL button (plan 353).</summary>
    public Button? LiftButton => _lift;

    /// <summary>Lights the CoL button while the centre-of-lift marker is shown.</summary>
    public void SetLiftShown(bool shown)
    {
        if (_lift is not null)
            UiKit.SetButtonLook(_lift, shown ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
    }

    /// <summary>The segmented row of buttons (the harness presses its buttons).</summary>
    public HBoxContainer? Row => _row;

    /// <summary>The Clear button (plan 309).</summary>
    public Button? ClearButton => _clear;

    /// <summary>The CoM/CoT button (plan 309).</summary>
    public Button? MarkersButton => _markers;

    /// <summary>Lights the CoM/CoT button while the markers are shown.</summary>
    public void SetMarkersShown(bool shown)
    {
        if (_markers is not null)
            UiKit.SetButtonLook(_markers, shown ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
    }

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _row = UiKit.Segmented(new[] { "Place", "Move", "Rotate", "Re-root" }, 0, i => Choose(Tools[i]));
        _row.Name = "Tools";
        var strip = new HFlowContainer(); // plan 716: wraps to two rows where the room between the side panels is short
        _strip = strip;
        strip.AddThemeConstantOverride("h_separation", UiTheme.PxI(UiTheme.Gap));
        strip.AddThemeConstantOverride("v_separation", UiTheme.PxI(UiTheme.Gap));
        strip.AddChild(_row);
        _clear = StripButton(ToolIcons.Trash, "Clear", "Clear: empty the craft (asks first)");
        _clear.Name = "Clear";
        _clear.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        StripStyle(_clear);
        _clear.AddThemeColorOverride("font_color", new Color(1f, 0.6f, 0.55f));
        _clear.Pressed += () => ClearRequested?.Invoke();
        strip.AddChild(_clear);
        // Plan 751: saves the selected part and what hangs beneath it as a subassembly (the part window's row does the same for the part it belongs to).
        _subassembly = UiKit.ActionButton("Subassembly", "Subassembly: save the selected part (Move or Rotate tool) and everything attached beneath it as a subassembly");
        _subassembly.Name = "SaveSubassembly";
        _subassembly.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        StripStyle(_subassembly);
        _subassembly.Pressed += () => SubassemblyRequested?.Invoke();
        strip.AddChild(_subassembly);
        _markers =StripButton(ToolIcons.CentreOfMass, "CoM", "CoM: show the centre of mass (yellow); only parts connected to the root count");
        _markers.Name = "Markers";
        _markers.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        StripStyle(_markers);
        _markers.Pressed += () => MarkersToggled?.Invoke();
        strip.AddChild(_markers);
        _thrust = StripButton(ToolIcons.CentreOfThrust, "CoT", "CoT: show the centre of thrust (cyan) of the craft's engines, with the thrust direction arrow");
        _thrust.Name = "ThrustMarker";
        _thrust.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        StripStyle(_thrust);
        _thrust.Pressed += () => ThrustToggled?.Invoke();
        strip.AddChild(_thrust);
        _lift = StripButton(ToolIcons.CentreOfLift, "CoL", "CoL: show the centre of lift (blue), where the wings and control surfaces lift, at 100 m/s and 5 degrees of attack");
        _lift.Name = "LiftMarker";
        _lift.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        StripStyle(_lift);
        _lift.Pressed += () => LiftToggled?.Invoke();
        strip.AddChild(_lift);
        var panel = UiKit.Panel(strip);
        _panel = panel;
        panel.Name = "ToolStripPanel";
        panel.MouseFilter = MouseFilterEnum.Stop;
        panel.SetAnchorsPreset(LayoutPreset.CenterTop);
        panel.GrowHorizontal = GrowDirection.Both;
        panel.OffsetTop = UiTheme.Px(UiTheme.EditorToolStripTop);
        AddChild(panel);
        // Plan 594: the centre of mass's distance from the thrust line, in a small panel under the strip while both markers are shown.
        _offsetLabel = UiKit.Text("", UiTheme.FontButton);
        _offsetPanel = UiKit.Panel(_offsetLabel);
        _offsetPanel.Name = "ThrustOffsetPanel";
        _offsetPanel.MouseFilter = MouseFilterEnum.Ignore;
        _offsetPanel.SetAnchorsPreset(LayoutPreset.CenterTop);
        _offsetPanel.GrowHorizontal = GrowDirection.Both;
        _offsetPanel.OffsetTop = UiTheme.Px(UiTheme.EditorToolStripTop) + UiTheme.Px(UiTheme.SettingsRowHeight) + UiTheme.Px(UiTheme.Gap) * 4;
        _offsetPanel.Visible = false;
        AddChild(_offsetPanel);
        Refresh();
    }

    private PanelContainer? _panel;
    private double _lastTop = double.NaN, _lastWidth = double.NaN;
    private Container? _strip;

    /// <summary>Plan 716: the controls the row must not cover (the craft summary pill, the career bar); where it would, the row drops below them.</summary>
    public Func<Control?[]>? Avoid { get; set; }

    private void KeepClear()
    {
        if (_panel is null || Avoid is null)
            return;
        var baseTop = UiTheme.Px(UiTheme.EditorToolStripTop);
        var gap = UiTheme.Px(UiTheme.Gap);
        var screen = GetViewport().GetVisibleRect().Size.X;
        // The width the row needs on one line.
        double natural = _panel.GetThemeStylebox("panel").GetMinimumSize().X - gap;
        foreach (var child in _strip!.GetChildren())
            if (child is Control { Visible: true } c)
                natural += c.GetCombinedMinimumSize().X + gap;
        var left = (screen - natural) * 0.5;
        double top = baseTop;
        double clearBottom = 0;
        foreach (var other in Avoid())
        {
            if (other is not { Visible: true })
                continue;
            var r = other.GetGlobalRect();
            if (left < r.End.X + gap && left + natural > r.Position.X - gap && top < r.End.Y + gap && top + 50 > r.Position.Y)
                clearBottom = Math.Max(clearBottom, r.End.Y + gap);
        }
        var dropped = clearBottom > 0;
        // Plan 1597: the row is always centred on the window (plan 716 put a dropped row between the side panels, which is off to one side when the two are not the same width).
        // Dropped, it goes on one line when that fits above the side panels' tops (the pill's bottom plus a small gap), otherwise it wraps between the panels, symmetric about the centre.
        var width = natural; // a flow container is as narrow as its widest child unless told
        if (dropped)
        {
            var oneLine = _panel.GetThemeStylebox("panel").GetMinimumSize().Y;
            foreach (var child in _strip!.GetChildren())
                if (child is Control { Visible: true } c)
                    oneLine = Math.Max(oneLine, _panel.GetThemeStylebox("panel").GetMinimumSize().Y + c.GetCombinedMinimumSize().Y);
            var panelsTop = UiTheme.Px(UiTheme.EditorCatalogueTop);
            top = clearBottom;
            if (top + oneLine > panelsTop)
                top = Math.Max(baseTop, clearBottom - gap + 2); // the gap shrinks to 2 px before the row wraps
            if (top + oneLine > panelsTop)
            {
                var centre = screen * 0.5;
                var sideLeft = UiTheme.Px(UiTheme.Margin + UiTheme.EditorCatalogueWidth) + gap;
                var sideRight = screen - UiTheme.Px(UiTheme.Margin + UiTheme.EditorStagingWidth) - gap;
                var half = Math.Min(centre - sideLeft, sideRight - centre);
                width = Math.Min(natural, Math.Max(2 * half, 0));
                top = clearBottom;
            }
        }
        width = Math.Min(width, screen);
        if (Math.Abs(top - _lastTop) < 0.01 && Math.Abs(width - _lastWidth) < 0.01)
            return;
        (_lastTop, _lastWidth) = (top, width);
        _panel.SetAnchorsPreset(LayoutPreset.CenterTop);
        _panel.GrowHorizontal = GrowDirection.Both;
        _panel.CustomMinimumSize = new Vector2(width, 0);
        _panel.OffsetTop = top;
        if (_offsetPanel is not null)
            _offsetPanel.OffsetTop = top + UiTheme.Px(UiTheme.SettingsRowHeight) * (width < natural - 0.5 ? 2 : 1) + UiTheme.Px(UiTheme.Gap) * 4;
    }

    private Label? _offsetLabel;
    private PanelContainer? _offsetPanel;

    /// <summary>The readout's text while it is shown (null while hidden); the harness reads it.</summary>
    public string? ThrustOffsetText => _offsetPanel is { Visible: true } ? _offsetLabel?.Text : null;

    /// <summary>Plan 594: shows "CoM off thrust 0.12 m" for the offset (metres), or hides the readout when it is null.</summary>
    public void SetThrustOffset(double? metres)
    {
        if (_offsetPanel is null || _offsetLabel is null)
            return;
        _offsetPanel.Visible = metres is not null;
        if (metres is { } m)
            _offsetLabel.Text = $"CoM off thrust {m:0.00} m";
    }

    /// <summary>Plan 573: a strip button with its icon (project-authored, <see cref="ToolIcons"/>), a short label beside it and a tooltip that names it.</summary>
    private static Button StripButton(string icon, string text, string tooltip)
    {
        var button = UiKit.IconButton(ToolIcons.Get(icon), text, tooltip);
        button.ExpandIcon = false;
        button.IconAlignment = HorizontalAlignment.Left;
        button.AddThemeConstantOverride("icon_max_width", UiTheme.PxI(UiTheme.FontButton + 8));
        return button;
    }

    /// <summary>A strip button the size of the tool buttons beside it: the text is never clipped.</summary>
    private static void StripStyle(Button button)
    {
        button.ClipText = false;
        button.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming; // plan 1597: ActionButton's ellipsis let the Subassembly button shrink to a 6 px stub
        button.CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.SettingsRowHeight));
        button.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontButton + 2));
    }

    /// <summary>Sets the tool as a click on its button does.</summary>
    public void Choose(EditorHangarTool tool)
    {
        _draft().HangarTool = tool;
        Refresh();
        ToolChosen?.Invoke(tool);
    }

    public override void _Process(double delta)
    {
        using var _ = Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ed.tool-strip");
        KeepClear();
        Refresh();
    }

    /// <summary>Brings the buttons to the draft's tool.</summary>
    public void Refresh()
    {
        if (_row is null)
            return;
        UiKit.SetSegment(_row, Math.Max(0, Array.IndexOf(Tools, _draft().HangarTool)));
    }
}
