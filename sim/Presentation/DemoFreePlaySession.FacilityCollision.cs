// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Collision;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.World;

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
        var previous = _facilityProbe?.World;
        _facilityProbe = new FacilityContactProbe(world);
        FacilityCollisionReady = true;
        ReseatOnFacilities(previous, world);
    }

    /// <summary>How far above a facility surface (metres) a flag or fixture still counts as standing on it.</summary>
    public const double ReseatStandingOnTolerance = 1.5;

    /// <summary>How far above a facility surface (metres) a landed craft's reference point may be and still count as standing on it (its point is a centre of mass).</summary>
    public const double ReseatCraftStandingOnTolerance = 25.0;

    /// <summary>How far under a facility surface (metres) a flag or fixture may be and still be raised onto it when a game loads.</summary>
    public const double ReseatBuriedTolerance = 30.0;

    /// <summary>
    /// Plan 1488: the space centre's collision world was replaced (a facility was upgraded, or a game was loaded). Every landed vessel, flag and ground fixture that stood on the old world's
    /// surface moves up or down by what that surface moved under it, keeping its place along the ground and its heading (the move is along the local up only). With no old world (a load)
    /// a flag or fixture that is buried under the new surface is raised onto it.
    /// </summary>
    private void ReseatOnFacilities(FacilityCollisionWorld? previous, FacilityCollisionWorld current)
    {
        var oldProbe = previous is null ? null : new WorldGroundProbe(previous);
        var newProbe = new WorldGroundProbe(current);
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            var entry = World.Vessels[i];
            if (i == PrimaryVesselIndex || entry.LandedBodyFixed is not { } point || entry.Vessel.DominantBodyId != PadBodyId)
                continue;
            if (entry.Kind is not (VesselKind.Flag or VesselKind.GroundFixture or VesselKind.Craft))
                continue;
            var radius = point.Magnitude;
            if (radius <= 0.0)
                continue;
            var up = point / radius;
            var origin = point + up * 40.0;
            if (!newProbe.TryCast(origin, up * -1.0, 120.0, out var newHit))
                continue;
            var newRadius = newHit.Point.Magnitude;
            var onCraft = entry.Kind == VesselKind.Craft;
            Vec3? seated = null;
            if (oldProbe is not null)
            {
                if (!oldProbe.TryCast(origin, up * -1.0, 120.0, out var oldHit))
                    continue;
                var oldRadius = oldHit.Point.Magnitude;
                var gap = radius - oldRadius;
                if (System.Math.Abs(newRadius - oldRadius) > 1e-4 && gap > -3.0 && gap < (onCraft ? ReseatCraftStandingOnTolerance : ReseatStandingOnTolerance))
                    seated = point + up * (newRadius - oldRadius);
            }
            else if (!onCraft)
            {
                var gap = radius - newRadius;
                if (gap < -1e-3 && gap > -ReseatBuriedTolerance)
                    seated = up * newRadius;
            }
            if (seated is { } place)
                World.SetLandedBodyFixed(i, place);
        }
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
