// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The burn readout (plan 270, reworked in plan 321), right of the navball under the vertical-velocity readout: the lines the shared <see cref="BurnBarModel"/> writes (the short and
/// staging cues, then the countdown to the burn start with the burn time, <c>T-1:05.0 (12.3s)</c>, or the burn's progress, <c>BURN 12.3s</c>, <c>120 / 500 m/s</c>, once it is under way).
/// Visible while a node is selected. The timing is also drawn as the burn-timer arc on the navball's right bezel (<see cref="NavballView.SetBurnArc"/>); the vertical band bar of plan 270 is gone.
/// </summary>
public sealed partial class BurnBar : Control
{
    private readonly BurnBarModel _model = new();
    private readonly VBoxContainer _lines;
    private readonly List<Label> _labels = new();

    public BurnBar()
    {
        Name = "BurnBar";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        var width = UiTheme.Px(UiTheme.BurnBarTextWidth);
        CustomMinimumSize = new Vector2(width, UiTheme.Px(UiTheme.BurnBarHeight + UiTheme.BurnStripGap + UiTheme.BurnStripHeight));
        Size = CustomMinimumSize;
        _lines = new VBoxContainer
        {
            MouseFilter = MouseFilterEnum.Ignore,
            Alignment = BoxContainer.AlignmentMode.Begin,
            Position = Vector2.Zero,
            Size = new Vector2(UiTheme.Px(UiTheme.BurnBarTextWidth), UiTheme.Px(UiTheme.BurnBarHeight)),
        };
        AddChild(_lines);
    }

    /// <summary>The model as of the last <see cref="Refresh"/> (the harness reads the bands and lines).</summary>
    public BurnBarModel Model => _model;

    /// <summary>
    /// Plan 385: the stacked strip under the lines, one segment per stage in its own colour (the harness reads the rectangles). Plan 416: in burn order, the stage that fires next leftmost, the strip
    /// anchored at its right end (<see cref="BurnBandLayout.Strip"/>).
    /// </summary>
    public IReadOnlyList<(int Stage, Rect2 Rect)> StripSegments()
    {
        var list = new List<(int, Rect2)>();
        var width = UiTheme.Px(UiTheme.BurnBarTextWidth);
        var top = UiTheme.Px(UiTheme.BurnBarHeight + UiTheme.BurnStripGap);
        var height = UiTheme.Px(UiTheme.BurnStripHeight);
        foreach (var span in BurnBandLayout.Strip(_model.Bands))
            list.Add((span.Stage, new Rect2(width * (float)span.From, top, width * (float)(span.To - span.From), height)));
        return list;
    }

    public override void _Draw()
    {
        if (!_model.Visible)
            return;
        var width = UiTheme.Px(UiTheme.BurnBarTextWidth);
        var top = UiTheme.Px(UiTheme.BurnBarHeight + UiTheme.BurnStripGap);
        var height = UiTheme.Px(UiTheme.BurnStripHeight);
        DrawRect(new Rect2(0f, top, width, height), UiTheme.GaugeTrack);
        foreach (var (stage, rect) in StripSegments())
            DrawRect(rect, UiTheme.BurnStageColour(stage));
    }

    /// <summary>The text of each line shown now, top to bottom.</summary>
    public IReadOnlyList<string> LineTexts
    {
        get
        {
            var list = new List<string>();
            foreach (var label in _labels)
            {
                if (label.Visible)
                    list.Add(label.Text);
            }
            return list;
        }
    }

    /// <summary>Updates the bar from one HUD snapshot.</summary>
    public void Refresh(in FlightHudSnapshot snapshot)
    {
        _model.Update(snapshot);
        Visible = _model.Visible;
        QueueRedraw();
        if (!_model.Visible)
            return;
        var lines = _model.Lines;
        while (_labels.Count < lines.Count)
        {
            var label = UiKit.Text("", UiTheme.FontChip, UiTheme.Text);
            label.HorizontalAlignment = HorizontalAlignment.Left;
            _lines.AddChild(label);
            _labels.Add(label);
        }
        for (var i = 0; i < _labels.Count; i++)
        {
            if (i >= lines.Count)
            {
                _labels[i].Visible = false;
                continue;
            }
            _labels[i].Visible = true;
            _labels[i].Text = lines[i].Text;
            _labels[i].AddThemeColorOverride("font_color", lines[i].Tone switch
            {
                BurnBarTone.Short => UiTheme.BurnShort,
                BurnBarTone.Staging => UiTheme.BurnLater,
                _ => UiTheme.Accent,
            });
        }
    }
}
