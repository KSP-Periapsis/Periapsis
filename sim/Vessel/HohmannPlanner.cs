// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Plan and execute coplanar Hohmann transfers for near-circular vessels using existing manoeuvre APIs.
/// </summary>
public static class HohmannPlanner
{
    /// <summary>Maximum eccentricity treated as circular for planning.</summary>
    public const double CircularEccentricityTolerance = 1e-6;

    /// <summary>
    /// Eccentricity ceiling for piloted Hohmann planning. Wider than CircularEccentricityTolerance
    /// (1e-6) because hand-flown circularisation lands at e ≈ 1e-3…1e-2. At e = 0.02 the circular
    /// approximation admits ~2% Δv error — acceptable because 023d nodes are editable.
    /// </summary>
    public const double PilotedEccentricityTolerance = 0.02;

    /// <summary>
    /// Mutual-inclination ceiling for piloted Hohmann planning (5° in radians).
    /// Wider than DefaultCoplanarToleranceRadians (1e-6) because hand-flown launches are a few
    /// degrees off any given plane. Plane change is still ignored — the transfer stays coplanar
    /// with the chaser. Documented as "coplanar approximation" in the HUD.
    /// </summary>
    public const double PilotedCoplanarToleranceRadians = 5.0 * System.Math.PI / 180.0;

    /// <summary>Height above the target body surface the planner aims the closest approach at (m).</summary>
    public const double DesiredClosestApproachAltitudeMetres = 100_000.0;

    /// <summary>
    /// Plan 384: walks the planned departure burn through the patched conics and returns the closest approach to the target body (m from its centre) when the
    /// path enters its sphere and gets to periapsis inside it, else null.
    /// </summary>
    public static double? ClosestApproach(
        RailsVessel chaser, IReadOnlyList<BodyRecord> bodies, int targetBodyId, TransferAimResult aim) =>
        ClosestApproach(chaser, bodies, targetBodyId, aim, out _);

    /// <summary>
    /// As <see cref="ClosestApproach(RailsVessel, IReadOnlyList{BodyRecord}, int, TransferAimResult)"/>, and <paramref name="escapes"/> says the path afterwards leaves the sphere
    /// the chaser started in (a pass on the leading side of the target gains energy and can throw the craft out; the trailing side keeps it bound).
    /// </summary>
    public static double? ClosestApproach(
        RailsVessel chaser, IReadOnlyList<BodyRecord> bodies, int targetBodyId, TransferAimResult aim, out bool escapes)
    {
        escapes = false;
        var dominant = FindBody(bodies, chaser.DominantBodyId);
        var (pos, vel) = BodyPropagator.ComputeAll(bodies, aim.DepartureUt);
        var atBurn = new RailsVessel(chaser.DominantBodyId, chaser.Elements, aim.DepartureUt);
        RailsVessel after;
        try
        {
            after = RailsPropagator.ApplyImpulsiveDeltaVLocal(atBurn, bodies, pos, aim.DeltaVPrograde, 0.0, 0.0, vel);
        }
        catch (ArgumentException)
        {
            return null;
        }
        var path = ForwardOrbitPath.Sample(after, bodies, pos, vel, aim.DepartureUt, 1024, dominant.EquatorialRadius ?? 0.0, revolutions: 1);
        foreach (var patch in path.Patches)
        {
            if (patch.BodyId != targetBodyId && patch.BodyId != chaser.DominantBodyId)
                escapes = true;
        }
        foreach (var patch in path.Patches)
        {
            if (patch.BodyId != targetBodyId)
                continue;
            var body = FindBody(bodies, patch.BodyId);
            return PatchGeometry.TryPeriapsis(body.Mu, patch, out var radius, out _, out _) ? radius : null;
        }
        return null;
    }

    /// <summary>Earliest departure burn after "now" (s): a node at this instant could not be flown.</summary>
    public const double MinimumDepartureLeadSeconds = 60.0;

    /// <summary>
    /// Plan two local-prograde manoeuvre nodes: burn 1 at current UT, burn 2 at UT + T_t.
    /// Vessel must be nearly circular about its dominant body.
    /// </summary>
    public static (ManoeuvreNode Node1, ManoeuvreNode Node2, HohmannTransferResult Transfer) Plan(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        double targetRadius)
    {
        Guard.ThrowIfNull(vessel);
        Guard.ThrowIfNull(bodies);

        var body = FindBody(bodies, vessel.DominantBodyId);
        if (vessel.Elements.Eccentricity > CircularEccentricityTolerance)
            throw new InvalidOperationException(
                $"Hohmann planner requires near-circular orbit (e ≤ {CircularEccentricityTolerance}); e={vessel.Elements.Eccentricity}.");

        if (vessel.Elements.SemiMajorAxis <= 0)
            throw new InvalidOperationException("Hohmann planner requires elliptical a > 0.");

        // For e ≈ 0, circular radius ≈ a (also ≈ |r| at any anomaly)
        var r1 = vessel.Elements.SemiMajorAxis;
        var transfer = HohmannTransfer.Plan(body.Mu, r1, targetRadius);

        var node1 = new ManoeuvreNode(
            vessel.UniversalTime,
            transfer.DeltaV1Prograde,
            DeltaVNormal: 0,
            DeltaVRadial: 0);

        var node2 = new ManoeuvreNode(
            vessel.UniversalTime + transfer.TransferTime,
            transfer.DeltaV2Prograde,
            DeltaVNormal: 0,
            DeltaVRadial: 0);

        return (node1, node2, transfer);
    }

    /// <summary>
    /// Plan then execute both Hohmann burns via <see cref="RailsPropagator.ExecuteManoeuvre"/>.
    /// </summary>
    public static RailsVessel Execute(
        RailsVessel vessel,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        double targetRadius,
        double maxStep,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null)
    {
        var (node1, node2, _) = Plan(vessel, bodies, targetRadius);
        var after1 = RailsPropagator.ExecuteManoeuvre(
            vessel, bodies, bodyPositionsInertial, node1, maxStep, bodyVelocitiesInertial);
        return RailsPropagator.ExecuteManoeuvre(
            after1, bodies, bodyPositionsInertial, node2, maxStep, bodyVelocitiesInertial);
    }

    /// <summary>
    /// Plan a Hohmann transfer from a chaser vessel to another body (moon/planet) orbiting the same parent.
    /// Returns false with a <paramref name="failureReason"/> for player-facing errors (bad target, out of tolerance).
    /// Programmer errors (null args) still throw.
    /// </summary>
    public static bool TryPlanToBody(
        RailsVessel chaser,
        IReadOnlyList<BodyRecord> bodies,
        int targetBodyId,
        out HohmannPlanToBodyResult? result,
        out string? failureReason,
        bool waitForInPlaneWindow = false,
        bool asap = false)
    {
        Guard.ThrowIfNull(chaser);
        Guard.ThrowIfNull(bodies);

        result = null;
        failureReason = null;

        // 1. Target body exists
        BodyRecord? targetBody = null;
        foreach (var b in bodies)
        {
            if (b.Id == targetBodyId) { targetBody = b; break; }
        }
        if (targetBody is null)
        {
            failureReason = $"Target body id {targetBodyId} not found in catalogue.";
            return false;
        }

        // 2. Target has an ephemeris
        if (targetBody.Value.Ephemeris is not { } eph)
        {
            failureReason = $"Target body id {targetBodyId} has no ephemeris (root body?).";
            return false;
        }

        // 3. Find common ancestor for the transfer
        // Intra-SOI: target orbits the chaser's dominant body (e.g., moon-to-moon around a planet)
        // Interplanetary: target is a sibling of the chaser's dominant body (e.g., planet-to-planet around the star)
        int transferCenterId;
        OrbitalElements chaserElementsAboutCenter;
        OrbitalElements targetElementsAboutCenter;
        double centerMu;

        if (targetBody.Value.ParentId == chaser.DominantBodyId)
        {
            // Intra-SOI transfer: both orbit the dominant body
            transferCenterId = chaser.DominantBodyId;
            chaserElementsAboutCenter = chaser.Elements;
            targetElementsAboutCenter = eph.Elements;
            var centerBody = FindBody(bodies, transferCenterId);
            centerMu = centerBody.Mu;
        }
        else
        {
            // Interplanetary transfer: both orbit the common ancestor (the star)
            var dominantBody = FindBody(bodies, chaser.DominantBodyId);
            if (!dominantBody.ParentId.HasValue)
            {
                failureReason = $"Cannot plan interplanetary transfer: dominant body {chaser.DominantBodyId} has no parent.";
                return false;
            }
            transferCenterId = dominantBody.ParentId.Value;

            // Get the dominant body's elements about the star
            if (dominantBody.Ephemeris is not { } dominantEph)
            {
                failureReason = $"Dominant body {chaser.DominantBodyId} has no ephemeris.";
                return false;
            }
            chaserElementsAboutCenter = dominantEph.Elements;
            targetElementsAboutCenter = eph.Elements;
            var centerBody = FindBody(bodies, transferCenterId);
            centerMu = centerBody.Mu;
        }

        // Eccentricity ignored — plan using semi-major axis as circular radius.
        // The transfer will be approximate for eccentric orbits, but usable.

        // 4. Relative inclination: no longer a refusal (plan 384). The transfer is planned in the chaser's own plane and the
        // angle is reported so the caller can warn that the planes differ.
        var relativeInclination = TransferAim.RelativeInclination(
            centerMu, chaserElementsAboutCenter, targetElementsAboutCenter, chaser.UniversalTime);

        // Intra-SOI transfer (plan 384): aim from the real states at the burn time, any eccentricity.
        if (targetBody.Value.ParentId == chaser.DominantBodyId)
        {
            var soi = targetBody.Value.SphereOfInfluenceRadius;
            // Plan 1581: an orbit that overlaps the target's radius range (no circular parking orbit to plan from) is planned by the Lambert search over the departure point and flight time.
            // Plan 1584: so is every orbit about the star towards a planet (the search also finds a phasing transfer over several turns, the cheapest or, with ASAP, the soonest at about that cost).
            bool TryOverlap(out HohmannPlanToBodyResult? overlapPlan)
            {
                overlapPlan = null;
                if (!OrbitOverlapTransfer.TryPlan(centerMu, chaserElementsAboutCenter, targetElementsAboutCenter, chaser.UniversalTime, MinimumDepartureLeadSeconds, soi, 0.0, out var overlap, asap)
                    || !(overlap.MissMetres < 0.5 * System.Math.Max(soi, 1.0)))
                    return false;
                // Plan 1590: the Lambert path aims at a point off the centre by a fixed share of the sphere, which the target's pull bends to wherever it likes (the drawn encounter of such a plan was an impact
                // with a planned "closest approach" of 963 km): the aim offset is solved until the periapsis the map draws is the wanted height above the surface.
                double? overlapPe = null;
                var tgt = targetBody.Value;
                var startOffset = SafeEncounter.StartOffset(tgt, overlap.ArrivalSpeed);
                var solved = false;
                var planned = overlap;
                // The radially outward side first; a slow arrival (the target's pull bends the path a lot) can have its periapsis fall as the offset grows on one side, then the other side is solved.
                // Each side is solved on the direct patched-conic construction round the arrival (cheap), then the map's own path (several turns of search, tens of ms) finishes from there.
                foreach (var side in new[] { 1.0, -1.0 })
                {
                    var offset = 0.0;
                    ManoeuvreNode? NodeAt(double off)
                    {
                        offset = off;
                        return OrbitOverlapTransfer.TryAimedNode(centerMu, chaserElementsAboutCenter, targetElementsAboutCenter, planned, side * off, out var aimedNode, out _, out _) ? aimedNode : null;
                    }
                    if (!SafeEncounter.TrySolve(
                            NodeAt,
                            _ => OrbitOverlapTransfer.QuickPeriapsis(centerMu, chaserElementsAboutCenter, targetElementsAboutCenter, tgt.Mu, soi, planned, side * offset),
                            tgt, startOffset, out var quickNode, out _, maxEvaluations: 30))
                        continue;
                    var quickOffset = offset;
                    if (SafeEncounter.TrySolve(NodeAt, n => SafeEncounter.DrawnPeriapsis(chaser, bodies, n, targetBodyId), tgt, quickOffset, out var safeNode, out var safePe, maxEvaluations: 8))
                    {
                        overlap = planned with { Node = safeNode };
                        overlapPe = safePe;
                        solved = true;
                        break;
                    }
                    overlap = planned with { Node = quickNode };
                }
                if (!solved)
                    overlapPe = SafeEncounter.DrawnPeriapsis(chaser, bodies, overlap.Node, targetBodyId);
                var overlapTransfer = new HohmannTransferResult(
                    overlap.Node.DeltaVPrograde, 0.0, overlap.TransferSemiMajorAxis, overlap.ArrivalUt - overlap.Node.UniversalTime, overlap.DepartureRadius, overlap.ArrivalRadius, centerMu);
                var overlapArrive = new ManoeuvreNode(overlap.ArrivalUt, 0.0, DeltaVNormal: 0, DeltaVRadial: 0);
                overlapPlan = new HohmannPlanToBodyResult(
                    overlap.Node, overlapArrive, overlapTransfer, overlap.Node.UniversalTime - chaser.UniversalTime, targetBodyId, relativeInclination, overlapPe);
                return true;
            }
            var nearChaserOrbit = targetElementsAboutCenter.SemiMajorAxis > 0.75 * TwoBody.PeriapsisRadius(chaserElementsAboutCenter.SemiMajorAxis, chaserElementsAboutCenter.Eccentricity)
                && targetElementsAboutCenter.SemiMajorAxis < 1.33 * TwoBody.ApoapsisRadius(chaserElementsAboutCenter.SemiMajorAxis, chaserElementsAboutCenter.Eccentricity);
            if (IsPlanetOfStar(bodies, targetBody.Value) && nearChaserOrbit && TryOverlap(out var starPlan))
            {
                result = starPlan;
                return true;
            }
            if (!TransferAim.TryAim(
                    centerMu, chaserElementsAboutCenter, targetElementsAboutCenter,
                    chaser.UniversalTime, MinimumDepartureLeadSeconds, soi, 0.0, out var aim, out var aimFailure, 0.0, waitForInPlaneWindow))
            {
                if (TryOverlap(out var overlapPlan))
                {
                    result = overlapPlan;
                    return true;
                }
                failureReason = aimFailure;
                return false;
            }
            var closest = ClosestApproach(chaser, bodies, targetBodyId, aim, out var closestEscapes);
            // Aimed at the centre the path flies into the body: shift the aim along the target orbit until the closest approach is a safe height.
            if (closest is double c0 && targetBody.Value.EquatorialRadius is double bodyRadius && soi > 0)
            {
                var wanted = bodyRadius + DesiredClosestApproachAltitudeMetres;
                if (c0 < wanted)
                {
                    // Gravity bends a slow arrival toward the body, so the closest approach is not simply the miss distance: it is nearly zero for one
                    // offset (not zero) and grows either side. Scan the offsets, keep the trial nearest the wanted height that clears the surface, then
                    // narrow around it.
                    var bestAim = aim;
                    var bestClosest = closest;
                    var bestOffset = 0.0;
                    var bestEscapes = closestEscapes;
                    var safe = bodyRadius + 10_000.0;
                    bool Consider(double offset)
                    {
                        if (!TransferAim.TryAim(
                                centerMu, chaserElementsAboutCenter, targetElementsAboutCenter,
                                chaser.UniversalTime, MinimumDepartureLeadSeconds, soi, offset, out var trial, out _, 0.0, waitForInPlaneWindow)
                            || ClosestApproach(chaser, bodies, targetBodyId, trial, out var trialEscapes) is not double cm || cm < safe)
                            return false;
                        // A path that stays bound beats one thrown out of the sphere; then the nearer to the wanted height.
                        var better = bestClosest is not double bc || bc < safe
                            || (bestEscapes && !trialEscapes)
                            || (bestEscapes == trialEscapes && System.Math.Abs(cm - wanted) < System.Math.Abs(bc - wanted));
                        if (better)
                        {
                            bestAim = trial;
                            bestClosest = cm;
                            bestOffset = offset;
                            bestEscapes = trialEscapes;
                            return true;
                        }
                        return false;
                    }
                    for (var offset = -0.4; offset <= 0.4001; offset += 0.04)
                        Consider(offset);
                    for (var step = 0.02; step > 0.001; step *= 0.5)
                    {
                        var centre = bestOffset;
                        Consider(centre - step);
                        Consider(centre + step);
                    }
                    aim = bestAim;
                    closest = bestClosest;
                }
            }
            var hohmann = HohmannTransfer.Plan(centerMu, aim.DepartureRadius, aim.TargetRadius);
            var aimed = new HohmannTransferResult(
                aim.DeltaVPrograde, hohmann.DeltaV2Prograde, aim.TransferSemiMajorAxis, aim.ArrivalUt - aim.DepartureUt,
                aim.DepartureRadius, aim.TargetRadius, centerMu);
            var depart = new ManoeuvreNode(aim.DepartureUt, aim.DeltaVPrograde, DeltaVNormal: 0, DeltaVRadial: 0);
            var arrive = new ManoeuvreNode(aim.ArrivalUt, hohmann.DeltaV2Prograde, DeltaVNormal: 0, DeltaVRadial: 0);
            result = new HohmannPlanToBodyResult(
                depart, arrive, aimed, aim.DepartureUt - chaser.UniversalTime, targetBodyId, relativeInclination, closest);
            return true;
        }

        // 7. Compute Hohmann transfer
        var r1 = chaserElementsAboutCenter.SemiMajorAxis;
        var r2 = targetElementsAboutCenter.SemiMajorAxis;
        var transfer = HohmannTransfer.Plan(centerMu, r1, r2);

        // 8. Compute wait time using the new piloted tolerance parameter
        // Plan 1570: the phase is the one at the chaser's time (the planets' elements give their anomaly at their own epoch, which is not now once the clock has run).
        var wait = HohmannPhase.TimeToHohmannPhase(
            AtTime(chaserElementsAboutCenter, centerMu, chaser.UniversalTime), AtTime(targetElementsAboutCenter, centerMu, chaser.UniversalTime), centerMu,
            eccentricityTolerance: PilotedEccentricityTolerance);

        // 9. Build manoeuvre nodes
        // For interplanetary transfers the Hohmann Δv is heliocentric (the velocity
        // change at the planet's orbital radius in the star's gravity field).  The
        // vessel, however, is in a parking orbit around the planet and must escape
        // the planet's gravity well first.  The patched-conic method converts the
        // heliocentric Δv into the actual burn magnitude from the parking orbit:
        //   v_inf  = |Δv_helio|   (hyperbolic excess speed needed)
        //   v_burn = √(v_inf² + 2μ_planet/r_park) − v_circular
        double burnDeltaV = transfer.DeltaV1Prograde;
        if (targetBody.Value.ParentId != chaser.DominantBodyId)
        {
            var dominantBody = FindBody(bodies, chaser.DominantBodyId);
            var vInf = System.Math.Abs(transfer.DeltaV1Prograde);
            var vCirc = System.Math.Sqrt(dominantBody.Mu / chaser.Elements.SemiMajorAxis);
            var vBurn = System.Math.Sqrt(
                vInf * vInf + 2.0 * dominantBody.Mu / chaser.Elements.SemiMajorAxis);
            burnDeltaV = vBurn - vCirc;
        }

        var node1 = new ManoeuvreNode(
            chaser.UniversalTime + wait,
            burnDeltaV,
            DeltaVNormal: 0,
            DeltaVRadial: 0);
        double? predicted = null;

        // Plan 1570: from a parking orbit about a planet the burn is timed within the orbit so the escape leaves along (or against) the planet's motion, and the time, the Δv and a normal
        // component are adjusted until the path passes inside the target's sphere of influence.
        // Plan 1581: first the cheapest transfer at the window the alarm clock reports (or, with <paramref name="asap"/>, the earliest departure that costs about as much);
        // the older aim (the burn walked until the path touches the target's sphere) is what is left when that search finds no encounter.
        if (targetBody.Value.ParentId != chaser.DominantBodyId
            && FindBody(bodies, chaser.DominantBodyId) is var homeBody0 && homeBody0.ParentId is int starId0
            && CheapestTransfer.TryPlan(chaser, bodies, homeBody0, FindBody(bodies, starId0), targetBody.Value,
                Periapsis.Sim.Transfer.TransferWindows.Next(bodies, homeBody0.Id, targetBodyId, chaser.UniversalTime, out _) is { } window ? window.DepartureUt : chaser.UniversalTime + wait,
                System.Math.Abs(transfer.DeltaV1Prograde), transfer.TransferTime, asap, out var cheapest)
            && cheapest.MissMetres < InterplanetaryAim.GoodShareOfSphere * targetBody.Value.SphereOfInfluenceRadius)
        {
            node1 = cheapest.Node;
            wait = node1.UniversalTime - chaser.UniversalTime;
            predicted = PredictedPeriapsis(chaser, bodies, node1, targetBodyId);
            var transferSeconds = cheapest.ArrivalUt - node1.UniversalTime;
            var arrive = new ManoeuvreNode(cheapest.ArrivalUt, transfer.DeltaV2Prograde, DeltaVNormal: 0, DeltaVRadial: 0);
            result = new HohmannPlanToBodyResult(node1, arrive, transfer with { TransferTime = transferSeconds }, wait, targetBodyId, relativeInclination, predicted);
            return true;
        }

        if (targetBody.Value.ParentId != chaser.DominantBodyId
            && FindBody(bodies, chaser.DominantBodyId) is var homeBody && homeBody.ParentId is int starId
            && InterplanetaryAim.TryAim(chaser, bodies, homeBody, FindBody(bodies, starId), targetBody.Value, chaser.UniversalTime + wait, transfer.DeltaV1Prograde, burnDeltaV, transfer.TransferTime, waitForInPlaneWindow ? InterplanetaryAim.InPlaneWindows : InterplanetaryAim.DefaultWindows, out var planetAim))
        {
            node1 = planetAim.Node;
            wait = node1.UniversalTime - chaser.UniversalTime;
            predicted = PredictedPeriapsis(chaser, bodies, node1, targetBodyId);
        }

        var node2 = new ManoeuvreNode(
            node1.UniversalTime + transfer.TransferTime,
            transfer.DeltaV2Prograde,
            DeltaVNormal: 0,
            DeltaVRadial: 0);

        result = new HohmannPlanToBodyResult(node1, node2, transfer, wait, targetBodyId, relativeInclination, predicted);
        return true;
    }

    /// <summary>True when <paramref name="body"/> orbits a body that orbits nothing (a planet of the star, not a moon).</summary>
    public static bool IsPlanetOfStar(IReadOnlyList<BodyRecord> bodies, BodyRecord body)
    {
        if (!body.ParentId.HasValue)
            return false;
        foreach (var b in bodies)
        {
            if (b.Id == body.ParentId.Value)
                return !b.ParentId.HasValue;
        }
        return false;
    }

    /// <summary>The elements of an orbit with the mean anomaly it has at <paramref name="ut"/> (epoch moved to it).</summary>
    private static OrbitalElements AtTime(OrbitalElements el, double mu, double ut)
    {
        if (!(el.SemiMajorAxis > 0.0) || el.Eccentricity >= 1.0)
            return el;
        var n = TwoBody.MeanMotion(mu, el.SemiMajorAxis);
        return el with { MeanAnomaly = OrbitalMath.WrapTwoPi(el.MeanAnomaly + n * (ut - el.Epoch)), Epoch = ut };
    }

    /// <summary>The closest approach (periapsis radius, m from its centre) the path after <paramref name="node"/> has inside <paramref name="targetBodyId"/>'s sphere, or null when it does not enter it.</summary>
    private static double? PredictedPeriapsis(RailsVessel chaser, IReadOnlyList<BodyRecord> bodies, ManoeuvreNode node, int targetBodyId)
    {
        return SafeEncounter.DrawnPeriapsis(chaser, bodies, node, targetBodyId, 1024);
    }

    /// <summary>The <see cref="HohmannPlanToBodyResult.TargetBodyId"/> of a plan to a vessel's orbit (plan 870): no body.</summary>
    public const int NoTargetBody = -1;

    /// <summary>
    /// Plan 870: the departure burn to a target <b>orbit</b> about the chaser's own dominant body (a station, an asteroid, a vessel): aimed from the real states
    /// at the burn time (<see cref="TransferAim.TryAim"/>, any eccentricity), with no sphere-of-influence offset search (a vessel has none). Only the departure
    /// node is meant to be added; no plane change (<see cref="HohmannPlanToBodyResult.RelativeInclinationRadians"/> is reported for the warning).
    /// </summary>
    public static bool TryPlanToOrbit(
        RailsVessel chaser,
        IReadOnlyList<BodyRecord> bodies,
        OrbitalElements target,
        out HohmannPlanToBodyResult? result,
        out string? failureReason)
    {
        Guard.ThrowIfNull(chaser);
        Guard.ThrowIfNull(bodies);
        result = null;
        var mu = FindBody(bodies, chaser.DominantBodyId).Mu;
        // A vessel's window comes once a synodic period, which is more than the chaser's own orbit when the two orbits are close: look that far (at most 50 orbits).
        double search = 0.0;
        if (chaser.Elements.SemiMajorAxis > 0 && target.SemiMajorAxis > 0)
        {
            var dn = System.Math.Abs(TwoBody.MeanMotion(mu, chaser.Elements.SemiMajorAxis) - TwoBody.MeanMotion(mu, target.SemiMajorAxis));
            var chaserPeriod = TwoBody.Period(mu, chaser.Elements.SemiMajorAxis);
            search = System.Math.Min(1.5 * OrbitalMath.TwoPi / System.Math.Max(1e-12, dn), 50.0 * chaserPeriod);
        }
        if (!TransferAim.TryAim(mu, chaser.Elements, target, chaser.UniversalTime, MinimumDepartureLeadSeconds, 0.0, 0.0, out var aim, out failureReason, search))
            return false;
        var hohmann = HohmannTransfer.Plan(mu, aim.DepartureRadius, aim.TargetRadius);
        var aimed = new HohmannTransferResult(
            aim.DeltaVPrograde, hohmann.DeltaV2Prograde, aim.TransferSemiMajorAxis, aim.ArrivalUt - aim.DepartureUt,
            aim.DepartureRadius, aim.TargetRadius, mu);
        var depart = new ManoeuvreNode(aim.DepartureUt, aim.DeltaVPrograde, DeltaVNormal: 0, DeltaVRadial: 0);
        var arrive = new ManoeuvreNode(aim.ArrivalUt, hohmann.DeltaV2Prograde, DeltaVNormal: 0, DeltaVRadial: 0);
        result = new HohmannPlanToBodyResult(
            depart, arrive, aimed, aim.DepartureUt - chaser.UniversalTime, NoTargetBody, aim.RelativeInclinationRadians, null);
        return true;
    }

    private static BodyRecord FindBody(IReadOnlyList<BodyRecord> bodies, int id)
    {
        foreach (var b in bodies)
        {
            if (b.Id == id)
                return b;
        }

        throw new InvalidOperationException($"Unknown body id {id}.");
    }
}

/// <summary>
/// Successful result of <see cref="HohmannPlanner.TryPlanToBody"/>: two manoeuvre nodes,
/// the underlying Hohmann transfer, the phasing wait time, and the target body id.
/// </summary>
public readonly record struct HohmannPlanToBodyResult(
    ManoeuvreNode Node1,
    ManoeuvreNode Node2,
    HohmannTransferResult Transfer,
    double WaitTime,
    int TargetBodyId,
    double RelativeInclinationRadians = 0.0,
    double? PredictedClosestApproachMetres = null);

/// <summary>
/// Player-facing failure from <see cref="HohmannPlanner.TryPlanToBody"/> (bad target, out of tolerance, etc.).
/// </summary>
public readonly record struct HohmannPlanToBodyFailure(string Reason);
