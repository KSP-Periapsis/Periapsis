// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Plan 1581: the transfer from any closed orbit about a body to a target body that orbits the same centre, with no "circular orbit" precondition. The Hohmann-style aim needs the target's orbit radius
/// outside or inside everything the craft's orbit reaches; a craft in a 4 by 6 Gm star orbit beside a planet whose orbit lies in that range has neither. Here the departure point on the craft's own orbit and
/// the flight time are searched (Lambert from the craft's position to where the target will be, a little off its centre so the path does not run into it), minimising the burn, then the best cell polished.
/// </summary>
public static class OrbitOverlapTransfer
{
    /// <summary>The result: the burn, the arrival time, the cost and how near the new orbit passes the target's centre.</summary>
    public readonly record struct Result(ManoeuvreNode Node, double DeltaV, double ArrivalUt, double MissMetres, double DepartureRadius, double ArrivalRadius, double TransferSemiMajorAxis);

    private const int DepartureSteps = 120;
    private const int FlightSteps = 80;

    /// <summary>The aim point is this share of the target's sphere radius outside its centre (away from the centre body).</summary>
    public const double AimOffsetShare = 0.1;

    /// <summary>
    /// The cheapest burn from <paramref name="craft"/> (about a body of <paramref name="mu"/>) at or after <paramref name="startUt"/> plus <paramref name="leadSeconds"/> that brings it to
    /// <paramref name="target"/>'s sphere of influence (<paramref name="targetSoi"/>), looking <paramref name="horizonSeconds"/> ahead for the departure (the craft's period when zero).
    /// </summary>
    public static bool TryPlan(
        double mu, OrbitalElements craft, OrbitalElements target, double startUt, double leadSeconds, double targetSoi, double horizonSeconds, out Result result)
    {
        result = default;
        if (!(mu > 0.0) || !(craft.SemiMajorAxis > 0.0) || craft.Eccentricity >= 1.0 || !(target.SemiMajorAxis > 0.0) || target.Eccentricity >= 1.0)
            return false;
        var craftPeriod = TwoBody.Period(mu, craft.SemiMajorAxis);
        var targetPeriod = TwoBody.Period(mu, target.SemiMajorAxis);
        var t0 = startUt + System.Math.Max(0.0, leadSeconds);
        var horizon = horizonSeconds > 0.0 ? horizonSeconds : craftPeriod;
        var offset = AimOffsetShare * targetSoi;
        var tofLo = 0.05 * System.Math.Min(craftPeriod, targetPeriod);
        var tofHi = 1.2 * System.Math.Max(craftPeriod, targetPeriod);

        double Cost(double td, double tof, out Vec3 burn)
        {
            burn = default;
            if (td < t0 || tof < tofLo * 0.5)
                return double.PositiveInfinity;
            var c = TwoBody.StateFromElements(mu, craft, td);
            var tp = TwoBody.StateFromElements(mu, target, td + tof).Position;
            var aim = tp + tp.Normalized * offset;
            var normal = Vec3.Cross(c.Position, c.Velocity).Normalized;
            if (!Lambert.TrySolve(mu, c.Position, aim, tof, normal, out var v1, out _))
                return double.PositiveInfinity;
            burn = v1 - c.Velocity;
            return burn.Magnitude;
        }

        var best = double.PositiveInfinity;
        var bestTd = t0;
        var bestTof = tofLo;
        for (var i = 0; i <= DepartureSteps; i++)
        {
            var td = t0 + horizon * i / DepartureSteps;
            for (var j = 0; j <= FlightSteps; j++)
            {
                var tof = tofLo + (tofHi - tofLo) * j / FlightSteps;
                var cost = Cost(td, tof, out _);
                if (cost < best)
                {
                    best = cost;
                    bestTd = td;
                    bestTof = tof;
                }
            }
        }
        if (!double.IsFinite(best))
            return false;
        var stepT = horizon / DepartureSteps;
        var stepF = (tofHi - tofLo) / FlightSteps;
        for (var iteration = 0; iteration < 80 && (stepT > 1.0 || stepF > 1.0); iteration++)
        {
            var moved = false;
            foreach (var (dt, df) in new[] { (stepT, 0.0), (-stepT, 0.0), (0.0, stepF), (0.0, -stepF) })
            {
                var cost = Cost(bestTd + dt, bestTof + df, out _);
                if (cost < best)
                {
                    best = cost;
                    bestTd += dt;
                    bestTof += df;
                    moved = true;
                    break;
                }
            }
            if (!moved)
            {
                stepT *= 0.5;
                stepF *= 0.5;
            }
        }

        Cost(bestTd, bestTof, out var burnVector);
        var state = TwoBody.StateFromElements(mu, craft, bestTd);
        var basis = OrbitalBasis.FromState(state.Position, state.Velocity);
        var node = new ManoeuvreNode(bestTd, Vec3.Dot(burnVector, basis.Prograde), Vec3.Dot(burnVector, basis.Normal), Vec3.Dot(burnVector, basis.Radial));
        var after = state.Velocity + burnVector;
        var afterElements = TwoBody.ElementsFromState(mu, new StateVector(state.Position, after), bestTd, craft.BodyRefId);
        // How near the new orbit passes the target's centre: the distance by a fine scan round the planned arrival.
        var miss = double.PositiveInfinity;
        if (afterElements.Eccentricity < 1.0 && afterElements.SemiMajorAxis > 0.0)
        {
            const int samples = 2000;
            var from = bestTd + 0.8 * bestTof;
            var span = 0.4 * bestTof;
            for (var s = 0; s <= samples + 1; s++)
            {
                // The last sample is the planned arrival itself (the scan's step can be wider than the target's sphere).
                var t = s == samples + 1 ? bestTd + bestTof : from + span * s / samples;
                var d = (TwoBody.StateFromElements(mu, afterElements, t).Position - TwoBody.StateFromElements(mu, target, t).Position).Magnitude;
                miss = System.Math.Min(miss, d);
            }
        }
        var arrivalRadius = TwoBody.StateFromElements(mu, target, bestTd + bestTof).Position.Magnitude;
        result = new Result(node, best, bestTd + bestTof, miss, state.Position.Magnitude, arrivalRadius, afterElements.SemiMajorAxis);
        return true;
    }
}
