// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Collision;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    private FacilityContactProbe? _facilityProbe;

    /// <summary>Wall time of the last probe run (measure and report), milliseconds.</summary>
    public double LastFacilityProbeMilliseconds { get; private set; }

    /// <summary>The engine-free facility collision world the session measures against, or null when a head measures contact itself (plan 263).</summary>
    public FacilityCollisionWorld? FacilityCollision => _facilityProbe?.World;

    /// <summary>The probe that measures against <see cref="FacilityCollision"/> after each step, or null.</summary>
    public FacilityContactProbe? FacilityProbe => _facilityProbe;

    /// <summary>The last measurement the session's own probe made, or null before the first or without a world.</summary>
    public FacilityProbeResult? LastFacilityProbeResult { get; private set; }

    /// <summary>
    /// Attaches a collision world and marks the facility collision ready (plan 263). From then on <see cref="Step"/> runs the probe after
    /// each step and reports to this session, exactly as a head's own probe does after <c>Step</c>; a head that keeps its own probe does not
    /// call this.
    /// </summary>
    public void AttachFacilityCollision(FacilityCollisionWorld world)
    {
        Guard.ThrowIfNull(world);
        world.Build(); // not on the first step's clock
        _facilityProbe = new FacilityContactProbe(world);
        FacilityCollisionReady = true;
    }

    private void RunFacilityProbe(double deltaTime, double warpRate)
    {
        if (_facilityProbe is not { } probe || !FacilityCollisionReady)
            return;
        // The probe's lead ray looks ahead by one frame of real time; the step is the frame scaled by the warp.
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        LastFacilityProbeResult = probe.MeasureAndReport(this, deltaTime / System.Math.Max(warpRate, 1.0));
        LastFacilityProbeMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }
}
