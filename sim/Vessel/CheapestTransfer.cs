// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Plan 1581: the departure burn of the cheapest transfer from a parking orbit about one planet to another planet, at the next window. The old planner timed the escape at the Hohmann phase and then
/// walked the burn until the path touched the target's sphere, so with a tilted, eccentric target it either gave up on the window or paid a large plane change (2036 m/s from a 100 km orbit
/// to the innermost planet against the chart's 1690). This one searches the pork-chop plot instead: for each departure time round the window and each flight time, the heliocentric conic (Lambert)
/// from the home planet to where the target will be at arrival gives the excess velocity needed, and the cost is the cheapest single burn from the parking orbit that leaves along it (the burn point is
/// searched round the orbit, so a plane change lands where it costs little). The cheapest cells are polished by shooting: the actual sphere-exit state of the burn is flown, a Lambert from it to the
/// target's arrival position says how far the velocity is off, and the excess velocity is corrected until the path meets the target's centre.
/// </summary>
public static class CheapestTransfer
{
    /// <summary>Departure times in the search grid.</summary>
    public const int DepartureSteps = 72;

    /// <summary>Flight times in the search grid.</summary>
    public const int FlightSteps = 48;

    /// <summary>Burn points round the parking orbit tried for each cell.</summary>
    public const int BurnPoints = 36;

    /// <summary>The search reaches this far (a share of the synodic period) each side of the window's departure time.</summary>
    public const double WindowHalfSpanShare = 0.3;

    /// <summary>"As soon as possible" takes the earliest departure that costs no more than this multiple of the cheapest one in the window.</summary>
    public const double AsapCostFactor = 1.35;

    /// <summary>The result: the departure node, its cost and the planned arrival.</summary>
    public readonly record struct Result(ManoeuvreNode Node, double DeltaV, double ArrivalUt, double MissMetres, double VInfinity, double HelioDepartureUt = 0.0, double ArrivalSpeed = 0.0);

    /// <summary>Diagnostics of the last search: the cheapest cost of each departure row of the grid (m/s), the time of the first row and the spacing (s).</summary>
    public static double[] LastRowCosts { get; private set; } = [];

    public static double LastRowStart { get; private set; }

    /// <summary>Diagnostics: one line per shot of the last search.</summary>
    public static List<string> Trace { get; } = new();

    public static double LastRowStep { get; private set; }

    /// <summary>Diagnostics of the last search.</summary>
    public static (int Cells, int Candidates, int ShotPaths) Last { get; private set; }

    /// <summary>
    /// The burn from the parking state (<paramref name="r"/>, <paramref name="vPark"/>, about a body of <paramref name="mu"/>) whose escape hyperbola has the excess velocity <paramref name="vInfinity"/>
    /// (closed form: the orbit plane holds the burn point and the asymptote; its eccentricity follows from the angle between them).
    /// </summary>
    public static Vec3 EjectionBurn(double mu, Vec3 r, Vec3 vPark, Vec3 vInfinity)
    {
        var vInf = vInfinity.Magnitude;
        var r0 = r.Magnitude;
        var rHat = r / r0;
        if (!(vInf > 1e-6))
            return rHat * System.Math.Sqrt(2.0 * mu / r0) - vPark;
        var s = vInfinity / vInf;
        var cosA = System.Math.Clamp(Vec3.Dot(rHat, s), -1.0, 1.0);
        var alpha = System.Math.Acos(cosA);
        var sinA = System.Math.Sin(alpha);
        var a = mu / (vInf * vInf);
        var u = (r0 * sinA + System.Math.Sqrt(r0 * r0 * sinA * sinA + 4.0 * a * r0 * (1.0 - cosA))) / (2.0 * a);
        var e = System.Math.Sqrt(1.0 + u * u);
        var p = a * u * u;
        var vp = System.Math.Sqrt(vInf * vInf + 2.0 * mu / r0);
        Vec3 v0;
        if (!(p > 1e-9 * r0) || sinA < 1e-9)
        {
            v0 = rHat * vp;
        }
        else
        {
            var h = System.Math.Sqrt(mu * p);
            var nuInf = System.Math.Acos(-1.0 / e);
            var nu0 = nuInf - alpha;
            var vr = mu / h * e * System.Math.Sin(nu0);
            var vt = h / r0;
            var w = (s - rHat * cosA).Normalized;
            v0 = rHat * vr + w * vt;
        }
        return v0 - vPark;
    }

    /// <summary>The node components (prograde, normal, radial) of an inertial burn vector at a parking state.</summary>
    private static (double Prograde, double Normal, double Radial) Components(Vec3 r, Vec3 v, Vec3 burn)
    {
        var basis = OrbitalBasis.FromState(r, v);
        return (Vec3.Dot(burn, basis.Prograde), Vec3.Dot(burn, basis.Normal), Vec3.Dot(burn, basis.Radial));
    }

    /// <summary>
    /// The cheapest transfer from <paramref name="chaser"/>'s parking orbit about <paramref name="home"/> to <paramref name="target"/> (both about <paramref name="star"/>), departing within
    /// <see cref="WindowHalfSpanShare"/> of a synodic period either side of <paramref name="anchorUt"/> (the window's time, shared with the alarm clock), or, with <paramref name="asap"/>, the earliest
    /// departure in that span that costs within <see cref="AsapCostFactor"/> of the cheapest.
    /// </summary>
    public static bool TryPlan(
        RailsVessel chaser,
        IReadOnlyList<BodyRecord> bodies,
        BodyRecord home,
        BodyRecord star,
        BodyRecord target,
        double anchorUt,
        double hohmannVInfinity,
        double hohmannSeconds,
        bool asap,
        out Result result)
    {
        result = default;
        Trace.Clear();
        if (home.Ephemeris is not { } homeEph || target.Ephemeris is not { } targetEph || !(chaser.Elements.SemiMajorAxis > 0.0) || chaser.Elements.Eccentricity >= 1.0)
            return false;
        var mu = home.Mu;
        var starMu = star.Mu;
        var radius = chaser.Elements.SemiMajorAxis;
        var period = TwoBody.Period(mu, radius);
        if (!(period > 0.0) || !double.IsFinite(period))
            return false;
        var nowUt = chaser.UniversalTime;
        var eInf = 1.0 + radius * hohmannVInfinity * hohmannVInfinity / mu;
        var exit = InterplanetaryAim.SecondsToSphereEdge(mu, radius, eInf, home.SphereOfInfluenceRadius);
        var n1 = TwoBody.MeanMotion(starMu, homeEph.Elements.SemiMajorAxis);
        var n2 = TwoBody.MeanMotion(starMu, targetEph.Elements.SemiMajorAxis);
        if (System.Math.Abs(n1 - n2) < 1e-18)
            return false;
        var synodic = OrbitalMath.TwoPi / System.Math.Abs(n1 - n2);
        var half = WindowHalfSpanShare * synodic;
        // The first departure is a parking period after the soonest one, so every point of the parking orbit can still be the burn point (at the soonest, only the craft's own place is).
        var earliest = nowUt + 60.0 + exit + period;

        // The windows to look at: the anchor's, and the one before it when its span has not ended (the clock is inside it).
        // The window whose span still holds the clock is the current one: the alarm clock has already moved on to the next (its first window after now), but the player at the window's time, or a
        // day into it, plans that one, not the one a synodic period later. Otherwise the anchor's.
        var anchors = new List<double> { anchorUt - synodic + half > earliest ? anchorUt - synodic : anchorUt };

        var flown = new List<Result>();
        var cells = 0;
        var candidatesFlown = 0;
        var shot = 0;
        foreach (var anchor in anchors)
        {
            var lo = System.Math.Max(anchor - half, earliest);
            var hi = anchor + half;
            if (hi <= lo + 3600.0)
                continue;

            // ---- the grid ----
            var cost = new double[DepartureSteps + 1, FlightSteps + 1];
            var bestTb = new double[DepartureSteps + 1, FlightSteps + 1];
            for (var i = 0; i <= DepartureSteps; i++)
            {
                var td = lo + (hi - lo) * i / DepartureSteps;
                var homeState = TwoBody.StateFromElements(starMu, homeEph.Elements, td);
                var h = Vec3.Cross(homeState.Position, homeState.Velocity).Normalized;
                var parking = new (double Tb, Vec3 R, Vec3 V)[BurnPoints];
                for (var k = 0; k < BurnPoints; k++)
                {
                    var tb = td - exit - period + period * (k + 1) / BurnPoints;
                    var ps = TwoBody.StateFromElements(mu, chaser.Elements, tb);
                    parking[k] = (tb, ps.Position, ps.Velocity);
                }
                for (var j = 0; j <= FlightSteps; j++)
                {
                    cells++;
                    var tof = hohmannSeconds * (0.5 + 1.2 * j / FlightSteps);
                    cost[i, j] = double.PositiveInfinity;
                    var arrival = TwoBody.StateFromElements(starMu, targetEph.Elements, td + tof).Position;
                    if (!Lambert.TrySolve(starMu, homeState.Position, arrival, tof, h, out var v1, out _))
                        continue;
                    var vinf = v1 - homeState.Velocity;
                    for (var k = 0; k < BurnPoints; k++)
                    {
                        if (parking[k].Tb < nowUt + 59.0)
                            continue;
                        var c = EjectionBurn(mu, parking[k].R, parking[k].V, vinf).Magnitude;
                        if (c < cost[i, j])
                        {
                            cost[i, j] = c;
                            bestTb[i, j] = parking[k].Tb;
                        }
                    }
                }
            }

            var rows = new double[DepartureSteps + 1];
            for (var i = 0; i <= DepartureSteps; i++)
            {
                rows[i] = double.PositiveInfinity;
                for (var j = 0; j <= FlightSteps; j++)
                    rows[i] = System.Math.Min(rows[i], cost[i, j]);
            }
            LastRowCosts = rows;
            LastRowStart = lo;
            LastRowStep = (hi - lo) / DepartureSteps;

            // ---- the cells to polish ----
            var picks = new List<(int I, int J, double Cost)>();
            if (asap)
            {
                var min = double.PositiveInfinity;
                for (var i = 0; i <= DepartureSteps; i++)
                    for (var j = 0; j <= FlightSteps; j++)
                        min = System.Math.Min(min, cost[i, j]);
                for (var i = 0; i <= DepartureSteps && picks.Count == 0; i++)
                {
                    var rowBest = -1;
                    for (var j = 0; j <= FlightSteps; j++)
                    {
                        if (cost[i, j] <= AsapCostFactor * min && (rowBest < 0 || cost[i, j] < cost[i, rowBest]))
                            rowBest = j;
                    }
                    if (rowBest >= 0)
                        picks.Add((i, rowBest, cost[i, rowBest]));
                }
            }
            else
            {
                for (var i = 0; i <= DepartureSteps; i++)
                    for (var j = 0; j <= FlightSteps; j++)
                    {
                        var c = cost[i, j];
                        if (!double.IsFinite(c))
                            continue;
                        var isMin = true;
                        for (var di = -1; di <= 1 && isMin; di++)
                            for (var dj = -1; dj <= 1; dj++)
                            {
                                int ii = i + di, jj = j + dj;
                                if ((di == 0 && dj == 0) || ii < 0 || jj < 0 || ii > DepartureSteps || jj > FlightSteps)
                                    continue;
                                if (cost[ii, jj] < c)
                                {
                                    isMin = false;
                                    break;
                                }
                            }
                        if (isMin)
                            picks.Add((i, j, c));
                    }
                picks.Sort((x, y) => x.Cost.CompareTo(y.Cost));
                if (picks.Count > 3)
                    picks.RemoveRange(3, picks.Count - 3);
                // The cost is flat near its lowest (a day's wait changes it by a few m/s): the earliest row within the tie share of the lowest is flown too and wins a tie.
                var lowest = double.PositiveInfinity;
                for (var i = 0; i <= DepartureSteps; i++)
                    for (var j = 0; j <= FlightSteps; j++)
                        lowest = System.Math.Min(lowest, cost[i, j]);
                for (var i = 0; i <= DepartureSteps; i++)
                {
                    var rowBest = -1;
                    for (var j = 0; j <= FlightSteps; j++)
                    {
                        if (cost[i, j] <= TieShare * lowest && (rowBest < 0 || cost[i, j] < cost[i, rowBest]))
                            rowBest = j;
                    }
                    if (rowBest >= 0)
                    {
                        picks.Add((i, rowBest, cost[i, rowBest]));
                        break;
                    }
                }
            }

            foreach (var pick in picks)
            {
                candidatesFlown++;
                var td0 = lo + (hi - lo) * pick.I / DepartureSteps;
                var tof0 = hohmannSeconds * (0.5 + 1.2 * pick.J / FlightSteps);
                // The burn points of the cell, cheapest first: the first may send the craft into a moon's sphere (the escape does not reach the star), then the next is tried.
                var cellState = TwoBody.StateFromElements(starMu, homeEph.Elements, td0);
                var cellNormal = Vec3.Cross(cellState.Position, cellState.Velocity).Normalized;
                var cellAim = TwoBody.StateFromElements(starMu, targetEph.Elements, td0 + tof0).Position;
                if (!Lambert.TrySolve(starMu, cellState.Position, cellAim, tof0, cellNormal, out var cellV1, out _))
                    continue;
                var cellVinf = cellV1 - cellState.Velocity;
                var options = new List<(double Cost, double Tb)>();
                for (var k = 0; k < BurnPoints; k++)
                {
                    var tb = td0 - exit - period + period * (k + 1) / BurnPoints;
                    if (tb < nowUt + 59.0)
                        continue;
                    var ps = TwoBody.StateFromElements(mu, chaser.Elements, tb);
                    options.Add((EjectionBurn(mu, ps.Position, ps.Velocity, cellVinf).Magnitude, tb));
                }
                options.Sort((x, y) => x.Cost.CompareTo(y.Cost));
                for (var o = 0; o < System.Math.Min(options.Count, 6); o++)
                {
                    if (TryShoot(chaser, bodies, home, star, target, td0, tof0, options[o].Tb, nowUt + 60.0, exit, ref shot, out var found))
                    {
                        flown.Add(found);
                        break;
                    }
                }
            }
        }

        Last = (cells, candidatesFlown, shot);
        // Among the paths that meet the target: the cheapest, or the earliest of those within the tie share of it (ASAP: the earliest of them all).
        var good = InterplanetaryAim.GoodShareOfSphere * target.SphereOfInfluenceRadius;
        var reaching = flown.FindAll(f => f.MissMetres < good);
        Result? chosenResult = null;
        if (reaching.Count > 0)
        {
            var cheapest = double.PositiveInfinity;
            foreach (var f in reaching)
                cheapest = System.Math.Min(cheapest, f.DeltaV);
            foreach (var f in reaching)
            {
                if ((asap || f.DeltaV <= TieShare * cheapest) && (chosenResult is not { } c || f.Node.UniversalTime < c.Node.UniversalTime))
                    chosenResult = f;
            }
        }
        else
        {
            foreach (var f in flown)
            {
                if (chosenResult is not { } c || f.MissMetres < c.MissMetres)
                    chosenResult = f;
            }
        }
        if (chosenResult is not { } chosen)
            return false;
        // Plan 1590: the path was aimed at the target's centre, and the target's pull bends it into the surface: aim off the centre, in the B-plane, until the periapsis the map draws is the wanted height.
        if (chosen.MissMetres < good && chosen.HelioDepartureUt > 0.0)
        {
            var td = chosen.HelioDepartureUt;
            var tof = chosen.ArrivalUt - td;
            var tb = chosen.Node.UniversalTime;
            var start = SafeEncounter.StartOffset(target, chosen.ArrivalSpeed);
            var aimed = chosen;
            Result lastShifted = chosen;
            foreach (var side in new[] { 1.0, -1.0 })
            {
                if (SafeEncounter.TrySolve(
                        off =>
                        {
                            if (!TryShoot(chaser, bodies, home, star, target, td, tof, tb, nowUt + 60.0, exit, ref shot, out var shifted, side * off))
                                return null;
                            lastShifted = shifted;
                            return shifted.Node;
                        },
                        n => SafeEncounter.DrawnPeriapsis(chaser, bodies, n, target.Id),
                        target, start, out var safeNode, out _))
                {
                    aimed = lastShifted with { Node = safeNode };
                    break;
                }
            }
            chosen = aimed;
            Last = (cells, candidatesFlown, shot);
        }
        result = chosen;
        return true;
    }

    /// <summary>Two transfers whose cost differs by less than this share count as equally cheap, and the earlier one is taken.</summary>
    public const double TieShare = 1.02;

    /// <summary>Plan 1590: a shot aimed off the target's centre is corrected until the path passes this near the aim point at the planned arrival (m).</summary>
    private const double AimToleranceMetres = 1500.0;

    /// <summary>
    /// Polishes one cell: from the cell's excess velocity, fly the burn at <paramref name="tb0"/> to the sphere's edge, ask Lambert for the velocity there that meets the target at the cell's arrival, and move
    /// the excess velocity by the difference until the path meets the target's centre (a few rounds), or, with <paramref name="offsetMetres"/> (plan 1590), the point that far off the centre in the arrival's B-plane.
    /// </summary>
    private static bool TryShoot(RailsVessel chaser, IReadOnlyList<BodyRecord> bodies, BodyRecord home, BodyRecord star, BodyRecord target, double td, double tof, double tb0, double earliestBurn, double exit, ref int shot, out Result result, double offsetMetres = 0.0)
    {
        result = default;
        var mu = home.Mu;
        var starMu = star.Mu;
        var homeEph = home.Ephemeris!.Value;
        var targetEph = target.Ephemeris!.Value;
        var arrivalUt = td + tof;
        var homeState = TwoBody.StateFromElements(starMu, homeEph.Elements, td);
        var h0 = Vec3.Cross(homeState.Position, homeState.Velocity).Normalized;
        var targetAtArrival = TwoBody.StateFromElements(starMu, targetEph.Elements, arrivalUt);
        var first = targetAtArrival.Position;
        if (!Lambert.TrySolve(starMu, homeState.Position, first, tof, h0, out var v1, out var vArrive))
            return false;
        var arrivalSpeed = (vArrive - targetAtArrival.Velocity).Magnitude;
        // Plan 1590: the aim point is moved off the target's centre in the B-plane of the arrival.
        var shift = offsetMetres != 0.0 ? SafeEncounter.OffsetDirection(first, vArrive - targetAtArrival.Velocity) * offsetMetres : Vec3.Zero;
        if (offsetMetres != 0.0 && !Lambert.TrySolve(starMu, homeState.Position, first + shift, tof, h0, out v1, out _))
            return false;
        var vinf = v1 - homeState.Velocity;
        var tb = tb0;
        var noPositions = new Dictionary<int, Vec3>();
        var ps = TwoBody.StateFromElements(mu, chaser.Elements, tb);
        var good = InterplanetaryAim.GoodShareOfSphere * target.SphereOfInfluenceRadius;
        Result? last = null;
        for (var round = 0; round < 10; round++)
        {
            shot++;
            var burn = EjectionBurn(mu, ps.Position, ps.Velocity, vinf);
            var (dp, dn, dr) = Components(ps.Position, ps.Velocity, burn);
            try
            {
                var pos = new Dictionary<int, Vec3>(bodies.Count);
                var vel = new Dictionary<int, Vec3>(bodies.Count);
                ForwardOrbitPath.PositionsAt(bodies, tb, noPositions, null, pos, vel);
                var atBurn = new RailsVessel(home.Id, chaser.Elements, tb);
                var after = RailsPropagator.ApplyImpulsiveDeltaVLocal(atBurn, bodies, pos, dp, dn, dr, vel);
                if (after.DominantBodyId != home.Id || after.Elements.Eccentricity <= 1.0)
                {
                    Trace.Add($"tb +{tb - chaser.UniversalTime:F0} round {round}: not an escape (dominant {after.DominantBodyId}, e {after.Elements.Eccentricity:F3}), burn {burn.Magnitude:F0}");
                    return last is { } l0 && Finish(l0, out result);
                }
                var pos2 = new Dictionary<int, Vec3>(bodies.Count);
                var vel2 = new Dictionary<int, Vec3>(bodies.Count);
                var horizon = tb + 12.0 * System.Math.Max(exit, 3600.0) + 86400.0;
                if (!PatchedPropagation.TryNextChange(bodies, home, after.Elements, tb, horizon, noPositions, null, pos2, vel2, out var tOut, out var newId) || newId != star.Id)
                {
                    Trace.Add($"tb +{tb - chaser.UniversalTime:F0} round {round}: no sphere change to the star found (new {newId})");
                    return last is { } l1 && Finish(l1, out result);
                }
                var rel = TwoBody.StateFromElements(mu, after.Elements, tOut);
                var inertial = new StateVector(rel.Position + pos2[home.Id], rel.Velocity + vel2[home.Id]);
                var (_, helio) = SphereOfInfluence.TransitionToBody(star, inertial, pos2[star.Id], vel2[star.Id], tOut);
                var miss = InterplanetaryAim.ClosestApproach(starMu, helio, targetEph.Elements, tOut);
                var node = new ManoeuvreNode(tb, dp, dn, dr);
                last = new Result(node, burn.Magnitude, arrivalUt, miss, vinf.Magnitude, td, arrivalSpeed);
                Trace.Add($"tb +{tb - chaser.UniversalTime:F0} round {round}: burn {burn.Magnitude:F0}, miss {miss:F0}");
                var aim = targetAtArrival.Position + shift;
                // An aim off the centre has to be met closely (the periapsis follows it); the centre aim only has to reach the sphere's middle.
                if (offsetMetres == 0.0 ? miss < 0.5 * good : (TwoBody.StateFromElements(starMu, helio, arrivalUt).Position - aim).Magnitude < AimToleranceMetres)
                    return Finish(last.Value, out result);

                var state = TwoBody.StateFromElements(starMu, helio, tOut);
                var normal = Vec3.Cross(state.Position, state.Velocity).Normalized;
                if (arrivalUt - tOut <= 3600.0 || !Lambert.TrySolve(starMu, state.Position, aim, arrivalUt - tOut, normal, out var vNeeded, out _))
                    return Finish(last.Value, out result);
                vinf += vNeeded - state.Velocity;
            }
            catch (ArgumentException)
            {
                return last is { } l3 && Finish(l3, out result);
            }
        }
        return last is { } l2 && Finish(l2, out result);
    }

    private static bool Finish(Result r, out Result o)
    {
        o = r;
        return true;
    }
}
