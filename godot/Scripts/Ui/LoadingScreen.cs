// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// One announcement of a staged load (plan 420): how far along it is, from 0 to 1, and what it is doing now. A staged load is an iterator that yields a step, <b>then does the work the step
/// names</b> the next time it is advanced, so the screen has drawn the words before the work starts. <see cref="Wait"/> (a null text) says "still on the same step, ask me next frame", which
/// a step that waits for a worker thread yields until its task is done.
/// </summary>
/// <param name="Fraction">Progress when the step starts, 0 to 1.</param>
/// <param name="Text">What is happening ("Reading the save"), or null to keep the step already shown.</param>
/// <param name="Ceiling">How far the bar may creep while the step runs (a worker step has no finer progress to report); by default the step's own <paramref name="Fraction"/>.</param>
public readonly record struct LoadStep(double Fraction, string? Text, double? Ceiling = null)
{
    /// <summary>The step has not finished: advance again next frame.</summary>
    public static LoadStep Wait => new(-1, null);
}

/// <summary>
/// The loading screen (plan 420): a progress bar, the step being done and the title ("Loading Moon Base"), over the menu's planet scene (or a plain dark backdrop when the menu has none), shown
/// from the moment a long transition is asked for until the scene is ready to use, so the window never sits frozen without a word. It is a <see cref="CanvasLayer"/> above every other screen
/// that swallows the mouse. <see cref="Report"/> sets the words and the bar; <see cref="Drive"/> runs a staged load one step a frame (the screen draws between steps); <see cref="Finish"/> takes
/// it away. The bar eases toward its target rather than jumping, and creeps toward the step's ceiling while a worker thread has the step.
/// </summary>
public sealed partial class LoadingScreen : CanvasLayer
{
    /// <summary>The canvas layer: above the menu (10), the flight HUD and the modal layer.</summary>
    public const int LayerIndex = 90;

    /// <summary>Frames the screen is drawn before the first step of work runs (so the player sees it, not a frozen menu).</summary>
    public const int FramesBeforeWork = 2;

    /// <summary>How much of the scene under the screen is dimmed away: all of it (a plain dark backdrop), a little (the menu's planet scene is the backdrop and the screen is the only thing over it), most of it (the running game's own scene).</summary>
    public const float DimOpaque = 1.0f, DimOverBackdrop = 0.38f, DimOverScene = 0.72f;

    private readonly string _title;
    private readonly float _dim;
    private Control _root = null!;
    private ColorRect? _back;
    private Label _titleLabel = null!;
    private Label _stepLabel = null!;
    private Label _percentLabel = null!;
    private ProgressBar _bar = null!;
    private double _target;
    private double _ceiling;
    private double _shown;
    private double _stepAge;
    private int _frames;
    private IEnumerator<LoadStep>? _steps;
    private Action? _done;
    private bool _finished;

    /// <summary>The screen shown now, or null.</summary>
    public static LoadingScreen? Current { get; private set; }

    /// <summary>Whether a player's load shows the screen: not in a scripted run (its timings and pictures are the plain ones) unless <c>PERIAPSIS_LOADING=on</c>; <c>off</c> turns it off everywhere (the behaviour before plan 420).</summary>
    public static bool EnabledFor(bool scriptedRun)
    {
        var setting = System.Environment.GetEnvironmentVariable("PERIAPSIS_LOADING");
        if (string.Equals(setting, "off", StringComparison.OrdinalIgnoreCase))
            return false;
        if (string.Equals(setting, "on", StringComparison.OrdinalIgnoreCase))
            return true;
        return !scriptedRun;
    }

    public LoadingScreen(string title, float dim)
    {
        _title = title;
        _dim = dim;
        Layer = LayerIndex;
        Name = "LoadingScreen";
        ProcessMode = ProcessModeEnum.Always;
    }

    /// <summary>Plan 509: the opacity of the screen's own backdrop as drawn now (1 = nothing behind it shows).</summary>
    public float BackdropAlpha => _back?.Color.A ?? 0f;

    /// <summary>The title line.</summary>
    public string Title => _title;

    /// <summary>The step text shown now.</summary>
    public string StepText => _stepLabel?.Text ?? "";

    /// <summary>Progress the screen is heading for, 0 to 1.</summary>
    public double Fraction => _target;

    /// <summary>The bar's drawn value, 0 to 1.</summary>
    public double ShownFraction => _shown;

    /// <summary>The percent label as drawn.</summary>
    public string PercentText => _percentLabel?.Text ?? "";

    /// <summary>True once <see cref="Finish"/> was called.</summary>
    public bool IsFinished => _finished;

    /// <summary>Frames the screen has been drawn.</summary>
    public int Frames => _frames;

    /// <summary>Whether a staged load is still running under <see cref="Drive"/>.</summary>
    public bool Driving => _steps is not null;

    /// <summary>Puts a new screen over <paramref name="host"/> (a node that stays for the load) and makes it the current one; <paramref name="dim"/> is one of the <c>Dim</c> constants.</summary>
    public static LoadingScreen Begin(Node host, string title, float dim)
    {
        Current?.Finish();
        var screen = new LoadingScreen(title, dim);
        host.AddChild(screen);
        Current = screen;
        LoadTimeline.Start(title);
        return screen;
    }

    public override void _Ready()
    {
        _root = new Control { Name = "Root", MouseFilter = Control.MouseFilterEnum.Stop, Theme = UiKit.BuildTheme() };
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
        var back = _back = new ColorRect { Color = new Color(_dim >= 1f ? 0.01f : 0f, _dim >= 1f ? 0.01f : 0f, _dim >= 1f ? 0.03f : 0.02f, _dim), MouseFilter = Control.MouseFilterEnum.Ignore };
        back.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(back);

        var column = new VBoxContainer { CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.PickerWidth) * 0.9f, 0) };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _titleLabel = UiKit.Text(_title, UiTheme.FontHeading);
        column.AddChild(_titleLabel);
        _stepLabel = UiKit.Text("", UiTheme.FontBody, UiTheme.TextDim);
        column.AddChild(_stepLabel);
        _bar = UiKit.Bar(0);
        column.AddChild(_bar);
        _percentLabel = UiKit.Text("0 %", UiTheme.FontCaption, UiTheme.TextDim);
        _percentLabel.HorizontalAlignment = HorizontalAlignment.Right;
        column.AddChild(_percentLabel);
        var panel = UiKit.Panel(column, active: true);
        panel.Name = "LoadingPanel";
        // Upper third, centred: the menu's planet fills the lower part of the picture.
        panel.AnchorLeft = panel.AnchorRight = 0.5f;
        panel.AnchorTop = panel.AnchorBottom = 0.30f;
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Both;
        _root.AddChild(panel);
    }

    /// <summary>
    /// Sets the step shown and the bar's target (never backwards). Nothing is drawn until the next frame, so a caller that is about to block the main thread yields to the engine first
    /// (<see cref="Drive"/> does).
    /// </summary>
    public void Report(double fraction, string? text, double? ceiling = null)
    {
        if (_finished)
            return;
        if (text is not null)
        {
            if (_stepLabel is not null)
                _stepLabel.Text = text;
            LoadTimeline.Step(text);
            _stepAge = 0;
        }
        _target = Math.Max(_target, Math.Clamp(fraction, 0, 1));
        _ceiling = Math.Max(_target, Math.Clamp(ceiling ?? fraction, 0, 1));
    }

    /// <summary>
    /// Runs <paramref name="steps"/> one advance a frame, after <see cref="FramesBeforeWork"/> frames of the screen alone; each yielded step is reported (the screen draws it), the work it names
    /// runs on the next advance, and <paramref name="done"/> is called when the iterator ends. The iterator's work is on the main thread unless it hands it to a worker and yields
    /// <see cref="LoadStep.Wait"/> until that finishes.
    /// </summary>
    public void Drive(IEnumerable<LoadStep> steps, Action done, Action<Exception>? failed = null)
    {
        _steps = steps.GetEnumerator();
        _done = done;
        _failed = failed;
    }

    private Action<Exception>? _failed;

    /// <summary>
    /// Plan 1657: one advance of the load. An exception stops the load and goes to the failure handler; before, it escaped this frame, the iterator then ended and the
    /// half-built scene was declared done (a black screen with Escape dead).
    /// </summary>
    private bool Advance()
    {
        try
        {
            return _steps!.MoveNext();
        }
        catch (Exception ex)
        {
            _steps!.Dispose();
            _steps = null;
            _done = null;
            var failed = _failed;
            _failed = null;
            if (failed is null)
                throw;
            failed(ex);
            return true;
        }
    }

    public override void _Process(double delta)
    {
        if (_finished)
            return;
        _frames++;
        _stepAge += delta;
        if (_steps is not null && _frames > FramesBeforeWork)
        {
            var more = Advance();
            if (_steps is null)
            {
                // The load failed and its handler has taken over.
            }
            else if (!more)
            {
                _steps.Dispose();
                _steps = null;
                var done = _done;
                _done = null;
                done?.Invoke();
            }
            else if (_steps.Current is { Fraction: >= 0 } step)
                Report(step.Fraction, step.Text, step.Ceiling);
        }
        // The bar eases toward the target and creeps toward the ceiling while a step is running.
        var heading = _target + (_ceiling - _target) * (1.0 - Math.Exp(-_stepAge / 3.0)) * 0.9;
        // Never backwards: a new step resets the creep, which would drag the heading below what the bar already shows.
        _shown = Math.Max(_shown, Mathf.MoveToward(_shown, heading, delta * 1.5));
        if (_bar is not null)
            _bar.Value = _shown;
        if (_percentLabel is not null)
            _percentLabel.Text = ((int)Math.Round(_shown * 100.0)).ToString(System.Globalization.CultureInfo.InvariantCulture) + " %";
    }

    /// <summary>Takes the screen away (idempotent).</summary>
    public void Finish()
    {
        if (_finished)
            return;
        _finished = true;
        _steps?.Dispose();
        _steps = null;
        if (Current == this)
            Current = null;
        if (IsInsideTree())
            GetParent().RemoveChild(this);
        QueueFree();
    }
}
