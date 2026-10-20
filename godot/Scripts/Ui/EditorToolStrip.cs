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

    public EditorToolStrip(Func<EditorAssemblyDraft> draft) => _draft = draft;

    /// <summary>Raised after the user chose a tool (the draft's tool is already set).</summary>
    public event Action<EditorHangarTool>? ToolChosen;

    /// <summary>Raised when Clear is pressed (plan 309): the editor asks before it empties the draft.</summary>
    public event Action? ClearRequested;

    /// <summary>Raised when the CoM/CoT button is pressed (plan 309): the editor shows or hides the two markers.</summary>
    public event Action? MarkersToggled;

    /// <summary>Raised when the CoL button is pressed (plan 353): the editor shows or hides the centre-of-lift marker.</summary>
    public event Action? LiftToggled;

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
        var strip = new HBoxContainer();
        strip.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        strip.AddChild(_row);
        _clear = UiKit.ActionButton("Clear", "Empty the craft (asks first)");
        _clear.Name = "Clear";
        _clear.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        StripStyle(_clear);
        _clear.AddThemeColorOverride("font_color", new Color(1f, 0.6f, 0.55f));
        _clear.Pressed += () => ClearRequested?.Invoke();
        strip.AddChild(_clear);
        _markers = UiKit.ActionButton("CoM/CoT", "Show the centre of mass (yellow) and the centre of thrust (cyan)");
        _markers.Name = "Markers";
        _markers.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        StripStyle(_markers);
        _markers.Pressed += () => MarkersToggled?.Invoke();
        strip.AddChild(_markers);
        _lift = UiKit.ActionButton("CoL", "Show the centre of lift (blue): where the wings and control surfaces lift, at 100 m/s and 5 degrees of attack");
        _lift.Name = "LiftMarker";
        _lift.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        StripStyle(_lift);
        _lift.Pressed += () => LiftToggled?.Invoke();
        strip.AddChild(_lift);
        var panel = UiKit.Panel(strip);
        panel.Name = "ToolStripPanel";
        panel.MouseFilter = MouseFilterEnum.Stop;
        panel.SetAnchorsPreset(LayoutPreset.CenterTop);
        panel.GrowHorizontal = GrowDirection.Both;
        panel.OffsetTop = UiTheme.Px(UiTheme.EditorToolStripTop);
        AddChild(panel);
        Refresh();
    }

    /// <summary>A strip button the size of the tool buttons beside it: the text is never clipped.</summary>
    private static void StripStyle(Button button)
    {
        button.ClipText = false;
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
