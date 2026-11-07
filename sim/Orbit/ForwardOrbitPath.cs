// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Orbit;

/// <summary>
/// Forward Kepler walk for a craft orbit line (plan 010 S9b).
/// Starts at the current anomaly, stops at the first SOI enter/exit, and may
/// attach <b>one</b> patched segment about the new body. A second crossing
/// (fly-by that would leave the new SOI) aborts — no chain of patches.
/// </summary>
public static class ForwardOrbitPath
{
    public readonly struct Point
    {
        public Point(double ut, Vec3 relative, int attractorId)
        {
            Ut = ut;
            Relative = relative;
            AttractorId = attractorId;
        }

        public double Ut { get; }
        public Vec3 Relative { get; }
        public int AttractorId { get; }
    }

    /// <summary>
    /// Plan 384: one patched segment about a body the path enters (the sphere of influence crossing in, the conic about that body, and where it leaves again).
    /// <see cref="Points"/> are body-relative, first point the entry crossing, last point the exit crossing for a path that leaves.
    /// </summary>
    public sealed class Patch
    {
        public Patch(int bodyId, IReadOnlyList<Point> points, OrbitalElements elements, double entryUt, double? exitUt, bool captured)
        {
            BodyId = bodyId;
            Points = points;
            Elements = elements;
            EntryUt = entryUt;
            ExitUt = exitUt;
            Captured = captured;
        }

        public int BodyId { get; }
        public IReadOnlyList<Point> Points { get; }

        /// <summary>The conic about <see cref="BodyId"/> (epoch at the entry crossing).</summary>
        public OrbitalElements Elements { get; }

        public double EntryUt { get; }

        /// <summary>When the path leaves the sphere again, or null for a captured orbit (it stays).</summary>
        public double? ExitUt { get; }

        /// <summary>True for a closed orbit that stays inside the sphere.</summary>
        public bool Captured { get; }
    }

    /// <summary>The most patches chained after the vessel own orbit (the encounter, then what follows it).</summary>
    public const int MaxPatches = 4;

    public sealed class Result
    {
        public Result(
            IReadOnlyList<Point> current,
            IReadOnlyList<Point> next,
            int? nextBodyId,
            bool loop,
            IReadOnlyList<Point>? transfer = null,
            int? transferAttractorId = null,
            IReadOnlyList<Patch>? patches = null)
        {
            Patches = patches ?? Array.Empty<Patch>();
            Current = current;
            Next = next;
            NextBodyId = nextBodyId;
            Loop = loop;
            Transfer = transfer ?? Array.Empty<Point>();
            TransferAttractorId = transferAttractorId;
        }

        /// <summary>Samples about the vessel's current dominant body, from now to the first SOI hit (or one period).</summary>
        public IReadOnlyList<Point> Current { get; }

        /// <summary>At most one patched segment about <see cref="NextBodyId"/>. Empty when the path stays put or the fly-by would re-exit.</summary>
        public IReadOnlyList<Point> Next { get; }

        public int? NextBodyId { get; }

        /// <summary>True only for a bound ellipse that never hits an SOI in the walk.</summary>
        public bool Loop { get; }

        /// <summary>Plan 384: every patch after the current segment in order (the first is <see cref="Next"/> with its conic and times); empty when there is none.</summary>
        public IReadOnlyList<Patch> Patches { get; }

        /// <summary>Heliocentric (parent-body) transfer arc for interplanetary departures. Empty for intra-SOI or non-transfer previews.</summary>
        public IReadOnlyList<Point> Transfer { get; }

        /// <summary>Attractor id for the <see cref="Transfer"/> segment (the parent body whose SOI was exited to). Null when no transfer.</summary>
        public int? TransferAttractorId { get; }
    }

    /// <summary>
    /// Sample the path. <paramref name="positionsNow"/> / <paramref name="velocitiesNow"/>
    /// seed bodies that have no ephemeris (static fixtures) and the "now" snapshot.
    /// <paramref name="surfaceRadius"/> clips points whose distance from the attractor falls below this radius.
    /// </summary>
    public static Result Sample(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> positionsNow,
        IReadOnlyDictionary<int, Vec3>? velocitiesNow,
        double startUt,
        int maxSamples,
        double surfaceRadius = 0)
    {
        Guard.ThrowIfNull(vessel);
        Guard.ThrowIfNull(bodies);
        Guard.ThrowIfNull(positionsNow);

        var empty = new Result(Array.Empty<Point>(), Array.Empty<Point>(), null, loop: false);
        if (maxSamples < 3)
            return empty;

        var current = FindBody(bodies, vessel.DominantBodyId);
        var el = vessel.Elements;
        if (!TrySpan(current.Mu, el, current.SphereOfInfluenceRadius, out var span, out var bound))
            return empty;

        var currentPts = new List<Point>(maxSamples);
        Point? lastInside = null;
        int? newBodyId = null;
        double tCross = startUt;
        StateVector? inertialCross = null;

        var denom = maxSamples - 1;

        // For elliptical orbits, sample in true-anomaly space (uniform dNu steps)
        // and convert each Nu to time via Kepler's equation. This clusters points
        // near periapsis where the vessel moves fastest, giving better spatial
        // resolution there. For hyperbolic orbits, keep uniform time sampling.
        var n = bound ? TwoBody.MeanMotion(current.Mu, el.SemiMajorAxis) : 0;
        var nuStart = 0.0;
        var dNu = 0.0;
        var M_now = 0.0;
        if (bound)
        {
            M_now = OrbitalMath.WrapTwoPi(el.MeanAnomaly + n * (startUt - el.Epoch));
            var E_start = TwoBody.SolveKeplerElliptical(M_now, el.Eccentricity);
            nuStart = TrueAnomalyTiming.TrueAnomalyFromEccentricAnomaly(E_start, el.Eccentricity);
            dNu = OrbitalMath.TwoPi / denom;
        }

        // Open path: even steps in true anomaly (plan 970), not in time, so periapsis is not one chord.
        var openTimes = bound
            ? null
            : TimesByTrueAnomaly(current.Mu, el, startUt, startUt + span, maxSamples, current.SphereOfInfluenceRadius * 1.1);

        double prevT = startUt;
        var clipped = false;
        var pos = new Dictionary<int, Vec3>(bodies.Count);
        var vel = new Dictionary<int, Vec3>(bodies.Count);
        for (var i = 0; i < maxSamples; i++)
        {
            double t;
            if (!bound)
            {
                t = openTimes is null ? startUt + span * i / denom : openTimes[i];
            }
            else if (i == 0)
            {
                t = startUt;
            }
            else
            {
                // Convert uniform nu step to time via Kepler's equation.
                var nu = nuStart + dNu * i;
                var nuW = OrbitalMath.WrapTwoPi(nu);
                var M_target = TrueAnomalyTiming.MeanAnomalyFromTrueAnomaly(nuW, el.Eccentricity);
                var dM = OrbitalMath.WrapTwoPi(M_target - M_now);
                t = startUt + dM / n;
                // Ensure monotonicity: if wrapping caused t to drop, add a period.
                if (t <= prevT + 1e-12)
                    t += span;
            }
            prevT = t;

            PositionsAt(bodies, t, positionsNow, velocitiesNow, pos, vel);
            if (!pos.TryGetValue(current.Id, out var centre))
                break;

            StateVector rel;
            try
            {
                rel = TwoBody.StateFromElements(current.Mu, el, t);
            }
            catch (ArgumentOutOfRangeException)
            {
                break;
            }

            var inertial = new StateVector(rel.Position + centre, rel.Velocity + VelAt(vel, current.Id));
            var dominant = SphereOfInfluence.SelectDominant(bodies, inertial.Position, pos);
            var pt = new Point(t, rel.Position, current.Id);

            // Surface clipping: the path ends at the ground. The first sample is the vessel's own
            // position, never clipped, so a path always has a start.
            if (i > 0 && surfaceRadius > 0 && rel.Position.SqrMagnitude < surfaceRadius * surfaceRadius)
            {
                clipped = true;
                break;
            }

            if (i == 0 || dominant == current.Id)
            {
                currentPts.Add(pt);
                lastInside = pt;
                continue;
            }

            // First SOI change. Refine the crossing, keep the last inside point.
            newBodyId = dominant;
            RefineCrossing(
                bodies, current, el, lastInside?.Ut ?? startUt, t,
                positionsNow, velocitiesNow, current.Id,
                out tCross, out inertialCross);
            if (inertialCross is StateVector cross)
            {
                var crossCentre = CentreAt(bodies, tCross, current.Id, positionsNow, velocitiesNow);
                currentPts.Add(new Point(tCross, cross.Position - crossCentre, current.Id));
            }

            break;
        }

        if (currentPts.Count == 0)
            return empty;

        if (newBodyId is null)
            return new Result(currentPts, Array.Empty<Point>(), null, loop: bound && !clipped);

        var chain = new List<Patch>();
        var next = BuildChain(
            bodies, newBodyId.Value, tCross, inertialCross,
            positionsNow, velocitiesNow, maxSamples / 2, chain);
        return new Result(currentPts, next, newBodyId, loop: false, patches: chain);
    }

    /// <summary>
    /// Builds the chain of patches from the first crossing: the first patch points are returned (they stay <see cref="Result.Next"/>) and every patch,
    /// that one included, is appended to <paramref name="chain"/> with its conic and times. A patch that leaves its sphere continues into the next, to <see cref="MaxPatches"/>.
    /// </summary>
    private static IReadOnlyList<Point> BuildChain(
        IReadOnlyList<BodyRecord> bodies,
        int firstBodyId,
        double tCross,
        StateVector? inertialCross,
        IReadOnlyDictionary<int, Vec3> positionsNow,
        IReadOnlyDictionary<int, Vec3>? velocitiesNow,
        int samples,
        List<Patch> chain)
    {
        IReadOnlyList<Point> first = Array.Empty<Point>();
        var bodyId = firstBodyId;
        for (var k = 0; k < MaxPatches; k++)
        {
            var body = FindBody(bodies, bodyId);
            var pts = TryBuildPatch(
                bodies, bodyId, tCross, inertialCross, positionsNow, velocitiesNow, samples,
                body.EquatorialRadius ?? 0, out var elements, out var captured, out var tOutside);
            if (pts.Count < 2)
                break;
            if (k == 0)
                first = pts;
            if (captured || double.IsNaN(tOutside))
            {
                chain.Add(new Patch(bodyId, pts, elements, tCross, null, captured));
                break;
            }

            // The patch leaves its sphere: refine the exit and carry on into whatever body takes over.
            RefineCrossing(
                bodies, body, elements, pts[pts.Count - 1].Ut, tOutside, positionsNow, velocitiesNow, bodyId,
                out var tExit, out var inertialExit);
            if (inertialExit is not StateVector exit)
            {
                chain.Add(new Patch(bodyId, pts, elements, tCross, null, false));
                break;
            }
            PositionsAt(bodies, tExit, positionsNow, velocitiesNow, out var posExit, out _);
            var exitRelative = exit.Position - (posExit.TryGetValue(bodyId, out var c) ? c : Vec3.Zero);
            var list = new List<Point>(pts) { new Point(tExit, exitRelative, bodyId) };
            chain.Add(new Patch(bodyId, list, elements, tCross, tExit, false));
            if (k == 0)
                first = list;

            // Which body is it in just outside?
            if (!TryInertial(bodies, body, elements, tOutside, positionsNow, velocitiesNow, out var outside, out var posOut))
                break;
            var nextId = SphereOfInfluence.SelectDominant(bodies, outside.Position, posOut);
            if (nextId == bodyId)
                break;
            bodyId = nextId;
            tCross = tExit;
            inertialCross = exit;
        }
        return first;
    }

    private static IReadOnlyList<Point> TryBuildPatch(
        IReadOnlyList<BodyRecord> bodies,
        int newBodyId,
        double tCross,
        StateVector? inertialCross,
        IReadOnlyDictionary<int, Vec3> positionsNow,
        IReadOnlyDictionary<int, Vec3>? velocitiesNow,
        int samples,
        double surfaceRadius,
        out OrbitalElements elNew,
        out bool captured,
        out double tOutside)
    {
        elNew = default;
        captured = false;
        tOutside = double.NaN;
        if (inertialCross is not StateVector inertial || samples < 3)
            return Array.Empty<Point>();

        var newBody = FindBody(bodies, newBodyId);
        PositionsAt(bodies, tCross, positionsNow, velocitiesNow, out var pos0, out var vel0);
        if (!pos0.TryGetValue(newBodyId, out var centre0))
            return Array.Empty<Point>();

        try
        {
            (_, elNew) = SphereOfInfluence.TransitionToBody(
                newBody, inertial, centre0, VelAt(vel0, newBodyId), tCross);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Array.Empty<Point>();
        }

        if (!TrySpan(newBody.Mu, elNew, newBody.SphereOfInfluenceRadius, out var span, out var bound))
            return Array.Empty<Point>();

        // A captured ellipse (apoapsis inside the new SOI) is limited to half the
        // period — showing a full orbit is visually misleading (the "transfer arc"
        // should indicate where the vessel is heading, not a complete loop).
        // A fly-by would leave again — walk a chord-scale span and cut at the exit
        // so the orange stub is actually visible instead of one sample then gone.
        var soi = newBody.SphereOfInfluenceRadius;
        captured = bound
            && soi > 0
            && TwoBody.ApoapsisRadius(elNew.SemiMajorAxis, elNew.Eccentricity) < soi;
        if (captured)
        {
            // Limit to half the orbital period for a transfer arc preview, or (plan 435) as far as the next periapsis if that is later: the periapsis marker
            // is on the drawn arc, not a point off its end (a patch entered past apoapsis reaches its periapsis more than half a period on).
            var meanMotion = TwoBody.MeanMotion(newBody.Mu, elNew.SemiMajorAxis);
            var untilPeriapsis = span;
            if (meanMotion > 0 && double.IsFinite(meanMotion))
            {
                var m = OrbitalMath.WrapTwoPi(elNew.MeanAnomaly + meanMotion * (tCross - elNew.Epoch));
                untilPeriapsis = OrbitalMath.WrapTwoPi(-m) / meanMotion;
            }
            span = System.Math.Min(span, System.Math.Max(span * 0.5, untilPeriapsis * 1.001));
        }
        else
        {
            var vRel = (inertial.Velocity - VelAt(vel0, newBodyId)).Magnitude;
            // Twice the straight-line crossing time: a bent path inside the sphere takes longer than the chord, and the radius cap ends the walk at the exit.
            var chord = 4.0 * soi / System.Math.Max(vRel, 1.0);
            if (chord > 0 && double.IsFinite(chord))
                span = System.Math.Min(span, chord);
        }

        // Plan 970: even steps in true anomaly (a flyby's bend at periapsis got one or two chords with even time steps).
        var patchTimes = TimesByTrueAnomaly(newBody.Mu, elNew, tCross, tCross + span, samples, captured ? 0 : soi * 1.1);
        var pts = new List<Point>(samples);
        var denom = samples - 1;
        var pos = new Dictionary<int, Vec3>(bodies.Count);
        var vel = new Dictionary<int, Vec3>(bodies.Count);
        for (var i = 0; i < samples; i++)
        {
            var t = patchTimes is null ? tCross + span * i / denom : patchTimes[i];
            PositionsAt(bodies, t, positionsNow, velocitiesNow, pos, vel);
            if (!pos.TryGetValue(newBodyId, out var centre))
                break;

            StateVector rel;
            try
            {
                rel = TwoBody.StateFromElements(newBody.Mu, elNew, t);
            }
            catch (ArgumentOutOfRangeException)
            {
                break;
            }

            // Surface clipping: stop if the point is below the surface radius.
            if (surfaceRadius > 0 && rel.Position.SqrMagnitude < surfaceRadius * surfaceRadius)
            {
                // Point is below the surface; stop sampling.
                break;
            }

            var inertialNow = rel.Position + centre;
            // The crossing sample is inside by construction. Later samples that
            // leave are the fly-by cut — no second leftover loop.
            if (i > 0 && SphereOfInfluence.SelectDominant(bodies, inertialNow, pos) != newBodyId)
            {
                tOutside = t;
                break;
            }

            pts.Add(new Point(t, rel.Position, newBodyId));
        }

        // A one-sample "patch" is just the crossing; not enough to draw.
        return pts.Count >= 2 ? pts : Array.Empty<Point>();
    }

    private static void RefineCrossing(
        IReadOnlyList<BodyRecord> bodies,
        BodyRecord current,
        OrbitalElements el,
        double t0,
        double t1,
        IReadOnlyDictionary<int, Vec3> positionsNow,
        IReadOnlyDictionary<int, Vec3>? velocitiesNow,
        int currentId,
        out double tCross,
        out StateVector? inertial)
    {
        // Keep the last *inside* time. Transition from an already-outside state
        // makes the first patch sample fail SelectDominant and we drop the
        // orange segment (the "you're about to hit this SOI" colour).
        tCross = t0;
        inertial = null;
        for (var n = 0; n < 10; n++)
        {
            var mid = 0.5 * (t0 + t1);
            if (!TryInertial(bodies, current, el, mid, positionsNow, velocitiesNow, out var st, out var pos))
                break;
            var dominant = SphereOfInfluence.SelectDominant(bodies, st.Position, pos);
            if (dominant == currentId)
            {
                t0 = mid;
                tCross = mid;
                inertial = st;
            }
            else
            {
                t1 = mid;
            }
        }

        if (TryInertial(bodies, current, el, tCross, positionsNow, velocitiesNow, out var final, out _))
            inertial = final;
    }

    private static bool TryInertial(
        IReadOnlyList<BodyRecord> bodies,
        BodyRecord current,
        OrbitalElements el,
        double t,
        IReadOnlyDictionary<int, Vec3> positionsNow,
        IReadOnlyDictionary<int, Vec3>? velocitiesNow,
        out StateVector inertial,
        out Dictionary<int, Vec3> pos)
    {
        inertial = default;
        PositionsAt(bodies, t, positionsNow, velocitiesNow, out pos, out var vel);
        if (!pos.TryGetValue(current.Id, out var centre))
            return false;
        try
        {
            var rel = TwoBody.StateFromElements(current.Mu, el, t);
            inertial = new StateVector(rel.Position + centre, rel.Velocity + VelAt(vel, current.Id));
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static Vec3 CentreAt(
        IReadOnlyList<BodyRecord> bodies,
        double t,
        int id,
        IReadOnlyDictionary<int, Vec3> positionsNow,
        IReadOnlyDictionary<int, Vec3>? velocitiesNow)
    {
        PositionsAt(bodies, t, positionsNow, velocitiesNow, out var pos, out _);
        return pos.TryGetValue(id, out var c) ? c : Vec3.Zero;
    }

    /// <summary>
    /// Times for <paramref name="samples"/> points spread evenly in true anomaly between <paramref name="tStart"/> and <paramref name="tEnd"/> (the first and last are those
    /// times exactly). Even time steps on an open or eccentric conic leave the whole bend at periapsis to one or two chords (a flyby of a moon at 104 km was drawn with a
    /// handful of long segments); even angle keeps the turn between neighbours bounded wherever the craft is. <paramref name="rMax"/> (0: none) stops the walk at that
    /// radius when the conic reaches it before <paramref name="tEnd"/>. Null when the conic cannot be walked this way (the caller keeps even time steps).
    /// </summary>
    private static double[]? TimesByTrueAnomaly(double mu, OrbitalElements el, double tStart, double tEnd, int samples, double rMax)
    {
        var e = el.Eccentricity;
        var a = el.SemiMajorAxis;
        if (samples < 3 || !(tEnd > tStart) || mu <= 0 || !double.IsFinite(tEnd))
            return null;
        var n = TwoBody.MeanMotion(mu, a);
        if (!(n > 0) || !double.IsFinite(n))
            return null;

        var bound = e < 1.0;
        var m0 = el.MeanAnomaly + n * (tStart - el.Epoch);
        var m1 = el.MeanAnomaly + n * (tEnd - el.Epoch);
        double nu0, nu1;
        if (bound)
        {
            nu0 = NuFromEllipticE(UnwrappedE(m0, e), e);
            nu1 = NuFromEllipticE(UnwrappedE(m1, e), e);
        }
        else
        {
            nu0 = NuFromHyperbolicF(TwoBody.SolveKeplerHyperbolic(m0, e), e);
            nu1 = NuFromHyperbolicF(TwoBody.SolveKeplerHyperbolic(m1, e), e);
        }

        if (rMax > 0)
        {
            var p = a * (1.0 - e * e);
            var c = (p / rMax - 1.0) / e;
            if (c >= -1.0 && c <= 1.0)
            {
                var cap = System.Math.Acos(c);
                if (cap > nu0 && cap < nu1)
                    nu1 = cap;
            }
        }

        if (!(nu1 > nu0) || !double.IsFinite(nu0) || !double.IsFinite(nu1))
            return null;

        var times = new double[samples];
        times[0] = tStart;
        var denom = samples - 1;
        for (var i = 1; i < denom; i++)
        {
            var nu = nu0 + (nu1 - nu0) * i / denom;
            double m;
            if (bound)
            {
                var ea = EllipticEFromNu(nu, e);
                m = ea - e * System.Math.Sin(ea);
            }
            else
            {
                var f = HyperbolicFFromNu(nu, e);
                m = e * System.Math.Sinh(f) - f;
            }

            var t = tStart + (m - m0) / n;
            times[i] = System.Math.Min(System.Math.Max(t, times[i - 1]), tEnd);
        }

        // The last sample is where the walk ends: tEnd, or the time of the radius cap.
        double mEnd;
        if (bound)
        {
            var ea = EllipticEFromNu(nu1, e);
            mEnd = ea - e * System.Math.Sin(ea);
        }
        else
        {
            var f = HyperbolicFFromNu(nu1, e);
            mEnd = e * System.Math.Sinh(f) - f;
        }

        times[denom] = System.Math.Min(System.Math.Max(tStart + (mEnd - m0) / n, times[denom - 1]), tEnd);
        return times;
    }

    private static double UnwrappedE(double meanAnomaly, double e)
    {
        var turns = System.Math.Floor(meanAnomaly / OrbitalMath.TwoPi);
        return TwoBody.SolveKeplerElliptical(OrbitalMath.WrapTwoPi(meanAnomaly), e) + turns * OrbitalMath.TwoPi;
    }

    private static double NuFromEllipticE(double ea, double e)
    {
        var k = System.Math.Round(ea / OrbitalMath.TwoPi);
        var er = ea - k * OrbitalMath.TwoPi;
        return 2.0 * System.Math.Atan(System.Math.Sqrt((1.0 + e) / (1.0 - e)) * System.Math.Tan(er / 2.0)) + k * OrbitalMath.TwoPi;
    }

    private static double EllipticEFromNu(double nu, double e)
    {
        var k = System.Math.Round(nu / OrbitalMath.TwoPi);
        var nr = nu - k * OrbitalMath.TwoPi;
        return 2.0 * System.Math.Atan(System.Math.Sqrt((1.0 - e) / (1.0 + e)) * System.Math.Tan(nr / 2.0)) + k * OrbitalMath.TwoPi;
    }

    private static double NuFromHyperbolicF(double f, double e) =>
        2.0 * System.Math.Atan(System.Math.Sqrt((e + 1.0) / (e - 1.0)) * System.Math.Tanh(f / 2.0));

    private static double HyperbolicFFromNu(double nu, double e)
    {
        var x = System.Math.Sqrt((e - 1.0) / (e + 1.0)) * System.Math.Tan(nu / 2.0);
        x = System.Math.Min(System.Math.Max(x, -1.0 + 1e-12), 1.0 - 1e-12);
        return 2.0 * 0.5 * System.Math.Log((1.0 + x) / (1.0 - x));
    }

    private static bool TrySpan(double mu, OrbitalElements el, double soiRadius, out double span, out bool bound)
    {
        span = 0;
        bound = false;
        if (mu <= 0)
            return false;

        try
        {
            var a = el.SemiMajorAxis;
            var e = el.Eccentricity;
            if (a > 0.0 && e < 1.0)
            {
                span = TwoBody.Period(mu, a);
                bound = true;
                return span > 0 && double.IsFinite(span);
            }

            if (a < 0.0 && e > 1.0)
            {
                var n = TwoBody.MeanMotion(mu, a);
                if (n <= 0 || !double.IsFinite(n))
                    return false;
                span = 8.0 / n;

                // For hyperbolic orbits, ensure the span reaches the SOI boundary.
                // The default 8/n can be far too short for energetic escapes where
                // the vessel crosses the SOI at a large hyperbolic anomaly.
                if (soiRadius > 0)
                {
                    var p = a * (1.0 - e * e); // semi-latus rectum (negative for hyperbola)
                    var cosNuAtSoi = (p - soiRadius) / (soiRadius * e);
                    if (cosNuAtSoi <= 1.0) // orbit does reach SOI radius
                    {
                        var nuAtSoi = System.Math.Acos(cosNuAtSoi);
                        var sinNu = System.Math.Sin(nuAtSoi);
                        var coshF = (e + cosNuAtSoi) / (1.0 + e * cosNuAtSoi);
                        if (coshF >= 1.0)
                        {
                            var F = System.Math.Acosh(coshF);
                            var Mh = e * System.Math.Sinh(F) - F;
                            var tToSoi = Mh / n;
                            // Add 50% margin for start-offset from periapsis.
                            var required = tToSoi * 1.5;
                            if (required > span && double.IsFinite(required))
                                span = required;
                        }
                    }
                }

                return double.IsFinite(span) && span > 0;
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }

        return false;
    }

    private static void PositionsAt(
        IReadOnlyList<BodyRecord> bodies,
        double ut,
        IReadOnlyDictionary<int, Vec3> fallbackPos,
        IReadOnlyDictionary<int, Vec3>? fallbackVel,
        out Dictionary<int, Vec3> pos,
        out Dictionary<int, Vec3> vel)
    {
        pos = new Dictionary<int, Vec3>(fallbackPos.Count);
        vel = new Dictionary<int, Vec3>();
        PositionsAt(bodies, ut, fallbackPos, fallbackVel, pos, vel);
    }

    /// <summary>The same answer as the allocating overload, written into two dictionaries the walk reuses for every sample (cleared first).</summary>
    private static void PositionsAt(
        IReadOnlyList<BodyRecord> bodies,
        double ut,
        IReadOnlyDictionary<int, Vec3> fallbackPos,
        IReadOnlyDictionary<int, Vec3>? fallbackVel,
        Dictionary<int, Vec3> pos,
        Dictionary<int, Vec3> vel)
    {
        if (HasEphemeris(bodies))
        {
            BodyPropagator.ComputeAllInto(bodies, ut, pos, vel);
            for (var i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                if (b.Ephemeris is not null)
                    continue;
                if (fallbackPos.TryGetValue(b.Id, out var p))
                    pos[b.Id] = p;
                if (fallbackVel is not null && fallbackVel.TryGetValue(b.Id, out var v))
                    vel[b.Id] = v;
            }
        }
        else
        {
            pos.Clear();
            vel.Clear();
            foreach (var kv in fallbackPos)
                pos[kv.Key] = kv.Value;
            if (fallbackVel is not null)
            {
                foreach (var kv in fallbackVel)
                    vel[kv.Key] = kv.Value;
            }
        }
    }

    private static bool HasEphemeris(IReadOnlyList<BodyRecord> bodies)
    {
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].Ephemeris is not null)
                return true;
        }
        return false;
    }

    private static Vec3 VelAt(IReadOnlyDictionary<int, Vec3> vel, int id) =>
        vel.TryGetValue(id, out var v) ? v : Vec3.Zero;

    private static BodyRecord FindBody(IReadOnlyList<BodyRecord> bodies, int id)
    {
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].Id == id)
                return bodies[i];
        }

        throw new InvalidOperationException($"Body id {id} is not in the catalogue.");
    }
}
