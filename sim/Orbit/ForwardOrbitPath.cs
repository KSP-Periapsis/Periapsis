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
    public const int MaxPatches = 20;

    /// <summary>The default of the player's "Conic patch limit" setting (owner, 2026-11-08; the original's is 3).</summary>
    public const int DefaultPatchLimit = 3;

    private static int _patchLimit = DefaultPatchLimit;

    /// <summary>
    /// Plan 1573: how many patches after the vessel's own orbit a path follows (the setting "Conic patch limit"), 1 to <see cref="MaxPatches"/>. The last one is not cut: a closed orbit is drawn for its
    /// revolution, an open one to the edge of its sphere. Set once by the head from the settings.
    /// </summary>
    public static int PatchLimit
    {
        get => _patchLimit;
        set => _patchLimit = System.Math.Clamp(value, 1, MaxPatches);
    }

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

        /// <summary>
        /// Plan 1587: where the path enters the first patch's sphere when that is not the end of <see cref="Current"/> (an encounter some revolutions after the start: <see cref="Current"/> is one
        /// revolution, drawn once, and the patch begins at this point on it). Null when <see cref="Current"/> ends at the crossing, or there is none.
        /// </summary>
        public Point? Crossing { get; init; }

        /// <summary>Plan 1587: the time up to which this result is good. A closed orbit searched over several revolutions sees as far as its window reaches; a cache asks again after it. Infinity: always.</summary>
        public double ValidUntilUt { get; init; } = double.PositiveInfinity;
    }

    /// <summary>
    /// Plan 1587: how many revolutions of a closed orbit are searched for a sphere of influence it enters. Eight covers the transfers plan 1584 plans (flights of up to four whole turns
    /// plus the part turn, measured at 4.9 revolutions of the post-burn orbit) with a margin, and a search of that many costs a few hundred evaluations (a few ms); a vessel that has not met
    /// a sphere in eight revolutions is asked again each revolution, as the window slides.
    /// </summary>
    public const int DefaultRevolutions = 8;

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
        double surfaceRadius = 0,
        int? patchLimit = null,
        int revolutions = DefaultRevolutions)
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
        // Plan 1558: a closed orbit takes the same turning-spaced times (one revolution from now).
        var boundTimes = bound ? TimesByTrueAnomaly(current.Mu, el, startUt, startUt + span, maxSamples, 0.0) : null;

        double prevT = startUt;
        double prevT0 = startUt;
        StateVector? prevState = null;
        // Plan 1558: the previous sample's body places are kept for the crossing search; the walk writes each sample into one of two dictionaries and swaps them (no allocation per sample).
        var prevPositions = new Dictionary<int, Vec3>(bodies.Count);
        var prevVelocities = new Dictionary<int, Vec3>(bodies.Count);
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
            else if (boundTimes is not null)
            {
                t = boundTimes[i];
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

            // Plan 1558: a short crossing of a small, fast moon's sphere falls between two samples (both outside), so the samples alone never see it. Between two samples inside the current
            // sphere, the distance to each child body is searched for a minimum inside its radius.
            var tRefineEnd = t;
            if (i > 0 && dominant == current.Id && prevState is StateVector before
                && TryFindMissedCrossing(bodies, current, el, prevT0, t, prevPositions, prevVelocities, before, pos, vel, inertial, positionsNow, velocitiesNow, out var missedBody, out var missedUt))
            {
                dominant = missedBody;
                tRefineEnd = missedUt;
            }

            if (i == 0 || dominant == current.Id)
            {
                currentPts.Add(pt);
                lastInside = pt;
                prevState = inertial;
                (prevVelocities, vel) = (vel, prevVelocities);
                (prevPositions, pos) = (pos, prevPositions);
                prevT0 = t;
                continue;
            }

            // First SOI change. Refine the crossing, keep the last inside point.
            newBodyId = dominant;
            RefineCrossing(
                bodies, current, el, lastInside?.Ut ?? startUt, tRefineEnd,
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
        {
            var closed = bound && !clipped;
            if (closed && revolutions > 1 && HasEphemeris(bodies))
            {
                // Plan 1587: the walk covered one revolution; a closed orbit meets a body some turns later (a phasing transfer, a moon met on a later pass). Search the turns after it.
                var windowEnd = startUt + span * revolutions;
                if (TryFindLaterEntry(bodies, current, el, startUt + span, windowEnd, positionsNow, velocitiesNow, out var tOutside, out var tInside))
                {
                    RefineCrossing(
                        bodies, current, el, tOutside, tInside, positionsNow, velocitiesNow, current.Id,
                        out var tLater, out var inertialLater, iterations: 40);
                    if (inertialLater is StateVector later && TryInertial(bodies, current, el, tInside, positionsNow, velocitiesNow, out var inside, out var posInside)
                        && SphereOfInfluence.SelectDominant(bodies, inside.Position, posInside) is var laterBody && laterBody != current.Id)
                    {
                        var laterChain = new List<Patch>();
                        var laterNext = BuildChain(
                            bodies, laterBody, tLater, later, positionsNow, velocitiesNow, maxSamples / 2, laterChain, System.Math.Clamp(patchLimit ?? PatchLimit, 1, MaxPatches));
                        if (laterChain.Count > 0)
                        {
                            var crossCentre = CentreAt(bodies, tLater, current.Id, positionsNow, velocitiesNow);
                            return new Result(currentPts, laterNext, laterBody, loop: true, patches: laterChain)
                            {
                                Crossing = new Point(tLater, later.Position - crossCentre, current.Id),
                                ValidUntilUt = tLater,
                            };
                        }
                    }
                }
                return new Result(currentPts, Array.Empty<Point>(), null, loop: true) { ValidUntilUt = startUt + span };
            }
            return new Result(currentPts, Array.Empty<Point>(), null, loop: closed);
        }

        // Plan 1558: the walk spread its samples over the whole revolution, and the path ends at the crossing: draw the part that is left with the full count, even in true anomaly.
        if (!clipped && tCross > startUt && currentPts.Count > 0
            && TimesByTrueAnomaly(current.Mu, el, startUt, tCross, maxSamples, 0.0) is { } fine)
        {
            var dense = new List<Point>(fine.Length);
            for (var k = 0; k < fine.Length; k++)
            {
                try
                {
                    dense.Add(new Point(fine[k], TwoBody.StateFromElements(current.Mu, el, fine[k]).Position, current.Id));
                }
                catch (ArgumentOutOfRangeException)
                {
                    dense = null!;
                    break;
                }
            }
            if (dense is not null && dense.Count >= 2)
                currentPts = dense;
        }

        var chain = new List<Patch>();
        var next = BuildChain(
            bodies, newBodyId.Value, tCross, inertialCross,
            positionsNow, velocitiesNow, maxSamples / 2, chain, System.Math.Clamp(patchLimit ?? PatchLimit, 1, MaxPatches));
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
        List<Patch> chain,
        int limit)
    {
        IReadOnlyList<Point> first = Array.Empty<Point>();
        var bodyId = firstBodyId;
        for (var k = 0; k < limit; k++)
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

        // A captured ellipse (apoapsis inside the new SOI). Plan 1573: a path never ends in empty space, so it is drawn for the whole revolution (it was half a period, or the next periapsis,
        // plans 384 and 435) or up to the sphere it meets, found below. An open path (a fly-by) is walked to the radius cap just outside the sphere.
        var soi = newBody.SphereOfInfluenceRadius;
        captured = bound
            && soi > 0
            && TwoBody.ApoapsisRadius(elNew.SemiMajorAxis, elNew.Eccentricity) < soi;

        // Plan 970: even steps in true anomaly (a flyby's bend at periapsis got one or two chords with even time steps). Plan 1573: an open path is walked to the radius cap just outside the
        // sphere (the walk ends at the cap), not to twice the straight crossing time: a fast flyby that bends and slows at periapsis was still inside its sphere when the line stopped.
        var haveCap = false;
        if (!captured && !bound && soi > 0 && TryHyperbolicSecondsToRadius(newBody.Mu, elNew, tCross, soi * 1.1, out var untilCap) && untilCap > 0.0)
        {
            // The end of the walk is the radius cap. (The span of an open path assumes it starts at periapsis, 1.5 times the time out to the sphere's edge: a path that enters the sphere
            // and has all of that still to go, a fast flyby, was cut at twice the way in.)
            span = untilCap * 1.001;
            haveCap = true;
        }
        var patchTimes = TimesByTrueAnomaly(newBody.Mu, elNew, tCross, tCross + span, samples, captured ? 0 : soi * 1.1);
        if (patchTimes is null && !captured && !haveCap)
        {
            var vRel = (inertial.Velocity - VelAt(vel0, newBodyId)).Magnitude;
            var chord = 4.0 * soi / System.Math.Max(vRel, 1.0);
            if (chord > 0 && double.IsFinite(chord))
                span = System.Math.Min(span, chord);
        }
        var pts = new List<Point>(samples);
        var denom = samples - 1;
        var pos = new Dictionary<int, Vec3>(bodies.Count);
        var vel = new Dictionary<int, Vec3>(bodies.Count);
        // Plan 1570: the walk of a patch also looks between its samples for a child's sphere it crosses (the first segment's walk does since plan 1558; a transfer to the innermost planet
        // meets its sphere inside one step of this patch's samples, and the encounter was never found).
        var prevPos = new Dictionary<int, Vec3>(bodies.Count);
        var prevVel = new Dictionary<int, Vec3>(bodies.Count);
        StateVector? prevState = null;
        var prevT = tCross;
        var clippedByGround = false;
        // Plan 1570: a closed orbit is drawn as far as half a period, or its periapsis, but a sphere it meets (the transfer to the innermost planet meets its sphere after the heliocentric
        // periapsis, inside one step of the samples) is part of the path: the trace of the whole revolution says when, and the patch then ends at that crossing and the chain goes on into it.
        double? changeUt = null;
        if (captured && elNew.Eccentricity < 1.0 && elNew.SemiMajorAxis > 0.0 && newBody.SphereOfInfluenceRadius > 0)
        {
            var full = TwoBody.Period(newBody.Mu, elNew.SemiMajorAxis);
            // From the second sample: the first is the crossing itself, still inside the sphere the path came out of.
            var from = patchTimes is { Length: > 1 } ? patchTimes[1] : tCross + span / denom;
            if (full > 0.0 && double.IsFinite(full) && from < tCross + full
                && PatchedPropagation.TryNextChange(bodies, newBody, elNew, from, tCross + full, positionsNow, velocitiesNow, new Dictionary<int, Vec3>(bodies.Count), new Dictionary<int, Vec3>(bodies.Count), out var tChange, out _)
                && tChange > from + 2.0)
                changeUt = tChange;
        }
        for (var i = 0; i < samples; i++)
        {
            var t = patchTimes is null ? tCross + span * i / denom : patchTimes[i];
            if (changeUt is double cu && t >= cu - 1.0)
            {
                // The patch ends just before the crossing.
                var te = cu - 1.0;
                if (pts.Count > 0 && te > pts[pts.Count - 1].Ut + 0.5)
                {
                    try
                    {
                        pts.Add(new Point(te, TwoBody.StateFromElements(newBody.Mu, elNew, te).Position, newBodyId));
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                    }
                }
                tOutside = cu;
                captured = false;
                break;
            }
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
                clippedByGround = true;
                break;
            }

            var inertialNow = rel.Position + centre;
            // The crossing sample is inside by construction. Later samples that
            // leave are the fly-by cut — no second leftover loop.
            if (i > 0 && SphereOfInfluence.SelectDominant(bodies, inertialNow, pos) != newBodyId)
            {
                tOutside = t;
                captured = false;
                break;
            }

            var stateNow = new StateVector(inertialNow, rel.Velocity + VelAt(vel, newBodyId));
            if (i > 0 && prevState is StateVector before && newBody.SphereOfInfluenceRadius > 0
                && TryFindMissedCrossing(bodies, newBody, elNew, prevT, t, prevPos, prevVel, before, pos, vel, stateNow, positionsNow, velocitiesNow, out _, out var missedUt))
            {
                tOutside = missedUt;
                captured = false;
                break;
            }

            prevState = stateNow;
            prevT = t;
            (prevPos, pos) = (pos, prevPos);
            (prevVel, vel) = (vel, prevVel);
            pts.Add(new Point(t, rel.Position, newBodyId));
        }

        // Plan 1570: a closed orbit is drawn as far as half a period, or its periapsis, but a sphere it meets after that (the transfer to the innermost planet meets its sphere after the
        // heliocentric periapsis) is part of the path: the walk goes on up to a full period for it, and the patch then ends at that crossing and the chain carries on into the sphere.
        if (captured && double.IsNaN(tOutside) && pts.Count >= 2 && changeUt is double lateChange && !clippedByGround)
        {
            var tEnd = pts[pts.Count - 1].Ut;
            if (lateChange - 1.0 > tEnd + 1.0)
            {
                var extra = TimesByTrueAnomaly(newBody.Mu, elNew, tEnd, lateChange - 1.0, System.Math.Max(8, samples / 4), 0.0);
                if (extra is not null)
                {
                    for (var k = 1; k < extra.Length; k++)
                    {
                        try
                        {
                            pts.Add(new Point(extra[k], TwoBody.StateFromElements(newBody.Mu, elNew, extra[k]).Position, newBodyId));
                        }
                        catch (ArgumentOutOfRangeException)
                        {
                            break;
                        }
                    }
                    captured = false;
                    tOutside = lateChange;
                }
            }
        }

        // A one-sample "patch" is just the crossing; not enough to draw.
        return pts.Count >= 2 ? pts : Array.Empty<Point>();
    }

    /// <summary>
    /// Plan 1558: whether the conic enters a child body's sphere of influence between two samples that both lie outside it. The sampled distance to a child bounds the closest the path can have
    /// come in between (the two can close at no more than their relative speed), and only when that bound reaches the sphere is the distance searched (a grid, then golden section) for a point inside.
    /// Gives the earliest such child and a time inside its sphere.
    /// </summary>
    private static bool TryFindMissedCrossing(
        IReadOnlyList<BodyRecord> bodies,
        BodyRecord current,
        OrbitalElements el,
        double t0,
        double t1,
        IReadOnlyDictionary<int, Vec3> pos0,
        IReadOnlyDictionary<int, Vec3> vel0,
        StateVector state0,
        IReadOnlyDictionary<int, Vec3> pos1,
        IReadOnlyDictionary<int, Vec3> vel1,
        StateVector state1,
        IReadOnlyDictionary<int, Vec3> positionsNow,
        IReadOnlyDictionary<int, Vec3>? velocitiesNow,
        out int bodyId,
        out double tInside)
    {
        bodyId = current.Id;
        tInside = t1;
        var dt = t1 - t0;
        if (!(dt > 0))
            return false;
        var bestT = double.PositiveInfinity;
        for (var k = 0; k < bodies.Count; k++)
        {
            var child = bodies[k];
            var soi = child.SphereOfInfluenceRadius;
            if (child.ParentId != current.Id || !(soi > 0) || !pos0.TryGetValue(child.Id, out var c0) || !pos1.TryGetValue(child.Id, out var c1))
                continue;
            var d0 = (state0.Position - c0).Magnitude;
            var d1 = (state1.Position - c1).Magnitude;
            // A child the path starts inside of (a patch begins at the edge of the sphere it came out of) is not one it is about to enter.
            if (d0 < soi)
                continue;
            // The two close at no more than the craft's fastest speed on this conic (its periapsis speed) plus the child's speed about the current body. The distance is then at least
            // (d0 + d1 - v * dt) / 2 inside the interval; an interval that bound clears is dropped, any other is halved (the earliest half first) until a sample is inside the sphere.
            var vChild = System.Math.Max((VelAt(vel0, child.Id) - VelAt(vel0, current.Id)).Magnitude, (VelAt(vel1, child.Id) - VelAt(vel1, current.Id)).Magnitude);
            var vMax = PeriapsisSpeed(current.Mu, el) + 1.2 * vChild;
            var evaluations = 0;

            double Dist(double t, out StateVector st, out Dictionary<int, Vec3> posAt)
            {
                st = default;
                posAt = null!;
                if (!TryInertial(bodies, current, el, t, positionsNow, velocitiesNow, out st, out posAt))
                    return double.PositiveInfinity;
                return posAt.TryGetValue(child.Id, out var c) ? (st.Position - c).Magnitude : double.PositiveInfinity;
            }

            double Search(double a, double da, double b, double db)
            {
                if (0.5 * (da + db - vMax * (b - a)) >= soi || b - a < 1.0 || ++evaluations > 400)
                    return double.NaN;
                var mid = 0.5 * (a + b);
                var dm = Dist(mid, out _, out _);
                if (dm < soi)
                    return mid;
                var left = Search(a, da, mid, dm);
                return double.IsNaN(left) ? Search(mid, dm, b, db) : left;
            }

            var tMin = Search(t0, d0, t1, d1);
            if (double.IsNaN(tMin) || tMin >= bestT)
                continue;
            if (Dist(tMin, out var stMin, out var posMin) is double.PositiveInfinity)
                continue;
            var dominant = SphereOfInfluence.SelectDominant(bodies, stMin.Position, posMin);
            if (dominant == current.Id)
                continue;
            bestT = tMin;
            bodyId = dominant;
        }

        if (double.IsInfinity(bestT))
            return false;
        tInside = bestT;
        return true;
    }

    /// <summary>Plan 1587: the evaluations one child may take in <see cref="TryFindLaterEntry"/> (a grazing pass slows the walk; this ends it).</summary>
    private const int LaterEntryEvaluations = 60000;

    /// <summary>
    /// Plan 1587: the first time in <paramref name="tFrom"/> to <paramref name="tTo"/> at which the closed conic <paramref name="el"/> about <paramref name="current"/> is inside the sphere of one of
    /// its child bodies, and the last time before it at which it was outside. Each child whose orbit's radial range overlaps the conic's is followed by safe advancement: the two cannot close faster than
    /// the sum of their periapsis speeds, so from a distance d the next time they can touch is (d - sphere) / that speed away, and the walk steps that far (never less than a twentieth of the sphere's
    /// crossing time, which no sphere falls between). Far from a meeting the steps are long, so a revolution costs tens to a few hundred evaluations, each two Kepler solutions.
    /// </summary>
    private static bool TryFindLaterEntry(
        IReadOnlyList<BodyRecord> bodies,
        BodyRecord current,
        OrbitalElements el,
        double tFrom,
        double tTo,
        IReadOnlyDictionary<int, Vec3> positionsNow,
        IReadOnlyDictionary<int, Vec3>? velocitiesNow,
        out double tOutside,
        out double tInside)
    {
        tOutside = tFrom;
        tInside = tTo;
        if (!(tTo > tFrom) || !(el.SemiMajorAxis > 0.0) || el.Eccentricity >= 1.0)
            return false;
        var rp = el.SemiMajorAxis * (1.0 - el.Eccentricity);
        var ra = el.SemiMajorAxis * (1.0 + el.Eccentricity);
        var vVessel = PeriapsisSpeed(current.Mu, el);
        var best = double.PositiveInfinity;
        for (var k = 0; k < bodies.Count; k++)
        {
            var child = bodies[k];
            var soi = child.SphereOfInfluenceRadius;
            if (child.ParentId != current.Id || !(soi > 0.0) || child.Ephemeris is not BodyEphemeris eph)
                continue;
            var ce = eph.Elements;
            if (!(ce.SemiMajorAxis > 0.0) || ce.Eccentricity >= 1.0)
                continue;
            if (rp > ce.SemiMajorAxis * (1.0 + ce.Eccentricity) + soi || ra < ce.SemiMajorAxis * (1.0 - ce.Eccentricity) - soi)
                continue;
            var vMax = vVessel + PeriapsisSpeed(current.Mu, ce);
            if (!(vMax > 0.0) || !double.IsFinite(vMax))
                continue;
            var minStep = 0.05 * soi / vMax;
            var t = tFrom;
            var lastOutside = tFrom;
            try
            {
                for (var n = 0; n < LaterEntryEvaluations && t < System.Math.Min(tTo, best); n++)
                {
                    var d = (TwoBody.StateFromElements(current.Mu, el, t).Position - TwoBody.StateFromElements(current.Mu, ce, t).Position).Magnitude;
                    if (d < soi)
                    {
                        if (TryInertial(bodies, current, el, t, positionsNow, velocitiesNow, out var st, out var pos)
                            && SphereOfInfluence.SelectDominant(bodies, st.Position, pos) != current.Id)
                        {
                            best = t;
                            tOutside = lastOutside;
                            tInside = t;
                            break;
                        }
                    }
                    else
                    {
                        lastOutside = t;
                    }
                    t += System.Math.Max((d - soi) / vMax, minStep);
                }
            }
            catch (ArgumentOutOfRangeException)
            {
            }
        }
        return !double.IsInfinity(best);
    }

    /// <summary>The fastest speed on a conic: at periapsis. Zero when it cannot be worked out.</summary>
    internal static double PeriapsisSpeed(double mu, OrbitalElements el)
    {
        var a = el.SemiMajorAxis;
        var e = el.Eccentricity;
        var v2 = e < 1.0 ? mu * (1.0 + e) / (a * (1.0 - e)) : mu * (e + 1.0) / (-a * (e - 1.0));
        return v2 > 0 && double.IsFinite(v2) ? System.Math.Sqrt(v2) : 0.0;
    }

    /// <summary>
    /// Plan 1558: the first time between <paramref name="t0"/> and <paramref name="t1"/> at which the conic <paramref name="el"/> about <paramref name="current"/> is inside the sphere of a body
    /// that is not <paramref name="current"/> (a child it meets), found by the search a sampled walk uses between its samples; the body then dominant there. For a caller that steps
    /// the clock in long jumps (rails warp) and would otherwise jump over a short crossing of a small moon's sphere.
    /// </summary>
    public static bool TryFindSoiEntry(
        IReadOnlyList<BodyRecord> bodies,
        BodyRecord current,
        OrbitalElements el,
        double t0,
        double t1,
        IReadOnlyDictionary<int, Vec3> positionsNow,
        IReadOnlyDictionary<int, Vec3>? velocitiesNow,
        out int bodyId,
        out double tInside)
    {
        bodyId = current.Id;
        tInside = t1;
        if (!(t1 > t0)
            || !TryInertial(bodies, current, el, t0, positionsNow, velocitiesNow, out var s0, out var p0)
            || !TryInertial(bodies, current, el, t1, positionsNow, velocitiesNow, out var s1, out var p1))
            return false;
        PositionsAt(bodies, t0, positionsNow, velocitiesNow, out _, out var v0);
        PositionsAt(bodies, t1, positionsNow, velocitiesNow, out _, out var v1);
        return TryFindMissedCrossing(bodies, current, el, t0, t1, p0, v0, s0, p1, v1, s1, positionsNow, velocitiesNow, out bodyId, out tInside);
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
        out StateVector? inertial,
        int iterations = 10)
    {
        // Keep the last *inside* time. Transition from an already-outside state
        // makes the first patch sample fail SelectDominant and we drop the
        // orange segment (the "you're about to hit this SOI" colour).
        tCross = t0;
        inertial = null;
        for (var n = 0; n < iterations; n++)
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
        // Plan 1558: even steps in true anomaly leave the sharp turn at the far end of a long ellipse (radius of curvature a(1-e^2), against a chord of r * dnu there: 20 times longer than the
        // bend at e 0.95) as a few straight segments. A dense candidate set is walked for the direction its velocity turns through, and the samples are spread evenly over that turning
        // (a quarter of the weight stays even in true anomaly, so a straight run is not left with one chord).
        const int denseFactor = 4;
        if (samples < 8)
            return TimesByTrueAnomalyEven(mu, el, tStart, tEnd, samples, rMax);
        var dense = TimesByTrueAnomalyEven(mu, el, tStart, tEnd, samples * denseFactor, rMax, evenEccentric: true);
        if (dense is null)
            return null;
        var times = new List<double>(dense);
        var param = new List<double>(dense.Length);
        for (var j = 0; j < dense.Length; j++)
            param.Add((double)j / (dense.Length - 1));
        var dirs = new List<Vec3>(dense.Length);
        const double stepTurn = 0.01; // a candidate step turns no more than this (0.6 degrees), found by halving the steps that turn more
        const int maxCandidates = 8000; // a near-radial pass (periapsis metres from the centre) turns half a revolution inside a fraction of a second: it takes the halvings to find it
        try
        {
            foreach (var t in dense)
            {
                var v = TwoBody.StateFromElements(mu, el, t).Velocity;
                var mag = v.Magnitude;
                if (!(mag > 0) || !double.IsFinite(mag))
                    return TimesByTrueAnomalyEven(mu, el, tStart, tEnd, samples, rMax);
                dirs.Add(v / mag);
            }

            for (var pass = 0; pass < 28 && times.Count < maxCandidates; pass++)
            {
                var added = false;
                var nextTimes = new List<double>(times.Count + 16);
                var nextParam = new List<double>(times.Count + 16);
                var nextDirs = new List<Vec3>(times.Count + 16);
                for (var j = 0; j < times.Count; j++)
                {
                    if (j > 0 && Turn(dirs[j - 1], dirs[j]) > stepTurn && times[j] - times[j - 1] > 1e-6)
                    {
                        var tm = 0.5 * (times[j - 1] + times[j]);
                        var vm = TwoBody.StateFromElements(mu, el, tm).Velocity;
                        var mm = vm.Magnitude;
                        if (mm > 0 && double.IsFinite(mm))
                        {
                            nextTimes.Add(tm);
                            nextParam.Add(0.5 * (param[j - 1] + param[j]));
                            nextDirs.Add(vm / mm);
                            added = true;
                        }
                    }
                    nextTimes.Add(times[j]);
                    nextParam.Add(param[j]);
                    nextDirs.Add(dirs[j]);
                }
                times = nextTimes;
                param = nextParam;
                dirs = nextDirs;
                if (!added)
                    break;
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            return TimesByTrueAnomalyEven(mu, el, tStart, tEnd, samples, rMax);
        }

        var m = times.Count;
        var measure = new double[m];
        var turn = 0.0;
        for (var j = 1; j < m; j++)
        {
            turn += Turn(dirs[j - 1], dirs[j]);
            measure[j] = turn;
        }
        if (!(turn > 1e-9))
            return TimesByTrueAnomalyEven(mu, el, tStart, tEnd, samples, rMax);
        for (var j = 0; j < m; j++)
            measure[j] = 0.75 * measure[j] / turn + 0.25 * param[j];
        var result = new double[samples];
        result[0] = times[0];
        var index = 0;
        for (var k = 1; k < samples - 1; k++)
        {
            var target = (double)k / (samples - 1);
            var next = index + 1;
            while (next < m - 1 && measure[next] < target)
                next++;
            // The nearer of the two candidates around the target, never one already used.
            if (next > index + 1 && System.Math.Abs(measure[next - 1] - target) < System.Math.Abs(measure[next] - target))
                next--;
            index = System.Math.Min(next, m - 1 - (samples - 1 - k));
            index = System.Math.Max(index, k);
            result[k] = times[index];
        }
        result[samples - 1] = times[m - 1];
        return result;
    }

    /// <summary>Plan 1573: the seconds from <paramref name="tFrom"/> until a hyperbola leaves (outbound) the radius <paramref name="radius"/>; false when it cannot be told or the path is already beyond it.</summary>
    private static bool TryHyperbolicSecondsToRadius(double mu, OrbitalElements el, double tFrom, double radius, out double seconds)
    {
        seconds = 0.0;
        var e = el.Eccentricity;
        var a = el.SemiMajorAxis;
        if (!(e > 1.0) || !(a < 0.0) || !(radius > 0.0))
            return false;
        var n = TwoBody.MeanMotion(mu, a);
        if (!(n > 0.0) || !double.IsFinite(n))
            return false;
        var p = a * (1.0 - e * e);
        var cosNu = (p / radius - 1.0) / e;
        if (!(cosNu > -1.0 && cosNu < 1.0))
            return false;
        var coshF = (e + cosNu) / (1.0 + e * cosNu);
        if (!(coshF >= 1.0))
            return false;
        var f = System.Math.Acosh(coshF);
        var mCap = e * System.Math.Sinh(f) - f;
        var m0 = el.MeanAnomaly + n * (tFrom - el.Epoch);
        seconds = (mCap - m0) / n;
        return double.IsFinite(seconds);
    }

    private static double Turn(Vec3 a, Vec3 b) =>
        System.Math.Acos(System.Math.Clamp(a.X * b.X + a.Y * b.Y + a.Z * b.Z, -1.0, 1.0));

    private static double[]? TimesByTrueAnomalyEven(double mu, OrbitalElements el, double tStart, double tEnd, int samples, double rMax, bool evenEccentric = false)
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
                // Plan 1558: the candidates of the turning-spaced walk are even in eccentric anomaly, which turns the same few degrees a step at both ends of the major axis.
                var ea = evenEccentric
                    ? EllipticEFromNu(nu0, e) + (EllipticEFromNu(nu1, e) - EllipticEFromNu(nu0, e)) * i / denom
                    : EllipticEFromNu(nu, e);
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
    internal static void PositionsAt(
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
