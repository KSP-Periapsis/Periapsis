// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Sim.CommNet;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The signal indicator of the flight HUD (plan 429, commnet step 07): a kit pill with rising bars and one line of text, hidden while the network is off. Connected, the lit bars and the
/// percentage are tinted by the strength band; with no connection the bars are dark and the line says "No Signal" (a crewed vessel), "Partial Control" or "No Signal (no control)", all in the
/// install's own words (<see cref="CommNetTexts"/>). The tooltip lists the path home and the control state. Everything shown is <see cref="CommNetHudState"/>.
/// </summary>
public sealed partial class SignalIndicator : Control
{
    private readonly CommNetTexts _texts;
    private readonly PanelContainer _pill;
    private readonly BarsControl _bars;
    private readonly Label _label;
    private CommNetHudState _state = CommNetHudState.Off;

    public SignalIndicator(CommNetTexts texts)
    {
        _texts = texts;
        MouseFilter = MouseFilterEnum.Ignore;
        Name = "SignalIndicator";
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _bars = new BarsControl { MouseFilter = MouseFilterEnum.Ignore };
        _label = UiKit.Text("", UiTheme.FontBody, UiTheme.Text);
        _label.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(_bars);
        row.AddChild(_label);
        _pill = new PanelContainer { MouseFilter = MouseFilterEnum.Pass, Visible = false };
        _pill.AddChild(row);
        _pill.AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        AddChild(_pill);
    }

    /// <summary>The state now shown.</summary>
    public CommNetHudState State => _state;

    /// <summary>True while the pill is drawn (the network is on and a craft is controlled).</summary>
    public bool Shown => _pill.Visible;

    /// <summary>The line's text (empty while hidden).</summary>
    public string Text => _pill.Visible ? _label.Text : "";

    /// <summary>The number of lit bars shown.</summary>
    public int LitBars => _pill.Visible ? _bars.Lit : 0;

    /// <summary>The tooltip text.</summary>
    public string Tooltip => _pill.TooltipText;

    /// <summary>The screen rectangle the pill occupies now (empty while hidden).</summary>
    public Rect2 PillRect => _pill.Visible ? new Rect2(_pill.GlobalPosition, _pill.Size) : new Rect2();

    /// <summary>The size of the pill (zero while hidden), for placing it: its minimum size, which is what it takes once laid out.</summary>
    public Vector2 PillSize => _pill.Visible ? _pill.GetCombinedMinimumSize() : Vector2.Zero;

    /// <summary>Shows <paramref name="state"/>. Returns true when the pill's size may have changed (the host places it again).</summary>
    public bool Set(CommNetHudState state)
    {
        var wasShown = _pill.Visible;
        var oldText = _label.Text;
        _state = state;
        _pill.Visible = state.Enabled;
        if (!state.Enabled)
            return wasShown;
        var band = SignalDisplay.Band(state.Strength);
        var tint = !state.Connected ? (state.Control == ControlState.Full ? UiTheme.TextDim : UiTheme.Danger) : UiTheme.NetBand(band);
        _label.Text = _texts.Line(state.Connected, state.Strength, state.Control);
        _label.AddThemeColorOverride("font_color", tint);
        _bars.Set(state.Bars, state.BarCount, tint);
        _pill.TooltipText = (state.Connected ? _texts.SignalStrength(state.Strength) : _texts.Get(CommNetTexts.NotConnectedKey)) + "\n" + state.Summary
            + (state.PathText.Length > 0 ? "\n" + state.PathText : "")
            + (state.Control == ControlState.Full ? "" : "\n" + (state.Control == ControlState.None ? _texts.Get(CommNetTexts.NoSignalNoControlKey) : _texts.Get(CommNetTexts.PartialControlKey)));
        return !wasShown || oldText != _label.Text;
    }

    /// <summary>The rising bars: <c>count</c> of them, the first <c>lit</c> in the tint, the rest dark.</summary>
    private sealed partial class BarsControl : Control
    {
        private int _lit;
        private int _count = 4;
        private Color _tint = UiTheme.NetStrong;

        public int Lit => _lit;

        public void Set(int lit, int count, Color tint)
        {
            if (lit == _lit && count == _count && tint == _tint)
                return;
            _lit = lit;
            _count = System.Math.Max(1, count);
            _tint = tint;
            CustomMinimumSize = new Vector2(_count * UiTheme.Px(UiTheme.SignalBarWidth) + (_count - 1) * UiTheme.Px(UiTheme.SignalBarGap), UiTheme.Px(UiTheme.SignalBarMaxHeight));
            QueueRedraw();
        }

        public override void _Draw()
        {
            var width = UiTheme.Px(UiTheme.SignalBarWidth);
            var gap = UiTheme.Px(UiTheme.SignalBarGap);
            var minHeight = UiTheme.Px(UiTheme.SignalBarMinHeight);
            var maxHeight = UiTheme.Px(UiTheme.SignalBarMaxHeight);
            for (var i = 0; i < _count; i++)
            {
                var height = _count == 1 ? maxHeight : minHeight + (maxHeight - minHeight) * i / (_count - 1);
                var rect = new Rect2(i * (width + gap), Size.Y - height, width, height);
                DrawRect(rect, i < _lit ? _tint : UiTheme.GaugeTrack);
            }
        }
    }
}
