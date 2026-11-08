// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Plan 1581: the transfer from any closed orbit about a body to a target body that orbits the same centre, with no "circular orbit" precondition. The Hohmann-style aim needs the target's orbit radius
/// outside or inside everything the craft's orbit reaches; a craft in a 4 by 6 Gm star orbit beside a planet whose orbit lies in that range has neither. Here the departure point on the craft's own orbit and
/// the flight time are searched (Lambert from the craft's position to where the target will be, a little off its centre so the path does not run into it), minimising the burn, then the best cells polished.
/// Plan 1584: the flight time may span several turns (<see cref="MaxRevolutions"/>): from an orbit close to the target's the cheap transfer is a phasing one, a slightly different orbit for a turn or more
/// until the planet is where the craft arrives, a few hundred m/s where a one-turn transfer costs thousands. The default looks over a whole synodic period of departures (the owner's rule: the cheapest
/// plan, however long the wait; only ASAP trades cost for time).
/// </summary>
public static class OrbitOverlapTransfer
{
    /// <summary>The result: the burn, the arrival time, the cost and how near the new orbit passes the target's centre.</summary>
    public readonly record struct Result(ManoeuvreNode Node, double DeltaV, double ArrivalUt, double MissMetres, double DepartureRadius, double ArrivalRadius, double TransferSemiMajorAxis, int Revolutions = 0, bool UpperBranch = false, double ArrivalSpeed = 0.0);

    /// <summary>
    /// Plan 1590: the departure node of <paramref name="plan"/>'s path (same departure, flight time and Lambert branch) aimed <paramref name="offsetMetres"/> off the target's centre in the B-plane
    /// (<see cref="SafeEncounter.OffsetDirection"/>), with its cost and the speed relative to the target on arrival. The plan itself aims a fixed share of the sphere radially outward.
    /// </summary>
    public static bool TryAimedNode(
        double mu, OrbitalElements craft, OrbitalElements target, Result plan, double offsetMetres, out ManoeuvreNode node, out double deltaV, out double arrivalSpeed)
    {
        node = default;
        deltaV = 0.0;
        arrivalSpeed = 0.0;
        var td = plan.Node.UniversalTime;
        var tof = plan.ArrivalUt - td;
        var c = TwoBody.StateFromElements(mu, craft, td);
        var t = TwoBody.StateFromElements(mu, target, td + tof);
        var normal = Vec3.Cross(c.Position, c.Velocity).Normalized;
        if (!Lambert.TrySolve(mu, c.Position, t.Position, tof, normal, plan.Revolutions, plan.UpperBranch, out _, out var centreArrival))
            return false;
        var relative = centreArrival - t.Velocity;
        var aim = t.Position + SafeEncounter.OffsetDirection(t.Position, relative) * offsetMetres;
        if (!Lambert.TrySolve(mu, c.Position, aim, tof, normal, plan.Revolutions, plan.UpperBranch, out var v1, out var v2))
            return false;
        var burn = v1 - c.Velocity;
        var basis = OrbitalBasis.FromState(c.Position, c.Velocity);
        node = new ManoeuvreNode(td, Vec3.Dot(burn, basis.Prograde), Vec3.Dot(burn, basis.Normal), Vec3.Dot(burn, basis.Radial));
        deltaV = burn.Magnitude;
        arrivalSpeed = (v2 - t.Velocity).Magnitude;
        return true;
    }

    /// <summary>Samples of the scan for the sphere's entry in <see cref="QuickPeriapsis"/>.</summary>
    private const int QuickScanSamples = 800;

    /// <summary>
    /// Plan 1590: the periapsis radius (m from the target's centre) of the encounter of the node <see cref="TryAimedNode"/> builds for <paramref name="offsetMetres"/>, by the patched-conic construction done directly
    /// on the two orbits round the planned arrival (scan for the entry to the target's sphere, bisect it, take the hyperbola of the relative state there). The map's own sampled search costs tens of ms a time
    /// (several turns of the orbit); this is the same geometry in a fraction of one, to find the offset whose periapsis is the wanted one, and the map's path then finishes the job.
    /// </summary>
    public static double? QuickPeriapsis(double mu, OrbitalElements craft, OrbitalElements target, double targetMu, double targetSoi, Result plan, double offsetMetres)
    {
        var td = plan.Node.UniversalTime;
        var tof = plan.ArrivalUt - td;
        var c = TwoBody.StateFromElements(mu, craft, td);
        var t = TwoBody.StateFromElements(mu, target, td + tof);
        var normal = Vec3.Cross(c.Position, c.Velocity).Normalized;
        if (!Lambert.TrySolve(mu, c.Position, t.Position, tof, normal, plan.Revolutions, plan.UpperBranch, out _, out var centreArrival))
            return null;
        var aim = t.Position + SafeEncounter.OffsetDirection(t.Position, centreArrival - t.Velocity) * offsetMetres;
        if (!Lambert.TrySolve(mu, c.Position, aim, tof, normal, plan.Revolutions, plan.UpperBranch, out var v1, out _))
            return null;
        var after = TwoBody.ElementsFromState(mu, new StateVector(c.Position, v1), td, craft.BodyRefId);
        if (after.Eccentricity >= 1.0 || !(after.SemiMajorAxis > 0.0))
            return null;
        var period = TwoBody.Period(mu, after.SemiMajorAxis);
        var turn = System.Math.Min(tof, period);
        var window = System.Math.Min(0.5 * turn, System.Math.Max(0.2 * turn, 2.0 * targetSoi / System.Math.Max(plan.ArrivalSpeed, 1.0)));
        var from = System.Math.Max(td, plan.ArrivalUt - window);
        var step = (plan.ArrivalUt + window - from) / QuickScanSamples;
        (double Distance, StateVector Craft, StateVector Target) At(double time)
        {
            var a = TwoBody.StateFromElements(mu, after, time);
            var b = TwoBody.StateFromElements(mu, target, time);
            return ((a.Position - b.Position).Magnitude, a, b);
        }
        var previous = from;
        for (var s = 0; s <= QuickScanSamples; s++)
        {
            var time = from + step * s;
            if (At(time).Distance > targetSoi)
            {
                previous = time;
                continue;
            }
            if (s == 0)
                return null;
            double lo = previous, hi = time;
            for (var i = 0; i < 40; i++)
            {
                var mid = 0.5 * (lo + hi);
                if (At(mid).Distance > targetSoi)
                    lo = mid;
                else
                    hi = mid;
            }
            var entry = At(hi);
            var r = entry.Craft.Position - entry.Target.Position;
            var v = entry.Craft.Velocity - entry.Target.Velocity;
            var h = Vec3.Cross(r, v).Magnitude;
            var energy = 0.5 * v.Magnitude * v.Magnitude - targetMu / r.Magnitude;
            var e = System.Math.Sqrt(System.Math.Max(0.0, 1.0 + 2.0 * energy * h * h / (targetMu * targetMu)));
            return h * h / targetMu / (1.0 + e);
        }
        return null;
    }

    private const int FlightSteps = 120;

    /// <summary>Departure rows of the search per craft period.</summary>
    private const double RowsPerPeriod = 14.0;

    /// <summary>The departures searched span the synodic period of the two orbits, but at most this many craft periods.</summary>
    public const double MaxHorizonPeriods = 16.0;

    /// <summary>The most whole turns a flight may take about the centre body.</summary>
    public const int MaxRevolutions = 4;

    /// <summary>The aim point is this share of the target's sphere radius outside its centre (away from the centre body).</summary>
    public const double AimOffsetShare = 0.1;

    /// <summary>
    /// The cheapest burn from <paramref name="craft"/> (about a body of <paramref name="mu"/>) at or after <paramref name="startUt"/> plus <paramref name="leadSeconds"/> that brings it to
    /// <paramref name="target"/>'s sphere of influence (<paramref name="targetSoi"/>), looking <paramref name="horizonSeconds"/> ahead for the departure (when zero: the synodic period of the two
    /// orbits, at least the craft's period and at most <see cref="MaxHorizonPeriods"/> of them). With <paramref name="asap"/> the earliest departure that costs within
    /// <see cref="CheapestTransfer.AsapCostFactor"/> of the cheapest instead.
    /// </summary>
    public static bool TryPlan(
        double mu, OrbitalElements craft, OrbitalElements target, double startUt, double leadSeconds, double targetSoi, double horizonSeconds, out Result result, bool asap = false)
    {
        result = default;
        if (!(mu > 0.0) || !(craft.SemiMajorAxis > 0.0) || craft.Eccentricity >= 1.0 || !(target.SemiMajorAxis > 0.0) || target.Eccentricity >= 1.0)
            return false;
        var craftPeriod = TwoBody.Period(mu, craft.SemiMajorAxis);
        var targetPeriod = TwoBody.Period(mu, target.SemiMajorAxis);
        var minPeriod = System.Math.Min(craftPeriod, targetPeriod);
        var t0 = startUt + System.Math.Max(0.0, leadSeconds);
        var rate = System.Math.Abs(1.0 / craftPeriod - 1.0 / targetPeriod);
        var synodic = rate > 1e-18 ? 1.0 / rate : double.PositiveInfinity;
        var horizon = horizonSeconds > 0.0
            ? horizonSeconds
            : System.Math.Clamp(synodic, craftPeriod, MaxHorizonPeriods * craftPeriod);
        var departureSteps = (int)System.Math.Clamp(System.Math.Ceiling(RowsPerPeriod * horizon / craftPeriod), 40.0, 260.0);
        var offset = AimOffsetShare * targetSoi;
        var tofLo = 0.05 * minPeriod;
        var tofHi = (MaxRevolutions + 1.2) * System.Math.Max(craftPeriod, targetPeriod);

        double Cost(double td, double tof, int revolutions, bool upper, out Vec3 burn)
        {
            burn = default;
            if (td < t0 || tof < tofLo * 0.5)
                return double.PositiveInfinity;
            var c = TwoBody.StateFromElements(mu, craft, td);
            var tp = TwoBody.StateFromElements(mu, target, td + tof).Position;
            var aim = tp + tp.Normalized * offset;
            var normal = Vec3.Cross(c.Position, c.Velocity).Normalized;
            if (!Lambert.TrySolve(mu, c.Position, aim, tof, normal, revolutions, upper, out var v1, out _))
                return double.PositiveInfinity;
            burn = v1 - c.Velocity;
            return burn.Magnitude;
        }

        var grid = new double[departureSteps + 1, FlightSteps + 1];
        var gridCode = new byte[departureSteps + 1, FlightSteps + 1];
        System.Threading.Tasks.Parallel.For(0, departureSteps + 1, i =>
        {
            var td = t0 + horizon * i / departureSteps;
            for (var j = 0; j <= FlightSteps; j++)
            {
                var tof = tofLo + (tofHi - tofLo) * j / FlightSteps;
                var cell = double.PositiveInfinity;
                byte cellCode = 0;
                var maxRev = System.Math.Min(MaxRevolutions, (int)(tof / (0.5 * minPeriod)));
                for (var n = 0; n <= maxRev; n++)
                {
                    for (var u = 0; u < (n == 0 ? 1 : 2); u++)
                    {
                        var cost = Cost(td, tof, n, u == 1, out _);
                        if (cost < cell)
                        {
                            cell = cost;
                            cellCode = (byte)(n * 2 + u);
                        }
                    }
                }
                grid[i, j] = cell;
                gridCode[i, j] = cellCode;
            }
        });
        var best = double.PositiveInfinity;
        for (var i = 0; i <= departureSteps; i++)
            for (var j = 0; j <= FlightSteps; j++)
                best = System.Math.Min(best, grid[i, j]);
        if (!double.IsFinite(best))
            return false;
        var stepT0 = horizon / departureSteps;
        var stepF0 = (tofHi - tofLo) / FlightSteps;

        // Polishes a cell: a pattern search over the departure and the flight time (the flight time only when the departure is held, ASAP).
        (double Cost, double Td, double Tof) Polish(int i, int j, bool holdDeparture)
        {
            var td = t0 + horizon * i / departureSteps;
            var tof = tofLo + (tofHi - tofLo) * j / FlightSteps;
            var rev = gridCode[i, j] / 2;
            var upper = gridCode[i, j] % 2 == 1;
            var cost = grid[i, j];
            var stepT = holdDeparture ? 0.0 : stepT0;
            var stepF = stepF0;
            for (var iteration = 0; iteration < 80 && (stepT > 1.0 || stepF > 1.0); iteration++)
            {
                var moved = false;
                foreach (var (dt, df) in new[] { (stepT, 0.0), (-stepT, 0.0), (0.0, stepF), (0.0, -stepF) })
                {
                    if (System.Math.Abs(dt) < 1e-9 && System.Math.Abs(df) < 1e-9)
                        continue;
                    var trial = Cost(td + dt, tof + df, rev, upper, out _);
                    if (trial < cost)
                    {
                        cost = trial;
                        td += dt;
                        tof += df;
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
            return (cost, td, tof);
        }

        (double Cost, double Td, double Tof, int Rev, bool Upper) pick;
        if (asap)
        {
            // Plan 1584: ASAP takes the earliest departure row that has a flight within AsapCostFactor of the cheapest cell, and polishes only the flight time there.
            pick = (double.PositiveInfinity, t0, tofLo, 0, false);
            for (var i = 0; i <= departureSteps && !double.IsFinite(pick.Cost); i++)
            {
                var rowBest = -1;
                for (var j = 0; j <= FlightSteps; j++)
                {
                    if (grid[i, j] <= CheapestTransfer.AsapCostFactor * best && (rowBest < 0 || grid[i, j] < grid[i, rowBest]))
                        rowBest = j;
                }
                if (rowBest >= 0)
                {
                    var p = Polish(i, rowBest, holdDeparture: true);
                    pick = (p.Cost, p.Td, p.Tof, gridCode[i, rowBest] / 2, gridCode[i, rowBest] % 2 == 1);
                }
            }
        }
        else
        {
            // The cheapest: the few best local minima of the grid, each polished, the lowest kept.
            var minima = new List<(int I, int J, double Cost)>();
            for (var i = 0; i <= departureSteps; i++)
                for (var j = 0; j <= FlightSteps; j++)
                {
                    var c = grid[i, j];
                    if (!double.IsFinite(c) || c > 3.0 * best)
                        continue;
                    var isMin = true;
                    for (var di = -1; di <= 1 && isMin; di++)
                        for (var dj = -1; dj <= 1; dj++)
                        {
                            int ii = i + di, jj = j + dj;
                            if ((di == 0 && dj == 0) || ii < 0 || jj < 0 || ii > departureSteps || jj > FlightSteps)
                                continue;
                            if (grid[ii, jj] < c)
                            {
                                isMin = false;
                                break;
                            }
                        }
                    if (isMin)
                        minima.Add((i, j, c));
                }
            minima.Sort((x, y) => x.Cost.CompareTo(y.Cost));
            if (minima.Count > 6)
                minima.RemoveRange(6, minima.Count - 6);
            pick = (double.PositiveInfinity, t0, tofLo, 0, false);
            foreach (var (i, j, _) in minima)
            {
                var p = Polish(i, j, holdDeparture: false);
                if (p.Cost < pick.Cost)
                    pick = (p.Cost, p.Td, p.Tof, gridCode[i, j] / 2, gridCode[i, j] % 2 == 1);
            }
        }
        if (!double.IsFinite(pick.Cost))
            return false;
        best = pick.Cost;
        var bestTd = pick.Td;
        var bestTof = pick.Tof;

        Cost(bestTd, bestTof, pick.Rev, pick.Upper, out var burnVector);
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
            var window = 0.2 * System.Math.Min(bestTof, TwoBody.Period(mu, afterElements.SemiMajorAxis));
            var from = bestTd + bestTof - window;
            var span = 2.0 * window;
            for (var s = 0; s <= samples + 1; s++)
            {
                // The last sample is the planned arrival itself (the scan's step can be wider than the target's sphere).
                var t = s == samples + 1 ? bestTd + bestTof : from + span * s / samples;
                var d = (TwoBody.StateFromElements(mu, afterElements, t).Position - TwoBody.StateFromElements(mu, target, t).Position).Magnitude;
                miss = System.Math.Min(miss, d);
            }
        }
        var arrivalRadius = TwoBody.StateFromElements(mu, target, bestTd + bestTof).Position.Magnitude;
        result = new Result(node, best, bestTd + bestTof, miss, state.Position.Magnitude, arrivalRadius, afterElements.SemiMajorAxis, pick.Rev, pick.Upper);
        if (TryAimedNode(mu, craft, target, result, 0.0, out _, out _, out var arrivalSpeed))
            result = result with { ArrivalSpeed = arrivalSpeed };
        return true;
    }
}
