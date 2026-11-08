// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Plan 1562: a vessel carried along its patched conics to a later time. Between sphere-of-influence changes the path is one Kepler conic, so the walk goes from one change to the next:
/// the next change is found by a sphere trace (the craft can close on a sphere's edge at no more than its fastest speed on the conic plus the sphere's own speed, so the next look is
/// that far in the future, never a fixed step), and bisected to the moment the dominant body changes. The bodies are where their ephemerides put them at that moment (the fixed map the
/// rails step uses is the present's, and a node placed an encounter or an escape ahead sat on the wrong side of it), and the state is re-elementised about the new body there.
/// The same walk takes a manoeuvre node's burn state to a later patch, and costs a handful of conic evaluations where the 60 s rails step took half a million for a quarter of a year.
/// </summary>
public static class PatchedPropagation
{
    /// <summary>The most sphere changes one walk follows (a path that bounces between spheres this often is not one a plan is made on).</summary>
    public const int MaxChanges = 24;

    /// <summary>The most looks a stretch of conic gets before the walk gives up finding a change in it (a path that skims a sphere's edge for ever).</summary>
    public const int MaxProbes = 20000;

    /// <summary>The shortest step of the sphere trace, seconds.</summary>
    public const double MinStepSeconds = 1.0;

    /// <summary>The bisection of a crossing stops at this width, seconds.</summary>
    public const double CrossingToleranceSeconds = 1e-3;

    /// <summary>
    /// <paramref name="vessel"/> at <paramref name="timeEnd"/>: the same conic when no sphere changes before it, else the state re-elementised about each body the path meets on the way (the
    /// result's elements are about the body it is then in, its time <paramref name="timeEnd"/>). Bodies without an ephemeris stay where <paramref name="positionsNow"/> puts them.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">When <paramref name="timeEnd"/> is before the vessel's time.</exception>
    public static RailsVessel Propagate(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> positionsNow,
        IReadOnlyDictionary<int, Vec3>? velocitiesNow,
        double timeEnd)
    {
        Guard.ThrowIfNull(vessel);
        Guard.ThrowIfNull(bodies);
        Guard.ThrowIfNull(positionsNow);
        if (timeEnd < vessel.UniversalTime)
            throw new ArgumentOutOfRangeException(nameof(timeEnd), "timeEnd must be at or after the vessel's time.");
        if (timeEnd == vessel.UniversalTime)
            return vessel;

        var current = vessel;
        var pos = new Dictionary<int, Vec3>(bodies.Count);
        var vel = new Dictionary<int, Vec3>(bodies.Count);
        for (var change = 0; change < MaxChanges && current.UniversalTime < timeEnd; change++)
        {
            var body = Find(bodies, current.DominantBodyId);
            if (!TryNextChange(bodies, body, current.Elements, current.UniversalTime, timeEnd, positionsNow, velocitiesNow, pos, vel, out var tChange, out var newBodyId))
                break;

            // pos and vel hold the bodies at tChange.
            StateVector rel;
            try
            {
                rel = TwoBody.StateFromElements(body.Mu, current.Elements, tChange);
            }
            catch (ArgumentOutOfRangeException)
            {
                break;
            }
            var newBody = Find(bodies, newBodyId);
            if (!pos.TryGetValue(body.Id, out var centre) || !pos.TryGetValue(newBodyId, out var newCentre))
                break;
            var inertial = new StateVector(rel.Position + centre, rel.Velocity + Vel(vel, body.Id));
            var (_, elements) = SphereOfInfluence.TransitionToBody(newBody, inertial, newCentre, Vel(vel, newBodyId), tChange);
            current = new RailsVessel(newBodyId, elements, tChange, vessel.Name);
        }

        return current.UniversalTime < timeEnd
            ? new RailsVessel(current.DominantBodyId, current.Elements, timeEnd, vessel.Name)
            : current;
    }

    /// <summary>
    /// The first time in (<paramref name="t0"/>, <paramref name="tEnd"/>] at which the conic about <paramref name="current"/> is not in that body's sphere (it enters a child's, or leaves for the
    /// parent's), and the body then dominant. <paramref name="pos"/> and <paramref name="vel"/> hold the bodies at the returned time.
    /// </summary>
    public static bool TryNextChange(
        IReadOnlyList<BodyRecord> bodies,
        BodyRecord current,
        OrbitalElements el,
        double t0,
        double tEnd,
        IReadOnlyDictionary<int, Vec3> positionsNow,
        IReadOnlyDictionary<int, Vec3>? velocitiesNow,
        Dictionary<int, Vec3> pos,
        Dictionary<int, Vec3> vel,
        out double tChange,
        out int newBodyId)
    {
        tChange = t0;
        newBodyId = current.Id;
        var canExit = current.ParentId is not null && current.SphereOfInfluenceRadius > 0.0 && double.IsFinite(current.SphereOfInfluenceRadius);
        var children = new List<BodyRecord>();
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].ParentId == current.Id && bodies[i].SphereOfInfluenceRadius > 0.0)
                children.Add(bodies[i]);
        }
        if (!canExit && children.Count == 0)
            return false;
        if (StaysClearOfEverySphere(current, el, children, canExit))
            return false;

        // A closed orbit that stays inside the sphere (apoapsis within it) and meets no child's sphere cannot exit: only the children are traced then.
        var vPeriapsis = ForwardOrbitPath.PeriapsisSpeed(current.Mu, el);
        var t = t0;
        var lastSame = t0;
        for (var probe = 0; probe < MaxProbes; probe++)
        {
            ForwardOrbitPath.PositionsAt(bodies, t, positionsNow, velocitiesNow, pos, vel);
            if (!pos.TryGetValue(current.Id, out var centre))
                return false;
            StateVector rel;
            try
            {
                rel = TwoBody.StateFromElements(current.Mu, el, t);
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
            var inertial = rel.Position + centre;
            var dominant = SphereOfInfluence.SelectDominant(bodies, inertial, pos);
            if (dominant != current.Id)
            {
                if (probe == 0)
                {
                    tChange = t;
                    newBodyId = dominant;
                    return true;
                }
                return Bisect(bodies, current, el, lastSame, t, positionsNow, velocitiesNow, pos, vel, out tChange, out newBodyId);
            }

            var gap = double.PositiveInfinity;
            var childSpeed = 0.0;
            for (var k = 0; k < children.Count; k++)
            {
                var child = children[k];
                if (!pos.TryGetValue(child.Id, out var childCentre))
                    continue;
                gap = System.Math.Min(gap, (inertial - childCentre).Magnitude - child.SphereOfInfluenceRadius);
                childSpeed = System.Math.Max(childSpeed, (Vel(vel, child.Id) - Vel(vel, current.Id)).Magnitude);
            }
            if (canExit)
                gap = System.Math.Min(gap, current.SphereOfInfluenceRadius - rel.Position.Magnitude);

            if (t >= tEnd)
                return false;
            lastSame = t;
            var speed = vPeriapsis + 1.5 * childSpeed;
            var step = speed > 0.0 && double.IsFinite(gap) ? 0.9 * gap / speed : tEnd - t;
            step = System.Math.Max(step, MinStepSeconds);
            t = System.Math.Min(t + step, tEnd);
        }
        return false;
    }

    /// <summary>
    /// Plan 1570: true when a closed orbit can never meet another sphere: it stays inside the body's own sphere (apoapsis below its edge) and its radius range keeps clear of the radius range each
    /// child's orbit sweeps (periapsis less its sphere to apoapsis plus its sphere). A craft in a low orbit then costs no probes however far ahead the node is (a node 877,000 s ahead was 330 looks,
    /// 90 ms, and the node panel asked every frame). False (may meet one) when anything is open, has no ephemeris or overlaps: the trace decides.
    /// </summary>
    private static bool StaysClearOfEverySphere(BodyRecord current, OrbitalElements el, List<BodyRecord> children, bool canExit)
    {
        if (!(el.SemiMajorAxis > 0.0) || !(el.Eccentricity >= 0.0) || el.Eccentricity >= 1.0)
            return false;
        var rp = el.SemiMajorAxis * (1.0 - el.Eccentricity);
        var ra = el.SemiMajorAxis * (1.0 + el.Eccentricity);
        if (!double.IsFinite(ra))
            return false;
        if (canExit && ra >= current.SphereOfInfluenceRadius)
            return false;
        for (var k = 0; k < children.Count; k++)
        {
            if (children[k].Ephemeris is not { } eph)
                return false;
            var c = eph.Elements;
            if (!(c.SemiMajorAxis > 0.0) || c.Eccentricity >= 1.0)
                return false;
            var soi = children[k].SphereOfInfluenceRadius;
            var low = c.SemiMajorAxis * (1.0 - c.Eccentricity) - soi;
            var high = c.SemiMajorAxis * (1.0 + c.Eccentricity) + soi;
            if (ra >= low && rp <= high)
                return false;
        }
        return true;
    }

    private static bool Bisect(
        IReadOnlyList<BodyRecord> bodies,
        BodyRecord current,
        OrbitalElements el,
        double lo,
        double hi,
        IReadOnlyDictionary<int, Vec3> positionsNow,
        IReadOnlyDictionary<int, Vec3>? velocitiesNow,
        Dictionary<int, Vec3> pos,
        Dictionary<int, Vec3> vel,
        out double tChange,
        out int newBodyId)
    {
        tChange = hi;
        newBodyId = current.Id;
        for (var i = 0; i < 80 && hi - lo > CrossingToleranceSeconds; i++)
        {
            var mid = 0.5 * (lo + hi);
            if (!DominantAt(bodies, current, el, mid, positionsNow, velocitiesNow, pos, vel, out var dominant))
                return false;
            if (dominant == current.Id)
                lo = mid;
            else
                hi = mid;
        }
        // The bodies at the first moment the dominant body is another one.
        if (!DominantAt(bodies, current, el, hi, positionsNow, velocitiesNow, pos, vel, out var after) || after == current.Id)
            return false;
        tChange = hi;
        newBodyId = after;
        return true;
    }

    private static bool DominantAt(
        IReadOnlyList<BodyRecord> bodies,
        BodyRecord current,
        OrbitalElements el,
        double t,
        IReadOnlyDictionary<int, Vec3> positionsNow,
        IReadOnlyDictionary<int, Vec3>? velocitiesNow,
        Dictionary<int, Vec3> pos,
        Dictionary<int, Vec3> vel,
        out int dominant)
    {
        dominant = current.Id;
        ForwardOrbitPath.PositionsAt(bodies, t, positionsNow, velocitiesNow, pos, vel);
        if (!pos.TryGetValue(current.Id, out var centre))
            return false;
        try
        {
            var rel = TwoBody.StateFromElements(current.Mu, el, t);
            dominant = SphereOfInfluence.SelectDominant(bodies, rel.Position + centre, pos);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static Vec3 Vel(IReadOnlyDictionary<int, Vec3> vel, int id) =>
        vel.TryGetValue(id, out var v) ? v : Vec3.Zero;

    private static BodyRecord Find(IReadOnlyList<BodyRecord> bodies, int id)
    {
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].Id == id)
                return bodies[i];
        }
        throw new InvalidOperationException($"Body id {id} is not in the catalogue.");
    }
}
