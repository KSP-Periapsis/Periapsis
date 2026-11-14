// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Plan 1570: the departure burn of a transfer from a parking orbit about one planet to another planet, found from the real geometry. The old plan burned prograde at the moment the planets had the
/// Hohmann phase, wherever the craft was on its parking orbit: the escape then left in any direction and the path missed the target planet by most of an orbit (a transfer to the innermost planet,
/// which needs the escape to leave against the home body's own motion, went out the other way). The burn is timed within the parking orbit so the escape asymptote leaves along (outward) or
/// against (inward) the home body's motion, then the time, the Δv and a normal component are adjusted until the heliocentric path passes inside the target's sphere of influence.
/// </summary>
public static class InterplanetaryAim
{
    /// <summary>The look for the burn time goes this far either side of the phase time, in steps of <see cref="CoarseStepSeconds"/> (parking orbits at this step keep the direction, the planets move on).</summary>
    public const int CoarseSteps = 60;

    /// <summary>Spacing of the first search over the departure time, seconds.</summary>
    public const double CoarseStepSeconds = 8000.0;

    /// <summary>The search stops once the path passes this far inside the target's sphere of influence (a share of its radius).</summary>
    public const double GoodShareOfSphere = 0.25;

    /// <summary>The most paths the refinement flies.</summary>
    public const int MaxRefinements = 300;

    /// <summary>Diagnostics of the last search: the paths flown and the miss it ended with (metres from the target's centre).</summary>
    public static (int Evaluations, double MissMetres) Last { get; private set; }

    /// <summary>The result of <see cref="TryAim"/>.</summary>
    /// <param name="Node">The departure burn.</param>
    /// <param name="MissMetres">How far from the target's centre the heliocentric path comes (its closest approach), m.</param>
    public readonly record struct Aim(ManoeuvreNode Node, double MissMetres);

    /// <summary>
    /// The departure burn from <paramref name="chaser"/>'s parking orbit about <paramref name="planet"/> to <paramref name="target"/> (both about <paramref name="star"/>). <paramref name="firstGuessUt"/> is when the
    /// planets have the Hohmann phase (the craft leaves its sphere then), <paramref name="heliocentricDeltaV"/> the signed Hohmann speed change at the home orbit (negative: inward) and
    /// <paramref name="burnDeltaV"/> the parking-orbit burn that gives its excess speed.
    /// </summary>
    public static bool TryAim(
        RailsVessel chaser,
        IReadOnlyList<BodyRecord> bodies,
        BodyRecord planet,
        BodyRecord star,
        BodyRecord target,
        double firstGuessUt,
        double heliocentricDeltaV,
        double burnDeltaV,
        double transferSeconds,
        int windows,
        out Aim aim)
    {
        aim = default;
        if (planet.Ephemeris is not { } planetEph || target.Ephemeris is not { } targetEph || !(chaser.Elements.SemiMajorAxis > 0.0) || chaser.Elements.Eccentricity >= 1.0)
            return false;
        var mu = planet.Mu;
        var radius = chaser.Elements.SemiMajorAxis;
        var vInf = System.Math.Abs(heliocentricDeltaV);
        var eInf = 1.0 + radius * vInf * vInf / mu;
        var nuInf = System.Math.Acos(-1.0 / eInf);
        var sign = heliocentricDeltaV >= 0.0 ? 1.0 : -1.0;
        var exitSeconds = SecondsToSphereEdge(mu, radius, eInf, planet.SphereOfInfluenceRadius);
        var parkingPeriod = TwoBody.Period(mu, radius);
        if (!(parkingPeriod > 0.0) || !double.IsFinite(parkingPeriod))
            return false;
        var nowUt = chaser.UniversalTime;

        // The parking orbit's state at any time (a closed Kepler orbit; the craft is not asked to be anywhere on it).
        StateVector Parking(double t) => TwoBody.StateFromElements(mu, chaser.Elements, t);

        // The best time within one parking orbit of t to burn: the asymptote of the escape (the burn point's position direction turned by the asymptote angle about the orbit normal)
        // along the home body's motion at the time it leaves, with the sign of the Hohmann burn.
        double Aligned(double t)
        {
            var best = t;
            var bestScore = double.NegativeInfinity;
            const int steps = 180;
            for (var i = 0; i <= steps; i++)
            {
                var tt = t - 0.5 * parkingPeriod + parkingPeriod * i / steps;
                var s = Parking(tt);
                var rHat = s.Position.Normalized;
                var nHat = Vec3.Cross(s.Position, s.Velocity).Normalized;
                var tHat = Vec3.Cross(nHat, rHat);
                var asymptote = rHat * System.Math.Cos(nuInf) + tHat * System.Math.Sin(nuInf);
                var wanted = TwoBody.StateFromElements(star.Mu, planetEph.Elements, tt + exitSeconds).Velocity.Normalized * sign;
                var score = Vec3.Dot(asymptote, wanted);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = tt;
                }
            }
            return best;
        }

        var noPositions = new Dictionary<int, Vec3>();
        var evaluations = 0;
        var home = planet;

        // How far the path passes from the target's centre for a burn at t with these Δv components.
        double Miss(double t, double dvPrograde, double dvNormal)
        {
            evaluations++;
            try
            {
                var pos = new Dictionary<int, Vec3>(bodies.Count);
                var vel = new Dictionary<int, Vec3>(bodies.Count);
                ForwardOrbitPath.PositionsAt(bodies, t, noPositions, null, pos, vel);
                var atBurn = new RailsVessel(home.Id, chaser.Elements, t);
                var after = RailsPropagator.ApplyImpulsiveDeltaVLocal(atBurn, bodies, pos, dvPrograde, dvNormal, 0.0, vel);
                if (after.DominantBodyId != home.Id || after.Elements.Eccentricity <= 1.0)
                    return double.PositiveInfinity;
                var pos2 = new Dictionary<int, Vec3>(bodies.Count);
                var vel2 = new Dictionary<int, Vec3>(bodies.Count);
                if (!PatchedPropagation.TryNextChange(bodies, home, after.Elements, t, t + 12.0 * exitSeconds + 86400.0, noPositions, null, pos2, vel2, out var tOut, out var newId) || newId != star.Id)
                    return double.PositiveInfinity;
                var rel = TwoBody.StateFromElements(mu, after.Elements, tOut);
                var inertial = new StateVector(rel.Position + pos2[home.Id], rel.Velocity + vel2[home.Id]);
                var (_, helio) = SphereOfInfluence.TransitionToBody(star, inertial, pos2[star.Id], vel2[star.Id], tOut);
                return ClosestApproach(star.Mu, helio, targetEph.Elements, tOut);
            }
            catch (ArgumentException)
            {
                return double.PositiveInfinity;
            }
        }

        var soi = target.SphereOfInfluenceRadius;
        var good = GoodShareOfSphere * soi;

        // One departure window: the aligned burn at the phase time, the times round it (the phase is only right for circular, coplanar orbits), then the time, the prograde burn and a normal
        // component stepped (a step that helps is widened, one that does not is halved) until the path passes inside the sphere.
        Aim? Window(double anchor)
        {
            double TimeOf(double tau) => Aligned(anchor + tau);
            bool Usable(double tau) => anchor + tau >= nowUt + 60.0 + 0.5 * parkingPeriod;
            var bestTau = 0.0;
            var bestMiss = Miss(TimeOf(0.0), burnDeltaV, 0.0);
            if (!(bestMiss < good))
            {
                for (var j = -CoarseSteps; j <= CoarseSteps; j++)
                {
                    var tau = j * CoarseStepSeconds;
                    if (!Usable(tau))
                        continue;
                    var m = Miss(TimeOf(tau), burnDeltaV, 0.0);
                    if (m < bestMiss)
                    {
                        bestMiss = m;
                        bestTau = tau;
                    }
                }
            }

            var steps = new[] { CoarseStepSeconds, 0.01 * System.Math.Abs(burnDeltaV), 0.02 * System.Math.Abs(burnDeltaV) };
            var minimum = new[] { 30.0, 0.02, 0.02 };
            var value = new[] { bestTau, burnDeltaV, 0.0 };
            var stalled = 0;
            var budget = evaluations + MaxRefinements;
            for (var turn = 0; !(bestMiss < good) && evaluations < budget && stalled < 4 * steps.Length; turn++)
            {
                var v = turn % steps.Length;
                var moved = false;
                foreach (var direction in new[] { 1.0, -1.0 })
                {
                    var trial = (double[])value.Clone();
                    trial[v] += direction * steps[v];
                    if (!Usable(trial[0]))
                        continue;
                    var m = Miss(TimeOf(trial[0]), trial[1], trial[2]);
                    if (m < bestMiss)
                    {
                        bestMiss = m;
                        value = trial;
                        moved = true;
                        break;
                    }
                }
                if (moved)
                {
                    steps[v] *= 1.6;
                    stalled = 0;
                }
                else
                {
                    steps[v] = System.Math.Max(minimum[v], steps[v] * 0.5);
                    stalled++;
                }
            }
            return double.IsFinite(bestMiss) ? new Aim(new ManoeuvreNode(TimeOf(value[0]), value[1], value[2], 0.0), bestMiss) : null;
        }

        // The windows: the first anchor is the Hohmann phase, the next ones one synodic period apart. A target whose orbit is tilted is out of the home body's plane at most arrivals, and the plane
        // change that costs is proportional to how far: the windows are tried from the one where the target is nearest the plane at arrival, the first that gets there is taken.
        var synodic = TwoBody.MeanMotion(star.Mu, planetEph.Elements.SemiMajorAxis) is var n1 && TwoBody.MeanMotion(star.Mu, targetEph.Elements.SemiMajorAxis) is var n2 && System.Math.Abs(n1 - n2) > 1e-18
            ? OrbitalMath.TwoPi / System.Math.Abs(n1 - n2)
            : 0.0;
        var firstAnchor = firstGuessUt - exitSeconds;
        while (firstAnchor < nowUt + 60.0 + 0.5 * parkingPeriod && synodic > 0.0)
            firstAnchor += synodic;
        var candidates = new List<(double Anchor, double OutOfPlane)>();
        for (var k = 0; k < (synodic > 0.0 ? System.Math.Max(1, windows) : 1); k++)
        {
            var anchor = firstAnchor + k * synodic;
            var departure = anchor + exitSeconds;
            var homeState = TwoBody.StateFromElements(star.Mu, planetEph.Elements, departure);
            var normal = Vec3.Cross(homeState.Position, homeState.Velocity).Normalized;
            var arrival = TwoBody.StateFromElements(star.Mu, targetEph.Elements, departure + transferSeconds).Position.Normalized;
            // Out of plane (the sine of the target's latitude at arrival) with a small price on each window waited.
            candidates.Add((anchor, System.Math.Abs(Vec3.Dot(arrival, normal)) + (windows >= InPlaneWindows ? 0.0 : WaitPricePerWindow) * k));
        }
        candidates.Sort((a, b) => a.OutOfPlane.CompareTo(b.OutOfPlane));

        Aim? best = null;
        for (var c = 0; c < System.Math.Min(candidates.Count, MaxWindowsTried); c++)
        {
            var found = Window(candidates[c].Anchor);
            if (found is not { } f)
                continue;
            if (best is not { } b || (f.MissMetres < good && !(b.MissMetres < good)) || (f.MissMetres < good == b.MissMetres < good && f.MissMetres < b.MissMetres && !(f.MissMetres < good)))
                best = f;
            if (f.MissMetres < good)
                break;
        }

        Last = (evaluations, best?.MissMetres ?? double.PositiveInfinity);
        if (best is not { } chosen)
            return false;
        aim = chosen;
        return true;
    }

    /// <summary>Departure windows looked at by default (about eight synodic periods) and with the "wait for an in-plane window" option.</summary>
    public const int DefaultWindows = 8;

    public const int InPlaneWindows = 30;

    /// <summary>How many departure windows (best first) are flown before the best of them is taken.</summary>
    public const int MaxWindowsTried = 6;

    /// <summary>What a window later costs against being out of plane (sine of latitude): 0.01 is about half a degree of the target's latitude.</summary>
    public const double WaitPricePerWindow = 0.01;

    /// <summary>
    /// The smallest distance between a craft on <paramref name="craft"/> and a body on <paramref name="body"/> (both about a body of <paramref name="mu"/>) from <paramref name="fromUt"/> over a little more
    /// than the craft's half period (or, on an open path, as long as it takes to cross the body's orbit): a scan, then the bracket of the smallest sample narrowed.
    /// </summary>
    public static double ClosestApproach(double mu, OrbitalElements craft, OrbitalElements body, double fromUt) =>
        ClosestApproach(mu, craft, body, fromUt, out _);

    /// <summary>As <see cref="ClosestApproach(double, OrbitalElements, OrbitalElements, double)"/>, and <paramref name="atUt"/> is when it happens (plan 1658).</summary>
    public static double ClosestApproach(double mu, OrbitalElements craft, OrbitalElements body, double fromUt, out double atUt)
    {
        atUt = fromUt;
        double span;
        if (craft.SemiMajorAxis > 0.0 && craft.Eccentricity < 1.0)
            span = 0.6 * TwoBody.Period(mu, craft.SemiMajorAxis);
        else
            span = 0.0;
        if (!(span > 0.0) || !double.IsFinite(span))
            return double.PositiveInfinity;
        const int steps = 800;
        var dt = span / steps;
        var best = double.PositiveInfinity;
        var bestIndex = 0;
        for (var i = 0; i <= steps; i++)
        {
            var d = Distance(mu, craft, body, fromUt + i * dt);
            if (d < best)
            {
                best = d;
                bestIndex = i;
            }
        }
        var lo = fromUt + System.Math.Max(0, bestIndex - 1) * dt;
        var hi = fromUt + System.Math.Min(steps, bestIndex + 1) * dt;
        const double phi = 0.6180339887498949;
        var a = hi - phi * (hi - lo);
        var b = lo + phi * (hi - lo);
        var fa = Distance(mu, craft, body, a);
        var fb = Distance(mu, craft, body, b);
        for (var i = 0; i < 40; i++)
        {
            if (fa < fb)
            {
                hi = b;
                b = a;
                fb = fa;
                a = hi - phi * (hi - lo);
                fa = Distance(mu, craft, body, a);
            }
            else
            {
                lo = a;
                a = b;
                fa = fb;
                b = lo + phi * (hi - lo);
                fb = Distance(mu, craft, body, b);
            }
        }
        atUt = fromUt + bestIndex * dt;
        if (fa < best || fb < best)
            atUt = fa < fb ? a : b;
        return System.Math.Min(best, System.Math.Min(fa, fb));
    }

    private static double Distance(double mu, OrbitalElements craft, OrbitalElements body, double t) =>
        (TwoBody.StateFromElements(mu, craft, t).Position - TwoBody.StateFromElements(mu, body, t).Position).Magnitude;

    /// <summary>Seconds from the periapsis of a hyperbola (periapsis <paramref name="rp"/>, eccentricity <paramref name="e"/>) to the radius <paramref name="rSphere"/>.</summary>
    internal static double SecondsToSphereEdge(double mu, double rp, double e, double rSphere)
    {
        var p = rp * (1.0 + e);
        var cosNu = (p / rSphere - 1.0) / e;
        if (!(cosNu > -1.0 && cosNu < 1.0))
            return 0.0;
        var a = rp / (e - 1.0); // |semi-major axis|
        var coshH = (e + cosNu) / (1.0 + e * cosNu);
        if (!(coshH >= 1.0))
            return 0.0;
        var h = System.Math.Acosh(coshH);
        var m = e * System.Math.Sinh(h) - h;
        var n = System.Math.Sqrt(mu / (a * a * a));
        return m / n;
    }
}
