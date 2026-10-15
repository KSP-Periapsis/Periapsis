// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The short on-screen messages (plan 268), the counterpart of the Unity <c>FlightMessage</c>: one kit pill at the top left that shows a text for
/// <see cref="HudText.MessageSeconds"/>, then fades out over <see cref="UiTheme.ToastFadeSeconds"/> and goes. A new message replaces the one on screen
/// (the Unity toast row has one key and does the same). The texts come from the shared rules (<see cref="HudText"/>, <see cref="FlightMessageFeed"/>);
/// time is counted by <see cref="Tick"/>, so a harness with a fixed step and a player with real frames both get the same duration.
/// </summary>
public sealed partial class FlightMessages : Control
{
    private readonly PanelContainer _pill;
    private readonly Label _label;
    private double _remaining;
    private double _fade;

    public FlightMessages()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _label = UiKit.Text("", UiTheme.FontBody, UiTheme.Text);
        _label.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ToastWidth - 2f * UiTheme.PanelPadding), 0);
        _pill = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _pill.AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        _pill.AddChild(_label);
        AddChild(_pill);
    }

    /// <summary>The text on screen, or null when no message is shown.</summary>
    public string? Current => _pill.Visible ? _label.Text : null;

    /// <summary>The pill's opacity: 1 while the text is held, falling to 0 over the fade.</summary>
    public double Alpha => _pill.Visible ? _pill.Modulate.A : 0.0;

    /// <summary>Seconds the current message is still held at full opacity (0 while it fades or when none is shown).</summary>
    public double Remaining => _pill.Visible ? _remaining : 0.0;

    /// <summary>Shows a message, replacing the one on screen, for <paramref name="seconds"/> before the fade.</summary>
    public void Show(string text, Color? color = null, double seconds = HudText.MessageSeconds)
    {
        _label.Text = text;
        _label.AddThemeColorOverride("font_color", color ?? UiTheme.Text);
        _remaining = seconds;
        _fade = UiTheme.ToastFadeSeconds;
        _pill.Modulate = UiTheme.NoModulate;
        _pill.Visible = true;
    }

    /// <summary>Counts <paramref name="deltaSeconds"/> of time: holds, then fades, then hides.</summary>
    public void Tick(double deltaSeconds)
    {
        if (!_pill.Visible)
            return;
        if (_remaining > 0)
        {
            _remaining = System.Math.Max(0.0, _remaining - deltaSeconds);
            return;
        }
        _fade -= deltaSeconds;
        if (_fade <= 0)
        {
            _pill.Visible = false;
            return;
        }
        _pill.Modulate = new Color(1f, 1f, 1f, (float)(_fade / UiTheme.ToastFadeSeconds));
    }
}
