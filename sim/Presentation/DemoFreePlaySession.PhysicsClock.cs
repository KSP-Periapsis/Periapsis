// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Time;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1485: the fixed physics tick in the session. A head hands <see cref="StepFrame"/> the real time of each rendered frame and the session runs the whole simulation in steps of
/// <see cref="PhysicsTickSeconds"/>, never in steps of the frame time (the head cannot forget the accumulator: it lives here). Rails warp (10x and above) is not physics and keeps one step per frame.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private PhysicsClock _physicsClock = new(PhysicsTick.DefaultSeconds);
    private bool _clockInPhysics;
    private double? _renderBlendAlpha;
    private bool _stepInsideFrame;
    private readonly PoseBlend _poseBlend = new();

    /// <summary>
    /// Plan 1485: keep the state before the last tick so <see cref="CaptureFrame"/> can draw between two ticks (<see cref="RenderBlendAlpha"/>). Off by default: a harness frame
    /// is one tick and a test steps by hand, so neither pays for it. The player's flight turns it on.
    /// </summary>
    public bool InterpolateRender { get; set; }

    /// <summary>Forgets the earlier pose: the next frame draws the current state whole (a teleport the head or a mode knows of).</summary>
    public void InvalidatePoseBlend() => _poseBlend.Invalidate();

    /// <summary>The accumulator of this session (read-only view for the debug line, the warp indicator and tests).</summary>
    public PhysicsClock PhysicsClock => _physicsClock;

    /// <summary>The length of one physics tick of this session, seconds. Set when the flight starts (<see cref="SetPhysicsTick"/>); it does not change mid-flight.</summary>
    public double PhysicsTickSeconds => _physicsClock.TickSeconds;

    /// <summary>True while the last frame's ticks were longer than the base tick to hold a physics warp (plan 1486 colours the warp marker yellow from it).</summary>
    public bool PhysicsTicksStretched => _physicsClock.Stretched;

    /// <summary>True while the last frame dropped time, so the game ran slower than the chosen rate (plan 1486: red). Frame time over the cap at 1x counts.</summary>
    public bool PhysicsTimeSlowed => _physicsClock.Slowed;

    /// <summary>The warp the last frame was asked for (plan 1486's tooltip gives <see cref="PhysicsActualRate"/> against it).</summary>
    public double PhysicsTargetRate { get; private set; } = 1.0;

    /// <summary>
    /// The time rate the game actually ran at, smoothed over about a second: sim seconds run per real second (equal to <see cref="PhysicsTargetRate"/> when the whole rate was held,
    /// lower when time was dropped, and a frame time over the cap shows here). On rails warp the target itself. For plan 1486's tooltip.
    /// </summary>
    public double PhysicsActualRate => _smoothedReal > 1e-9 ? _smoothedRan / _smoothedReal : PhysicsTargetRate;

    private double _smoothedRan;
    private double _smoothedReal;

    private void NoteRate(double warp, double real, double ran)
    {
        PhysicsTargetRate = warp;
        var keep = System.Math.Exp(-real);
        _smoothedRan = _smoothedRan * keep + ran;
        _smoothedReal = _smoothedReal * keep + real;
    }

    /// <summary>Ticks the last <see cref="StepFrame"/> ran (0 for a frame between two ticks).</summary>
    public int PhysicsTicksLastFrame { get; private set; }

    /// <summary>Steps taken through <see cref="StepFrame"/> since the session was built (rails frames count one each).</summary>
    public long PhysicsTicksTotal { get; private set; }

    /// <summary>
    /// How far between the last two ticks the picture is, for <see cref="CaptureFrame"/> (<c>blendAlpha</c>): null on rails warp or when nothing was stepped by the clock, where the
    /// current state is drawn as it is.
    /// </summary>
    public double? RenderBlendAlpha => _renderBlendAlpha;

    /// <summary>Sets the tick rate (sanitised) and starts a new clock. Called once when the flight is built, before the first step.</summary>
    public void SetPhysicsTick(double hz)
    {
        _physicsClock = new PhysicsClock(PhysicsTick.Seconds(hz));
        _clockInPhysics = false;
        _renderBlendAlpha = null;
    }

    /// <summary>Empties the accumulator: stepping stopped (a hold, a pause, a scene change, a quickload) or is about to resume. See <see cref="PhysicsClock.Reset"/>.</summary>
    public void ResetPhysicsClock()
    {
        _physicsClock.Reset();
        _clockInPhysics = false;
        _renderBlendAlpha = null;
        _poseBlend.Invalidate();
        _smoothedRan = 0.0;
        _smoothedReal = 0.0;
    }

    /// <summary>
    /// One rendered frame of a flight: runs the physics ticks the real time <paramref name="realDeltaSeconds"/> owes (0 to <see cref="PhysicsClock.MaxTicksPerFrame"/>), each a <see cref="Step"/> of
    /// <see cref="PhysicsTickSeconds"/> (longer when a physics warp stretches it). On rails warp (above <see cref="TimeWarp.PhysicsMaxRate"/>) there is no accumulator: one step of
    /// <c>real × warp</c>, as before the plan. Returns the number of steps taken.
    /// </summary>
    public int StepFrame(double realDeltaSeconds, double warpRate)
    {
        if (double.IsNaN(realDeltaSeconds) || realDeltaSeconds <= 0.0)
        {
            PhysicsTicksLastFrame = 0;
            return 0;
        }
        if (!TimeWarp.AllowsPhysics(warpRate))
        {
            if (_clockInPhysics)
            {
                _physicsClock.Reset();
                _clockInPhysics = false;
            }
            _renderBlendAlpha = null;
            PhysicsTicksLastFrame = 1;
            PhysicsTicksTotal++;
            NoteRate(warpRate, realDeltaSeconds, realDeltaSeconds * warpRate);
            Step(realDeltaSeconds * warpRate, warpRate);
            return 1;
        }

        if (!_clockInPhysics)
        {
            _physicsClock.Reset();
            _clockInPhysics = true;
        }
        var frame = _physicsClock.Advance(realDeltaSeconds, warpRate);
        NoteRate(warpRate, realDeltaSeconds, frame.Ticks * frame.TickSeconds);
        _stepInsideFrame = true;
        try
        {
            for (var i = 0; i < frame.Ticks; i++)
            {
                // The state before the last tick of the frame is the earlier end of the blend the picture shows until the next tick.
                if (InterpolateRender && i == frame.Ticks - 1)
                    _poseBlend.Capture(World, EffectiveAttitude, PrimaryVesselIndex);
                Step(frame.TickSeconds, warpRate);
            }
        }
        finally
        {
            _stepInsideFrame = false;
        }
        _renderBlendAlpha = InterpolateRender ? frame.Alpha : null;
        PhysicsTicksLastFrame = frame.Ticks;
        PhysicsTicksTotal += frame.Ticks;
        return frame.Ticks;
    }
}
