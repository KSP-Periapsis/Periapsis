// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The measurements of the harness scenario <c>messages</c> (plan 268), run with a craft that has no landing legs or gear (<c>Ships/VAB/Ariane 5.craft</c>
/// on the pad): the gear key (G, sent through <see cref="FlightInput"/> like the keyboard's) is refused by the session ("no landing legs") and the
/// message "Gear: no landing legs" is shown (a gear toggle that works is silent, as in the Unity head). Every frame the message on screen and its opacity are recorded. Held to
/// by hand: the text is the one written out here, it appears in the frame of the key press, it is fully opaque for
/// <see cref="HudText.MessageSeconds"/> (2 s, within 0.05), it is gone after the fade (<see cref="UiTheme.ToastFadeSeconds"/>, 2.5 s in all, within 0.05),
/// and no other message was said meanwhile.
/// </summary>
public sealed class MessagesCheck
{
    public const double PressAtSeconds = 1.0;
    public const double EndAfterPressSeconds = 4.0;
    private const double Tolerance = 0.05;
    /// <summary>The text the refusal must produce, written out by hand: "Gear: " and the sim's own refusal for a craft without legs, "no landing legs".</summary>
    public static string ExpectedText => Periapsis.Data.Localization.OwnText.Get("#PERI_ag_msg_no_legs");

    private readonly Hud _hud;
    private readonly FlightInput _input;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private bool _pressed;
    private double _pressTime = double.NaN;
    private double? _firstSeen, _lastSeen, _lastOpaque;
    private readonly HashSet<string> _texts = new();
    private bool _shot;
    private bool _done;
    private double? _alphaAtHold, _alphaAtFade;

    /// <summary>True when a measured value is outside its tolerance (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public MessagesCheck(Hud hud, FlightInput input, Action finish, Action<string> saveShot, string outDir)
    {
        _hud = hud;
        _input = input;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    /// <summary>Presses G once, at <see cref="PressAtSeconds"/>, through the same input path the keyboard takes.</summary>
    public void DriveBeforeStep(double t)
    {
        if (_pressed || t < PressAtSeconds - 1e-9)
            return;
        _pressed = true;
        _pressTime = t;
        _input.Apply(new FlightKeyState { Gear = true }, Harness.FixedStepSeconds);
    }

    /// <summary>Records the message on screen after the HUD was refreshed for this step.</summary>
    public void Sample(double t)
    {
        if (_done || !_pressed || _hud.Messages is not { } messages)
            return;
        var text = messages.Current;
        if (text is not null)
        {
            _texts.Add(text);
            _firstSeen ??= t;
            _lastSeen = t;
            if (messages.Alpha > 0.999)
                _lastOpaque = t;
            if (!_shot && t - _pressTime >= 0.5)
            {
                _shot = true;
                _saveShot(System.IO.Path.Combine(_outDir, "messages-gear.png"));
            }
        }
        if (_alphaAtHold is null && t - _pressTime >= 1.9)
            _alphaAtHold = messages.Alpha;
        if (_alphaAtFade is null && t - _pressTime >= 2.25)
            _alphaAtFade = messages.Alpha;
        if (t - _pressTime >= EndAfterPressSeconds)
        {
            _done = true;
            _finish();
        }
    }

    /// <summary>The report object for the JSON.</summary>
    public object Report()
    {
        var first = _firstSeen - _pressTime;
        var held = _lastOpaque - _firstSeen;
        var visible = _lastSeen - _firstSeen;
        var textOk = _texts.Count == 1 && _texts.Contains(ExpectedText);
        // The first sample is the step after the press, one step (1/60 s) later at the most.
        var appearsOk = first is { } f && f <= 2 * Harness.FixedStepSeconds + 1e-9;
        var heldOk = held is { } h && Math.Abs(h - HudText.MessageSeconds) < Tolerance;
        var visibleOk = visible is { } v && Math.Abs(v - (HudText.MessageSeconds + UiTheme.ToastFadeSeconds)) < Tolerance;
        var fadeOk = _alphaAtHold is { } a1 && a1 > 0.999 && _alphaAtFade is { } a2 && a2 is > 0.0 and < 0.999;
        var goneOk = _hud.Messages?.Current is null;
        var pass = textOk && appearsOk && heldOk && visibleOk && fadeOk && goneOk && _done;
        Failed |= !pass;
        return new Dictionary<string, object?>
        {
            ["expectedText"] = ExpectedText,
            ["textsSeen"] = new List<string>(_texts),
            ["secondsFromKeyToMessage"] = first is { } x ? Math.Round(x, 4) : null,
            ["secondsFullyOpaque"] = held is { } y ? Math.Round(y, 4) : null,
            ["secondsVisible"] = visible is { } z ? Math.Round(z, 4) : null,
            ["alphaAt1.9s"] = _alphaAtHold is { } p ? Math.Round(p, 4) : null,
            ["alphaAt2.25s"] = _alphaAtFade is { } q ? Math.Round(q, 4) : null,
            ["goneAtEnd"] = goneOk,
            ["toleranceSeconds"] = Tolerance,
            ["pass"] = pass,
        };
    }
}
