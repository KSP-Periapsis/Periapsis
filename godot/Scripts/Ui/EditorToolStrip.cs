// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Craft;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The vessel editor's tool strip (plan 276), the counterpart of the Unity <c>EditorToolStrip</c>: Place (pick parts off the craft and put them back), Move and Rotate (select a part and drag
/// the offset gizmo's arrows or rings). It shows and sets the draft's own <see cref="EditorAssemblyDraft.HangarTool"/>, so the shared rules and the gizmo read one state.
/// </summary>
public sealed partial class EditorToolStrip : Control
{
    private static readonly EditorHangarTool[] Tools = { EditorHangarTool.Place, EditorHangarTool.Move, EditorHangarTool.Rotate };

    private readonly Func<EditorAssemblyDraft> _draft;
    private HBoxContainer? _row;

    public EditorToolStrip(Func<EditorAssemblyDraft> draft) => _draft = draft;

    /// <summary>Raised after the user chose a tool (the draft's tool is already set).</summary>
    public event Action<EditorHangarTool>? ToolChosen;

    /// <summary>The segmented row of buttons (the harness presses its buttons).</summary>
    public HBoxContainer? Row => _row;

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _row = UiKit.Segmented(new[] { "Place", "Move", "Rotate" }, 0, i => Choose(Tools[i]));
        _row.Name = "Tools";
        var panel = UiKit.Panel(_row);
        panel.Name = "ToolStripPanel";
        panel.MouseFilter = MouseFilterEnum.Stop;
        panel.SetAnchorsPreset(LayoutPreset.CenterTop);
        panel.GrowHorizontal = GrowDirection.Both;
        panel.OffsetTop = UiTheme.Px(UiTheme.EditorToolStripTop);
        AddChild(panel);
        Refresh();
    }

    /// <summary>Sets the tool as a click on its button does.</summary>
    public void Choose(EditorHangarTool tool)
    {
        _draft().HangarTool = tool;
        Refresh();
        ToolChosen?.Invoke(tool);
    }

    public override void _Process(double delta) => Refresh();

    /// <summary>Brings the buttons to the draft's tool.</summary>
    public void Refresh()
    {
        if (_row is null)
            return;
        UiKit.SetSegment(_row, Math.Max(0, Array.IndexOf(Tools, _draft().HangarTool)));
    }
}
