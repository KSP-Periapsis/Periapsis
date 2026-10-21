// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Robotics;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The timeline of the KAL window (plan 459, robotics step 7): one lane per track with its key frames as diamonds on a shared time ruler, the track's value drawn as a faint curve behind them, and the play head as a
/// vertical line. A press on a diamond selects it and a drag moves it in time; a double click on a lane adds a key frame there; a press on the ruler moves the play head. It draws and reports: what an edit does to the
/// program is <see cref="KalEdit"/>'s, called by the window through the delegates.
/// </summary>
public sealed partial class KalTimeline : Control
{
    /// <summary>Unscaled width of the track-name column.</summary>
    public const float LabelWidth = 210f;

    /// <summary>Unscaled height of one lane and of the ruler.</summary>
    public const float LaneHeight = 30f, RulerHeight = 22f;

    /// <summary>The shortest span the ruler shows, seconds (an empty program still has a ruler).</summary>
    public const double MinSpan = 1.0;

    private KalProgram _program = KalProgram.Empty;
    private IReadOnlyList<string> _labels = Array.Empty<string>();
    private IReadOnlyList<(double Min, double Max)> _ranges = Array.Empty<(double, double)>();
    private double _playHead;
    private int _dragTrack = -1;
    private int _dragKey = -1;

    /// <summary>The track and key frame selected (-1: none).</summary>
    public int SelectedTrack { get; private set; } = -1;

    public int SelectedKey { get; private set; } = -1;

    /// <summary>Raised when the selection changed (a press on a diamond or a lane).</summary>
    public event Action? SelectionChanged;

    /// <summary>The window's answer to a drag: move key <c>key</c> of track <c>track</c> to a time; returns the key's index after the keys were put in order again.</summary>
    public Func<int, int, double, int>? MoveKey { get; set; }

    /// <summary>A double click on a lane: add a key frame on track <c>track</c> at a time.</summary>
    public Action<int, double>? AddKeyAt { get; set; }

    /// <summary>A press on the ruler: move the play head to a time.</summary>
    public Action<double>? SeekTo { get; set; }

    /// <summary>Seconds the ruler shows from its left edge to its right edge.</summary>
    public double Span => System.Math.Max(MinSpan, _program.Duration) * 1.04;

    /// <summary>The window's lane count.</summary>
    public int LaneCount => _program.Tracks.Count;

    public KalTimeline()
    {
        Name = "Timeline";
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
    }

    /// <summary>Shows <paramref name="program"/>: lane names, the value range of each lane (for the curve) and the play head.</summary>
    public void SetProgram(KalProgram program, IReadOnlyList<string> labels, IReadOnlyList<(double Min, double Max)> ranges, double playHead)
    {
        _program = program;
        _labels = labels;
        _ranges = ranges;
        _playHead = playHead;
        if (SelectedTrack >= program.Tracks.Count || (SelectedTrack >= 0 && SelectedKey >= program.Tracks[SelectedTrack].Keys.Count))
        {
            SelectedKey = -1;
            if (SelectedTrack >= program.Tracks.Count)
                SelectedTrack = -1;
        }
        CustomMinimumSize = new Vector2(0, UiTheme.Px(RulerHeight + LaneHeight * System.Math.Max(2, program.Tracks.Count)));
        QueueRedraw();
    }

    /// <summary>Moves the play head line.</summary>
    public void SetPlayHead(double playHead)
    {
        if (System.Math.Abs(playHead - _playHead) < 1e-9)
            return;
        _playHead = playHead;
        QueueRedraw();
    }

    /// <summary>Selects a key frame (or a whole lane with <paramref name="key"/> -1).</summary>
    public void Select(int track, int key)
    {
        SelectedTrack = track;
        SelectedKey = key;
        QueueRedraw();
        SelectionChanged?.Invoke();
    }

    /// <summary>The x of a time in this control, pixels.</summary>
    public float XOf(double time)
    {
        var left = UiTheme.Px(LabelWidth);
        return (float)(left + time / Span * (Size.X - left - UiTheme.Px(8f)));
    }

    /// <summary>The time at an x in this control, seconds, not below 0.</summary>
    public double TimeAt(double x)
    {
        var left = UiTheme.Px(LabelWidth);
        return System.Math.Max(0.0, (x - left) / (Size.X - left - UiTheme.Px(8f)) * Span);
    }

    /// <summary>The y of the middle of a lane.</summary>
    public float LaneCentre(int track) => UiTheme.Px(RulerHeight) + UiTheme.Px(LaneHeight) * (track + 0.5f);

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        var small = UiTheme.PxI(UiTheme.FontCaption);
        var left = UiTheme.Px(LabelWidth);
        var ruler = UiTheme.Px(RulerHeight);
        var lane = UiTheme.Px(LaneHeight);
        DrawRect(new Rect2(left, 0, Size.X - left, Size.Y), new Color(UiTheme.ControlBg, 0.6f));
        // Ruler ticks: a round step so about eight labels show.
        var step = RoundStep(Span / 8.0);
        for (var t = 0.0; t <= Span; t += step)
        {
            var x = XOf(t);
            DrawLine(new Vector2(x, ruler - UiTheme.Px(6f)), new Vector2(x, Size.Y), UiTheme.Divider, 1f);
            DrawString(font, new Vector2(x + UiTheme.Px(3f), ruler - UiTheme.Px(7f)), t.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " s", HorizontalAlignment.Left, -1, small, UiTheme.TextDim);
        }
        for (var i = 0; i < _program.Tracks.Count; i++)
        {
            var track = _program.Tracks[i];
            var top = ruler + lane * i;
            if (i == SelectedTrack)
                DrawRect(new Rect2(0, top, Size.X, lane), new Color(UiTheme.Accent, 0.12f));
            DrawLine(new Vector2(0, top + lane), new Vector2(Size.X, top + lane), UiTheme.Divider, 1f);
            var label = i < _labels.Count ? _labels[i] : track.PartId + ": " + track.Field;
            DrawString(font, new Vector2(UiTheme.Px(6f), top + lane * 0.62f), label, HorizontalAlignment.Left, left - UiTheme.Px(10f), small, i == SelectedTrack ? UiTheme.Text : UiTheme.TextDim);
            // The value curve: sampled across the span, scaled into the lane.
            var (min, max) = i < _ranges.Count ? _ranges[i] : (0.0, 1.0);
            var range = System.Math.Max(1e-9, max - min);
            var points = new List<Vector2>();
            const int samples = 64;
            for (var s = 0; s <= samples; s++)
            {
                var time = Span * s / samples;
                if (KalPlayback.Evaluate(track, time) is not { } value)
                    continue;
                var norm = System.Math.Clamp((value - min) / range, 0.0, 1.0);
                points.Add(new Vector2(XOf(time), top + lane - UiTheme.Px(4f) - (float)norm * (lane - UiTheme.Px(8f))));
            }
            if (points.Count > 1)
                DrawPolyline(points.ToArray(), new Color(UiTheme.Accent, 0.35f), 1.5f, true);
            for (var k = 0; k < track.Keys.Count; k++)
            {
                var c = new Vector2(XOf(track.Keys[k].Time), top + lane * 0.5f);
                var half = UiTheme.Px(k == SelectedKey && i == SelectedTrack ? 7.5f : 6f);
                var colour = i == SelectedTrack && k == SelectedKey ? UiTheme.Reticle : UiTheme.Accent;
                DrawColoredPolygon(new[] { c + new Vector2(0, -half), c + new Vector2(half, 0), c + new Vector2(0, half), c + new Vector2(-half, 0) }, colour);
            }
        }
        var head = XOf(_playHead);
        DrawLine(new Vector2(head, 0), new Vector2(head, Size.Y), UiTheme.Warning, UiTheme.Px(2f));
    }

    private static double RoundStep(double raw)
    {
        if (raw <= 0)
            return 1.0;
        var magnitude = System.Math.Pow(10, System.Math.Floor(System.Math.Log10(raw)));
        var n = raw / magnitude;
        return (n <= 1 ? 1 : n <= 2 ? 2 : n <= 5 ? 5 : 10) * magnitude;
    }

    private bool Hit(Vector2 at, out int track, out int key)
    {
        track = key = -1;
        var ruler = UiTheme.Px(RulerHeight);
        var lane = UiTheme.Px(LaneHeight);
        if (at.Y < ruler)
            return false;
        track = (int)((at.Y - ruler) / lane);
        if (track < 0 || track >= _program.Tracks.Count)
        {
            track = -1;
            return false;
        }
        var reach = UiTheme.Px(9f);
        var best = double.MaxValue;
        var keys = _program.Tracks[track].Keys;
        for (var k = 0; k < keys.Count; k++)
        {
            var d = System.Math.Abs(XOf(keys[k].Time) - at.X);
            if (d <= reach && d < best)
            {
                best = d;
                key = k;
            }
        }
        return key >= 0;
    }

    public override void _GuiInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } press:
                if (press.Pressed)
                {
                    if (press.Position.Y < UiTheme.Px(RulerHeight))
                    {
                        SeekTo?.Invoke(TimeAt(press.Position.X));
                        return;
                    }
                    if (Hit(press.Position, out var track, out var key))
                    {
                        Select(track, key);
                        _dragTrack = track;
                        _dragKey = key;
                    }
                    else
                    {
                        var lane = (int)((press.Position.Y - UiTheme.Px(RulerHeight)) / UiTheme.Px(LaneHeight));
                        if (lane >= 0 && lane < _program.Tracks.Count)
                        {
                            if (press.DoubleClick && press.Position.X > UiTheme.Px(LabelWidth))
                                AddKeyAt?.Invoke(lane, TimeAt(press.Position.X));
                            else
                                Select(lane, -1);
                        }
                    }
                }
                else
                {
                    _dragTrack = _dragKey = -1;
                }
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when _dragKey >= 0 && MoveKey is not null:
                var index = MoveKey(_dragTrack, _dragKey, TimeAt(motion.Position.X));
                _dragKey = index >= 0 ? index : _dragKey;
                SelectedKey = _dragKey;
                AcceptEvent();
                break;
        }
    }
}
