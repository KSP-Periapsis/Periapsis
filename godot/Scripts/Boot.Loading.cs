// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Txt = Periapsis.Data.Localization.OwnText;
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 420: the long transitions inside a running game (opening a building's editor, launching a craft, going back to the space centre) behind the loading screen. The work is not done in the
/// frame of the click: the screen is drawn first, the work runs a frame later, and the screen stays until the new scene has been drawn and has settled (<see cref="TransitionReady"/>), with the
/// sim and the keys held meanwhile. In a scripted run, or with <c>PERIAPSIS_LOADING=off</c>, the work runs at once as before; the load timeline is kept in both.
/// </summary>
public partial class Boot
{
    /// <summary>Set by the boot flow: whether a player's transitions show the loading screen (false in a scripted run).</summary>
    public bool LoadingEnabled { get; set; }

    private LoadingScreen? _transitionScreen;
    private bool _transitionWatch;
    private Func<bool>? _transitionReady;
    private int _transitionFrames;
    private double _transitionSeconds;
    private bool _transitionBusy;
    private Func<(double Fraction, string Text)>? _transitionProgress;
    private int _transitionReadyFrames;

    /// <summary>True from a transition's request until its scene is ready (a second click on a building is ignored meanwhile).</summary>
    public bool TransitionBusy => _transitionBusy;

    /// <summary>The Space Centre button, as a player presses it (the game is saved and the hub shown; the work is a few milliseconds, so no loading screen; the harness uses it).</summary>
    public void RequestSpaceCentre() => ReturnToHub();

    /// <summary>The per-frame budget of the space centre's build while the loading screen is up, ms (a frame of that length still lets the screen redraw several times a second).</summary>
    public const double LoadBudgetMilliseconds = 40.0;

    /// <summary>Longest a transition may keep the screen up, seconds.</summary>
    public const double TransitionTimeoutSeconds = 40.0;

    /// <summary>
    /// Runs <paramref name="work"/> as the transition called <paramref name="title"/>, announcing it as <paramref name="step"/>; <paramref name="ready"/> says when the result may be shown
    /// (after at least three frames; null: the three frames alone). Returns false, and does nothing, while another transition is running.
    /// </summary>
    private bool BeginTransition(string title, string step, Action work, Func<bool>? ready = null, Func<(double Fraction, string Text)>? progress = null)
    {
        _transitionProgress = progress;
        _transitionReadyFrames = 0;
        if (!LoadingEnabled && (_transitionBusy || !_loadComplete || _watchReady))
        {
            // A scripted run presses faster than a player: the work is never refused or put off, it just goes untimed.
            work();
            return true;
        }
        if (_transitionBusy || !_loadComplete || _watchReady)
            return false;
        _transitionReady = ready;
        _transitionFrames = 0;
        _transitionSeconds = 0;
        if (LoadingEnabled)
        {
            _transitionBusy = true;
            _transitionScreen = LoadingScreen.Begin(this, title, LoadingScreen.DimOpaque);
            _loadingHold = true;
            _transitionScreen.Drive(TransitionSteps(step, work), () => _transitionWatch = true);
        }
        else
        {
            LoadTimeline.Start(title);
            LoadTimeline.Step(step);
            work();
            _transitionBusy = true;
            _transitionWatch = true;
        }
        return true;
    }

    private System.Collections.Generic.IEnumerable<LoadStep> TransitionSteps(string step, Action work)
    {
        yield return new LoadStep(0.10, step, 0.90);
        RunTransitionWork(work);
    }

    private static void RunTransitionWork(Action work)
    {
        try
        {
            work();
        }
        catch (Exception ex)
        {
            GD.PushError($"[Periapsis.Godot] a transition failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>One frame of a finished transition's wait: when the new scene is ready the screen, the hold and the timeline are closed.</summary>
    private void WatchTransition(double delta)
    {
        _transitionFrames++;
        _transitionSeconds += delta;
        var timedOut = _transitionSeconds > TransitionTimeoutSeconds;
        var ready = _transitionFrames >= 3 && (_transitionReady?.Invoke() ?? true);
        // Plan 486: ready for two frames in a row (one frame drawn with everything in place under the screen), and the bar has reached its end before the screen goes.
        _transitionReadyFrames = ready ? _transitionReadyFrames + 1 : 0;
        if (_transitionProgress is not null)
        {
            var (fraction, text) = _transitionProgress();
            _transitionScreen?.Report(0.10 + 0.88 * fraction, text, 0.99);
        }
        if (ready && _transitionReadyFrames >= 2)
            _transitionScreen?.Report(1.0, Txt.Get("#PERI_ed_ready"));
        var barDone = _transitionScreen is null || _transitionScreen.ShownFraction >= 0.99;
        if ((!ready || _transitionReadyFrames < 2 || !barDone) && !timedOut)
        {
            if (_transitionProgress is null)
                _transitionScreen?.Report(0.90 + 0.05 * Math.Min(1.0, _transitionFrames / 60.0), Txt.Get("#PERI_boot_starting"), 0.99);
            return;
        }
        if (timedOut && !ready)
            GD.PushWarning($"[Periapsis.Godot] the transition '{LoadTimeline.Title}' did not settle in {TransitionTimeoutSeconds:0} s; the loading screen goes anyway");
        _transitionWatch = false;
        _transitionBusy = false;
        _transitionReady = null;
        if (_transitionScreen is not null)
        {
            _transitionScreen.Finish();
            _transitionScreen = null;
            _loadingHold = false;
        }
        LoadTimeline.Complete();
    }

    /// <summary>Whether the pad's collision is attached and the craft may be shown standing on it (a launch is ready then).</summary>
    private bool LaunchSettled() =>
        _session is null || !_session.SpawnedOnPad || _session.FacilityCollisionReady || _facilitySource is null || _siteTried && _siteNodes is null;
}
