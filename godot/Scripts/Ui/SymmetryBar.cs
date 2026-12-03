// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Craft;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The vessel editor's symmetry bar (plan 274), in the kit's style: the method (Radial: copies turned evenly about the parent's axis; Mirror: the reflected twin opposite the aim), the count
/// and the hull snap, with the keys that do the same (X, R, C). It shows and sets the draft's own tool state (<see cref="EditorAssemblyDraft.ToolMethod"/>,
/// <see cref="EditorAssemblyDraft.RadialCount"/>, <see cref="EditorAssemblyDraft.SurfaceSnap"/>), which the shared copy rule reads.
/// </summary>
public sealed partial class SymmetryBar : Control
{
    private readonly Func<EditorAssemblyDraft> _draft;
    private HBoxContainer? _method;
    private HBoxContainer? _count;
    private Button? _snap;
    private Button? _axes;
    private Label? _state;
    private HBoxContainer? _host;
    private float _rightReserve;

    public SymmetryBar(Func<EditorAssemblyDraft> draft) => _draft = draft;

    /// <summary>The panel of the bar (the editor's rail is placed by its edge; the harness reads its rectangle).</summary>
    public Control? Panel => FindChild("SymmetryPanel", true, false) as Control;

    /// <summary>
    /// Plan 2068: the width the bar leaves free at its right edge, next to the staging column (the editor's mod row sits there, to the right of the bar).
    /// The bar keeps its width and moves left by it.
    /// </summary>
    public float RightReserve
    {
        get => _rightReserve;
        set
        {
            _rightReserve = Mathf.Max(0f, value);
            if (_host is not null)
                _host.OffsetRight = -UiTheme.Px(UiTheme.Margin * 2f + UiTheme.EditorStagingWidth) - _rightReserve;
        }
    }

    /// <summary>Plan 719: the size of the symmetry group the held part is hovering (2 or more), or null; while set the bar shows it instead of the chosen count (which stays).</summary>
    public Func<int?>? HoveredGroupSize { get; set; }

    /// <summary>Plan 1510: true while the held part hovers a member of a Mirror group: the original places it with Mirror whatever the tool says, so the bar shows Mirror (the tool's own setting stays).</summary>
    public Func<bool>? HoveredGroupForcesMirror { get; set; }

    /// <summary>The method the bar displays: Mirror while the hovered parent forces it, else the tool's.</summary>
    public EditorSymmetryMethod ShownMethod(EditorAssemblyDraft draft) =>
        draft.RadialCount > 1 && HoveredGroupForcesMirror?.Invoke() == true ? EditorSymmetryMethod.Mirror : draft.ToolMethod;

    /// <summary>The count the bar displays: the hovered group's size while placing onto a group, else the draft's chosen count.</summary>
    public int ShownCount(EditorAssemblyDraft draft) =>
        draft.RadialCount > 1 && HoveredGroupSize?.Invoke() is { } n && n >= 2 && Array.IndexOf(EditorSymmetry.CopyCounts, n) >= 0 ? n : draft.RadialCount;

    /// <summary>The state line (the harness reads it).</summary>
    public string StateText => _state?.Text ?? "";

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 2f));
        row.AddChild(UiKit.Text(Txt.Get("#PERI_sym_symmetry"), UiTheme.FontBody, UiTheme.TextDim));
        _method = UiKit.Segmented(new[] { Txt.Get("#PERI_sym_radial"), Txt.Get("#PERI_sym_mirror") }, 0, // Plan 390: the labels are the code's own names: Radial is the ring (a rotation), Mirror the reflected twin.
             i =>
        {
            _draft().ToolMethod = i == 0 ? EditorSymmetryMethod.Radial : EditorSymmetryMethod.Mirror;
            Refresh();
        });
        _method.Name = "Method";
        row.AddChild(_method);
        _count = UiKit.Segmented(CountLabels(), 0, i =>
        {
            _draft().RadialCount = EditorSymmetry.CopyCounts[i];
            Refresh();
        });
        _count.Name = "Count";
        row.AddChild(_count);
        _snap = new Button { Text = Txt.Get("#PERI_sym_snap"), ToggleMode = false, FocusMode = Control.FocusModeEnum.None, Name = "Snap" };
        _snap.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontButton + 2));
        UiKit.WithHotkey(_snap, "editor.toggle_surface_snap");
        _snap.Pressed += () =>
        {
            _draft().ToggleSurfaceSnap();
            Refresh();
        };
        row.AddChild(_snap);
        // Plan 1433: the gizmo's local/absolute axes toggle (F), the original's.
        _axes = new Button { FocusMode = Control.FocusModeEnum.None, Name = "Axes" };
        _axes.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontButton + 2));
        UiKit.WithHotkey(_axes, "editor.toggle_gizmo_axes");
        _axes.Pressed += () =>
        {
            _draft().ToggleGizmoLocalAxes();
            Refresh();
        };
        row.AddChild(_axes);
        _state = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        row.AddChild(_state);

        var panel = UiKit.Panel(row);
        panel.Name = "SymmetryPanel";
        Periapsis.GodotHead.Ui.ModReservedHud.Add(panel); // plan 2069: the editor's bottom bar (symmetry, axes) is a panel a mod window first shown stays off
        panel.MouseFilter = MouseFilterEnum.Stop;
        // Plan 1603: the bar is centred in the space left of the staging column (it was centred on the screen, and its state text ran under the column at 1280 px).
        var host = new HBoxContainer { Name = "SymmetryHost", Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        host.SetAnchorsPreset(LayoutPreset.BottomWide);
        host.GrowVertical = GrowDirection.Begin;
        host.OffsetLeft = UiTheme.Px(UiTheme.Margin);
        host.OffsetRight = -UiTheme.Px(UiTheme.Margin * 2f + UiTheme.EditorStagingWidth) - _rightReserve;
        host.OffsetBottom = -UiTheme.Px(UiTheme.EditorSymmetryBottom);
        host.AddChild(panel);
        _host = host;
        AddChild(host);
        Refresh();
    }

    private static IReadOnlyList<string> CountLabels()
    {
        var labels = new List<string>();
        foreach (var count in EditorSymmetry.CopyCounts)
            labels.Add("x" + count);
        return labels;
    }

    public override void _Process(double delta)
    {
        using var _ = Periapsis.Sim.Diagnostics.FrameProfiler.Begin("ed.symmetry-bar");
        Refresh();
    }

    /// <summary>Brings the buttons and the state line to the draft's tool state.</summary>
    public void Refresh()
    {
        if (_method is null || _count is null || _snap is null || _state is null || _axes is null)
            return;
        var draft = _draft();
        if (_host is not null)
        {
            // Narrow windows: the bar sits against the staging column (it would cover too much of the parts panel centred); wide ones centre it in the free space.
            var wanted = GetViewportRect().Size.X >= 1600f ? BoxContainer.AlignmentMode.Center : BoxContainer.AlignmentMode.End;
            if (_host.Alignment != wanted)
                _host.Alignment = wanted;
        }
        _axes.Text =Txt.Get(draft.GizmoLocalAxes ? "#PERI_sym_axes_local" : "#PERI_sym_axes_absolute");
        _axes.TooltipText = Txt.Get("#PERI_sym_axes_tip");
        var shownMethod = ShownMethod(draft);
        UiKit.SetSegment(_method, shownMethod == EditorSymmetryMethod.Mirror ? 1 : 0);
        UiKit.SetSegment(_count, Math.Max(0, Array.IndexOf(EditorSymmetry.CopyCounts, ShownCount(draft))));
        // Plan 561: Radial is the plane mirror, so only 1x and 2x exist; the other counts are greyed with the reason.
        var reason = Txt.Get("#PERI_sym_radial_limit");
        for (var i = 0; i < _count.GetChildCount(); i++)
        {
            if (_count.GetChild(i) is not Button b || i >= EditorSymmetry.CopyCounts.Length)
                continue;
            var allowed = draft.ToolMethod != EditorSymmetryMethod.Radial || EditorSymmetry.CopyCounts[i] <= EditorAssemblyDraft.MaxSymmetryCount;
            b.Disabled = !allowed;
            b.TooltipText = allowed ? "" : reason;
        }
        UiKit.SetButtonLook(_snap, draft.SurfaceSnap ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
        var about = Txt.Get(shownMethod == EditorSymmetryMethod.Mirror ? "#PERI_sym_about_mirror" : "#PERI_sym_about_radial");
        var word = Txt.Get(shownMethod == EditorSymmetryMethod.Mirror ? "#PERI_sym_mirror" : "#PERI_sym_radial");
        var snap8 = draft.SurfaceSnap ? ", " + Txt.Get("#PERI_sym_snap_8") : "";
        var shown = ShownCount(draft);
        _state.Text = shown <= 1
            ? "x1" + snap8
            : Txt.Get("#PERI_sym_state", word, shown.ToString(System.Globalization.CultureInfo.InvariantCulture), about + snap8);
    }

    /// <summary>The method button row (the harness presses its buttons).</summary>
    public HBoxContainer? MethodRow => _method;

    /// <summary>The count button row.</summary>
    public HBoxContainer? CountRow => _count;

    /// <summary>The snap button.</summary>
    public Button? SnapButton => _snap;

    /// <summary>The gizmo local/absolute axes button.</summary>
    public Button? AxesButton => _axes;
}
