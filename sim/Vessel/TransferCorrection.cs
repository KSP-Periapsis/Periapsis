// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>The closest approach of the craft's coasting path to a body that orbits the same centre (plan 1658): when, and how far from the body's centre.</summary>
public readonly record struct CorrectionApproach(double UniversalTime, double DistanceMetres);

/// <summary>
/// A course correction (plan 1658): the burn, its size, the approach it corrects, and what the patched conics make of the corrected path (the periapsis inside the target's
/// sphere, null when the path does not enter it).
/// </summary>
public readonly record struct CorrectionPlan(
    ManoeuvreNode Node,
    double DeltaVMetresPerSecond,
    CorrectionApproach Before,
    double AimPeriapsisMetres,
    double? PredictedPeriapsisMetres,
    double BurnShareOfCoast);

/// <summary>
/// Plan 1658 <c>[H]</c>: a correction burn for a craft whose coasting path already passes near the target (a transfer flown a little off). The planner's fresh transfer waits for
/// the next window, which can be a year away when the craft is days from a near miss; this finds the small burn that turns that near miss into an encounter.
/// <para>
/// Offered when the closest approach (about the target's parent, two-body) is within <see cref="OfferRadius"/>: 5 percent of the target's orbital semi-major axis, or twice its
/// sphere of influence for a body whose sphere is a large share of its orbit (a moon). The miss a correction has to remove grows with the orbit's size, and its cost is
/// about miss / coast time: 5 percent of the orbit radius over a third of a few weeks' coast is a few hundred m/s, well under any fresh transfer from an orbit about the star.
/// </para>
/// <para>
/// The burn goes at one of <see cref="BurnShares"/> of the coast to the approach (the cheapest one, measured: a burn earlier on has longer to move the arrival point, but
/// at the start it must also turn the whole orbit). Its three components are solved by a differential corrector: the post-burn path must reach, at the arrival time, the point
/// beside the target that gives the aimed periapsis (the impact parameter of a hyperbola of that periapsis, on the side of the current miss so the burn is smallest); the arrival
/// time is chosen for the smallest burn. The corrected path is then flown through the patched conics to check the encounter.
/// </para>
/// </summary>
public static class TransferCorrection
{
    /// <summary>A correction is offered when the closest approach is within this share of the target's orbital semi-major axis.</summary>
    public const double OfferShareOfTargetOrbit = 0.05;

    /// <summary>... or within this many sphere-of-influence radii, whichever is larger.</summary>
    public const double OfferSphereMultiple = 2.0;

    /// <summary>Where the burn may go, as shares of the time from now to the closest approach.</summary>
    public static readonly double[] BurnShares = [0.1, 0.2, 1.0 / 3.0, 0.4, 0.5, 0.6];

    /// <summary>The corrector stops when the arrival point is this close to the aim point (m).</summary>
    public const double ArrivalToleranceMetres = 1000.0;

    private const int NewtonIterations = 12;
    private const int ArrivalSearchIterations = 24;
    private const double ArrivalWindowShare = 0.25;

    /// <summary>The distance within which a closest approach is worth correcting (m from the target's centre).</summary>
    public static double OfferRadius(BodyRecord target)
    {
        var a = target.Ephemeris is { } eph ? System.Math.Abs(eph.Elements.SemiMajorAxis) : 0.0;
        return System.Math.Max(OfferShareOfTargetOrbit * a, OfferSphereMultiple * target.SphereOfInfluenceRadius);
    }

    /// <summary>
    /// The closest approach of <paramref name="craft"/>'s coasting path (no burns) to <paramref name="targetBodyId"/>, from <paramref name="nowUt"/> over the coming half orbit.
    /// False when the target does not orbit the craft's body or the craft's orbit is not closed.
    /// </summary>
    public static bool TryFindApproach(RailsVessel craft, IReadOnlyList<BodyRecord> bodies, int targetBodyId, double nowUt, out CorrectionApproach approach)
    {
        approach = default;
        if (!TryGeometry(craft, bodies, targetBodyId, out var centre, out var target))
            return false;
        var d = InterplanetaryAim.ClosestApproach(centre.Mu, craft.Elements, target.Ephemeris!.Value.Elements, nowUt, out var at);
        if (!double.IsFinite(d))
            return false;
        approach = new CorrectionApproach(at, d);
        return true;
    }

    /// <summary>
    /// True when <paramref name="approach"/> is worth a correction: close enough (<see cref="OfferRadius"/>), far enough ahead for a burn to be placed, and before
    /// <paramref name="nextWindowDepartureUt"/> (the fresh transfer's departure, when known: a window that comes first is the better plan).
    /// </summary>
    public static bool Offers(CorrectionApproach approach, BodyRecord target, double nowUt, double? nextWindowDepartureUt = null) =>
        approach.DistanceMetres <= OfferRadius(target)
        && approach.UniversalTime - nowUt > 3.0 * HohmannPlanner.MinimumDepartureLeadSeconds
        && (nextWindowDepartureUt is not double next || approach.UniversalTime < next);

    /// <summary>
    /// Solves the correction for <paramref name="approach"/>. Every burn place is solved with the aim offset of <see cref="SafeEncounter.StartOffset"/>; then, cheapest first, the offset is refined
    /// (<see cref="SafeEncounter.TrySolve"/>) until the encounter the map draws has the wanted periapsis (<see cref="SafeEncounter.WantedRadius"/>). A place whose refinement does not converge but
    /// whose path still enters the sphere is kept as a fallback. False when no place reaches an encounter.
    /// </summary>
    public static bool TrySolve(RailsVessel craft, IReadOnlyList<BodyRecord> bodies, int targetBodyId, double nowUt, CorrectionApproach approach, out CorrectionPlan plan)
    {
        plan = default;
        if (!TryGeometry(craft, bodies, targetBodyId, out var centre, out var target))
            return false;
        var mu = centre.Mu;
        var craftEl = craft.Elements;
        var targetEl = target.Ephemeris!.Value.Elements;
        var tA = approach.UniversalTime;
        if (!TryArrivalSpeed(mu, craftEl, targetEl, tA, out var vInf))
            return false;
        var start = SafeEncounter.StartOffset(target, vInf);
        var coast = tA - nowUt;
        var candidates = new List<(double Dv, ManoeuvreNode Node, double Share, double Tb)>(BurnShares.Length);
        foreach (var share in BurnShares)
        {
            var tb = nowUt + System.Math.Max(HohmannPlanner.MinimumDepartureLeadSeconds, share * coast);
            if (tb >= tA - HohmannPlanner.MinimumDepartureLeadSeconds)
                continue;
            if (NodeAt(mu, craftEl, targetEl, start, tb, tA) is { } node)
                candidates.Add((Magnitude(node), node, share, tb));
        }
        if (candidates.Count == 0)
            return false;
        candidates.Sort((x, y) => x.Dv.CompareTo(y.Dv));
        (ManoeuvreNode Node, double Share, double Pe)? fallback = null;
        foreach (var c in candidates)
        {
            var tb = c.Tb;
            if (SafeEncounter.TrySolve(
                    offset => NodeAt(mu, craftEl, targetEl, offset, tb, tA),
                    n => SafeEncounter.DrawnPeriapsis(craft, bodies, n, targetBodyId),
                    target, start, out var solved, out var pe))
            {
                plan = new CorrectionPlan(solved, Magnitude(solved), approach, SafeEncounter.WantedRadius(target), pe, c.Share);
                return true;
            }
            if (fallback is null && SafeEncounter.DrawnPeriapsis(craft, bodies, c.Node, targetBodyId) is double startPe && startPe > (target.EquatorialRadius ?? 0.0))
                fallback = (c.Node, c.Share, startPe);
        }
        if (fallback is not { } f)
            return false;
        plan = new CorrectionPlan(f.Node, Magnitude(f.Node), approach, SafeEncounter.WantedRadius(target), f.Pe, f.Share);
        return true;
    }

    private static double Magnitude(ManoeuvreNode n) =>
        System.Math.Sqrt(n.DeltaVPrograde * n.DeltaVPrograde + n.DeltaVNormal * n.DeltaVNormal + n.DeltaVRadial * n.DeltaVRadial);

    /// <summary>The correction node at <paramref name="tb"/> for an aim offset of <paramref name="offsetMetres"/>, in the burn's prograde/normal/radial frame; null when it cannot be solved.</summary>
    private static ManoeuvreNode? NodeAt(double mu, OrbitalElements craft, OrbitalElements target, double offsetMetres, double tb, double tA)
    {
        if (!TrySolveAt(mu, craft, target, offsetMetres, tb, tA, out var dv))
            return null;
        try
        {
            var basis = OrbitalBasis.FromState(TwoBody.StateFromElements(mu, craft, tb));
            return new ManoeuvreNode(tb, Vec3.Dot(dv, basis.Prograde), Vec3.Dot(dv, basis.Normal), Vec3.Dot(dv, basis.Radial));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The speed of the craft's coasting path relative to the target at <paramref name="tA"/> (the encounter's arrival speed, near enough).</summary>
    public static bool TryArrivalSpeed(double mu, OrbitalElements craft, OrbitalElements target, double tA, out double speed)
    {
        speed = (TwoBody.StateFromElements(mu, craft, tA).Velocity - TwoBody.StateFromElements(mu, target, tA).Velocity).Magnitude;
        return speed > 0.0 && double.IsFinite(speed);
    }

    private static bool TryGeometry(RailsVessel craft, IReadOnlyList<BodyRecord> bodies, int targetBodyId, out BodyRecord centre, out BodyRecord target)
    {
        centre = default;
        target = default;
        var foundCentre = false;
        var foundTarget = false;
        foreach (var b in bodies)
        {
            if (b.Id == targetBodyId) { target = b; foundTarget = true; }
            if (b.Id == craft.DominantBodyId) { centre = b; foundCentre = true; }
        }
        if (!foundCentre || !foundTarget || target.Ephemeris is null || target.ParentId != craft.DominantBodyId)
            return false;
        return craft.Elements.SemiMajorAxis > 0.0 && craft.Elements.Eccentricity < 1.0 && centre.Mu > 0.0;
    }

    /// <summary>The inertial burn at <paramref name="tb"/> whose path reaches the aim point beside the target; the arrival time is searched near <paramref name="tApproach"/> for the smallest burn.</summary>
    public static bool TrySolveAt(double mu, OrbitalElements craft, OrbitalElements target, double offsetMetres, double tb, double tApproach, out Vec3 dv)
    {
        dv = default;
        var s0 = TwoBody.StateFromElements(mu, craft, tb);
        // The aim offset: perpendicular to the arrival relative velocity (in the B-plane), on the side of the current miss so the burn is smallest.
        var c = TwoBody.StateFromElements(mu, craft, tApproach);
        var tg = TwoBody.StateFromElements(mu, target, tApproach);
        var vRel = c.Velocity - tg.Velocity;
        var vInf = vRel.Magnitude;
        if (!(vInf > 0.0))
            return false;
        var vHat = vRel / vInf;
        var miss = c.Position - tg.Position;
        var perp = miss - vHat * Vec3.Dot(miss, vHat);
        if (perp.Magnitude < 1e-6 * System.Math.Max(1.0, miss.Magnitude))
        {
            perp = Vec3.Cross(vHat, new Vec3(0, 0, 1));
            if (perp.Magnitude < 1e-6)
                perp = Vec3.Cross(vHat, new Vec3(1, 0, 0));
        }
        var offset = perp.Normalized * offsetMetres;

        var coast = tApproach - tb;
        var lo = tApproach - ArrivalWindowShare * coast;
        var hi = tApproach + ArrivalWindowShare * coast;
        const double phi = 0.6180339887498949;
        var x1 = hi - phi * (hi - lo);
        var x2 = lo + phi * (hi - lo);
        var f1 = Cost(x1, out var v1);
        var f2 = Cost(x2, out var v2);
        for (var i = 0; i < ArrivalSearchIterations; i++)
        {
            if (f1 < f2)
            {
                hi = x2; x2 = x1; f2 = f1; v2 = v1;
                x1 = hi - phi * (hi - lo);
                f1 = Cost(x1, out v1);
            }
            else
            {
                lo = x1; x1 = x2; f1 = f2; v1 = v2;
                x2 = lo + phi * (hi - lo);
                f2 = Cost(x2, out v2);
            }
        }
        var best = f1 < f2 ? v1 : v2;
        var bestCost = System.Math.Min(f1, f2);
        if (!double.IsFinite(bestCost))
            return false;
        dv = best - s0.Velocity;
        return true;

        double Cost(double tArrive, out Vec3 v)
        {
            var aim = TwoBody.StateFromElements(mu, target, tArrive).Position + offset;
            if (!TryReach(mu, s0, tb, tArrive, aim, out v))
                return double.PositiveInfinity;
            return (v - s0.Velocity).Magnitude;
        }
    }

    /// <summary>Newton's method on the burn velocity: the path from <paramref name="s0"/> at <paramref name="t0"/> is at <paramref name="aim"/> at <paramref name="t1"/>.</summary>
    public static bool TryReach(double mu, StateVector s0, double t0, double t1, Vec3 aim, out Vec3 v)
    {
        v = s0.Velocity;
        var h = System.Math.Max(1e-3, 1e-7 * v.Magnitude);
        for (var i = 0; i < NewtonIterations; i++)
        {
            if (!TryPosition(mu, s0.Position, v, t0, t1, out var p))
                return false;
            var err = p - aim;
            if (err.Magnitude < ArrivalToleranceMetres)
                return true;
            if (!TryPosition(mu, s0.Position, v + new Vec3(h, 0, 0), t0, t1, out var px)
                || !TryPosition(mu, s0.Position, v + new Vec3(0, h, 0), t0, t1, out var py)
                || !TryPosition(mu, s0.Position, v + new Vec3(0, 0, h), t0, t1, out var pz))
                return false;
            var cx = (px - p) / h;
            var cy = (py - p) / h;
            var cz = (pz - p) / h;
            // Solve [cx cy cz] x = -err (Cramer's rule).
            var det = Vec3.Dot(cx, Vec3.Cross(cy, cz));
            if (!(System.Math.Abs(det) > 1e-30))
                return false;
            var rhs = err * -1.0;
            var x = new Vec3(
                Vec3.Dot(rhs, Vec3.Cross(cy, cz)) / det,
                Vec3.Dot(cx, Vec3.Cross(rhs, cz)) / det,
                Vec3.Dot(cx, Vec3.Cross(cy, rhs)) / det);
            // A step larger than the orbital speed is a corrector running away, not a correction.
            if (!(x.Magnitude < v.Magnitude))
                return false;
            v += x;
        }
        return TryPosition(mu, s0.Position, v, t0, t1, out var last) && (last - aim).Magnitude < ArrivalToleranceMetres;
    }

    private static bool TryPosition(double mu, Vec3 r, Vec3 v, double t0, double t1, out Vec3 p)
    {
        p = default;
        try
        {
            var el = TwoBody.ElementsFromState(mu, new StateVector(r, v), t0);
            p = TwoBody.StateFromElements(mu, el, t1).Position;
            return double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z);
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
