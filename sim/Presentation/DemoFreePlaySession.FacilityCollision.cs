// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Collision;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;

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

    // Plan 346: the collision worlds of surface objects (the island airfield, the anomalies, other launch sites), one per place, on any body. The space
    // centre's world above keeps its own probe; each frame the probe of the world nearest the craft, on the craft's body, measures.
    private readonly List<(int BodyId, FacilityContactProbe Probe, Vec3 Centre, double Radius)> _surfaceProbes = new();

    /// <summary>The number of surface-object collision worlds attached (plan 346).</summary>
    public int SurfaceCollisionWorldCount => _surfaceProbes.Count;

    /// <summary>
    /// Attaches the collision world of a placed surface object group on <paramref name="bodyId"/> (plan 346). The world is in that body's body-fixed
    /// numbers. The session measures the craft against the nearest attached world on the craft's body; the space centre's own stays
    /// <see cref="AttachFacilityCollision"/>.
    /// </summary>
    public void AttachSurfaceCollision(int bodyId, FacilityCollisionWorld world)
    {
        Guard.ThrowIfNull(world);
        world.Build();
        world.GetBoundingSphere(out var centre, out var radius);
        _surfaceProbes.Add((bodyId, new FacilityContactProbe(world), centre, radius));
        FacilityCollisionReady = true;
    }

    /// <summary>Removes a surface-object collision world (its node was freed).</summary>
    public void DetachSurfaceCollision(FacilityCollisionWorld world) =>
        _surfaceProbes.RemoveAll(p => ReferenceEquals(p.Probe.World, world));

    private FacilityContactProbe? NearestProbe()
    {
        if (_surfaceProbes.Count == 0)
            return _facilityProbe;
        if (!TryPrimaryPhys(out var phys, out var body))
            return _facilityProbe;
        var bodyFixed = BodyFixedFrame.FromInertial(phys.Position, body.RotationAngleAt(UniversalTime));
        var best = _facilityProbe;
        var bestDistance = double.MaxValue;
        // The space centre's world sits on the pad's body.
        if (_facilityProbe is { } kscProbe && body.Id == PadBodyId)
        {
            kscProbe.World.GetBoundingSphere(out var kscCentre, out var kscRadius);
            bestDistance = (bodyFixed - kscCentre).Magnitude - kscRadius;
        }
        else
            best = null;
        foreach (var (bodyId, probe, centre, radius) in _surfaceProbes)
        {
            if (bodyId != body.Id)
                continue;
            // The gap to the world's bounding sphere: inside one is negative, so the world the craft is in wins over a nearer centre.
            var d = (bodyFixed - centre).Magnitude - radius;
            if (d < bestDistance)
            {
                bestDistance = d;
                best = probe;
            }
        }
        return best;
    }

    private void RunFacilityProbe(double deltaTime, double warpRate)
    {
        if (!FacilityCollisionReady || NearestProbe() is not { } probe)
            return;
        // The probe's lead ray looks ahead by one frame of real time; the step is the frame scaled by the warp.
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var lapR = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
        var measured = probe.Measure(this, deltaTime / System.Math.Max(warpRate, 1.0));
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("fp.measure", ref lapR);
        Periapsis.Sim.Collision.FacilityContactProbe.Report(this, measured);
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("fp.report", ref lapR);
        LastFacilityProbeResult = measured;
        LastFacilityProbeMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }
}
